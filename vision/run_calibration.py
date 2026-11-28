"""
Calibración de la cámara de WILDWING con fotos de un damero.

Desde vision/ (entorno voi-lab):

    python run_calibration.py --images "RUTA/A/LAS/FOTOS"
    python run_calibration.py --images fotos --pattern 6x8 --square-mm 25 --debug-dir calibration/debug

--pattern son las esquinas INTERIORES (columnas x filas): un damero de 7x9 cuadros tiene 6x8.
--square-mm es el lado de un cuadro medido con regla en el papel impreso (solo afecta a la escala
de las traslaciones, no a K ni a la distorsión).

Resultado: calibration/camera_intrinsics.json (matriz K, distorsión, error de reproyección por foto).
Con --debug-dir guarda cada foto con las esquinas detectadas y una comparación antes/después de
corregir la distorsión. Con --show las enseña en una ventana.
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path
from typing import Optional

import cv2
import numpy as np

from wildwing_vision.calibration import (
    AUTO_MODEL, MODELS, Undistorter, calibrate_images, list_images, parse_pattern, save_calibration,
)

HERE = Path(__file__).resolve().parent
DEFAULT_OUTPUT = HERE / "calibration" / "camera_intrinsics.json"
# Carpeta donde la app Cámara de Windows guarda las fotos (con y sin OneDrive)
DEFAULT_IMAGE_DIRS = (
    Path.home() / "OneDrive" / "Pictures" / "Camera Roll",
    Path.home() / "Pictures" / "Camera Roll",
)


def default_images_dir() -> Optional[Path]:
    return next((d for d in DEFAULT_IMAGE_DIRS if d.is_dir()), None)


def parse_args(argv=None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Calibra la cámara con fotos de un damero (OpenCV).")
    parser.add_argument("--images", type=Path, default=None,
                        help="carpeta con las fotos del damero (por defecto, el Camera Roll de Windows)")
    parser.add_argument("--pattern", type=parse_pattern, default=(6, 8),
                        help="esquinas interiores COLUMNASxFILAS (por defecto 6x8 = damero de 7x9 cuadros)")
    parser.add_argument("--square-mm", type=float, default=25.0, help="lado de un cuadro en mm (por defecto 25)")
    parser.add_argument("--model", choices=(AUTO_MODEL, *MODELS), default=AUTO_MODEL,
                        help="modelo de distorsión; auto lo elige por validación cruzada (por defecto)")
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT, help="JSON de salida")
    parser.add_argument("--max-error", type=float, default=None,
                        help="descarta las fotos con error de reproyección mayor (px) y recalibra")
    parser.add_argument("--alpha", type=float, default=0.0,
                        help="corrección: 0 recorta los bordes negros, 1 conserva todos los píxeles")
    parser.add_argument("--debug-dir", type=Path, default=None,
                        help="guarda aquí las detecciones y la comparación antes/después")
    parser.add_argument("--show", action="store_true", help="muestra cada detección en una ventana")
    args = parser.parse_args(argv)
    if args.square_mm <= 0:
        parser.error("--square-mm debe ser positivo")
    if args.images is None:
        args.images = default_images_dir()
        if args.images is None:
            parser.error("no encuentro la carpeta Camera Roll: indica las fotos con --images")
    return args


def side_by_side(before: np.ndarray, after: np.ndarray) -> np.ndarray:
    """Original | corregida, con una rejilla para ver cómo se enderezan las líneas."""
    panels = []
    for image, label in ((before, "ORIGINAL"), (after, "SIN DISTORSION")):
        panel = image.copy()
        h, w = panel.shape[:2]
        for x in range(0, w, w // 8):
            cv2.line(panel, (x, 0), (x, h), (0, 255, 255), 1)
        for y in range(0, h, h // 6):
            cv2.line(panel, (0, y), (w, y), (0, 255, 255), 1)
        cv2.putText(panel, label, (20, 45), cv2.FONT_HERSHEY_SIMPLEX, 1.2, (0, 0, 0), 5, cv2.LINE_AA)
        cv2.putText(panel, label, (20, 45), cv2.FONT_HERSHEY_SIMPLEX, 1.2, (255, 255, 255), 2, cv2.LINE_AA)
        panels.append(panel)
    return np.hstack(panels)


def main(argv=None) -> int:
    args = parse_args(argv)
    paths = list_images(args.images) if args.images.is_dir() else []
    if not paths:
        print(f"No hay fotos (.jpg/.png/.bmp) en {args.images}", file=sys.stderr)
        return 1

    cols, rows = args.pattern
    print(f"Calibrando con {len(paths)} fotos · damero de {cols}x{rows} esquinas interiores "
          f"({cols + 1}x{rows + 1} cuadros) · cuadro de {args.square_mm:g} mm")

    if args.debug_dir is not None:
        args.debug_dir.mkdir(parents=True, exist_ok=True)

    def on_image(path: Path, image: np.ndarray, corners: Optional[np.ndarray]) -> None:
        status = "OK" if corners is not None else "sin damero"
        print(f"  {path.name:<40} {status}")
        if args.debug_dir is None and not args.show:
            return
        drawn = image.copy()
        if corners is not None:
            cv2.drawChessboardCorners(drawn, args.pattern, corners, True)
        if args.debug_dir is not None:
            cv2.imwrite(str(args.debug_dir / f"esquinas_{path.stem}.jpg"), drawn)
        if args.show:
            cv2.imshow("Calibracion - esquinas", drawn)
            cv2.waitKey(400)

    try:
        result = calibrate_images(paths, args.pattern, args.square_mm, args.max_error, on_image, args.model)
    except ValueError as exc:
        print(f"Error: {exc}", file=sys.stderr)
        return 1
    finally:
        if args.show:
            cv2.destroyAllWindows()

    save_calibration(result, args.output)

    k = result.camera_matrix
    fov_h, fov_v = result.fov_deg
    np.set_printoptions(precision=3, suppress=True)
    print()
    if result.model_scores:
        print("Modelos de distorsión (error medio dejando una foto fuera):")
        for name, score in result.model_scores.items():
            mark = "  <- elegido" if name == result.model else ""
            print(f"  {name:<16} {MODELS[name][1]:<48} {score:.4f} px{mark}")
        print()
    print(f"Fotos usadas: {len(result.view_names)} de {len(paths)} · resolución {result.image_size[0]}x{result.image_size[1]}")
    print(f"Modelo: {result.model} ({MODELS[result.model][1]})")
    print("Matriz intrínseca K:")
    print(k)
    fx, fy, cx, cy = (f"{value:.1f} ± {std:.1f} px" if std > 0 else f"{value:.1f} px (fijo)"
                      for value, std in zip((result.fx, result.fy, result.cx, result.cy), result.std_fx_fy_cx_cy))
    print(f"  fx = {fx}   fy = {fy}")
    print(f"  cx = {cx}   cy = {cy}")
    print(f"  campo de visión: {fov_h:.1f}° horizontal · {fov_v:.1f}° vertical")
    print(f"Distorsión (k1, k2, p1, p2, k3): {np.array2string(result.dist_coeffs, precision=5)}")
    print(f"Error RMS de reproyección: {result.rms_px:.4f} px")
    if result.cv_error_px is not None:
        print(f"Error dejando una foto fuera: {result.cv_error_px:.4f} px")
    print("Error por foto:")
    for name, err, dist in zip(result.view_names, result.view_errors_px, result.distances_mm):
        print(f"  {name:<40} {err:.4f} px   a {dist / 10:.1f} cm")
    if result.rejected:
        print("Descartadas:")
        for item in result.rejected:
            print(f"  {item}")
    print(f"\nGuardado en {args.output}")

    if args.debug_dir is not None:
        undistort = Undistorter(result.camera_matrix, result.dist_coeffs, result.image_size, args.alpha)
        first = cv2.imread(str(args.images / result.view_names[0]))
        comparison = side_by_side(first, undistort(first))
        out = args.debug_dir / "antes_despues.jpg"
        cv2.imwrite(str(out), comparison)
        print(f"Detecciones y comparación antes/después en {args.debug_dir}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
