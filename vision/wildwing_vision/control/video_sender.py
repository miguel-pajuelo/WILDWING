"""
Vista previa de la cámara para Unity: el fotograma (ya con el esqueleto dibujado) reducido y en JPEG,
por UDP a un puerto distinto del de control (ver docs/protocolo_udp.md, canal de vídeo).

Datagrama = cabecera de 8 bytes (b"WWV" + versión 1 + nº de secuencia uint32 big-endian) + JPEG.
"""

from __future__ import annotations

import socket
import struct

import cv2
import numpy as np

DEFAULT_VIDEO_PORT = 5006
VIDEO_MAGIC = b"WWV"
VIDEO_VERSION = 1
HEADER = struct.Struct(">3sBI")
MAX_DATAGRAM = 60000          # por debajo del máximo de UDP (65507)


def encode_preview(frame_bgr: np.ndarray, seq: int, width: int, quality: int) -> bytes:
    """Reduce el fotograma a 'width' de ancho y lo comprime; baja la calidad si no cabe en un datagrama."""
    height, src_width = frame_bgr.shape[:2]
    if src_width != width:
        frame_bgr = cv2.resize(frame_bgr, (width, int(round(height * width / src_width))), interpolation=cv2.INTER_AREA)
    header = HEADER.pack(VIDEO_MAGIC, VIDEO_VERSION, seq % (1 << 32))
    q = quality
    while True:
        ok, jpeg = cv2.imencode(".jpg", frame_bgr, [cv2.IMWRITE_JPEG_QUALITY, q])
        if not ok:
            raise RuntimeError("No se pudo comprimir la vista previa")
        data = header + jpeg.tobytes()
        if len(data) <= MAX_DATAGRAM or q <= 20:
            return data
        q -= 15


def decode_header(data: bytes):
    """(seq, jpeg) o None si el datagrama no es de vídeo v1."""
    if len(data) <= HEADER.size:
        return None
    magic, version, seq = HEADER.unpack_from(data)
    if magic != VIDEO_MAGIC or version != VIDEO_VERSION:
        return None
    return seq, data[HEADER.size:]


class VideoPreviewSender:
    def __init__(self, host: str = "127.0.0.1", port: int = DEFAULT_VIDEO_PORT,
                 width: int = 640, quality: int = 70, max_fps: float = 20.0):
        self.address = (host, port)
        self.width = width
        self.quality = quality
        self.min_interval = 1.0 / max_fps if max_fps > 0 else 0.0
        self.sent = 0
        self._seq = 0
        self._next_t = None
        self._sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self._sock.setblocking(False)

    def due(self, t: float) -> bool:
        """True si send(t) enviaría una imagen (para no dibujar paneles que luego se descartan)."""
        return self._next_t is None or t + 1e-6 >= self._next_t

    def send(self, frame_bgr: np.ndarray, t: float) -> None:
        # Límite de FPS por "próximo instante permitido": a 30 FPS de cámara y 20 de límite salen 20/s, no 15.
        if self._next_t is None:
            self._next_t = t
        if t + 1e-6 < self._next_t:
            return
        self._next_t = max(self._next_t + self.min_interval, t - self.min_interval / 2)
        try:
            self._sock.sendto(encode_preview(frame_bgr, self._seq, self.width, self.quality), self.address)
            self.sent += 1
        except OSError:
            pass  # Unity cerrado: no pasa nada
        self._seq += 1

    def close(self) -> None:
        self._sock.close()
