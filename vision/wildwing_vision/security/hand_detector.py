"""
WILDWING - Detector de Seguridad por Cuadrantes Tácticos (Visión Clásica Pura)
Implementa dos estrategias:
  1. Visión Clásica por Cuadrantes Tácticos (MOG2 + Diferencia de Fondo + Momentos de Imagen):
     - Sustracción de fondo adaptable con MOG2 y cuadro de referencia estático.
     - Filtrado morfológico de apertura y cierre para suprimir ruido granular.
     - Monitorización de presencia/densidad en los 4 cuadrantes interactivos de la pantalla.
     - Estimación del centroide de masa de la mano mediante Momentos Espaciales (cv2.moments).
     - 100% inmune a paredes de madera, iluminación variable y tonos de piel.
  2. MediaPipe Hands (modo alternativo conmutable con tecla [M]):
     - Grafo de 21 landmarks tridimensionales.
"""

import math
import traceback
import importlib
from dataclasses import dataclass
from typing import Optional, Tuple, List, Dict
import cv2
import numpy as np

from .. import config

# =================================
# IMPORTACIÓN DINÁMICA DE MEDIAPIPE 
# =================================
MEDIAPIPE_AVAILABLE = False
mp_hands = None
mp_drawing = None

try:
    import mediapipe as mp
    if hasattr(mp, "solutions") and hasattr(mp.solutions, "hands"):
        mp_hands = mp.solutions.hands # type: ignore
        mp_drawing = getattr(mp.solutions, "drawing_utils", None)
        MEDIAPIPE_AVAILABLE = True
    else:
        try:
            hands_mod = importlib.import_module("mediapipe.python.solutions.hands")
            draw_mod = importlib.import_module("mediapipe.python.solutions.drawing_utils")
            mp_hands = hands_mod
            mp_drawing = draw_mod
            MEDIAPIPE_AVAILABLE = True
        except (ModuleNotFoundError, ImportError, AttributeError):
            MEDIAPIPE_AVAILABLE = False
except (ImportError, ModuleNotFoundError):
    MEDIAPIPE_AVAILABLE = False


@dataclass
class HandDetectionResult:
    """Estructura normalizada que encapsula los resultados de la detección."""
    fingers: int                               # Dígito detectado: Cuadrante 1 a 4 (o -1 si ninguno)
    bbox: Optional[Tuple[int, int, int, int]]  # (x, y, w, h) del cuadrante activo o mano
    center: Optional[Tuple[int, int]]          # Centroide (cx, cy) de la mano mediante cv2.moments
    mode: str                                  # "Clásico Cuadrantes" o "MediaPipe"
    confidence: float                          # [0.0, 1.0]
    # Datos de depuración geométrica y cuadrantes
    landmarks: Optional[List[Tuple[int, int]]] = None
    contour: Optional[np.ndarray] = None
    hull_points: Optional[np.ndarray] = None
    defects_points: Optional[List[Tuple[int, int]]] = None
    finger_tips: Optional[List[Tuple[int, int]]] = None
    palm_circle: Optional[Tuple[Tuple[int, int], int]] = None
    skin_mask: Optional[np.ndarray] = None
    roi_rect: Optional[Tuple[int, int, int, int]] = None
    quadrant_ratios: Optional[Dict[int, float]] = None    # Ocupación en cada cuadrante {1..4: float}
    active_quadrant: Optional[int] = None                 # Cuadrante actualmente seleccionado


