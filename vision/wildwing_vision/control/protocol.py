"""
Protocolo UDP visión -> Unity (v1). Implementación de referencia de docs/protocolo_udp.md.

Solo usa la biblioteca estándar, así que se puede probar sin cámara ni OpenCV.

    stream = ControlPacketStream()          # lado emisor (Python)
    stream.register_flap()                  # al detectar un aletazo
    data = encode_packet(stream.next_packet(forward=1.0, turn=-0.4, gesture="TURN"))
    sock.sendto(data, (DEFAULT_HOST, DEFAULT_PORT))

    receiver = ControlPacketReceiver()      # lado receptor (lo que hace Unity, aquí para pruebas)
    new_flaps = receiver.accept(decode_packet(data))
"""

from __future__ import annotations

import json
import math
import random
import time
from dataclasses import dataclass
from typing import Callable, Optional

PROTOCOL_VERSION = 1
DEFAULT_HOST = "127.0.0.1"
DEFAULT_PORT = 5005
MAX_PACKET_BYTES = 512
NO_DATA_TIMEOUT_S = 0.5

U32 = 1 << 32
_HALF_U32 = 1 << 31
MAX_SID = (1 << 31) - 1

GESTURES = ("NONE", "GLIDE", "FLAP", "TURN", "DIVE", "BRAKE")

# Rango de cada eje: (mínimo, máximo)
AXIS_RANGES = {
    "forward": (0.0, 1.0),
    "turn": (-1.0, 1.0),
    "dive": (0.0, 1.0),
    "brake": (0.0, 1.0),
}

NO_AIM = -1.0
MIN_FLAP_POWER = 0.01
MAX_FPS = 1000.0

# Estado del sistema de seguridad (clave de 4 patrones) que se manda a Unity mientras no se ha superado.
SECURITY_STATES = ("CALIB", "LOCKED", "HOLDING", "DENIED", "GRANTED")
MAX_PIN_LENGTH = 8

_REQUIRED_FIELDS = ("v", "sid", "seq", "t", "tracking", "forward", "turn", "dive", "brake", "flaps")


class ProtocolError(ValueError):
    """Paquete que no cumple el protocolo (el receptor lo descarta)."""


@dataclass(frozen=True)
class SecurityStatus:
    """Progreso de la clave gestual: Unity no deja empezar a jugar hasta recibir GRANTED."""
    state: str                # uno de SECURITY_STATES
    entered: int = 0          # dígitos ya introducidos
    length: int = 4           # longitud de la clave
    hold: float = 0.0         # progreso [0, 1] del dígito que se está manteniendo

    def __post_init__(self):
        if self.state not in SECURITY_STATES:
            raise ProtocolError(f"estado de seguridad desconocido: {self.state!r}")
        if not 1 <= self.length <= MAX_PIN_LENGTH or not 0 <= self.entered <= self.length:
            raise ProtocolError(f"progreso de la clave fuera de rango: {self.entered}/{self.length}")


@dataclass(frozen=True)
class ControlPacket:
    sid: int
    seq: int
    t: float
    tracking: bool
    forward: float = 0.0
    turn: float = 0.0
    dive: float = 0.0
    brake: float = 0.0
    flaps: int = 0
    gesture: str = "NONE"
    flap_power: float = 1.0           # (0, 1] fuerza del último aletazo
    flap_aim: float = NO_AIM          # 0 recto .. 1 vertical; NO_AIM (-1) = dirección por defecto
    fps: float = 0.0                  # fotogramas por segundo que procesa la visión; 0 = desconocido
    security: Optional[SecurityStatus] = None   # None = el emisor no usa la clave (--skip-security)


def _clamp_axis(name: str, value: float) -> float:
    lo, hi = AXIS_RANGES[name]
    value = float(value)
    if math.isnan(value):
        return 0.0
    return round(min(hi, max(lo, value)), 3)


def _clamp_power(value: float) -> float:
    value = float(value)
    if not math.isfinite(value):
        return 1.0
    return round(min(1.0, max(MIN_FLAP_POWER, value)), 3)


def _clamp_aim(value: Optional[float]) -> float:
    if value is None:
        return NO_AIM
    value = float(value)
    if not math.isfinite(value) or value < 0.0:
        return NO_AIM
    return round(min(1.0, value), 3)


