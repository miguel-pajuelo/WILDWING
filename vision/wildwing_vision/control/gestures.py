"""
De la pose a las órdenes de vuelo (BirdInput): medidas de los brazos + reglas de gestos.

Todo se mide en "anchuras de hombros" (sw) con origen en el punto medio de los hombros y el eje Y hacia
arriba, así no depende de lo cerca que esté la persona de la cámara. Se trabaja con la geometría de la
pantalla (imagen en espejo): la muñeca de la derecha de la pantalla es la mano derecha del usuario.

Gestos (por prioridad):
    BRAKE  ambas manos por encima de los hombros y delante del cuerpo ("alto")       -> brake = 1
    DIVE   ambas manos bajas y pegadas al torso                                     -> dive = 1
    FLAP   bajada rápida de los brazos abiertos (evento)                             -> un aletazo
             fuerza (0, 1]  = amplitud del arco (cuánto bajan los brazos)
             dirección 0..1 = postura de las manos (distancia pulgar-meñique):
                              mano plana, palma abajo (pulgar y meñique juntos en la imagen) -> 1 vertical
                              palma de cara a la cámara (pulgar y meñique separados)          -> 0 recto
    TURN   desnivel entre muñecas con los brazos abiertos: el giro es proporcional a la diferencia
           de altura entre las dos muñecas                                          -> turn -1..1
    GLIDE  brazos muy abiertos, a la altura de los hombros y quietos                -> forward 0..1

Solo usa la biblioteca estándar: se prueba con poses sintéticas, sin cámara.
"""

from __future__ import annotations

import math
from dataclasses import dataclass
from typing import Mapping, Optional, Tuple

Point = Tuple[float, float]


def _ramp(value: float, start: float, end: float) -> float:
    """0 en start, 1 en end, lineal entre medias (sirve también con start > end)."""
    if start == end:
        return 1.0 if value >= end else 0.0
    return min(1.0, max(0.0, (value - start) / (end - start)))


def _smoothing(dt: float, tau: float) -> float:
    """Factor de un filtro exponencial de constante de tiempo tau (independiente de los FPS)."""
    if tau <= 0.0:
        return 1.0
    return 1.0 - math.exp(-max(dt, 0.0) / tau)


def _dist(a: Point, b: Point) -> float:
    return math.hypot(a[0] - b[0], a[1] - b[1])


@dataclass
class GestureConfig:
    min_visibility: float = 0.5
    hand_min_visibility: float = 0.3  # los puntos de la mano en Pose son menos fiables
    min_shoulder_px: float = 20.0
    landmark_tau: float = 0.05        # s, suavizado de las posiciones (quita temblor)
    velocity_tau: float = 0.06        # s, suavizado de la velocidad vertical
    hand_tau: float = 0.12            # s, suavizado de la postura de las manos
    output_tau: float = 0.12          # s, suavizado de los ejes que se envían

    # Giro: proporcional a la diferencia de altura entre muñecas (sw)
    turn_min_span: float = 0.8        # sw entre muñecas para leer el giro
    turn_dead_zone: float = 0.12      # sw de desnivel que no cuentan (temblor, hombros algo torcidos)
    turn_full: float = 1.0            # sw de desnivel para girar al máximo

    # Planeo
    glide_span_start: float = 2.0
    glide_span_full: float = 2.8
    glide_max_height: float = 0.5     # sw de desnivel medio respecto a los hombros sin penalizar
    glide_height_cutoff: float = 1.0
    glide_still_speed: float = 0.8    # sw/s: por debajo, brazos "quietos"
    glide_moving_speed: float = 2.0

    # Aletazo
    flap_amplitude: float = 0.6       # sw que hay que bajar desde el punto más alto (umbral)
    flap_full_amplitude: float = 2.0  # sw de arco para un aletazo a fuerza 1
    flap_min_strength: float = 0.15   # fuerza mínima de un aletazo válido (nunca 0)
    flap_min_speed: float = 1.5       # sw/s de bajada
    flap_end_speed: float = 0.4       # sw/s: por debajo de esta velocidad de bajada el arco ha terminado
    flap_max_stroke_s: float = 0.4    # s máximos midiendo el arco tras pasar el umbral
    flap_min_span: float = 1.0
    flap_rearm: float = 0.3           # sw que hay que volver a subir para el siguiente
    flap_refractory_s: float = 0.25

    # Dirección del aletazo: distancia pulgar-meñique / largo de la mano (muñeca-índice)
    aim_vertical_ratio: float = 0.25  # por debajo: mano plana -> vertical (1)
    aim_straight_ratio: float = 0.65  # por encima: palma a la cámara -> recto (0)

    # Picado
    dive_max_x: float = 1.0           # cada muñeca a menos de esto del centro
    dive_max_height: float = -0.3     # y por debajo de los hombros
    dive_max_span: float = 1.6

    # Freno
    brake_min_height: float = 0.25
    brake_max_x: float = 1.4

    # Etiqueta del HUD
    flap_label_s: float = 0.35


