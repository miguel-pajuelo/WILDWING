"""
Tracker corporal: MediaPipe Pose sobre cada fotograma -> puntos del tren superior y bounding box.

Solo se usan hombros, codos, muñecas, manos (pulgar, índice, meñique), caderas y nariz. Las coordenadas se devuelven en píxeles
del fotograma tal y como se le pasa (si va en espejo, en espejo).
"""

from __future__ import annotations

import importlib
from dataclasses import dataclass, field
from typing import Dict, Optional, Tuple

import cv2
import numpy as np

try:
    mp_pose = importlib.import_module("mediapipe.python.solutions.pose")
    MEDIAPIPE_POSE_AVAILABLE = True
except (ImportError, ModuleNotFoundError, AttributeError):
    mp_pose = None
    MEDIAPIPE_POSE_AVAILABLE = False

# Índices de MediaPipe Pose (33 puntos) que usa el control
LANDMARKS = {
    "nose": 0,
    "left_shoulder": 11, "right_shoulder": 12,
    "left_elbow": 13, "right_elbow": 14,
    "left_wrist": 15, "right_wrist": 16,
    "left_pinky": 17, "right_pinky": 18,
    "left_index": 19, "right_index": 20,
    "left_thumb": 21, "right_thumb": 22,
    "left_hip": 23, "right_hip": 24,
}

# Segmentos que se dibujan en el HUD
SKELETON = [
    ("left_shoulder", "right_shoulder"),
    ("left_shoulder", "left_elbow"), ("left_elbow", "left_wrist"),
    ("right_shoulder", "right_elbow"), ("right_elbow", "right_wrist"),
    ("left_shoulder", "left_hip"), ("right_shoulder", "right_hip"), ("left_hip", "right_hip"),
]

Point = Tuple[float, float]


@dataclass
class PoseFrame:
    """Resultado del tracker en un fotograma."""
    detected: bool = False
    points: Dict[str, Point] = field(default_factory=dict)        # píxeles (x, y)
    visibility: Dict[str, float] = field(default_factory=dict)    # 0..1
    bbox: Optional[Tuple[int, int, int, int]] = None              # (x0, y0, x1, y1)

    def visible(self, name: str, min_visibility: float = 0.5) -> bool:
        return name in self.points and self.visibility.get(name, 0.0) >= min_visibility


def compute_bbox(points: Dict[str, Point], visibility: Dict[str, float], frame_size: Tuple[int, int],
                 min_visibility: float = 0.5, pad_ratio: float = 0.35) -> Optional[Tuple[int, int, int, int]]:
    """Caja que envuelve los puntos visibles, con un margen proporcional a la anchura de hombros."""
    width, height = frame_size
    pts = [p for name, p in points.items() if visibility.get(name, 0.0) >= min_visibility]
    if len(pts) < 2:
        return None
    xs = [p[0] for p in pts]
    ys = [p[1] for p in pts]
    pad = 20.0
    if "left_shoulder" in points and "right_shoulder" in points:
        ls, rs = points["left_shoulder"], points["right_shoulder"]
        pad = max(pad, pad_ratio * float(np.hypot(ls[0] - rs[0], ls[1] - rs[1])))
    x0 = int(max(0, min(xs) - pad))
    y0 = int(max(0, min(ys) - pad))
    x1 = int(min(width - 1, max(xs) + pad))
    y1 = int(min(height - 1, max(ys) + pad))
    if x1 <= x0 or y1 <= y0:
        return None
    return x0, y0, x1, y1


class PoseTracker:
    """Envoltorio de MediaPipe Pose (modo vídeo: sigue a la persona entre fotogramas)."""

    def __init__(self, model_complexity: int = 0, min_detection_confidence: float = 0.6,
                 min_tracking_confidence: float = 0.5, max_input_width: int = 640):
        # MediaPipe reduce la imagen a 256 px por dentro: darle 1280x720 solo gasta CPU en la conversión
        # y el escalado. Con una copia a 640 px de ancho va ~2x más rápido y la precisión es la misma.
        # Los puntos se siguen devolviendo en píxeles del fotograma ORIGINAL (las coordenadas son normalizadas).
        self.max_input_width = max_input_width
        if not MEDIAPIPE_POSE_AVAILABLE:
            raise RuntimeError("MediaPipe Pose no está disponible. Instala: pip install mediapipe==0.10.14")
        self._pose = mp_pose.Pose(
            static_image_mode=False,
            model_complexity=model_complexity,
            smooth_landmarks=True,
            enable_segmentation=False,
            min_detection_confidence=min_detection_confidence,
            min_tracking_confidence=min_tracking_confidence,
        )

    def process(self, frame_bgr: np.ndarray) -> PoseFrame:
        height, width = frame_bgr.shape[:2]
        small = frame_bgr
        if self.max_input_width and width > self.max_input_width:
            new_h = max(1, int(round(height * self.max_input_width / width)))
            small = cv2.resize(frame_bgr, (self.max_input_width, new_h), interpolation=cv2.INTER_AREA)
        rgb = cv2.cvtColor(small, cv2.COLOR_BGR2RGB)
        rgb.flags.writeable = False
        result = self._pose.process(rgb)
        if result.pose_landmarks is None:
            return PoseFrame()

        landmarks = result.pose_landmarks.landmark
        points: Dict[str, Point] = {}
        visibility: Dict[str, float] = {}
        for name, index in LANDMARKS.items():
            lm = landmarks[index]
            points[name] = (lm.x * width, lm.y * height)
            vis = float(lm.visibility)
            # Si una muñeca o mano sale del encuadre (sobre todo por abajo al hacer picado),
            # MediaPipe extrapola su X/Y con mucho ruido aunque deje visibility > 0.5.
            if name in ("left_wrist", "right_wrist", "left_pinky", "right_pinky",
                        "left_index", "right_index", "left_thumb", "right_thumb"):
                if lm.y > 1.02 or lm.y < -0.05 or lm.x < -0.15 or lm.x > 1.15:
                    vis = min(vis, 0.35)
            visibility[name] = vis

        return PoseFrame(
            detected=True,
            points=points,
            visibility=visibility,
            bbox=compute_bbox(points, visibility, (width, height)),
        )

    def close(self) -> None:
        self._pose.close()
