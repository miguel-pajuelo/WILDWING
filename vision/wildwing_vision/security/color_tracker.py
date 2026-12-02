"""
WILDWING - Puntero de color: calibración del tono y seguimiento fotograma a fotograma.

El jugador usa un objeto de color (tapón de boli, pósit, rotulador...) como puntero:
  1. ColorCalibrator: el objeto se pone dentro de un recuadro y se aprende su tono con un
     histograma de H (solo píxeles saturados). Se exige que el tono se mantenga estable
     CALIB_HOLD_SECONDS y que ese color NO esté en el resto de la imagen (fondo, cara, brazo).
  2. ColorMarkerTracker: cada fotograma, umbral en HSV + apertura/cierre + contornos +
     centroide por momentos + suavizado exponencial.

Visión clásica pura (OpenCV). Todo se calcula sobre la imagen reducida a PROCESS_WIDTH de ancho
y las posiciones se devuelven en píxeles de la imagen ORIGINAL. Los tiempos van en segundos.
"""

from dataclasses import dataclass
from typing import List, Optional, Tuple

import cv2
import numpy as np

from .. import config

Rect = Tuple[int, int, int, int]   # (x, y, ancho, alto)

# ==============================================================================
# CONSTANTES INTERNAS
# ==============================================================================
# Desenfoque previo a HSV: quita el ruido del sensor y los bordes de compresión
_BLUR_KSIZE = (5, 5)

# Histograma de tono: 180 bins (H de OpenCV es 0-179) suavizado en ventana circular de ±3 bins,
# así un objeto rojo (picos en 178 y en 1) suma en un único pico
_HUE_BINS = 180
_HIST_HALF_WINDOW = 3

# La tolerancia de tono se amplía si el objeto tiene más dispersión (brillos, sombras), con tope:
# más de ~18 (36 grados de 180) empezaría a abarcar colores vecinos y el fondo
_MAX_HUE_TOLERANCE = 18
_HUE_SPREAD_PERCENTILE = 90

# Umbrales de S y V a partir del percentil 10 de los píxeles del objeto (ignora el 10 % de píxeles
# más apagados: bordes y brillos). Se restan márgenes porque en el recuadro el objeto está quieto
# y bien iluminado, pero al moverlo por el teclado pasa por sombras y sufre desenfoque de
# movimiento (baja S y V). El suelo impide aceptar grises y pieles poco saturadas; el techo evita
# un rango tan estricto que el puntero se pierda al cambiar ligeramente la luz.
_LOW_PERCENTILE = 10
_SAT_MARGIN = 40
_VAL_MARGIN = 60
_SAT_FLOOR = config.CALIB_MIN_SATURATION - 20
_VAL_FLOOR = config.CALIB_MIN_VALUE - 10
_SAT_CEIL = 150
_VAL_CEIL = 120

# Piel: tono 0-25 y saturación baja-media. La mano que sujeta el objeto también entra en el
# recuadro; si lo que domina es piel (aunque supere el umbral de S) se rechaza directamente.
# Un objeto naranja/rojo de verdad tiene S mucho más alta. Los tonos rosas (H > 160) no se tocan.
_SKIN_HUE_MAX = 25
_SKIN_MAX_MEDIAN_SAT = 120

# Validación del fondo: las manchas que tocan el recuadro son el propio objeto (aunque sobresalga,
# como un rotulador) y no cuentan como fondo... salvo que sean enormes (pared del mismo color
# pegada al recuadro): por encima de este múltiplo del área del recuadro sí cuentan
_OBJECT_MAX_BOX_AREAS = 4.0

# Seguimiento
_LOST_RESET_SECONDS = 0.3          # perdido más tiempo -> se olvida la posición y el suavizado
_JUMP_NO_SMOOTH_FRACTION = 0.25    # salto > 25 % del ancho -> movimiento real, sin suavizar
_CONTINUITY_AREA_RATIO = 0.6       # mancha candidata a continuidad: área >= 60 % de la mayor
_CONTINUITY_DIST_RATIO = 0.5       # ... y a menos de la mitad de distancia que la mayor