@dataclass
class ArmFeatures:
    tracking: bool = False
    shoulder_px: float = 0.0
    left: Point = (0.0, 0.0)          # muñeca a la izquierda de la pantalla, en sw (y hacia arriba)
    right: Point = (0.0, 0.0)         # muñeca a la derecha de la pantalla
    span: float = 0.0                 # distancia horizontal entre muñecas (sw)
    height: float = 0.0               # altura media de las muñecas respecto a los hombros (sw)
    height_diff: float = 0.0          # > 0 si la mano derecha (de la pantalla) está más baja (sw)
    tilt_deg: float = 0.0             # mismo desnivel expresado como ángulo (solo informativo)
    vertical_speed: float = 0.0       # sw/s, > 0 subiendo
    hand_ratio: Optional[float] = None  # distancia pulgar-meñique / largo de la mano (None = no se ve)


@dataclass
class ControlOutput:
    forward: float = 0.0
    turn: float = 0.0
    dive: float = 0.0
    brake: float = 0.0
    flap: bool = False                # True en el fotograma en que se detecta un aletazo
    flap_strength: float = 1.0        # (0, 1] fuerza del último aletazo (amplitud del arco)
    flap_aim: Optional[float] = None  # 0 recto .. 1 vertical (None = no se ven las manos)
    gesture: str = "NONE"
    tracking: bool = False


