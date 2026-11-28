"""
Calibración de la cámara con un damero (método de Zhang, 2000), con OpenCV.

Modelo: cámara pinhole + distorsión de Brown-Conrady (radial k1, k2, k3 y tangencial p1, p2).

    [u, v, 1]^T ~ K [R | t] [X, Y, Z, 1]^T          K = [[fx, 0, cx], [0, fy, cy], [0, 0, 1]]

Pasos:
  1. En cada foto se buscan las esquinas interiores del damero (findChessboardCorners) y se
     refinan a precisión subpíxel (cornerSubPix). Si el detector clásico falla se prueba el
     de OpenCV basado en sectores (findChessboardCornersSB).
  2. Cada esquina tiene una posición 3D conocida en el plano del damero (Z = 0), en milímetros.
  3. calibrateCamera estima K, los coeficientes de distorsión y la pose (R, t) de cada foto
     minimizando el error de reproyección (Levenberg-Marquardt).
  4. El error de reproyección por foto dice qué fotos encajan peor; opcionalmente se descartan
     las que superan un umbral y se recalibra.

Elección del modelo de distorsión: con pocas fotos y un damero pequeño, el modelo completo
(k1, k2, p1, p2, k3) sobreajusta: baja el error sobre las propias fotos pero los términos
tangenciales desplazan el centro óptico. Por eso se comparan varios modelos con validación cruzada
dejando una foto fuera: se calibra sin ella, se estima su pose con solvePnP y se mide cuánto se
equivoca al reproyectarla. Gana el modelo con menor error en las fotos que no ha visto.

El tamaño del cuadro solo fija la escala de las traslaciones: K y la distorsión no dependen de él.
"""

from __future__ import annotations

import json
import math
from dataclasses import dataclass, field
from datetime import datetime
from pathlib import Path
from typing import Callable, Dict, Iterable, List, Optional, Sequence, Tuple

import cv2
import numpy as np

Pattern = Tuple[int, int]      # esquinas interiores (columnas, filas)
Size = Tuple[int, int]         # (ancho, alto) en píxeles

SUBPIX_WINDOW = (11, 11)
SUBPIX_CRITERIA = (cv2.TERM_CRITERIA_EPS + cv2.TERM_CRITERIA_MAX_ITER, 30, 1e-3)
CLASSIC_FLAGS = cv2.CALIB_CB_ADAPTIVE_THRESH | cv2.CALIB_CB_NORMALIZE_IMAGE
SB_FLAGS = cv2.CALIB_CB_NORMALIZE_IMAGE | cv2.CALIB_CB_EXHAUSTIVE | cv2.CALIB_CB_ACCURACY
MIN_VIEWS = 3
IMAGE_EXTENSIONS = (".jpg", ".jpeg", ".png", ".bmp")

_RADIAL_K1K2 = cv2.CALIB_FIX_K3 | cv2.CALIB_ZERO_TANGENT_DIST
# Modelos de distorsión candidatos, del más complejo al más sencillo: nombre -> (flags, descripción)
MODELS = {
    "completo": (0, "k1, k2, p1, p2, k3 · centro libre"),
    "k1k2_tangencial": (cv2.CALIB_FIX_K3, "k1, k2, p1, p2 · centro libre"),
    "k1k2": (_RADIAL_K1K2, "k1, k2 · centro libre"),
    "k1k2_centro": (_RADIAL_K1K2 | cv2.CALIB_FIX_PRINCIPAL_POINT, "k1, k2 · centro en el centro de la imagen"),
    "k1_centro": (_RADIAL_K1K2 | cv2.CALIB_FIX_K2 | cv2.CALIB_FIX_PRINCIPAL_POINT | cv2.CALIB_FIX_ASPECT_RATIO,
                  "k1 · centro en el centro de la imagen · fx = fy"),
}
AUTO_MODEL = "auto"