_KERNEL_OPEN = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (3, 3))
_KERNEL_CLOSE = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (5, 5))

# Mensajes para el jugador
MSG_PLACE = "Pon el objeto de color dentro del recuadro"
MSG_SINGLE_COLOR = "Usa un objeto de un solo color que llene el recuadro"
MSG_SKIN = "Eso parece piel: usa un objeto de color vivo"
MSG_BACKGROUND = "Ese color también está en el fondo: usa otro objeto"
MSG_HOLD = "Mantenlo quieto..."
MSG_DONE = "Color aprendido"


# ==============================================================================
# UTILIDADES
# ==============================================================================
def _downscale(frame_bgr: np.ndarray) -> np.ndarray:
    """Reduce la imagen a PROCESS_WIDTH de ancho (INTER_AREA promedia: también quita ruido)."""
    h, w = frame_bgr.shape[:2]
    if w <= config.PROCESS_WIDTH:
        return frame_bgr
    sw = config.PROCESS_WIDTH
    sh = max(1, int(round(h * sw / w)))
    return cv2.resize(frame_bgr, (sw, sh), interpolation=cv2.INTER_AREA)


def _to_hsv(small_bgr: np.ndarray) -> np.ndarray:
    """Desenfoque gaussiano suave y paso a HSV."""
    return cv2.cvtColor(cv2.GaussianBlur(small_bgr, _BLUR_KSIZE, 0), cv2.COLOR_BGR2HSV)


def _hue_distance(h, center: int):
    """Distancia circular de tono (H de OpenCV, periodo 180). Vale para escalares y arrays."""
    d = np.abs(np.asarray(h, dtype=np.int16) - int(center))
    return np.minimum(d, _HUE_BINS - d)


def _clip_rect(rect: Rect, width: int, height: int) -> Rect:
    x, y, w, h = rect
    x = min(max(x, 0), width - 1)
    y = min(max(y, 0), height - 1)
    return x, y, max(1, min(w, width - x)), max(1, min(h, height - y))


# ==============================================================================
# RANGO DE COLOR
# ==============================================================================
@dataclass(frozen=True)
class HsvRange:
    """Rango de color aprendido: tono central ± tolerancia (con vuelta del rojo) y mínimos de S y V."""
    h_center: int      # 0..179
    h_tol: int
    s_min: int
    v_min: int

    def mask(self, hsv: np.ndarray) -> np.ndarray:
        """Máscara uint8 0/255 de los píxeles dentro del rango. Si el intervalo de tono cruza
        0/179 (rojos) se parte en dos tramos y se unen."""
        c = int(self.h_center) % _HUE_BINS
        tol = int(min(max(self.h_tol, 0), 89))
        s, v = int(self.s_min), int(self.v_min)
        lo, hi = c - tol, c + tol

        def band(h_lo: int, h_hi: int) -> np.ndarray:
            return cv2.inRange(hsv, np.array([h_lo, s, v], np.uint8), np.array([h_hi, 255, 255], np.uint8))

        if lo >= 0 and hi <= _HUE_BINS - 1:
            return band(lo, hi)
        if lo < 0:
            return cv2.bitwise_or(band(0, hi), band(lo + _HUE_BINS, _HUE_BINS - 1))
        return cv2.bitwise_or(band(lo, _HUE_BINS - 1), band(0, hi - _HUE_BINS))

    def bgr(self) -> Tuple[int, int, int]:
        """Color representativo (tono central, vivo y luminoso) para pintar el puntero."""
        px = np.uint8([[[int(self.h_center) % _HUE_BINS, 230, 255]]])
        b, g, r = cv2.cvtColor(px, cv2.COLOR_HSV2BGR)[0, 0]
        return int(b), int(g), int(r)


# ==============================================================================
# CALIBRACIÓN
# ==============================================================================
@dataclass
class CalibrationStatus:
    progress: float                      # 0..1 (tiempo estable / CALIB_HOLD_SECONDS)
    ok: bool                             # False si hay algo en el recuadro pero no vale
    message: str                         # instrucción corta para el jugador
    done: bool
    hsv_range: Optional[HsvRange] = None  # solo cuando done


