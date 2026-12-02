"""
HUD del sistema de seguridad: dibuja todos los estados sin excepciones, conserva el tamaño y no muta la
entrada. También el estado CALIB en el protocolo UDP. Desde vision/:  python -m unittest discover -s tests
"""

import unittest

import numpy as np

from wildwing_vision.control.protocol import (
    ControlPacketStream, ProtocolError, SecurityStatus, SECURITY_STATES, decode_packet, encode_packet,
)
from wildwing_vision.security.hud_renderer import SecurityHudRenderer
from wildwing_vision.security.view import SecurityView


def _keypad(w: int, h: int) -> dict:
    kw, kh = int(w * 0.09), int(h * 0.13)
    rects = {}
    for i, key in enumerate("123456789C0<"):
        r, c = divmod(i, 3)
        rects[key] = (int(w * 0.62) + c * (kw + 8), int(h * 0.25) + r * (kh + 8), kw, kh)
    return rects


def _views(w: int, h: int):
    box = (int(w * 0.4), int(h * 0.35), int(w * 0.2), int(h * 0.25))
    mask = np.zeros((h // 2, w // 2), np.uint8)
    mask[10:50, 10:50] = 255
    keys = _keypad(w, h)
    base = dict(keypad_rects=keys, pointer=(w // 2, h // 2), mask=mask, shortcuts="[R] borrar  [B] calibrar")
    return [
        SecurityView("CALIB", message="Pon el objeto en el recuadro", calib_box=box, calib_progress=0.0, **base),
        SecurityView("CALIB", message="Color no valido", calib_box=box, calib_ok=False, **base),
        SecurityView("CALIB", message="Calibrando", calib_box=box, calib_progress=0.6, **base),
        SecurityView("CALIB", calib_box=None),
        SecurityView("LOCKED", message="Introduce la clave", **base),
        SecurityView("LOCKED", entered=2, hover_key="5", hold_progress=0.0, pressed_key="3", pressed_age=0.1, **base),
        SecurityView("HOLDING", entered=1, hover_key="7", hold_progress=0.5, **base),
        SecurityView("DENIED", entered=4, message="x", **base),
        SecurityView("GRANTED", entered=4, **base),
        SecurityView("LOCKED", pointer=None, mask=None),
    ]


class SecurityHudTests(unittest.TestCase):
    def test_draw_all_states_two_resolutions(self):
        hud = SecurityHudRenderer()
        for w, h in ((1280, 720), (640, 480)):
            frame = np.full((h, w, 3), 90, np.uint8)
            for view in _views(w, h):
                with self.subTest(size=(w, h), state=view.state, msg=view.message):
                    out = hud.draw(frame, view, 29.7)
                    self.assertEqual(out.shape, frame.shape)
                    self.assertEqual(out.dtype, np.uint8)

    def test_does_not_mutate_input_and_returns_copy(self):
        hud = SecurityHudRenderer()
        frame = np.full((480, 640, 3), 90, np.uint8)
        original = frame.copy()
        for view in _views(640, 480):
            out = hud.draw(frame, view, 30.0)
            self.assertIsNot(out, frame)
        np.testing.assert_array_equal(frame, original)

    def test_draws_something(self):
        hud = SecurityHudRenderer()
        frame = np.full((480, 640, 3), 90, np.uint8)
        out = hud.draw(frame, _views(640, 480)[4], 30.0)
        self.assertFalse(np.array_equal(out, frame))

    def test_pointer_none_is_ok(self):
        hud = SecurityHudRenderer()
        frame = np.zeros((480, 640, 3), np.uint8)
        hud.draw(frame, SecurityView("LOCKED", pointer=None), 0.0)


class CalibProtocolTests(unittest.TestCase):
    def test_calib_is_a_known_state(self):
        self.assertIn("CALIB", SECURITY_STATES)

    def test_round_trip(self):
        stream = ControlPacketStream(sid=7)
        status = SecurityStatus("CALIB", 0, 4, 0.5)
        packet = decode_packet(encode_packet(stream.next_packet(tracking=False, security=status)))
        self.assertEqual(packet.security, status)

    def test_unknown_state_still_fails(self):
        with self.assertRaises(ProtocolError):
            SecurityStatus("OPEN")


if __name__ == "__main__":
    unittest.main()
