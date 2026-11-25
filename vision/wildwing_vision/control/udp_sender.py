"""Envío de las órdenes de vuelo a Unity por UDP (protocolo de docs/protocolo_udp.md)."""

from __future__ import annotations

import socket
from typing import Optional

from .gestures import ControlOutput
from .protocol import DEFAULT_HOST, DEFAULT_PORT, ControlPacketStream, encode_packet


class UdpControlSender:
    def __init__(self, host: str = DEFAULT_HOST, port: int = DEFAULT_PORT):
        self.address = (host, port)
        self.stream = ControlPacketStream()
        self.sent = 0
        self.errors = 0
        self._sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self._sock.setblocking(False)

    @property
    def flaps(self) -> int:
        return self.stream.flaps

    def send(self, output: ControlOutput, capture_time: Optional[float] = None) -> None:
        """Manda un paquete. Si no hay nadie escuchando (Unity cerrado) no pasa nada."""
        if output.flap:
            self.stream.register_flap(strength=output.flap_strength)
        packet = self.stream.next_packet(
            forward=output.forward, turn=output.turn, dive=output.dive, brake=output.brake,
            tracking=output.tracking, gesture=output.gesture, t=capture_time, flap_aim=output.flap_aim,
        )
        try:
            self._sock.sendto(encode_packet(packet), self.address)
            self.sent += 1
        except OSError:
            # Windows avisa con ConnectionReset si el puerto de destino estaba cerrado: se ignora.
            self.errors += 1

    def close(self) -> None:
        self._sock.close()