class ColorCalibrator:
    """
    Aprende el color del puntero a partir de lo que hay dentro del recuadro CALIB_BOX.

    Por fotograma: píxeles saturados del recuadro -> histograma circular de tono -> pico.
    El progreso avanza mientras el pico se mantiene (no salta más de CALIB_HUE_TOLERANCE);
    si cambia o el objeto desaparece, vuelve a 0. Al completar CALIB_HOLD_SECONDS se valida
    que el color no esté en el resto de la imagen: así se descartan también los rangos que
    coinciden con la cara o el brazo del jugador (están fuera del recuadro).
    """

    def __init__(self):
        self._ref_hue: Optional[int] = None       # tono de referencia de la espera en curso
        self._hold_start: float = 0.0
        self._rejected_hue: Optional[int] = None  # tono rechazado por estar en el fondo
        self._result: Optional[HsvRange] = None

    def box(self, width: int, height: int) -> Rect:
        """Recuadro de calibración en píxeles para una imagen width x height."""
        return config.frac_rect(config.CALIB_BOX, width, height)

    def reset(self) -> None:
        """Olvida el color aprendido y empieza de cero."""
        self._ref_hue = None
        self._hold_start = 0.0
        self._rejected_hue = None
        self._result = None

    def _restart_hold(self) -> None:
        self._ref_hue = None

    def update(self, frame_bgr: np.ndarray, now: float) -> CalibrationStatus:
        """Procesa un fotograma (BGR, cualquier resolución) en el instante now (segundos)."""
        if self._result is not None:
            return CalibrationStatus(1.0, True, MSG_DONE, True, self._result)

        hsv = _to_hsv(_downscale(frame_bgr))
        sh, sw = hsv.shape[:2]
        x, y, w, h = _clip_rect(self.box(sw, sh), sw, sh)
        roi = hsv[y:y + h, x:x + w].reshape(-1, 3)
        n_box = roi.shape[0]

        # Solo píxeles con color "de verdad": fuera grises, blancos, negros y casi toda la piel
        sat = (roi[:, 1] >= config.CALIB_MIN_SATURATION) & (roi[:, 2] >= config.CALIB_MIN_VALUE)
        if np.count_nonzero(sat) < config.CALIB_MIN_FILL * n_box:
            self._restart_hold()
            self._rejected_hue = None
            return CalibrationStatus(0.0, True, MSG_PLACE, False)

        hues = roi[sat, 0]
        sats = roi[sat, 1]
        vals = roi[sat, 2]

        # Tono dominante: histograma de H con suavizado circular (np.roll da la vuelta 179 -> 0)
        hist = np.bincount(hues, minlength=_HUE_BINS).astype(np.float32)
        smooth = np.zeros_like(hist)
        for k in range(-_HIST_HALF_WINDOW, _HIST_HALF_WINDOW + 1):
            smooth += np.roll(hist, k)
        coarse = int(np.argmax(smooth))
        # Refinado: media ponderada del histograma sin suavizar dentro de la ventana (con un tono
        # casi único el suavizado deja una meseta y argmax se iría a su borde)
        offsets = np.arange(-_HIST_HALF_WINDOW, _HIST_HALF_WINDOW + 1)
        weights = hist[(coarse + offsets) % _HUE_BINS]
        peak = int(round(coarse + float(np.dot(weights, offsets)) / float(weights.sum()))) % _HUE_BINS

        # Tolerancia: la de config, ampliada si el tono del objeto está más disperso
        dist = _hue_distance(hues, peak)
        near = dist <= _MAX_HUE_TOLERANCE
        spread = float(np.percentile(dist[near], _HUE_SPREAD_PERCENTILE)) if np.any(near) else 0.0
        tol = int(np.clip(np.ceil(spread) + 2, config.CALIB_HUE_TOLERANCE, _MAX_HUE_TOLERANCE))

        obj = dist <= tol
        if np.count_nonzero(obj) < config.CALIB_MIN_FILL * n_box:
            # Hay color, pero repartido entre varios tonos: no hay un objeto dominante
            self._restart_hold()
            return CalibrationStatus(0.0, False, MSG_SINGLE_COLOR, False)

        obj_s = sats[obj]
        obj_v = vals[obj]

        if peak <= _SKIN_HUE_MAX and float(np.median(obj_s)) < _SKIN_MAX_MEDIAN_SAT:
            self._restart_hold()
            return CalibrationStatus(0.0, False, MSG_SKIN, False)

        s_min = int(np.clip(np.percentile(obj_s, _LOW_PERCENTILE) - _SAT_MARGIN, _SAT_FLOOR, _SAT_CEIL))
        v_min = int(np.clip(np.percentile(obj_v, _LOW_PERCENTILE) - _VAL_MARGIN, _VAL_FLOOR, _VAL_CEIL))
        rng = HsvRange(h_center=peak, h_tol=tol, s_min=s_min, v_min=v_min)

        # Mismo color que el que se rechazó: se sigue avisando mientras el fondo lo tenga
        # (se comprueba cada fotograma: si el jugador quita lo que molestaba, se reintenta)
        if self._rejected_hue is not None and _hue_distance(peak, self._rejected_hue) <= config.CALIB_HUE_TOLERANCE:
            if self._background_fraction(hsv, rng, (x, y, w, h)) > config.CALIB_MAX_BACKGROUND_FRACTION:
                self._restart_hold()
                return CalibrationStatus(0.0, False, MSG_BACKGROUND, False)
        self._rejected_hue = None

        # Estabilidad: el pico no debe saltar más de la tolerancia respecto al inicio de la espera
        if self._ref_hue is None or _hue_distance(peak, self._ref_hue) > config.CALIB_HUE_TOLERANCE:
            self._ref_hue = peak
            self._hold_start = now
        elapsed = now - self._hold_start
        if elapsed < config.CALIB_HOLD_SECONDS - 1e-6:
            return CalibrationStatus(max(0.0, elapsed / config.CALIB_HOLD_SECONDS), True, MSG_HOLD, False)

        # Validación del fondo: el rango no puede aparecer fuera del recuadro (fondo, cara, brazo)
        if self._background_fraction(hsv, rng, (x, y, w, h)) > config.CALIB_MAX_BACKGROUND_FRACTION:
            self._rejected_hue = peak
            self._restart_hold()
            return CalibrationStatus(0.0, False, MSG_BACKGROUND, False)

        self._result = rng
        return CalibrationStatus(1.0, True, MSG_DONE, True, rng)

    @staticmethod
    def _background_fraction(hsv: np.ndarray, rng: HsvRange, box: Rect) -> float:
        """Fracción de los píxeles de fuera del recuadro que cumplen el rango (tras una apertura
        que quita píxeles sueltos). No cuentan las manchas que tocan el recuadro (el propio objeto,
        aunque sobresalga) salvo que sean enormes."""
        mask = cv2.morphologyEx(rng.mask(hsv), cv2.MORPH_OPEN, _KERNEL_OPEN)
        x, y, w, h = box
        box_area = w * h
        _, labels, stats, _ = cv2.connectedComponentsWithStats(mask, connectivity=8)
        background = mask > 0
        background[y:y + h, x:x + w] = False
        for lab in np.unique(labels[y:y + h, x:x + w]):
            if lab != 0 and stats[lab, cv2.CC_STAT_AREA] <= _OBJECT_MAX_BOX_AREAS * box_area:
                background[labels == lab] = False
        outside = max(1, mask.size - box_area)
        return float(np.count_nonzero(background)) / outside


