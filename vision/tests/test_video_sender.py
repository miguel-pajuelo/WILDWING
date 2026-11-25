"""Vista previa de la cámara para Unity. Desde vision/:  python -m unittest discover -s tests"""

import socket
import unittest

import cv2
import numpy as np

from wildwing_vision.control.video_sender import (
    MAX_DATAGRAM, VideoPreviewSender, decode_header, encode_preview,
)


def noisy_frame(width=1280, height=720):
    """Ruido: el peor caso para JPEG (lo que más ocupa)."""
    return np.random.default_rng(0).integers(0, 256, (height, width, 3), dtype=np.uint8)


class VideoPreviewTests(unittest.TestCase):
    def test_preview_fits_in_one_datagram_and_decodes(self):
        data = encode_preview(noisy_frame(), seq=7, width=480, quality=70)
        self.assertLessEqual(len(data), MAX_DATAGRAM)
        seq, jpeg = decode_header(data)
        self.assertEqual(seq, 7)
        image = cv2.imdecode(np.frombuffer(jpeg, np.uint8), cv2.IMREAD_COLOR)
        self.assertEqual(image.shape[:2], (270, 480))

    def test_header_matches_unity_reader(self):
        data = encode_preview(np.zeros((90, 160, 3), np.uint8), seq=0x01020304, width=160, quality=70)
        self.assertEqual(data[:4], b"WWV\x01")
        self.assertEqual(list(data[4:8]), [1, 2, 3, 4])

    def test_foreign_datagram_is_ignored(self):
        self.assertIsNone(decode_header(b"{\"v\":1}"))

    def test_sender_respects_max_fps(self):
        listener = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        listener.bind(("127.0.0.1", 0))
        listener.settimeout(0.3)
        sender = VideoPreviewSender("127.0.0.1", listener.getsockname()[1], width=160, max_fps=10.0)
        try:
            frame = np.zeros((360, 640, 3), np.uint8)
            for i in range(10):            # 10 fotogramas en 0.3 s a 30 FPS -> como mucho 4 envíos a 10 FPS
                sender.send(frame, t=i / 30.0)
            received = []
            try:
                while True:
                    received.append(decode_header(listener.recvfrom(65535)[0])[0])
            except socket.timeout:
                pass
            self.assertEqual(received, [0, 1, 2, 3])
        finally:
            sender.close()
            listener.close()


if __name__ == "__main__":
    unittest.main()
