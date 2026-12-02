"""
WILDWING - Sesión de seguridad: une calibración del color, seguimiento del puntero, teclado virtual
y máquina de estados. run_control.py y run_security.py solo llaman a process() cada fotograma.

    CALIB  -> el jugador pone el objeto de color en el recuadro (se aprende su tono)
    cuenta atrás (KEYPAD_START_DELAY) -> se ve el teclado y el puntero pero no se pulsa nada
    LOCKED / HOLDING -> deja el puntero sobre cada tecla hasta que se llena el anillo
    DENIED -> clave incorrecta: se vuelve al estado inicial (0 dígitos, el color se conserva)
    GRANTED -> clave correcta
"""

import math
import time
import unicodedata
from typing import List, Optional

import numpy as np

from .. import config
from ..control.protocol import SecurityStatus
from . import view as V
from .color_tracker import ColorCalibrator, ColorMarkerTracker, HsvRange, MarkerResult
from .keypad import VirtualKeypad
from .security_fsm import SecuritySequenceDecoder, SecurityState

# SecurityState -> valor de "sec" en el protocolo
_WIRE_STATE = {
    SecurityState.LOCKED: V.LOCKED,
    SecurityState.DIGIT_HOLDING: V.HOLDING,
    SecurityState.ACCESS_DENIED: V.DENIED,
    SecurityState.ACCESS_GRANTED: V.GRANTED,
}


def _ascii(text: str) -> str:
    """cv2.putText (Hershey) no pinta tildes ni eñes."""
    return unicodedata.normalize("NFKD", text).encode("ascii", "ignore").decode("ascii")


class SecuritySession:
    def __init__(self, secret_pin: Optional[List[int]] = None, shortcuts: str = ""):
        self.calibrator = ColorCalibrator()
        self.keypad = VirtualKeypad()
        self.decoder = SecuritySequenceDecoder(secret_pin)
        self.shortcuts = shortcuts
        self.tracker: Optional[ColorMarkerTracker] = None
        self.hsv_range: Optional[HsvRange] = None
        self._arm_pending = True                 # empezar la cuenta atrás en el próximo fotograma
        self._armed_at = 0.0                     # instante a partir del cual cuentan las pulsaciones
        self._status = SecurityStatus(V.CALIB, 0, self.decoder.pin_length, 0.0)

    @property
    def calibrating(self) -> bool:
        return self.tracker is None

    @property
    def is_unlocked(self) -> bool:
        return self.decoder.is_unlocked

    def status(self) -> SecurityStatus:
        """Estado que se manda a Unity (campo "sec" del protocolo)."""
        return self._status

    # ------------------------------------------------------------------ Teclas

    def clear(self) -> None:
        """Tecla R: borra los dígitos introducidos."""
        if not self.calibrating and not self.is_unlocked:
            self.decoder.reset_buffer(reason="tecla R")
            self._status = SecurityStatus(V.LOCKED, 0, self.decoder.pin_length, 0.0)

    def recalibrate(self) -> None:
        """Tecla B: vuelve a aprender el color del puntero (y borra la clave)."""
        self.calibrator.reset()
        self.tracker = self.hsv_range = None
        self.decoder.reset_buffer(reason="calibrar el color otra vez")
        self._status = SecurityStatus(V.CALIB, 0, self.decoder.pin_length, 0.0)
        print("[Seguridad] Pon el objeto de color en el recuadro para calibrarlo.")

    def relock(self) -> None:
        """Tecla L (durante el vuelo): vuelve a pedir la clave conservando el color aprendido."""
        self.decoder = SecuritySequenceDecoder(self.decoder.secret_pin)
        if self.tracker is not None:
            self.tracker.reset()
        self._arm_pending = True
        self._status = SecurityStatus(V.CALIB if self.calibrating else V.LOCKED, 0, self.decoder.pin_length, 0.0)

    # ------------------------------------------------------------------ Fotograma

    def process(self, frame: np.ndarray, now: Optional[float] = None) -> V.SecurityView:
        now = time.monotonic() if now is None else now
        h, w = frame.shape[:2]
        length = self.decoder.pin_length

        if self.tracker is None:
            calib = self.calibrator.update(frame, now)
            if calib.done and calib.hsv_range is not None:
                self.hsv_range = calib.hsv_range
                self.tracker = ColorMarkerTracker(calib.hsv_range)
                self._arm_pending = True
                print(f"[Seguridad] Color del puntero aprendido (tono {calib.hsv_range.h_center}). "
                      f"Introduce la clave.")
            else:
                self._status = SecurityStatus(V.CALIB, 0, length, float(min(1.0, max(0.0, calib.progress))))
                return V.SecurityView(
                    state=V.CALIB, message=_ascii(calib.message).upper(), entered=0, length=length,
                    calib_box=self.calibrator.box(w, h), calib_progress=calib.progress, calib_ok=calib.ok,
                    shortcuts=self.shortcuts,
                )

        if self._arm_pending:
            self._arm_pending = False
            self._armed_at = now + config.KEYPAD_START_DELAY

        marker: MarkerResult = self.tracker.track(frame, now)
        pointer = marker.center if marker.found else None
        pointer_bgr = self.hsv_range.bgr() if self.hsv_range else (0, 255, 255)

        if now < self._armed_at:
            # Cuenta atrás: se ve el teclado y el puntero, pero todavía no se pulsa nada
            remaining = int(math.ceil(self._armed_at - now))
            self._status = SecurityStatus(V.LOCKED, 0, length, 0.0)
            return V.SecurityView(
                state=V.LOCKED, message=f"PREPARATE: EMPIEZA EN {remaining}...", entered=0, length=length,
                keypad_rects=self.keypad.key_rects(w, h), pointer=pointer, pointer_color_bgr=pointer_bgr,
                mask=marker.mask, shortcuts=self.shortcuts,
            )

        key = self.keypad.key_at(pointer, w, h, sticky=self.decoder.candidate_key)
        state = self.decoder.update(key, now)

        wire = _WIRE_STATE[state]
        entered = min(len(self.decoder.entered_pin), length)
        hold = self.decoder.hold_progress if wire == V.HOLDING else 0.0
        self._status = SecurityStatus(wire, entered, length, float(hold))

        pressed_age = now - self.decoder.last_pressed_time if self.decoder.last_pressed else 99.0
        return V.SecurityView(
            state=wire, message=self._message(wire, entered, length, pointer is not None),
            entered=entered, length=length,
            keypad_rects=self.keypad.key_rects(w, h), hover_key=key, hold_progress=hold,
            pressed_key=self.decoder.last_pressed, pressed_age=pressed_age,
            pointer=pointer, pointer_color_bgr=pointer_bgr,
            mask=marker.mask, shortcuts=self.shortcuts,
        )

    @staticmethod
    def _message(state: str, entered: int, length: int, pointer_visible: bool) -> str:
        if state == V.GRANTED:
            return "ACCESO CONCEDIDO"
        if state == V.DENIED:
            return "CLAVE INCORRECTA - VUELVES AL INICIO"
        if not pointer_visible:
            return "NO VEO EL PUNTERO: ENSENA EL OBJETO DE COLOR A LA CAMARA"
        if state == V.HOLDING:
            return "MANTEN EL PUNTERO QUIETO SOBRE LA TECLA"
        return f"DEJA EL PUNTERO SOBRE EL DIGITO {min(entered + 1, length)} DE {length}"
