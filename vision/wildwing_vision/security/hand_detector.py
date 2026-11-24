"""
WILDWING - Detector de Manos y Conteo de Dedos
Implementa dos estrategias avanzadas:
  1. MediaPipe Hands: Grafo de 21 landmarks tridimensionales (modo moderno de alta fidelidad).
  2. Visión Clásica Optimizada:
     - Región de Interés (ROI) para aislar la mano del rostro, cuerpo y muebles.
     - Fusión espectral HSV + YCrCb + Regla fotométrica de Kovac (RGB) para discriminar madera de pino.
     - Estimación del centro y radio de la palma mediante Transformada de Distancia (Distance Transform).
     - Análisis de puntas de dedos y defectos de convexidad basados en el círculo circunscrito de la palma.
"""

import math
import traceback
import importlib
from dataclasses import dataclass
from typing import Optional, Tuple, List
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
    fingers: int                               # Número de dedos (0 a 5, o -1 si no hay mano)
    bbox: Optional[Tuple[int, int, int, int]]  # (x, y, w, h) en coordenadas globales de fotograma
    center: Optional[Tuple[int, int]]          # Centroide (cx, cy)
    mode: str                                  # "MediaPipe" o "Clásico HSV"
    confidence: float                          # [0.0, 1.0]
    # Datos de depuración geométrica
    landmarks: Optional[List[Tuple[int, int]]] = None
    contour: Optional[np.ndarray] = None
    hull_points: Optional[np.ndarray] = None
    defects_points: Optional[List[Tuple[int, int]]] = None
    finger_tips: Optional[List[Tuple[int, int]]] = None
    palm_circle: Optional[Tuple[Tuple[int, int], int]] = None  # ((cx, cy), radio)
    skin_mask: Optional[np.ndarray] = None
    roi_rect: Optional[Tuple[int, int, int, int]] = None       # Caja ROI activa


