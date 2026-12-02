"""
WILDWING - Configuración del Módulo de Seguridad y Visión
Autores: Jorge Ois y Miguel Pajuelo (Grupo B)
Asignatura: Visión por Ordenador I - ICAI

Seguridad: teclado numérico virtual dibujado sobre la imagen de la cámara que se maneja con un
objeto de color (tapón de boli, pósit, rotulador...) como puntero. Visión clásica pura:
umbral en HSV + morfología + contornos + momentos. Los rectángulos van en fracciones de la
imagen (x, y, ancho, alto), así valen para cualquier resolución de cámara.
"""

# ==============================================================================
# CLAVE Y TIEMPOS DE LA MÁQUINA DE ESTADOS (segundos, no fotogramas)
# ==============================================================================
SECRET_PIN = [3, 1, 4, 2]
PIN_LENGTH = len(SECRET_PIN)

# Mantener el puntero sobre una tecla para pulsarla
DIGIT_HOLD_SECONDS = 0.7
# Tiempo fuera de la última tecla pulsada antes de que pueda volver a pulsarse
RELEASE_SECONDS = 0.2
# Pérdida breve del puntero (o salto a otra tecla) que se tolera sin reiniciar la pulsación
HOLD_DROPOUT_SECONDS = 0.2
# Sin puntero en pantalla durante este tiempo, con algún dígito introducido -> se borra la clave
TIMEOUT_SECONDS = 10.0
# Tiempo mostrando "clave incorrecta" antes de volver al estado inicial
DENIED_DISPLAY_SECONDS = 1.8

# ==============================================================================
# CÁMARA Y VÍDEO
# ==============================================================================
DEFAULT_CAMERA_INDEX = 0
FRAME_WIDTH = 1280
FRAME_HEIGHT = 720
TARGET_FPS = 30
MIRROR_VIEW = True

# Toda la visión de la seguridad se calcula sobre la imagen reducida a este ancho
PROCESS_WIDTH = 320

# ==============================================================================
# CALIBRACIÓN DEL COLOR DEL PUNTERO
# ==============================================================================
# Recuadro donde se pone el objeto para aprender su color (a la derecha de la cara: con la imagen
# en espejo es la mano derecha del jugador)
CALIB_BOX = (0.66, 0.36, 0.12, 0.2133)
# Píxeles con color "de verdad" (en OpenCV: H 0-179, S y V 0-255)
CALIB_MIN_SATURATION = 80
CALIB_MIN_VALUE = 50
# Fracción mínima del recuadro que debe ocupar el objeto
CALIB_MIN_FILL = 0.25
# Segundos seguidos con el objeto quieto en el recuadro para dar el color por aprendido
CALIB_HOLD_SECONDS = 1.0
# Tolerancia de tono alrededor del tono dominante (con vuelta del rojo 179 -> 0)
CALIB_HUE_TOLERANCE = 10
# Si el color aprendido ocupa más de esta fracción de la imagen FUERA del recuadro, el fondo
# tiene ese color y el puntero no sería fiable: se pide otro objeto
CALIB_MAX_BACKGROUND_FRACTION = 0.01

# ==============================================================================
# SEGUIMIENTO DEL PUNTERO
# ==============================================================================
# Área mínima de la mancha de color (fracción de la imagen) para aceptarla como puntero
MARKER_MIN_AREA = 0.0008
# Suavizado exponencial de la posición (0 = sin suavizar, 1 = no se mueve)
MARKER_SMOOTHING = 0.45

# ==============================================================================
# TECLADO VIRTUAL
# ==============================================================================
# Teclas 1-4 en una rejilla 2x2 de teclas grandes (fáciles de apuntar). La máquina de estados
# también entiende "C" (borrar todo) y "<" (borrar el último) si se añaden al teclado.
KEYPAD_LAYOUT = [
    ["1", "2"],
    ["3", "4"],
]
# Zona de la imagen que ocupa el teclado (centrado, por debajo de las casillas y del aviso de estado)
KEYPAD_AREA = (0.20, 0.285, 0.60, 0.68)
# Separación entre teclas (fracción del tamaño de cada celda)
KEYPAD_GAP = 0.10
# Proporción máxima ancho/alto de la celda de cada tecla (1 = cuadradas; más = aprovechar el ancho de la imagen)
KEYPAD_MAX_ASPECT = 1.4
# Margen extra de la tecla que se está pulsando (fracción de la tecla): el temblor del pulso
# en el borde no reinicia la pulsación
KEYPAD_STICKY_MARGIN = 0.15
# Segundos tras aprender el color antes de empezar a contar pulsaciones (cuenta atrás en
# pantalla): da tiempo a llevar el objeto al teclado sin pulsar nada sin querer
KEYPAD_START_DELAY = 3.0


def frac_rect(rect, width: int, height: int):
    """Rectángulo en fracciones (x, y, w, h) -> píxeles (x, y, w, h) para una imagen width x height."""
    fx, fy, fw, fh = rect
    return int(round(fx * width)), int(round(fy * height)), int(round(fw * width)), int(round(fh * height))