# ==============================================================================
# SEGUIMIENTO
# ==============================================================================
@dataclass
class MarkerResult:
    found: bool
    center: Optional[Tuple[int, int]]      # suavizado, píxeles de la imagen ORIGINAL
    raw_center: Optional[Tuple[int, int]]  # sin suavizar
    area: float                            # fracción de la imagen
    mask: np.ndarray                       # máscara a la escala reducida (miniatura de depuración)


class ColorMarkerTracker:
    """
    Sigue el objeto de color fotograma a fotograma (sin adaptar el rango: así no deriva hacia
    el fondo). Máscara HSV -> apertura 3x3 + cierre 5x5 -> contornos externos -> mancha elegida
    (la mayor, o la que da continuidad con la posición anterior) -> centroide por momentos ->
    suavizado exponencial MARKER_SMOOTHING.
    """

    def __init__(self, hsv_range: HsvRange):
        self.hsv_range = hsv_range
        self._smoothed: Optional[np.ndarray] = None            # (x, y) suavizado, px originales
        self._last_raw: Optional[Tuple[float, float]] = None   # (x, y) en la imagen reducida
        self._last_seen: Optional[float] = None

    def reset(self) -> None:
        """Olvida la posición anterior y el suavizado."""
        self._smoothed = None
        self._last_raw = None
        self._last_seen = None

    def track(self, frame_bgr: np.ndarray, now: float) -> MarkerResult:
        """Busca el puntero en un fotograma BGR (cualquier resolución) en el instante now."""
        full_h, full_w = frame_bgr.shape[:2]
        hsv = _to_hsv(_downscale(frame_bgr))
        sh, sw = hsv.shape[:2]

        mask = self.hsv_range.mask(hsv)
        mask = cv2.morphologyEx(mask, cv2.MORPH_OPEN, _KERNEL_OPEN)    # quita puntos sueltos
        mask = cv2.morphologyEx(mask, cv2.MORPH_CLOSE, _KERNEL_CLOSE)  # rellena huecos (brillos)

        # Perdido demasiado tiempo: la posición anterior ya no sirve ni para continuidad ni para suavizar
        if self._last_seen is not None and now - self._last_seen > _LOST_RESET_SECONDS:
            self.reset()

        contours = cv2.findContours(mask, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)[-2]
        min_area = config.MARKER_MIN_AREA * sw * sh
        blobs: List[Tuple[float, float, float]] = []   # (área, cx, cy) en la imagen reducida
        for c in contours:
            m = cv2.moments(c)
            if m["m00"] > 0 and m["m00"] >= min_area:
                blobs.append((m["m00"], m["m10"] / m["m00"], m["m01"] / m["m00"]))
        if not blobs:
            return MarkerResult(False, None, None, 0.0, mask)

        area, cx, cy = self._choose(blobs)
        self._last_raw = (cx, cy)
        self._last_seen = now

        # Imagen reducida -> original (centros de píxel: (i + 0.5) * escala - 0.5)
        raw = np.array([(cx + 0.5) * full_w / sw - 0.5, (cy + 0.5) * full_h / sh - 0.5])
        if self._smoothed is None or np.linalg.norm(raw - self._smoothed) > _JUMP_NO_SMOOTH_FRACTION * full_w:
            self._smoothed = raw   # primera detección o salto grande: movimiento real, sin retraso
        else:
            a = config.MARKER_SMOOTHING
            self._smoothed = a * self._smoothed + (1.0 - a) * raw

        center = (int(round(self._smoothed[0])), int(round(self._smoothed[1])))
        raw_center = (int(round(raw[0])), int(round(raw[1])))
        return MarkerResult(True, center, raw_center, area / float(sw * sh), mask)

    def _choose(self, blobs: List[Tuple[float, float, float]]) -> Tuple[float, float, float]:
        """La mancha mayor; pero si hay posición previa y otra mancha casi tan grande
        (>= 60 % del área) está mucho más cerca, se prefiere esa (continuidad)."""
        largest = max(blobs, key=lambda b: b[0])
        if self._last_raw is None:
            return largest
        px, py = self._last_raw

        def dist(b: Tuple[float, float, float]) -> float:
            return float(np.hypot(b[1] - px, b[2] - py))

        best, best_d = largest, dist(largest)
        for b in blobs:
            if b is largest or b[0] < _CONTINUITY_AREA_RATIO * largest[0]:
                continue
            d = dist(b)
            if d < _CONTINUITY_DIST_RATIO * dist(largest) and d < best_d:
                best, best_d = b, d
        return best