def parse_pattern(text: str) -> Pattern:
    """'6x8' -> (6, 8): esquinas interiores (columnas x filas), no cuadros."""
    try:
        cols, rows = (int(part) for part in text.lower().replace("×", "x").split("x"))
    except ValueError as exc:
        raise ValueError(f"patrón inválido {text!r}: se espera COLUMNASxFILAS, p. ej. 6x8") from exc
    if cols < 2 or rows < 2:
        raise ValueError(f"patrón inválido {text!r}: hacen falta al menos 2x2 esquinas")
    return cols, rows


def board_object_points(pattern: Pattern, square_size: float) -> np.ndarray:
    """Coordenadas 3D (N, 3) de las esquinas en el plano del damero, en el orden en que las da OpenCV
    (fila a fila: primero varía la columna)."""
    cols, rows = pattern
    points = np.zeros((cols * rows, 3), np.float32)
    points[:, :2] = np.mgrid[0:cols, 0:rows].T.reshape(-1, 2) * float(square_size)
    return points


def find_board_corners(gray: np.ndarray, pattern: Pattern) -> Optional[np.ndarray]:
    """Esquinas interiores (N, 1, 2) con precisión subpíxel, o None si no se ve el damero entero."""
    if gray.ndim == 3:
        gray = cv2.cvtColor(gray, cv2.COLOR_BGR2GRAY)
    found, corners = cv2.findChessboardCorners(gray, pattern, flags=CLASSIC_FLAGS)
    if found:
        return cv2.cornerSubPix(gray, corners, SUBPIX_WINDOW, (-1, -1), SUBPIX_CRITERIA)
    found, corners = cv2.findChessboardCornersSB(gray, pattern, flags=SB_FLAGS)
    return corners.astype(np.float32) if found else None


@dataclass
class CalibrationResult:
    image_size: Size
    pattern: Pattern
    square_size_mm: float
    camera_matrix: np.ndarray
    dist_coeffs: np.ndarray
    rms_px: float
    view_names: List[str]
    view_errors_px: List[float]
    model: str = "completo"
    std_fx_fy_cx_cy: Tuple[float, float, float, float] = (0.0, 0.0, 0.0, 0.0)   # desviación típica (px)
    cv_error_px: Optional[float] = None          # error medio dejando una foto fuera
    model_scores: Dict[str, float] = field(default_factory=dict)                # modelo -> cv_error_px
    rvecs: List[np.ndarray] = field(default_factory=list, repr=False)
    tvecs: List[np.ndarray] = field(default_factory=list, repr=False)
    rejected: List[str] = field(default_factory=list)

    @property
    def fx(self) -> float:
        return float(self.camera_matrix[0, 0])

    @property
    def fy(self) -> float:
        return float(self.camera_matrix[1, 1])

    @property
    def cx(self) -> float:
        return float(self.camera_matrix[0, 2])

    @property
    def cy(self) -> float:
        return float(self.camera_matrix[1, 2])

    @property
    def fov_deg(self) -> Tuple[float, float]:
        """Campo de visión (horizontal, vertical) en grados."""
        w, h = self.image_size
        return (math.degrees(2 * math.atan(w / (2 * self.fx))),
                math.degrees(2 * math.atan(h / (2 * self.fy))))

    @property
    def distances_mm(self) -> List[float]:
        """Distancia de la cámara al origen del damero en cada foto (en la unidad de square_size)."""
        return [float(np.linalg.norm(t)) for t in self.tvecs]


def _view_errors(object_points, image_points, rvecs, tvecs, camera_matrix, dist_coeffs) -> List[float]:
    """Error RMS de reproyección (px) de cada foto."""
    errors = []
    for obj, img, rvec, tvec in zip(object_points, image_points, rvecs, tvecs):
        projected, _ = cv2.projectPoints(obj, rvec, tvec, camera_matrix, dist_coeffs)
        diff = projected.reshape(-1, 2) - img.reshape(-1, 2)
        errors.append(float(np.sqrt(np.mean(np.sum(diff ** 2, axis=1)))))
    return errors