class ArmFeatureExtractor:
    """Convierte los puntos de la pose en medidas normalizadas y suavizadas de los brazos."""

    def __init__(self, cfg: Optional[GestureConfig] = None):
        self.cfg = cfg or GestureConfig()
        self.reset()

    def reset(self) -> None:
        self._t: Optional[float] = None
        self._shoulder_px: Optional[float] = None
        self._left: Optional[Point] = None
        self._right: Optional[Point] = None
        self._height: Optional[float] = None
        self._speed = 0.0
        self._hand_ratio: Optional[float] = None

    def _hand_ratio_raw(self, points: Mapping[str, Point], visibility: Mapping[str, float]) -> Optional[float]:
        """Media de las dos manos de |pulgar - meñique| / |muñeca - índice| (solo manos visibles)."""
        ratios = []
        for side in ("left", "right"):
            names = (f"{side}_wrist", f"{side}_thumb", f"{side}_pinky", f"{side}_index")
            if any(n not in points or visibility.get(n, 0.0) < self.cfg.hand_min_visibility for n in names):
                continue
            hand_length = _dist(points[f"{side}_wrist"], points[f"{side}_index"])
            if hand_length < 1.0:
                continue
            ratios.append(_dist(points[f"{side}_thumb"], points[f"{side}_pinky"]) / hand_length)
        return sum(ratios) / len(ratios) if ratios else None

    def update(self, points: Mapping[str, Point], visibility: Mapping[str, float], t: float) -> ArmFeatures:
        cfg = self.cfg
        needed = ("left_shoulder", "right_shoulder", "left_wrist", "right_wrist")
        if any(name not in points or visibility.get(name, 0.0) < cfg.min_visibility for name in needed):
            self.reset()
            return ArmFeatures(tracking=False)

        ls, rs = points["left_shoulder"], points["right_shoulder"]
        shoulder_px = _dist(ls, rs)
        if shoulder_px < cfg.min_shoulder_px:
            self.reset()
            return ArmFeatures(tracking=False)

        dt = 0.0 if self._t is None else max(0.0, t - self._t)
        first = self._t is None
        self._t = t

        a_pos = 1.0 if first else _smoothing(dt, cfg.landmark_tau)
        self._shoulder_px = shoulder_px if first else self._shoulder_px + a_pos * (shoulder_px - self._shoulder_px)
        scale = self._shoulder_px
        cx, cy = (ls[0] + rs[0]) / 2.0, (ls[1] + rs[1]) / 2.0

        # Muñecas ordenadas por su posición en pantalla (no por la etiqueta de MediaPipe).
        wrists = sorted((points["left_wrist"], points["right_wrist"]), key=lambda p: p[0])
        raw_left = ((wrists[0][0] - cx) / scale, (cy - wrists[0][1]) / scale)
        raw_right = ((wrists[1][0] - cx) / scale, (cy - wrists[1][1]) / scale)
        if first:
            self._left, self._right = raw_left, raw_right
        else:
            self._left = (self._left[0] + a_pos * (raw_left[0] - self._left[0]),
                          self._left[1] + a_pos * (raw_left[1] - self._left[1]))
            self._right = (self._right[0] + a_pos * (raw_right[0] - self._right[0]),
                           self._right[1] + a_pos * (raw_right[1] - self._right[1]))

        height = (self._left[1] + self._right[1]) / 2.0
        if self._height is not None and dt > 0.0:
            raw_speed = (height - self._height) / dt
            self._speed += _smoothing(dt, cfg.velocity_tau) * (raw_speed - self._speed)
        self._height = height

        raw_ratio = self._hand_ratio_raw(points, visibility)
        if raw_ratio is None:
            self._hand_ratio = None
        elif self._hand_ratio is None:
            self._hand_ratio = raw_ratio
        else:
            self._hand_ratio += _smoothing(dt, cfg.hand_tau) * (raw_ratio - self._hand_ratio)

        span = self._right[0] - self._left[0]
        height_diff = self._left[1] - self._right[1]
        tilt = math.degrees(math.atan2(height_diff, max(span, 1e-6)))

        return ArmFeatures(
            tracking=True,
            shoulder_px=scale,
            left=self._left,
            right=self._right,
            span=span,
            height=height,
            height_diff=height_diff,
            tilt_deg=tilt,
            vertical_speed=self._speed,
            hand_ratio=self._hand_ratio,
        )


class FlapDetector:
    """
    Detecta bajadas rápidas de los brazos. Al pasar el umbral (bajar flap_amplitude a buena velocidad) empieza
    a medir el arco y, cuando la bajada termina, emite UN aletazo con fuerza = arco / flap_full_amplitude.
    """

    IDLE, STROKE, REARM = range(3)

    def __init__(self, cfg: GestureConfig):
        self.cfg = cfg
        self.reset()

    def reset(self) -> None:
        self._state = self.IDLE
        self._peak: Optional[float] = None
        self._trough: Optional[float] = None
        self._stroke_start = 0.0
        self._last_flap_t = -1e9

    def strength(self, arc: float) -> float:
        cfg = self.cfg
        return max(cfg.flap_min_strength, min(1.0, arc / cfg.flap_full_amplitude))

    def update(self, height: float, speed: float, span: float, t: float) -> Optional[float]:
        """Devuelve la fuerza (0, 1] cuando termina un aletazo, o None."""
        cfg = self.cfg
        if self._state == self.IDLE:
            self._peak = height if self._peak is None else max(self._peak, height)
            fell = self._peak - height >= cfg.flap_amplitude
            if (fell and speed <= -cfg.flap_min_speed and span >= cfg.flap_min_span
                    and t - self._last_flap_t >= cfg.flap_refractory_s):
                self._state = self.STROKE
                self._trough = height
                self._stroke_start = t
            return None

        if self._state == self.STROKE:
            self._trough = min(self._trough, height)
            ended = speed > -cfg.flap_end_speed or t - self._stroke_start >= cfg.flap_max_stroke_s
            if ended:
                self._state = self.REARM
                self._last_flap_t = t
                return self.strength(self._peak - self._trough)
            return None

        # REARM: hay que volver a subir los brazos para el siguiente
        self._trough = min(self._trough, height)
        if height - self._trough >= cfg.flap_rearm:
            self._state = self.IDLE
            self._peak = height
        return None