def _clamp_fps(value: Optional[float]) -> float:
    if value is None:
        return 0.0
    value = float(value)
    if not math.isfinite(value) or value < 0.0:
        return 0.0
    return round(min(MAX_FPS, value), 1)


def is_newer_seq(seq: int, last_seq: int) -> bool:
    """True si seq es posterior a last_seq teniendo en cuenta la vuelta en 2^32."""
    diff = (seq - last_seq) % U32
    return 0 < diff <= _HALF_U32


def encode_packet(packet: ControlPacket) -> bytes:
    """Serializa un paquete (recorta los ejes y los pone a 0 si no hay tracking)."""
    if not 0 <= packet.sid <= MAX_SID:
        raise ProtocolError(f"sid fuera de rango: {packet.sid}")
    if packet.gesture not in GESTURES:
        raise ProtocolError(f"gesto desconocido: {packet.gesture!r}")

    tracking = bool(packet.tracking)
    axes = {name: (_clamp_axis(name, getattr(packet, name)) if tracking else 0.0) for name in AXIS_RANGES}

    message = {
        "v": PROTOCOL_VERSION,
        "sid": int(packet.sid),
        "seq": int(packet.seq) % U32,
        "t": round(float(packet.t), 3),
        "tracking": tracking,
        **axes,
        "flaps": int(packet.flaps) % U32,
        "gesture": packet.gesture if tracking else "NONE",
        "flap_power": _clamp_power(packet.flap_power),
        "flap_aim": _clamp_aim(packet.flap_aim) if tracking else NO_AIM,
        "fps": _clamp_fps(packet.fps),
    }
    if packet.security is not None:
        sec = packet.security
        message.update({
            "sec": sec.state,
            "sec_n": int(sec.entered),
            "sec_len": int(sec.length),
            "sec_hold": round(min(1.0, max(0.0, float(sec.hold))), 3) if math.isfinite(sec.hold) else 0.0,
        })
    data = json.dumps(message, separators=(",", ":"), allow_nan=False).encode("utf-8")
    if len(data) > MAX_PACKET_BYTES:
        raise ProtocolError(f"paquete de {len(data)} bytes (máximo {MAX_PACKET_BYTES})")
    return data


def _require_int(message: dict, key: str, lo: int, hi: int) -> int:
    value = message[key]
    if isinstance(value, bool) or not isinstance(value, int) or not lo <= value <= hi:
        raise ProtocolError(f"'{key}' debe ser un entero en [{lo}, {hi}]: {value!r}")
    return value


def _require_number(message: dict, key: str) -> float:
    value = message[key]
    if isinstance(value, bool) or not isinstance(value, (int, float)) or not math.isfinite(value):
        raise ProtocolError(f"'{key}' debe ser un número finito: {value!r}")
    return float(value)