def _initial_camera_matrix(image_size: Size) -> np.ndarray:
    """Punto de partida: centro óptico en el centro de la imagen y fx/fy = 1 (lo usan FIX_PRINCIPAL_POINT
    y FIX_ASPECT_RATIO; sin CALIB_USE_INTRINSIC_GUESS OpenCV estima la focal por su cuenta)."""
    w, h = image_size
    return np.array([[1.0, 0.0, w / 2.0], [0.0, 1.0, h / 2.0], [0.0, 0.0, 1.0]])


def _model_flags(model: str) -> int:
    if model not in MODELS:
        raise ValueError(f"modelo desconocido {model!r}; opciones: {', '.join(MODELS)} o {AUTO_MODEL}")
    return MODELS[model][0]


def calibrate_from_points(object_points: Sequence[np.ndarray], image_points: Sequence[np.ndarray],
                          image_size: Size, pattern: Pattern, square_size_mm: float,
                          view_names: Optional[Sequence[str]] = None, model: str = "completo") -> CalibrationResult:
    """calibrateCamera sobre correspondencias 3D-2D ya detectadas, con el modelo de distorsión dado."""
    if len(image_points) < MIN_VIEWS:
        raise ValueError(f"hacen falta al menos {MIN_VIEWS} fotos con el damero (hay {len(image_points)})")
    rms, camera_matrix, dist_coeffs, rvecs, tvecs, std_intrinsics, _, _ = cv2.calibrateCameraExtended(
        list(object_points), list(image_points), tuple(image_size), _initial_camera_matrix(image_size), None,
        flags=_model_flags(model))
    names = list(view_names) if view_names is not None else [f"vista_{i}" for i in range(len(image_points))]
    std = [float(s) for s in np.asarray(std_intrinsics).reshape(-1)[:4]]
    if _model_flags(model) & cv2.CALIB_FIX_ASPECT_RATIO:
        std[0] = std[1]  # fx = fy: OpenCV solo da la incertidumbre de fy
    std = tuple(std)    # 0 = parámetro fijado por el modelo
    return CalibrationResult(
        image_size=tuple(image_size), pattern=tuple(pattern), square_size_mm=float(square_size_mm),
        camera_matrix=camera_matrix, dist_coeffs=dist_coeffs.reshape(-1)[:5], rms_px=float(rms),
        view_names=names,
        view_errors_px=_view_errors(object_points, image_points, rvecs, tvecs, camera_matrix, dist_coeffs),
        model=model, std_fx_fy_cx_cy=std,
        rvecs=list(rvecs), tvecs=list(tvecs),
    )


def cross_validation_error(object_points: Sequence[np.ndarray], image_points: Sequence[np.ndarray],
                           image_size: Size, model: str) -> float:
    """
    Error medio (px) dejando una foto fuera: para cada foto se calibra con las demás, se estima su pose
    con solvePnP (con K y distorsión fijas) y se mide el error RMS al reproyectar el damero.
    """
    flags = _model_flags(model)
    errors = []
    for i in range(len(image_points)):
        train_obj = [p for j, p in enumerate(object_points) if j != i]
        train_img = [p for j, p in enumerate(image_points) if j != i]
        _, k, dist, _, _ = cv2.calibrateCamera(train_obj, train_img, tuple(image_size),
                                               _initial_camera_matrix(image_size), None, flags=flags)
        ok, rvec, tvec = cv2.solvePnP(object_points[i], image_points[i], k, dist)
        if not ok:
            return float("inf")
        errors.extend(_view_errors([object_points[i]], [image_points[i]], [rvec], [tvec], k, dist))
    return float(np.mean(errors))


def select_model(object_points: Sequence[np.ndarray], image_points: Sequence[np.ndarray],
                 image_size: Size) -> Tuple[str, Dict[str, float]]:
    """Modelo con menor error de validación cruzada (si hay empate gana el más sencillo)."""
    if len(image_points) < MIN_VIEWS + 1:
        raise ValueError(f"para elegir el modelo hacen falta al menos {MIN_VIEWS + 1} fotos")
    scores = {name: cross_validation_error(object_points, image_points, image_size, name) for name in MODELS}
    best = min(reversed(list(scores)), key=lambda name: scores[name])
    return best, scores


