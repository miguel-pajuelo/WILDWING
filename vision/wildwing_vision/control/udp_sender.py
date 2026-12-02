"""Envío de las órdenes de vuelo a Unity por UDP (protocolo de docs/protocolo_udp.md)."""

from __future__ import annotations

import socket
from typing import Optional

from .gestures import ControlOutput
from .protocol import DEFAULT_HOST, DEFAULT_PORT, ControlPacketStream, SecurityStatus, encode_packet

# SecurityState (security_fsm) -> valor de "sec" en el protocolo
_WIRE_SECURITY_STATE = {
    "LOCKED": "LOCKED",
    "DIGIT_HOLDING": "HOLDING",
    "ACCESS_DENIED": "DENIED",
    "ACCESS_GRANTED": "GRANTED",
}


def security_status_from(decoder) -> SecurityStatus:
    """Resume el estado de un SecuritySequenceDecoder para mandarlo a Unity."""
    length = decoder.pin_length
    return SecurityStatus(
        state=_WIRE_SECURITY_STATE[decoder.state.name],
        entered=min(len(decoder.entered_pin), length),
        length=length,
        hold=decoder.hold_progress,
    )


class UdpControlSender:
    def __init__(self, host: str = DEFAULT_HOST, port: int = DEFAULT_PORT):
        self.address = (host, port)
        self.stream = ControlPacketStream()
        self.sent = 0
        self.errors = 0
        # Estado de la clave que acompaña a todos los paquetes (None = sin sistema de seguridad).
        self.security: Optional[SecurityStatus] = None
        self._sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self._sock.setblocking(False)

    @property
    def flaps(self) -> int:
        return self.stream.flaps

    def set_security(self, status: Optional[SecurityStatus]) -> None:
        self.security = status

    def send(self, output: ControlOutput, capture_time: Optional[float] = None, fps: Optional[float] = None) -> None:
        """Manda un paquete (fps = fotogramas por segundo de la visión, para el HUD de Unity).
        Si no hay nadie escuchando (Unity cerrado) no pasa nada."""
        if output.flap:
            self.stream.register_flap(strength=output.flap_strength)
        packet = self.stream.next_packet(
            forward=output.forward, turn=output.turn, dive=output.dive, brake=output.brake,
            tracking=output.tracking, gesture=output.gesture, t=capture_time, flap_aim=output.flap_aim, fps=fps,
            security=self.security,
        )
        self._send(packet)

    def send_locked(self, capture_time: Optional[float] = None, fps: Optional[float] = None) -> None:
        """Paquete sin control (tracking false) mientras se introduce la clave: Unity solo lee el estado."""
        self._send(self.stream.next_packet(tracking=False, t=capture_time, fps=fps, security=self.security))

    def _send(self, packet) -> None:
        try:
            self._sock.sendto(encode_packet(packet), self.address)
            self.sent += 1
        except OSError:
            # Windows avisa con ConnectionReset si el puerto de destino estaba cerrado: se ignora.
            self.errors += 1

    def close(self) -> None:
        self._sock.close()
