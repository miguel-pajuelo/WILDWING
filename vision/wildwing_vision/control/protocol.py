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

_REQUIRED_FIELDS = ("v", "sid", "seq", "t", "tracking", "forward", "turn", "dive", "brake", "flaps")


class ProtocolError(ValueError):
    """Paquete que no cumple el protocolo (el receptor lo descarta)."""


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


def _clamp_axis(name: str, value: float) -> float:
    lo, hi = AXIS_RANGES[name]
    value = float(value)
    if math.isnan(value):
        return 0.0
    return round(min(hi, max(lo, value)), 3)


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
    }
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

    return ControlPacket(
        sid=_require_int(message, "sid", 0, MAX_SID),
        seq=_require_int(message, "seq", 0, U32 - 1),
        t=_require_number(message, "t"),
        tracking=tracking,
        flaps=_require_int(message, "flaps", 0, U32 - 1),
        gesture=gesture,
        **axes,
    )


class ControlPacketStream:
    """Estado del emisor: id de sesión, contador de paquetes y total de aletazos."""

    def __init__(self, sid: Optional[int] = None, clock: Callable[[], float] = time.monotonic):
        self.sid = random.randint(0, MAX_SID) if sid is None else sid
        self._clock = clock
        self._seq = 0
        self.flaps = 0

    def register_flap(self, count: int = 1) -> None:
        """Llamar una vez por cada aletazo detectado."""
        if count < 0:
            raise ValueError("count no puede ser negativo")
        self.flaps = (self.flaps + count) % U32

    def next_packet(self, forward: float = 0.0, turn: float = 0.0, dive: float = 0.0, brake: float = 0.0,
                    tracking: bool = True, gesture: str = "NONE", t: Optional[float] = None) -> ControlPacket:
        packet = ControlPacket(
            sid=self.sid,
            seq=self._seq,
            t=self._clock() if t is None else t,
            tracking=tracking,
            forward=forward, turn=turn, dive=dive, brake=brake,
            flaps=self.flaps,
            gesture=gesture,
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