def list_images(folder: Path) -> List[Path]:
    return sorted(p for p in Path(folder).iterdir() if p.suffix.lower() in IMAGE_EXTENSIONS)


def calibrate_images(paths: Iterable[Path], pattern: Pattern, square_size_mm: float,
                     max_view_error: Optional[float] = None,
                     on_image: Optional[Callable[[Path, np.ndarray, Optional[np.ndarray]], None]] = None,
                     model: str = AUTO_MODEL) -> CalibrationResult:
    """
    Calibra con las fotos dadas. Las fotos sin damero o con otra resolución se descartan (quedan en
    result.rejected). model = "auto" elige el modelo de distorsión por validación cruzada (MODELS).
    Si max_view_error está puesto, quita las fotos cuyo error supera ese valor y recalibra una vez.
    on_image(path, imagen, esquinas_o_None) permite guardar o mostrar cada detección.
    """
    if model != AUTO_MODEL:
        _model_flags(model)  # valida el nombre antes de leer las fotos
    template = board_object_points(pattern, square_size_mm)
    object_points, image_points, names, rejected = [], [], [], []
    image_size: Optional[Size] = None

    for path in paths:
        path = Path(path)
        image = cv2.imread(str(path))
        if image is None:
            rejected.append(f"{path.name} (no se puede leer)")
            continue
        size = (image.shape[1], image.shape[0])
        if image_size is None:
            image_size = size
        elif size != image_size:
            rejected.append(f"{path.name} (resolución {size[0]}x{size[1]} distinta de {image_size[0]}x{image_size[1]})")
            continue
        corners = find_board_corners(cv2.cvtColor(image, cv2.COLOR_BGR2GRAY), pattern)
        if on_image is not None:
            on_image(path, image, corners)
        if corners is None:
            rejected.append(f"{path.name} (no se encuentra el damero {pattern[0]}x{pattern[1]})")
            continue
        object_points.append(template)
        image_points.append(corners)
        names.append(path.name)

    if image_size is None:
        raise ValueError("no hay ninguna foto que se pueda leer")
    if len(image_points) < MIN_VIEWS:
        raise ValueError(f"hacen falta al menos {MIN_VIEWS} fotos con el damero (hay {len(image_points)})")

    scores: Dict[str, float] = {}
    if model == AUTO_MODEL:
        model, scores = select_model(object_points, image_points, image_size)
    result = calibrate_from_points(object_points, image_points, image_size, pattern, square_size_mm, names, model)

    if max_view_error is not None:
        keep = [i for i, e in enumerate(result.view_errors_px) if e <= max_view_error]
        if len(keep) < len(names) and len(keep) >= MIN_VIEWS:
            dropped = [f"{names[i]} (error {result.view_errors_px[i]:.3f} px > {max_view_error} px)"
                       for i in range(len(names)) if i not in keep]
            object_points = [object_points[i] for i in keep]
            image_points = [image_points[i] for i in keep]
            result = calibrate_from_points(object_points, image_points, image_size, pattern, square_size_mm,
                                           [names[i] for i in keep], model)
            rejected.extend(dropped)

    if len(image_points) > MIN_VIEWS:
        result.cv_error_px = cross_validation_error(object_points, image_points, image_size, model)
    result.model_scores = scores
    result.rejected = rejected
    return result


