import unittest
import numpy as np
import cv2

from wildwing_vision import config
from wildwing_vision.security.hand_detector import ClassicalHandDetector, HandDetectorManager
from wildwing_vision.security.security_fsm import SecuritySequenceDecoder, SecurityState
from wildwing_vision.security.hud_renderer import SecurityHudRenderer


class TestQuadrantSecurity(unittest.TestCase):
    def setUp(self):
        self.detector = HandDetectorManager(preferred_mode="classical")
        self.decoder = SecuritySequenceDecoder(secret_pin=config.SECRET_PIN)
        self.hud = SecurityHudRenderer()

        self.h, self.w = config.FRAME_HEIGHT, config.FRAME_WIDTH
        self.blank = np.full((self.h, self.w, 3), 40, dtype=np.uint8)

        # Warmup background
        for _ in range(12):
            self.detector.detect(self.blank)

    def test_blank_frame_no_quadrant(self):
        res = self.detector.detect(self.blank)
        self.assertEqual(res.fingers, -1)
        self.assertIsNone(res.active_quadrant)

    def test_full_quadrant_sequence_unlock(self):
        # Clave esperada: [3, 1, 4, 2]
        sequence = [3, 1, 4, 2]
        for digit in sequence:
            qx, qy, qw, qh = config.QUADRANTS[digit]["rect"]
            frame_digit = self.blank.copy()
            # Simular presencia/mano en el cuadrante correspondiente
            cv2.circle(frame_digit, (qx + qw // 2, qy + qh // 2), 60, (200, 180, 150), -1)

            # Mantener durante 18 frames para superar STABLE_FRAMES_REQUIRED (15)
            for _ in range(18):
                res = self.detector.detect(frame_digit)
                self.decoder.update(res.fingers)
                out = self.hud.draw(frame_digit.copy(), res, self.decoder, fps=30.0)
                self.assertEqual(out.shape, (self.h, self.w, 3))

            # Simular retirada de mano para cooldown
            for _ in range(10):
                res = self.detector.detect(self.blank)
                self.decoder.update(res.fingers)

        self.assertEqual(self.decoder.entered_pin, config.SECRET_PIN)
        self.assertEqual(self.decoder.state, SecurityState.ACCESS_GRANTED)
        self.assertTrue(self.decoder.is_unlocked)


if __name__ == "__main__":
    unittest.main()
