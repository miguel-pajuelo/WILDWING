"""
WILDWING - Configuración del Módulo de Seguridad y Visión
Autores: Jorge Ois y Miguel Pajuelo (Grupo B)
Asignatura: Visión por Ordenador I - ICAI
"""

import numpy as np

# ==============================================================================
# CONFIGURACIÓN DEL SISTEMA DE SEGURIDAD (PIN POR CUADRANTES)
# ==============================================================================
# Clave secreta por defecto: [3, 1, 4, 2]
SECRET_PIN = [3, 1, 4, 2]
PIN_LENGTH = len(SECRET_PIN)

# Fotogramas consecutivos manteniendo la mano en el cuadrante para confirmar (~0.5 s a 30 FPS)
STABLE_FRAMES_REQUIRED = 15

# Tiempo máximo de inactividad antes de resetear el buffer (segundos)
TIMEOUT_SECONDS = 6.0

# Pausa mínima de liberación/salida entre dígitos (para no repetir el mismo cuadrante sin querer)
RELEASE_COOLDOWN_FRAMES = 12

# Modo de detector predeterminado ("classical" = Cuadrantes Tácticos, o "mediapipe")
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
# CONFIGURACIÓN DE CUADRANTES TÁCTICOS (VISIÓN CLÁSICA PURA)
# ==============================================================================
# Coordenadas y dimensiones de los 4 cuadrantes interactivos en pantalla (x, y, w, h)
# Los cuadrantes se ubican en las 4 esquinas/laterales para que el usuario, sentado
# cómodamente en el centro, simplemente extienda la mano hacia cada zona.
QUADRANT_1 = (40, 175, 330, 230)    # [1] Arriba - Izquierda
QUADRANT_2 = (910, 175, 330, 230)   # [2] Arriba - Derecha
QUADRANT_3 = (40, 440, 330, 230)    # [3] Abajo - Izquierda
QUADRANT_4 = (910, 440, 330, 230)   # [4] Abajo - Derecha

QUADRANTS = {
    1: {"rect": QUADRANT_1, "name": "ARRIBA - IZQ", "digit": 1},
    2: {"rect": QUADRANT_2, "name": "ARRIBA - DER", "digit": 2},
    3: {"rect": QUADRANT_3, "name": "ABAJO - IZQ", "digit": 3},
    4: {"rect": QUADRANT_4, "name": "ABAJO - DER", "digit": 4},
}

# Fracción mínima de ocupación/actividad en el cuadrante para considerarlo activo (10%)
QUADRANT_ACTIVATION_THRESHOLD = 0.10

# Fotogramas iniciales para asentar el modelo de fondo de referencia
BACKGROUND_WARMUP_FRAMES = 10

# Umbral de diferencia de intensidad en escala de grises para sustracción de fondo
DIFF_INTENSITY_THRESHOLD = 28

# Mostrar Picture-in-Picture (PiP) de la máscara de movimiento/fondo
SHOW_MASK_PIP = True

# ==============================================================================
# CONFIGURACIÓN DE MEDIAPIPE (CONTROL DE VUELO Y DETECTOR ALTERNATIVO)
# ==============================================================================
MP_MAX_NUM_HANDS = 1
MP_MIN_DETECTION_CONFIDENCE = 0.7
MP_MIN_TRACKING_CONFIDENCE = 0.6