def save_calibration(result: CalibrationResult, path: Path) -> None:
    """Guarda la calibración en JSON (solo nombres de archivo, nunca rutas completas)."""
    fov_h, fov_v = result.fov_deg
    data = {
        "description": "Calibración de la cámara de WILDWING (OpenCV calibrateCamera, damero)",
        "created": datetime.now().isoformat(timespec="seconds"),
        "image_size": {"width": result.image_size[0], "height": result.image_size[1]},
        "pattern_inner_corners": {"cols": result.pattern[0], "rows": result.pattern[1]},
        "square_size_mm": result.square_size_mm,
        "camera_matrix": np.round(result.camera_matrix, 6).tolist(),
        "dist_coeffs": {
            "order": "k1, k2, p1, p2, k3",
            "values": [round(float(v), 8) for v in result.dist_coeffs],
        },
        "distortion_model": {"name": result.model, "description": MODELS[result.model][1]},
        "fx": round(result.fx, 3), "fy": round(result.fy, 3),
        "cx": round(result.cx, 3), "cy": round(result.cy, 3),
        "std_dev_px": dict(zip(("fx", "fy", "cx", "cy"), (round(s, 3) for s in result.std_fx_fy_cx_cy))),
        "fov_deg": {"horizontal": round(fov_h, 2), "vertical": round(fov_v, 2)},
        "rms_reprojection_error_px": round(result.rms_px, 4),
        "leave_one_out_error_px": None if result.cv_error_px is None else round(result.cv_error_px, 4),
        "model_selection_leave_one_out_px": {name: round(score, 4) for name, score in result.model_scores.items()},
        "views": [{"image": name, "error_px": round(err, 4), "distance_mm": round(dist, 1)}
                  for name, err, dist in zip(result.view_names, result.view_errors_px, result.distances_mm)],
        "rejected": result.rejected,
    }
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


def load_calibration(path: Path) -> Tuple[np.ndarray, np.ndarray, Size]:
    """(K, coeficientes de distorsión, (ancho, alto)) desde el JSON de save_calibration."""
    data = json.loads(Path(path).read_text(encoding="utf-8"))
    camera_matrix = np.array(data["camera_matrix"], dtype=np.float64)
    dist_coeffs = np.array(data["dist_coeffs"]["values"], dtype=np.float64)
    size = (int(data["image_size"]["width"]), int(data["image_size"]["height"]))
    return camera_matrix, dist_coeffs, size


def scale_camera_matrix(camera_matrix: np.ndarray, from_size: Size, to_size: Size) -> np.ndarray:
    """K para otra resolución de la misma cámara (mismo encuadre, solo cambia la escala).
    La distorsión no cambia porque se expresa en coordenadas normalizadas."""
    sx, sy = to_size[0] / from_size[0], to_size[1] / from_size[1]
    scaled = np.array(camera_matrix, dtype=np.float64, copy=True)
    scaled[0, 0] *= sx
    scaled[0, 2] *= sx
    scaled[1, 1] *= sy
    scaled[1, 2] *= sy
    return scaled


class Undistorter:
    """
    Quita la distorsión de los fotogramas con mapas precalculados (initUndistortRectifyMap + remap),
    que es mucho más rápido que llamar a cv2.undistort en cada fotograma.

    alpha = 0: recorta para que no queden bordes negros · alpha = 1: conserva todos los píxeles.
    """

    def __init__(self, camera_matrix: np.ndarray, dist_coeffs: np.ndarray, calib_size: Size, alpha: float = 0.0):
        self.camera_matrix = np.asarray(camera_matrix, dtype=np.float64)
        self.dist_coeffs = np.asarray(dist_coeffs, dtype=np.float64)
        self.calib_size = tuple(calib_size)
        self.alpha = float(alpha)
        self._size: Optional[Size] = None
        self._maps = None
        self.new_camera_matrix: Optional[np.ndarray] = None

    @classmethod
    def from_file(cls, path: Path, alpha: float = 0.0) -> "Undistorter":
        camera_matrix, dist_coeffs, size = load_calibration(path)
        return cls(camera_matrix, dist_coeffs, size, alpha)

    def _build(self, size: Size) -> None:
        k = scale_camera_matrix(self.camera_matrix, self.calib_size, size)
        new_k, _ = cv2.getOptimalNewCameraMatrix(k, self.dist_coeffs, size, self.alpha, size)
        self._maps = cv2.initUndistortRectifyMap(k, self.dist_coeffs, None, new_k, size, cv2.CV_16SC2)
        self.new_camera_matrix = new_k
        self._size = size

    def __call__(self, frame: np.ndarray) -> np.ndarray:
        size = (frame.shape[1], frame.shape[0])
        if size != self._size:
            self._build(size)
        return cv2.remap(frame, self._maps[0], self._maps[1], cv2.INTER_LINEAR)
