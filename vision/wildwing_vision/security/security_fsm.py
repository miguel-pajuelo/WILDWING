"""
WILDWING - Máquina de Estados Finitos (FSM) y Decodificador de Secuencia
Gestiona el buffer de memoria de hasta 4 patrones consecutivos, la lógica de
estabilidad temporal (antirrebote), el timeout de inactividad y el desbloqueo.
"""

import time
from enum import Enum
from typing import List, Optional
from .. import config


class SecurityState(Enum):
    LOCKED = "BLOQUEADO"
    DIGIT_HOLDING = "MANTENIENDO DÍGITO"
    ACCESS_GRANTED = "ACCESO PERMITIDO"
    ACCESS_DENIED = "CLAVE INCORRECTA"


class SecuritySequenceDecoder:
    """
    Decodificador secuencial con memoria temporal y comprobación de clave.
    """

    def __init__(self, secret_pin: Optional[List[int]] = None):
        self.secret_pin = secret_pin if secret_pin is not None else list(config.SECRET_PIN)
        self.pin_length = len(self.secret_pin)

        # Buffer de dígitos introducidos hasta el momento
        self.entered_pin: List[int] = []

        # Estado actual del autómata
        self.state = SecurityState.LOCKED

        # Variables para el filtro de estabilidad temporal (antirrebote)
        self.candidate_digit: Optional[int] = None
        self.stable_counter: int = 0

        # Temporizador de inactividad (timeout de 5 segundos)
        self.last_activity_time: float = time.time()

        # Cooldown tras registrar un dígito para obligar a soltar o cambiar el gesto
        self.cooldown_counter: int = 0
        self.last_confirmed_digit: Optional[int] = None

        # Temporizador de visualización de error/éxito
        self.state_message_timer: float = 0.0

    @property
    def is_unlocked(self) -> bool:
        """Devuelve True si el sistema ha superado la autenticación con éxito."""
        return self.state == SecurityState.ACCESS_GRANTED

    @property
    def hold_progress(self) -> float:
        """Devuelve el progreso de estabilización del candidato actual en [0.0, 1.0]."""
        if self.candidate_digit is None or self.candidate_digit < 0:
            return 0.0
        return min(1.0, float(self.stable_counter) / float(config.STABLE_FRAMES_REQUIRED))

    def reset_buffer(self, reason: str = "Manual"):
        """Limpia el buffer de dígitos introducidos y reinicia el autómata."""
        self.entered_pin.clear()
        self.candidate_digit = None
        self.stable_counter = 0
        self.cooldown_counter = 0
        self.last_confirmed_digit = None
        self.last_activity_time = time.time()
        if self.state != SecurityState.ACCESS_GRANTED:
            self.state = SecurityState.LOCKED
        print(f"[Seguridad] Buffer reseteado ({reason}). Clave actual: {self.get_display_pin()}")

    def update(self, detected_fingers: int) -> SecurityState:
        """
        Procesa el número de dedos detectado en el fotograma actual y actualiza
        el estado del decodificador.
        """
        now = time.time()

        # Si ya está desbloqueado, se mantiene el acceso
        if self.state == SecurityState.ACCESS_GRANTED:
            return self.state

        # Gestión del mensaje temporal de clave incorrecta
        if self.state == SecurityState.ACCESS_DENIED:
            if now - self.state_message_timer > 1.8:
                self.reset_buffer(reason="Reintento tras error")
            return self.state

        # Comprobación de timeout por inactividad (> 5 segundos tras introducir algún dígito)
        if len(self.entered_pin) > 0 and (now - self.last_activity_time > config.TIMEOUT_SECONDS):
            print(f"[Seguridad] Timeout de {config.TIMEOUT_SECONDS}s superado.")
            self.reset_buffer(reason="Timeout de inactividad")
            return self.state

        # Decremento del cooldown entre dígitos
        if self.cooldown_counter > 0:
            self.cooldown_counter -= 1
            # Si el usuario sigue mostrando exactamente el mismo dígito confirmado, mantenemos el cooldown
            if detected_fingers == self.last_confirmed_digit:
                return self.state

        # Si no hay mano válida en pantalla
        if detected_fingers < 0 or detected_fingers > 5:
            self.candidate_digit = None
            self.stable_counter = 0
            if self.state == SecurityState.DIGIT_HOLDING:
                self.state = SecurityState.LOCKED
            return self.state

        # Filtro de estabilidad temporal:
        # El mismo número de dedos debe mantenerse N fotogramas seguidos
        if detected_fingers == self.candidate_digit:
            self.stable_counter += 1
            self.state = SecurityState.DIGIT_HOLDING

            # Si se alcanza el umbral de persistencia (~0.5 s), se confirma el dígito
            if self.stable_counter >= config.STABLE_FRAMES_REQUIRED:
                self._confirm_digit(detected_fingers)
        else:
            # Nuevo candidato detectado, se resetea el contador
            self.candidate_digit = detected_fingers
            self.stable_counter = 1

        return self.state

    def _confirm_digit(self, digit: int):
        """Registra un dígito confirmado en el buffer y evalúa la clave completa."""
        self.entered_pin.append(digit)
        self.last_confirmed_digit = digit
        self.cooldown_counter = config.RELEASE_COOLDOWN_FRAMES
        self.candidate_digit = None
        self.stable_counter = 0
        self.last_activity_time = time.time()

        print(f"[Seguridad] Dígito {digit} confirmado. Buffer: {self.get_display_pin()}")

        # Si se han completado los 4 dígitos
        if len(self.entered_pin) == self.pin_length:
            if self.entered_pin == self.secret_pin:
                self.state = SecurityState.ACCESS_GRANTED
                print("[Seguridad] ¡AUTENTICACIÓN CORRECTA! Acceso permitido al Tracker de Vuelo.")
            else:
                self.state = SecurityState.ACCESS_DENIED
                self.state_message_timer = time.time()
                print(f"[Seguridad] ERROR: Clave {self.entered_pin} incorrecta. Clave esperada: {self.secret_pin}")
        else:
            self.state = SecurityState.LOCKED

    def get_display_pin(self) -> str:
        """Devuelve una representación textual elegante del estado del PIN."""
        slots = []
        for i in range(self.pin_length):
            if i < len(self.entered_pin):
                slots.append(str(self.entered_pin[i]))
            else:
                slots.append("_")
        return "  ".join(slots)