class ClassicalHandDetector:
    """
    Detector basado en visión clásica robusta:
    ROI -> Segmentación HSV + YCrCb + Kovac -> Distance Transform (Palma) -> Convex Hull & Defectos.
    """

    def __init__(self):
        self.kernel_open = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (5, 5))
        self.kernel_close = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (9, 9))

    def get_skin_mask(self, img: np.ndarray) -> np.ndarray:
        """
        Segmenta los tonos de piel humana combinando HSV + YCrCb y la regla fotométrica de Kovac (RGB).
        La regla de Kovac exige una dominancia clara del canal rojo (R - G >= 12), lo que
        elimina drásticamente falsos positivos originados por paredes o estanterías de madera de pino (R ~ G).
        """
        blurred = cv2.GaussianBlur(img, (5, 5), 0)

        # 1. Espacio de color HSV
        hsv = cv2.cvtColor(blurred, cv2.COLOR_BGR2HSV)
        mask_hsv = cv2.inRange(hsv, config.LOWER_SKIN_HSV, config.UPPER_SKIN_HSV)

        # 2. Espacio de color YCrCb
        ycrcb = cv2.cvtColor(blurred, cv2.COLOR_BGR2YCrCb)
        mask_ycrcb = cv2.inRange(ycrcb, config.LOWER_SKIN_YCRCB, config.UPPER_SKIN_YCRCB)

        # 3. Regla fotométrica de Kovac en espacio BGR
        # La piel humana presenta alta concentración de hemoglobina (R > G, R > B, R - G >= umbral).
        # La madera barnizada de pino presenta R y G prácticamente iguales (R - G < 10).
        b, g, r = cv2.split(blurred)
        r_int = r.astype(np.int16)
        g_int = g.astype(np.int16)

        mask_kovac = (
            (r > 75) & (g > 35) & (b > 20) &
            (r > g) & (r > b) &
            ((r_int - g_int) >= config.MIN_R_MINUS_G)
        ).astype(np.uint8) * 255

        # Fusión lógica booleana
        mask = cv2.bitwise_and(mask_hsv, mask_ycrcb)
        mask = cv2.bitwise_and(mask, mask_kovac)

        # Filtrado morfológico para suprimir ruido granular y rellenar la región sólida de la palma
        mask = cv2.morphologyEx(mask, cv2.MORPH_OPEN, self.kernel_open, iterations=2)
        mask = cv2.morphologyEx(mask, cv2.MORPH_CLOSE, self.kernel_close, iterations=2)
        mask = cv2.medianBlur(mask, 5)

        return mask

    def detect(self, frame: np.ndarray) -> HandDetectionResult:
        h_frame, w_frame = frame.shape[:2]

        # 1. Extracción de la Región de Interés (ROI) para aislar la mano
        if config.CLASSICAL_USE_ROI:
            rx, ry, rw, rh = config.CLASSICAL_ROI_RECT
            # Asegurar límites dentro de la resolución de la cámara
            rx = max(0, min(rx, w_frame - 50))
            ry = max(0, min(ry, h_frame - 50))
            rw = min(rw, w_frame - rx)
            rh = min(rh, h_frame - ry)
            roi = frame[ry:ry+rh, rx:rx+rw]
        else:
            roi = frame
            rx, ry, rw, rh = 0, 0, w_frame, h_frame

        if roi.size == 0:
            return HandDetectionResult(fingers=-1, bbox=None, center=None, mode="Clásico HSV",
                                      confidence=0.0, roi_rect=(rx, ry, rw, rh))

        skin_mask = self.get_skin_mask(roi)

        # 2. Extracción de contornos
        contours, _ = cv2.findContours(skin_mask, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)
        if not contours:
            return HandDetectionResult(fingers=-1, bbox=None, center=None, mode="Clásico HSV",
                                      confidence=0.0, skin_mask=skin_mask, roi_rect=(rx, ry, rw, rh))

        # Seleccionar el contorno mayor (la mano candidata)
        max_contour = max(contours, key=cv2.contourArea)
        area = cv2.contourArea(max_contour)

        if area < config.MIN_HAND_AREA:
            return HandDetectionResult(fingers=-1, bbox=None, center=None, mode="Clásico HSV",
                                      confidence=0.0, skin_mask=skin_mask, roi_rect=(rx, ry, rw, rh))

        # 3. Estimación geométrica del Centro y Radio de la Palma mediante Transformada de Distancia
        dist_map = cv2.distanceTransform(skin_mask, cv2.DIST_L2, 5)
        _, max_radius, _, palm_center_roi = cv2.minMaxLoc(dist_map)
        palm_radius = int(max_radius)

        # Si el radio máximo inscrito es diminuto, no es una mano sólida
        if palm_radius < 18:
            return HandDetectionResult(fingers=-1, bbox=None, center=None, mode="Clásico HSV",
                                      confidence=0.0, skin_mask=skin_mask, roi_rect=(rx, ry, rw, rh))

        pcx_local = int(palm_center_roi[0])
        pcy_local = int(palm_center_roi[1])
        palm_center_global = (pcx_local + rx, pcy_local + ry)

        # 4. Simplificación del contorno poligonal
        epsilon = 0.003 * cv2.arcLength(max_contour, True)
        approx_contour = cv2.approxPolyDP(max_contour, epsilon, True)
        if len(approx_contour) < 4:
            approx_contour = max_contour

        # 5. Envolvente Convexa (Convex Hull)
        hull_indices = cv2.convexHull(approx_contour, returnPoints=False)
        hull_points_roi = cv2.convexHull(approx_contour, returnPoints=True)

        if hull_indices is None or len(hull_indices) < 3:
            return HandDetectionResult(fingers=-1, bbox=None, center=palm_center_global,
                                      mode="Clásico HSV", confidence=0.2, skin_mask=skin_mask,
                                      roi_rect=(rx, ry, rw, rh))

        # 6. Identificación de Puntas de Dedos Extendidos:
        # Vértices del Convex Hull que sobresalen significativamente del círculo circunscrito de la palma
        min_finger_dist = palm_radius * config.FINGER_EXTEND_RATIO
        candidate_tips_roi: List[Tuple[int, int]] = []

        for pt in hull_points_roi:
            px = int(pt[0][0])
            py = int(pt[0][1])
            # La mano se coloca orientada hacia arriba: puntas por encima de la base de la palma
            if py < (pcy_local + palm_radius * 0.4):
                d = math.hypot(px - pcx_local, py - pcy_local)
                if d > min_finger_dist:
                    # Supresión de no-máximos para evitar puntas duplicadas en un mismo dedo
                    if not any(math.hypot(px - ox, py - oy) < (palm_radius * 0.35) for ox, oy in candidate_tips_roi):
                        candidate_tips_roi.append((px, py))

        # 7. Análisis de Defectos de Convexidad (Valles interdigitales)
        valid_defects_count = 0
        defects_points_roi: List[Tuple[int, int]] = []

        if hull_indices is not None and len(hull_indices) >= 3 and len(approx_contour) >= 3:
            try:
                defects = cv2.convexityDefects(approx_contour, hull_indices)
                if defects is not None:
                    for i in range(defects.shape[0]):
                        s_idx, e_idx, f_idx, depth_fixed = defects[i, 0]
                        if s_idx < len(approx_contour) and e_idx < len(approx_contour) and f_idx < len(approx_contour):
                            start = (int(approx_contour[s_idx][0][0]), int(approx_contour[s_idx][0][1]))
                            end = (int(approx_contour[e_idx][0][0]), int(approx_contour[e_idx][0][1]))
                            far = (int(approx_contour[f_idx][0][0]), int(approx_contour[f_idx][0][1]))

                            depth = depth_fixed / 256.0

                            # Teorema del coseno en el triángulo start-far-end
                            a = math.hypot(start[0] - far[0], start[1] - far[1])
                            b = math.hypot(end[0] - far[0], end[1] - far[1])
                            c = math.hypot(start[0] - end[0], start[1] - end[1])

                            if a * b > 0:
                                cos_gamma = (a**2 + b**2 - c**2) / (2.0 * a * b)
                                cos_gamma = max(-1.0, min(1.0, cos_gamma))
                                angle_deg = math.degrees(math.acos(cos_gamma))

                                dist_far_to_palm = math.hypot(far[0] - pcx_local, far[1] - pcy_local)
                                if (angle_deg <= config.MAX_DEFECT_ANGLE_DEG and 
                                    depth >= (palm_radius * 0.25) and 
                                    dist_far_to_palm <= (palm_radius * 1.6)):
                                    valid_defects_count += 1
                                    defects_points_roi.append(far)
            except Exception:
                pass

        # 8. Regla de Decisión para el Conteo de Dedos
        num_tips = len(candidate_tips_roi)

        if num_tips == 0:
            # Ninguna punta sobresale del radio de la palma -> Puño cerrado (0 dedos)
            fingers = 0
        elif num_tips == 1 and valid_defects_count == 0:
            # 1 sola punta sobresaliente sin valles interdigitales -> Dedo índice o pulgar (1 dedo)
            fingers = 1
        elif valid_defects_count > 0:
            # Con valles interdigitales detectados, el conteo suele ser valles + 1
            fingers = min(5, max(valid_defects_count + 1, num_tips))
        else:
            fingers = min(5, max(1, num_tips))

        # 9. Trasladar coordenadas locales del ROI a coordenadas globales del fotograma
        bx, by, bw, bh = cv2.boundingRect(approx_contour)
        global_bbox = (bx + rx, by + ry, bw, bh)
        global_contour = approx_contour + np.array([[[rx, ry]]], dtype=np.int32)
        global_hull = np.array(hull_points_roi + np.array([[[rx, ry]]]), dtype=np.int32)
        global_defects = [(dx + rx, dy + ry) for dx, dy in defects_points_roi]
        global_tips = [(tx + rx, ty + ry) for tx, ty in candidate_tips_roi]

        return HandDetectionResult(
            fingers=fingers,
            bbox=global_bbox,
            center=palm_center_global,
            mode="Clásico HSV",
            confidence=0.90,
            contour=global_contour,
            hull_points=global_hull,
            defects_points=global_defects,
            finger_tips=global_tips,
            palm_circle=(palm_center_global, palm_radius),
            skin_mask=skin_mask,
            roi_rect=(rx, ry, rw, rh)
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
    durante la ejecución con la tecla 'm' o 'M', y alternar el ROI con 't' o 'T'.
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
                print(f"[Aviso] MediaPipe no inicializado: {e}. Usando visión clásica.")
                self.active_mode = "classical"
        elif MEDIAPIPE_AVAILABLE:
            try:
                self.mediapipe_detector = MediaPipeHandDetector()
                print("[Detector] MediaPipe disponible (Modo inicial: Clásico).")
            except Exception:
                pass

        if not MEDIAPIPE_AVAILABLE:
            print("[Detector] MediaPipe 'solutions' no disponible. Iniciando en Visión Clásica optimizada.")

    def toggle_mode(self) -> str:
        """Conmuta dinámicamente entre el detector clásico y MediaPipe."""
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

    def toggle_roi_position(self):
        """Alterna la caja de interacción (ROI) entre el lado izquierdo y el lado derecho."""
        if config.CLASSICAL_ROI_RECT == config.CLASSICAL_ROI_LEFT:
            config.CLASSICAL_ROI_RECT = config.CLASSICAL_ROI_RIGHT
            side = "DERECHA"
        else:
            config.CLASSICAL_ROI_RECT = config.CLASSICAL_ROI_LEFT
            side = "IZQUIERDA"
        print(f"[ROI] Posición alternada a la {side}: {config.CLASSICAL_ROI_RECT}")

    def detect(self, frame: np.ndarray) -> HandDetectionResult:
        """Ejecuta la detección de mano según el modo activo con manejo seguro de excepciones."""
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
                mode="Clásico HSV" if self.active_mode == "classical" else "MediaPipe",
                confidence=0.0,
                roi_rect=config.CLASSICAL_ROI_RECT if config.CLASSICAL_USE_ROI else None
            )