class GestureClassifier:
    """Reglas de gestos + suavizado de los ejes de salida."""

    def __init__(self, cfg: Optional[GestureConfig] = None):
        self.cfg = cfg or GestureConfig()
        self.flaps = FlapDetector(self.cfg)
        self.reset()

    def reset(self) -> None:
        self.flaps.reset()
        self._t: Optional[float] = None
        self._axes = {"forward": 0.0, "turn": 0.0, "dive": 0.0, "brake": 0.0}
        self._last_flap_t = -1e9
        self._last_flap_strength = 1.0

    def aim(self, f: ArmFeatures) -> Optional[float]:
        """Dirección del aletazo a partir de la postura de las manos: 1 vertical, 0.5 diagonal, 0 recto."""
        if f.hand_ratio is None:
            return None
        return 1.0 - _ramp(f.hand_ratio, self.cfg.aim_vertical_ratio, self.cfg.aim_straight_ratio)

    def targets(self, f: ArmFeatures) -> Tuple[str, dict]:
        """Valores objetivo (sin suavizar) y modo dominante para unas medidas dadas."""
        cfg = self.cfg
        targets = {"forward": 0.0, "turn": 0.0, "dive": 0.0, "brake": 0.0}
        (lx, ly), (rx, ry) = f.left, f.right

        if ly >= cfg.brake_min_height and ry >= cfg.brake_min_height \
                and abs(lx) <= cfg.brake_max_x and abs(rx) <= cfg.brake_max_x:
            targets["brake"] = 1.0
            return "BRAKE", targets

        if ly <= cfg.dive_max_height and ry <= cfg.dive_max_height \
                and abs(lx) <= cfg.dive_max_x and abs(rx) <= cfg.dive_max_x and f.span <= cfg.dive_max_span:
            targets["dive"] = 1.0
            return "DIVE", targets

        if f.span >= cfg.turn_min_span:
            magnitude = _ramp(abs(f.height_diff), cfg.turn_dead_zone, cfg.turn_full)
            targets["turn"] = math.copysign(magnitude, f.height_diff) if magnitude > 0 else 0.0

        spread = _ramp(f.span, cfg.glide_span_start, cfg.glide_span_full)
        level = 1.0 - _ramp(abs(f.height), cfg.glide_max_height, cfg.glide_height_cutoff)
        still = 1.0 - _ramp(abs(f.vertical_speed), cfg.glide_still_speed, cfg.glide_moving_speed)
        targets["forward"] = spread * level * still
        return "FLIGHT", targets

    def update(self, f: ArmFeatures, t: float) -> ControlOutput:
        cfg = self.cfg
        if not f.tracking:
            self.reset()
            return ControlOutput(tracking=False)

        dt = 0.0 if self._t is None else max(0.0, t - self._t)
        self._t = t

        mode, targets = self.targets(f)
        strength = None
        if mode == "FLIGHT":
            strength = self.flaps.update(f.height, f.vertical_speed, f.span, t)
        else:
            self.flaps.reset()
        if strength is not None:
            self._last_flap_t = t
            self._last_flap_strength = strength

        a = _smoothing(dt, cfg.output_tau) if dt > 0 else 0.0
        for name, target in targets.items():
            value = self._axes[name] + a * (target - self._axes[name])
            self._axes[name] = 0.0 if abs(value) < 1e-3 else value

        if mode in ("BRAKE", "DIVE"):
            gesture = mode
        elif t - self._last_flap_t <= cfg.flap_label_s:
            gesture = "FLAP"
        elif abs(self._axes["turn"]) > 0.3:
            gesture = "TURN"
        elif self._axes["forward"] > 0.5:
            gesture = "GLIDE"
        else:
            gesture = "NONE"

        return ControlOutput(flap=strength is not None, flap_strength=self._last_flap_strength,
                             flap_aim=self.aim(f), gesture=gesture, tracking=True, **self._axes)
