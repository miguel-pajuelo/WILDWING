"""Máquina de estados del sistema de seguridad: clave de N dígitos con teclado virtual y 'dwell'."""

import time
from enum import Enum
from typing import Dict, List, Optional, Tuple

from .. import config


class SecurityState(Enum):
    # El .name lo usa udp_sender.py (LOCKED/HOLDING/GRANTED/DENIED)
    LOCKED = "BLOQUEADO"
    DIGIT_HOLDING = "MANTENIENDO TECLA"
    ACCESS_GRANTED = "ACCESO PERMITIDO"
    ACCESS_DENIED = "CLAVE INCORRECTA"


class SecuritySequenceDecoder:
    """Decodifica pulsaciones por permanencia ('dwell') del puntero sobre las teclas."""

    def __init__(self, secret_pin: Optional[List[int]] = None):
        self.secret_pin: List[int] = list(secret_pin if secret_pin is not None else config.SECRET_PIN)
        self.pin_length: int = len(self.secret_pin)
        self.entered_pin: List[int] = []
        self.state = SecurityState.LOCKED
        self.candidate_key: Optional[str] = None
        self.last_pressed: Optional[str] = None
        self.last_pressed_time: float = 0.0

        self._tracks: Dict[str, Tuple[float, float]] = {}  # tecla -> (inicio, última vez vista)
        self._candidate_start: float = 0.0
        self._blocked_key: Optional[str] = None  # tecla pulsada que hay que soltar
        self._release_start: Optional[float] = None
        self._last_activity: float = 0.0
        self._denied_time: float = 0.0

    @property
    def is_unlocked(self) -> bool:
        return self.state == SecurityState.ACCESS_GRANTED

    @property
    def hold_progress(self) -> float:
        """Progreso (0..1) de la pulsación de la tecla candidata."""
        if self.candidate_key is None or self._now_ref is None:
            return 0.0
        return max(0.0, min(1.0, (self._now_ref - self._candidate_start) / config.DIGIT_HOLD_SECONDS))

    _now_ref: Optional[float] = None

    def get_display_pin(self) -> str:
        """Clave enmascarada para pantalla, p. ej. '* * _ _' (nunca los dígitos)."""
        n = len(self.entered_pin)
        return " ".join(["*"] * n + ["_"] * (self.pin_length - n))

    def reset_buffer(self, reason: str = "Manual", now: Optional[float] = None):
        """Vacía la clave y vuelve al estado inicial (conserva la tecla pendiente de soltar)."""
        now = time.monotonic() if now is None else now
        self.entered_pin = []
        self._tracks.clear()
        self.candidate_key = None
        self.state = SecurityState.LOCKED
        self._last_activity = now
        self._now_ref = now
        print(f"[Seguridad] Reinicio ({reason}).")

    def update(self, key: Optional[str], now: Optional[float] = None) -> SecurityState:
        """Procesa la tecla bajo el puntero (o None) en el instante `now`."""
        now = time.monotonic() if now is None else now
        self._now_ref = now

        if self.state == SecurityState.ACCESS_GRANTED:
            return self.state

        self._track_release(key, now)

        if self.state == SecurityState.ACCESS_DENIED:
            if now - self._denied_time >= config.DENIED_DISPLAY_SECONDS:
                self.reset_buffer("tras clave incorrecta", now)
            return self.state

        # La tecla recién pulsada no cuenta hasta que se suelte
        effective = None if (key is not None and key == self._blocked_key) else key
        self._update_candidate(effective, now)

        if self.entered_pin:
            if key is not None:
                self._last_activity = now
            elif now - self._last_activity >= config.TIMEOUT_SECONDS:
                self.entered_pin = []
                print("[Seguridad] Clave borrada por inactividad.")

        if self.state == SecurityState.ACCESS_DENIED or self.state == SecurityState.ACCESS_GRANTED:
            return self.state
        self.state = SecurityState.DIGIT_HOLDING if self.candidate_key else SecurityState.LOCKED
        return self.state

    # ------------------------------------------------------------------ internos

    def _track_release(self, key: Optional[str], now: float):
        """Libera la tecla bloqueada tras RELEASE_SECONDS seguidos fuera de ella."""
        if self._blocked_key is None:
            return
        if key == self._blocked_key:
            self._release_start = None
        elif self._release_start is None:
            self._release_start = now
        elif now - self._release_start >= config.RELEASE_SECONDS:
            self._blocked_key = None
            self._release_start = None

    def _update_candidate(self, key: Optional[str], now: float):
        # Olvida las cuentas que llevan más de HOLD_DROPOUT_SECONDS sin verse
        self._tracks = {k: (s, seen) for k, (s, seen) in self._tracks.items()
                        if now - seen <= config.HOLD_DROPOUT_SECONDS}
        if key is None:
            self.candidate_key = None
            return
        start = self._tracks[key][0] if key in self._tracks else now
        self._tracks[key] = (start, now)
        self.candidate_key = key
        self._candidate_start = start
        if now - start >= config.DIGIT_HOLD_SECONDS:
            self._press(key, now)

    def _press(self, key: str, now: float):
        self._tracks.clear()
        self.candidate_key = None
        self._blocked_key = key
        self._release_start = None
        self._last_activity = now
        self.last_pressed = key
        self.last_pressed_time = now

        if key == "C":
            self.entered_pin = []
            print("[Seguridad] Clave borrada (tecla C).")
        elif key == "<":
            if self.entered_pin:
                self.entered_pin.pop()
            print(f"[Seguridad] Último dígito borrado (tecla <): {self.get_display_pin()}")
        else:
            self.entered_pin.append(int(key))
            print(f"[Seguridad] Tecla pulsada: {self.get_display_pin()}")
            if len(self.entered_pin) >= self.pin_length:
                self._evaluate(now)

    def _evaluate(self, now: float):
        if self.entered_pin == self.secret_pin:
            self.state = SecurityState.ACCESS_GRANTED
            print("[Seguridad] Clave correcta: ACCESO PERMITIDO.")
        else:
            self.state = SecurityState.ACCESS_DENIED
            self._denied_time = now
            print("[Seguridad] Clave incorrecta: ACCESO DENEGADO.")