def decode_packet(data: bytes) -> ControlPacket:
    """Lee un datagrama. Lanza ProtocolError si no cumple el protocolo."""
    if len(data) > MAX_PACKET_BYTES:
        raise ProtocolError(f"paquete de {len(data)} bytes (máximo {MAX_PACKET_BYTES})")
    try:
        message = json.loads(data.decode("utf-8"))
    except (UnicodeDecodeError, json.JSONDecodeError) as exc:
        raise ProtocolError(f"JSON inválido: {exc}") from exc
    if not isinstance(message, dict):
        raise ProtocolError("el mensaje debe ser un objeto JSON")

    missing = [key for key in _REQUIRED_FIELDS if key not in message]
    if missing:
        raise ProtocolError(f"faltan campos: {', '.join(missing)}")
    if message["v"] != PROTOCOL_VERSION or isinstance(message["v"], bool):
        raise ProtocolError(f"versión {message['v']!r} no soportada (se espera {PROTOCOL_VERSION})")
    if not isinstance(message["tracking"], bool):
        raise ProtocolError("'tracking' debe ser true/false")

    tracking = message["tracking"]
    axes = {name: _clamp_axis(name, _require_number(message, name)) for name in AXIS_RANGES}
    if not tracking:
        axes = {name: 0.0 for name in AXIS_RANGES}

    gesture = message.get("gesture", "NONE")
    if gesture not in GESTURES:
        gesture = "NONE"  # informativo: un gesto desconocido no invalida el paquete

    # Campos opcionales (si faltan: aletazo a fuerza 1 en la dirección por defecto)
    flap_power = _clamp_power(_require_number(message, "flap_power")) if "flap_power" in message else 1.0
    flap_aim = _clamp_aim(_require_number(message, "flap_aim")) if "flap_aim" in message else NO_AIM
    if not tracking:
        flap_aim = NO_AIM
    fps = _clamp_fps(_require_number(message, "fps")) if "fps" in message else 0.0

    security = None
    if "sec" in message:
        if message["sec"] not in SECURITY_STATES:
            raise ProtocolError(f"'sec' desconocido: {message['sec']!r}")
        if "sec_n" not in message or "sec_len" not in message:
            raise ProtocolError("con 'sec' son obligatorios 'sec_n' y 'sec_len'")
        length = _require_int(message, "sec_len", 1, MAX_PIN_LENGTH)
        security = SecurityStatus(
            state=message["sec"],
            entered=_require_int(message, "sec_n", 0, length),
            length=length,
            hold=min(1.0, max(0.0, _require_number(message, "sec_hold"))) if "sec_hold" in message else 0.0,
        )

    return ControlPacket(
        sid=_require_int(message, "sid", 0, MAX_SID),
        seq=_require_int(message, "seq", 0, U32 - 1),
        t=_require_number(message, "t"),
        tracking=tracking,
        flaps=_require_int(message, "flaps", 0, U32 - 1),
        gesture=gesture,
        flap_power=flap_power,
        flap_aim=flap_aim,
        fps=fps,
        security=security,
        **axes,
    )


class ControlPacketStream:
    """Estado del emisor: id de sesión, contador de paquetes y total de aletazos."""

    def __init__(self, sid: Optional[int] = None, clock: Callable[[], float] = time.monotonic):
        self.sid = random.randint(0, MAX_SID) if sid is None else sid
        self._clock = clock
        self._seq = 0
        self.flaps = 0
        self.flap_power = 1.0

    def register_flap(self, count: int = 1, strength: float = 1.0) -> None:
        """Llamar una vez por cada aletazo detectado, con su fuerza (0, 1]."""
        if count < 0:
            raise ValueError("count no puede ser negativo")
        self.flaps = (self.flaps + count) % U32
        if count > 0:
            self.flap_power = _clamp_power(strength)

    def next_packet(self, forward: float = 0.0, turn: float = 0.0, dive: float = 0.0, brake: float = 0.0,
                    tracking: bool = True, gesture: str = "NONE", t: Optional[float] = None,
                    flap_aim: Optional[float] = None, fps: Optional[float] = None,
                    security: Optional[SecurityStatus] = None) -> ControlPacket:
        packet = ControlPacket(
            sid=self.sid,
            seq=self._seq,
            t=self._clock() if t is None else t,
            tracking=tracking,
            forward=forward, turn=turn, dive=dive, brake=brake,
            flaps=self.flaps,
            gesture=gesture,
            flap_power=self.flap_power,
            flap_aim=_clamp_aim(flap_aim),
            fps=_clamp_fps(fps),
            security=security,
        )
        self._seq = (self._seq + 1) % U32
        return packet


class ControlPacketReceiver:
    """
    Lógica del receptor (la misma que debe seguir UdpBirdInputSource en Unity).
    accept() devuelve los aletazos nuevos de ese paquete, o None si el paquete se descarta.
    """

    def __init__(self):
        self.sid: Optional[int] = None
        self.last_seq: Optional[int] = None
        self.last_flaps: Optional[int] = None
        self.last_packet: Optional[ControlPacket] = None

    def accept(self, packet: ControlPacket) -> Optional[int]:
        if packet.sid != self.sid:
            # Emisor nuevo o reiniciado: se toma como referencia sin disparar aletazos.
            self.sid = packet.sid
            self.last_seq = packet.seq
            self.last_flaps = packet.flaps
            self.last_packet = packet
            return 0

        if not is_newer_seq(packet.seq, self.last_seq):
            return None  # duplicado o fuera de orden

        new_flaps = (packet.flaps - self.last_flaps) % U32
        self.last_seq = packet.seq
        self.last_flaps = packet.flaps
        self.last_packet = packet
        return new_flaps
