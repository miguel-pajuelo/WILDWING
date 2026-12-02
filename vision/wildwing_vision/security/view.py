"""
Lo que hay que dibujar del sistema de seguridad en un fotograma (contrato entre la sesión y el HUD).
Todas las coordenadas están en píxeles de la imagen que se pasa al HUD.
"""

from dataclasses import dataclass, field
from typing import Dict, Optional, Tuple

import numpy as np

Rect = Tuple[int, int, int, int]   # (x, y, ancho, alto)

# Fases / estados tal como viajan a Unity en el campo "sec" del protocolo UDP
CALIB = "CALIB"        # aprendiendo el color del puntero
LOCKED = "LOCKED"      # esperando teclas
HOLDING = "HOLDING"    # puntero quieto sobre una tecla (hold = progreso)
DENIED = "DENIED"      # clave incorrecta (se vuelve al estado inicial)
GRANTED = "GRANTED"    # clave correcta


@dataclass
class SecurityView:
    state: str                                   # CALIB, LOCKED, HOLDING, DENIED o GRANTED
    message: str = ""                            # instrucción corta para el jugador
    entered: int = 0                             # dígitos introducidos (nunca se dibujan los valores)
    length: int = 4

    # Calibración del color (solo en CALIB)
    calib_box: Optional[Rect] = None
    calib_progress: float = 0.0                  # 0..1
    calib_ok: bool = True                        # False si lo que hay en el recuadro no vale (se explica en message)

    # Teclado (fuera de CALIB)
    keypad_rects: Dict[str, Rect] = field(default_factory=dict)
    hover_key: Optional[str] = None              # tecla bajo el puntero
    hold_progress: float = 0.0                   # 0..1 de la tecla que se está pulsando
    pressed_key: Optional[str] = None            # última tecla pulsada (para un destello)
    pressed_age: float = 99.0                    # segundos desde esa pulsación

    # Puntero de color
    pointer: Optional[Tuple[int, int]] = None
    pointer_color_bgr: Tuple[int, int, int] = (0, 255, 255)   # color aprendido, para pintar el puntero
    mask: Optional[np.ndarray] = None            # máscara de color (miniatura de depuración)

    shortcuts: str = ""                          # pie con los atajos de teclado
