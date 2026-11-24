"""
WILDWING - Configuración del Módulo de Seguridad y Visión
Autores: Jorge Ois y Miguel Pajuelo (Grupo B)
Asignatura: Visión por Ordenador I - ICAI
"""

import numpy as np

# ==============================================================================
# CONFIGURACIÓN DEL SISTEMA DE SEGURIDAD
# ==============================================================================
SECRET_PIN = [3, 1, 4, 2]
PIN_LENGTH = len(SECRET_PIN)

# Fotogramas consecutivos para confirmar un dígito (~0.5 s a 30 FPS)
STABLE_FRAMES_REQUIRED = 15

# Tiempo máximo de inactividad antes de resetear el buffer (segundos)
TIMEOUT_SECONDS = 5.0

# Pausa mínima de liberación/cambio entre dígitos
RELEASE_COOLDOWN_FRAMES = 8

# Modo de detector predeterminado ("classical" o "mediapipe")
DEFAULT_DETECTOR_MODE = "classical"

# ==============================================================================
# CONFIGURACIÓN DE CÁMARA Y VÍDEO
# ==============================================================================
DEFAULT_CAMERA_INDEX = 0
FRAME_WIDTH = 1280
FRAME_HEIGHT = 720
TARGET_FPS = 30
MIRROR_VIEW = True

# ==============================================================================
# CONFIGURACIÓN DE VISIÓN CLÁSICA ROBUSTA
# ==============================================================================
# Caja de interacción (ROI) para aislar la mano de rostro, cuello y muebles de madera
CLASSICAL_USE_ROI = True

# Posición predeterminada de la caja ROI:
# En modo espejo, la mano derecha del usuario aparece a la IZQUIERDA de la pantalla:
# (x, y, w, h)
CLASSICAL_ROI_LEFT = (60, 90, 480, 530)
CLASSICAL_ROI_RIGHT = (740, 90, 480, 530)
CLASSICAL_ROI_RECT = CLASSICAL_ROI_LEFT

# Parámetros espectrales de piel humana inmunes a madera (Regla de Kovac + YCrCb + HSV)
MIN_R_MINUS_G = 12            # Diferencia mínima (R - G) en piel; la madera de pino suele tener R ~ G (<10)
LOWER_SKIN_HSV = np.array([0, 25, 45], dtype=np.uint8)
UPPER_SKIN_HSV = np.array([25, 255, 255], dtype=np.uint8)

LOWER_SKIN_YCRCB = np.array([0, 133, 75], dtype=np.uint8)
UPPER_SKIN_YCRCB = np.array([255, 178, 135], dtype=np.uint8)

# Área mínima de contorno dentro del ROI
MIN_HAND_AREA = 3000

# Parámetros geométricos para filtrado con Transformada de Distancia y Convex Hull
MAX_DEFECT_ANGLE_DEG = 85.0   # Ángulo interdigital máximo
FINGER_EXTEND_RATIO = 1.25    # Ratio distancia punta-palma respecto al radio de la palma

# Mostrar Picture-in-Picture (PiP) de la máscara binaria en modo clásico
SHOW_MASK_PIP = True

# ==============================================================================
# CONFIGURACIÓN DE MEDIAPIPE HANDS
# ==============================================================================
MP_MAX_NUM_HANDS = 1
MP_MIN_DETECTION_CONFIDENCE = 0.7
MP_MIN_TRACKING_CONFIDENCE = 0.6