class ClassicalHandDetector:
    """
    Detector clásico basado en sustracción de fondo, morfología matemática y
    momentos espaciales (cv2.moments) para interacción por cuadrantes tácticos.
    """

    def __init__(self):
        # Sustractor de fondo gaussiano adaptable (MOG2)
        self.bg_subtractor = cv2.createBackgroundSubtractorMOG2(
            history=300, varThreshold=25, detectShadows=False
        )
        # Cuadro de referencia estático en escala de grises
        self.bg_gray: Optional[np.ndarray] = None
        self.warmup_counter = 0

        # Elementos estructurantes para morfología matemática
        self.kernel_open = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (5, 5))
        self.kernel_close = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (9, 9))

    def recalibrate_background(self, frame: np.ndarray):
        """Reinicia el cuadro de referencia de fondo con el fotograma actual."""
        gray = cv2.cvtColor(frame, cv2.COLOR_BGR2GRAY)
        self.bg_gray = cv2.GaussianBlur(gray, (7, 7), 0)
        self.bg_subtractor = cv2.createBackgroundSubtractorMOG2(
            history=300, varThreshold=25, detectShadows=False
        )
        print("[Visión Clásica] Fondo de referencia recalibrado con éxito.")

    def get_motion_mask(self, frame: np.ndarray) -> np.ndarray:
        """
        Calcula la máscara binaria de primer plano combinando diferencia estática y MOG2.
        Técnicas: cv2.absdiff + cv2.threshold + cv2.morphologyEx.
        """
        gray = cv2.cvtColor(frame, cv2.COLOR_BGR2GRAY)
        blurred = cv2.GaussianBlur(gray, (7, 7), 0)

        # Asentamiento inicial del fondo si aún no existe
        if self.bg_gray is None:
            self.bg_gray = blurred.copy()
            self.warmup_counter = 1
        elif self.warmup_counter < config.BACKGROUND_WARMUP_FRAMES:
            # Acumulación progresiva durante el arranque con addWeighted (uint8)
            self.bg_gray = cv2.addWeighted(blurred, 0.2, self.bg_gray, 0.8, 0)
            self.warmup_counter += 1

        # 1. Diferencia absoluta con el fondo de referencia
        diff_static = cv2.absdiff(blurred, self.bg_gray)
        _, mask_static = cv2.threshold(
            diff_static, config.DIFF_INTENSITY_THRESHOLD, 255, cv2.THRESH_BINARY
        )

        # 2. Modelo adaptable MOG2
        mask_mog = self.bg_subtractor.apply(frame, learningRate=0.003)

        # 3. Fusión lógica OR
        combined = cv2.bitwise_or(mask_static, mask_mog)

        # 4. Limpieza morfológica: apertura para eliminar ruido y cierre para rellenar
        combined = cv2.morphologyEx(combined, cv2.MORPH_OPEN, self.kernel_open, iterations=1)
        combined = cv2.morphologyEx(combined, cv2.MORPH_CLOSE, self.kernel_close, iterations=2)
        combined = cv2.medianBlur(combined, 5)

        return combined

    def detect(self, frame: np.ndarray) -> HandDetectionResult:
        """
        Evalúa la presencia y centroide en los 4 cuadrantes tácticos.
        """
        fg_mask = self.get_motion_mask(frame)

        quadrant_ratios: Dict[int, float] = {}
        active_quadrant: Optional[int] = None
        best_ratio = 0.0
        best_center: Optional[Tuple[int, int]] = None
        best_rect: Optional[Tuple[int, int, int, int]] = None

        # Evaluar cada uno de los 4 cuadrantes interactivos
        for q_id, q_data in config.QUADRANTS.items():
            qx, qy, qw, qh = q_data["rect"]
            q_patch = fg_mask[qy:qy+qh, qx:qx+qw]
            active_pixels = np.count_nonzero(q_patch)
            ratio = float(active_pixels) / float(qw * qh)
            quadrant_ratios[q_id] = ratio

            if ratio >= config.QUADRANT_ACTIVATION_THRESHOLD and ratio > best_ratio:
                best_ratio = ratio
                active_quadrant = q_id
                best_rect = (qx, qy, qw, qh)

                # Cálculo del centroide de masa con Momentos de Imagen (cv2.moments)
                M = cv2.moments(q_patch)
                if M["m00"] > 0:
                    cx = int(M["m10"] / M["m00"]) + qx
                    cy = int(M["m01"] / M["m00"]) + qy
                    best_center = (cx, cy)
                else:
                    best_center = (qx + qw // 2, qy + qh // 2)

        # Si se supera el umbral en el cuadrante líder
        if active_quadrant is not None:
            detected_digit = active_quadrant
            confidence = min(1.0, best_ratio / 0.35)
        else:
            detected_digit = -1
            confidence = 0.0

        return HandDetectionResult(
            fingers=detected_digit,
            bbox=best_rect,
            center=best_center,
            mode="Clásico Cuadrantes",
            confidence=confidence,
            skin_mask=fg_mask,
            quadrant_ratios=quadrant_ratios,
            active_quadrant=active_quadrant
        )


class MediaPipeHandDetector:
    """
    Detector basado en el grafo cinemático de MediaPipe Hands (21 landmarks).
    Determina con alta robustez si cada dedo está abierto o cerrado.
    """

    def __init__(self):
        if not MEDIAPIPE_AVAILABLE or mp_hands is None:
            raise RuntimeError("MediaPipe Hands no está disponible en este entorno.")

        self.hands = mp_hands.Hands(
            static_image_mode=False,
            max_num_hands=config.MP_MAX_NUM_HANDS,
            min_detection_confidence=config.MP_MIN_DETECTION_CONFIDENCE,
            min_tracking_confidence=config.MP_MIN_TRACKING_CONFIDENCE
        )

    def detect(self, frame: np.ndarray) -> HandDetectionResult:
        h, w = frame.shape[:2]
        rgb_frame = cv2.cvtColor(frame, cv2.COLOR_BGR2RGB)
        results = self.hands.process(rgb_frame)

        if not results.multi_hand_landmarks:
            return HandDetectionResult(fingers=-1, bbox=None, center=None,
                                      mode="MediaPipe", confidence=0.0)

        hand_landmarks = results.multi_hand_landmarks[0]
        points = [(int(lm.x * w), int(lm.y * h)) for lm in hand_landmarks.landmark]

        xs = [p[0] for p in points]
        ys = [p[1] for p in points]
        pad = 20
        x_min = max(0, min(xs) - pad)
        y_min = max(0, min(ys) - pad)
        bw = min(w - x_min, max(xs) - min(xs) + 2 * pad)
        bh = min(h - y_min, max(ys) - min(ys) + 2 * pad)
        center = (int(np.mean(xs)), int(np.mean(ys)))

        fingers_up = 0

        # Para los 4 dedos largos (Índice, Corazón, Anular, Meñique)
        finger_tips = [8, 12, 16, 20]
        finger_pips = [6, 10, 14, 18]

        for tip, pip in zip(finger_tips, finger_pips):
            if points[tip][1] < points[pip][1]:
                fingers_up += 1

        # Para el Pulgar
        dist_tip = math.hypot(points[4][0] - points[17][0], points[4][1] - points[17][1])
        dist_ip = math.hypot(points[3][0] - points[17][0], points[3][1] - points[17][1])
        if dist_tip > dist_ip * 1.15:
            fingers_up += 1

        return HandDetectionResult(
            fingers=fingers_up,
            bbox=(x_min, y_min, bw, bh),
            center=center,
            mode="MediaPipe",
            confidence=0.95,
            landmarks=points
        )


class HandDetectorManager:
    """
    Gestor maestro que unifica ambos detectores y permite conmutar entre ellos
    durante la ejecución con la tecla 'm' o 'M', y recalibrar el fondo con 'b' o 'B'.
    """

    def __init__(self, preferred_mode: str = config.DEFAULT_DETECTOR_MODE):
        self.classical_detector = ClassicalHandDetector()
        self.mediapipe_detector = None
        self.active_mode = "classical"

        if preferred_mode == "mediapipe" and MEDIAPIPE_AVAILABLE:
            try:
                self.mediapipe_detector = MediaPipeHandDetector()
                self.active_mode = "mediapipe"
                print("[Detector] MediaPipe Hands inicializado correctamente.")
            except Exception as e:
                print(f"[Aviso] MediaPipe no inicializado: {e}. Usando Visión Clásica (Cuadrantes).")
                self.active_mode = "classical"
        elif MEDIAPIPE_AVAILABLE:
            try:
                self.mediapipe_detector = MediaPipeHandDetector()
                print("[Detector] MediaPipe disponible (Modo inicial: Clásico Cuadrantes).")
            except Exception:
                pass

        if not MEDIAPIPE_AVAILABLE:
            print("[Detector] MediaPipe 'solutions' no disponible. Usando Visión Clásica (Cuadrantes Tácticos).")

    def toggle_mode(self) -> str:
        """Conmuta dinámicamente entre el detector clásico de cuadrantes y MediaPipe."""
        if self.mediapipe_detector is None:
            if MEDIAPIPE_AVAILABLE:
                try:
                    self.mediapipe_detector = MediaPipeHandDetector()
                except Exception as e:
                    print(f"[Aviso] No se pudo activar MediaPipe: {e}")
                    return self.active_mode
            else:
                print("\n[Aviso] MediaPipe no está instalado con 'solutions'.")
                print("        Para habilitarlo en tu terminal ejecuta: pip install mediapipe==0.10.14\n")
                self.active_mode = "classical"
                return self.active_mode

        if self.active_mode == "mediapipe":
            self.active_mode = "classical"
        else:
            self.active_mode = "mediapipe"

        print(f"[Detector] Modo conmutado a: {self.active_mode.upper()}")
        return self.active_mode

    def recalibrate_background(self, frame: np.ndarray):
        """Recalibra el fondo estático de referencia."""
        if hasattr(self.classical_detector, "recalibrate_background"):
            self.classical_detector.recalibrate_background(frame)

    def detect(self, frame: np.ndarray) -> HandDetectionResult:
        """Ejecuta la detección de interacción según el modo activo."""
        try:
            if self.active_mode == "mediapipe" and self.mediapipe_detector is not None:
                return self.mediapipe_detector.detect(frame)
            else:
                return self.classical_detector.detect(frame)
        except Exception as e:
            print(f"[Detector Error] Excepción en detector ({self.active_mode}): {e}")
            traceback.print_exc()
            return HandDetectionResult(
                fingers=-1,
                bbox=None,
                center=None,
                mode="Clásico Cuadrantes" if self.active_mode == "classical" else "MediaPipe",
                confidence=0.0
            )
