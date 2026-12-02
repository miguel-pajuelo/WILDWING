"""
Sistema de seguridad completo con imágenes sintéticas: calibrar el color de un objeto, usarlo como
puntero sobre el teclado virtual y meter la clave. Desde vision/:  python -m unittest discover -s tests
"""

import unittest

import cv2
import numpy as np

from wildwing_vision import config
from wildwing_vision.security import view as V
from wildwing_vision.security.hud_renderer import SecurityHudRenderer
from wildwing_vision.security.session import SecuritySession

DT = 1.0 / 30.0
BLUE = (200, 80, 20)   # BGR: tapón de boli azul


class Scene:
    """Fondo gris con ruido y, opcionalmente, el objeto de color en un punto."""

    def __init__(self, width=config.FRAME_WIDTH, height=config.FRAME_HEIGHT, seed=0):
        rng = np.random.default_rng(seed)
        self.w, self.h = width, height
        self.background = np.clip(110 + rng.normal(0, 6, (height, width, 3)), 0, 255).astype(np.uint8)
        self.radius = max(8, int(0.022 * width))

    def frame(self, point=None):
        img = self.background.copy()
        if point is not None:
            cv2.circle(img, (int(point[0]), int(point[1])), self.radius, BLUE, -1)
        return img


class SecuritySessionTests(unittest.TestCase):
    def setUp(self):
        self.scene = Scene()
        self.session = SecuritySession(config.SECRET_PIN)
        self.t = 100.0

    def run_for(self, point, seconds):
        view = None
        for _ in range(int(seconds / DT) + 1):
            self.t += DT
            view = self.session.process(self.scene.frame(point), self.t)
        return view

    def calibrate(self):
        x, y, w, h = self.session.calibrator.box(self.scene.w, self.scene.h)
        self.scene.radius = int(min(w, h) * 0.4)
        view = self.run_for((x + w / 2, y + h / 2), config.CALIB_HOLD_SECONDS + 0.5)
        self.scene.radius = max(8, int(0.022 * self.scene.w))
        self.run_for(None, config.KEYPAD_START_DELAY + 0.1)   # cuenta atrás antes de capturar teclas
        return view

    def key_center(self, key):
        x, y, w, h = self.session.keypad.key_rects(self.scene.w, self.scene.h)[key]
        return x + w / 2, y + h / 2

    def press(self, key):
        self.run_for(self.key_center(key), config.DIGIT_HOLD_SECONDS + 0.15)
        self.run_for(None, config.RELEASE_SECONDS + 0.15)

    def test_starts_calibrating(self):
        view = self.run_for(None, 0.5)
        self.assertEqual(view.state, V.CALIB)
        self.assertEqual(self.session.status().state, V.CALIB)
        self.assertIsNotNone(view.calib_box)

    def test_calibration_then_correct_pin_grants_access(self):
        self.calibrate()
        self.assertFalse(self.session.calibrating)
        view = self.run_for(None, 0.2)
        self.assertEqual(view.state, V.LOCKED)
        for digit in config.SECRET_PIN:
            self.press(str(digit))
        self.assertTrue(self.session.is_unlocked)
        self.assertEqual(self.session.status().state, V.GRANTED)

    def test_wrong_pin_goes_back_to_initial_state_keeping_the_color(self):
        self.calibrate()
        wrong = [d % 4 + 1 for d in config.SECRET_PIN]   # otra clave con las teclas 1-4
        self.assertNotEqual(wrong, config.SECRET_PIN)
        for digit in wrong:
            self.press(str(digit))
        self.assertEqual(self.session.status().state, V.DENIED)
        self.run_for(None, config.DENIED_DISPLAY_SECONDS + 0.2)
        status = self.session.status()
        self.assertEqual((status.state, status.entered), (V.LOCKED, 0))
        self.assertFalse(self.session.calibrating)

    def test_pointer_left_on_a_key_counts_once(self):
        self.calibrate()
        self.run_for(self.key_center("2"), 3.0)
        self.assertEqual(self.session.status().entered, 1)

    def test_nothing_is_pressed_during_the_countdown(self):
        x, y, w, h = self.session.calibrator.box(self.scene.w, self.scene.h)
        self.scene.radius = int(min(w, h) * 0.4)
        self.run_for((x + w / 2, y + h / 2), config.CALIB_HOLD_SECONDS + 0.5)
        self.scene.radius = max(8, int(0.022 * self.scene.w))
        self.assertFalse(self.session.calibrating)
        view = self.run_for(self.key_center("1"), config.KEYPAD_START_DELAY - 1.2)
        self.assertIn("EMPIEZA", view.message)
        self.assertEqual(self.session.status().entered, 0)
        # Al acabar la cuenta atrás, mantener la tecla ya cuenta
        self.run_for(self.key_center("1"), 1.2 + config.DIGIT_HOLD_SECONDS + 0.2)
        self.assertEqual(self.session.status().entered, 1)

    def test_keypad_has_only_keys_1_to_4(self):
        self.assertEqual(set(self.session.keypad.key_rects(self.scene.w, self.scene.h)), set("1234"))

    def test_clear_and_recalibrate_keys(self):
        self.calibrate()
        self.press(str(config.SECRET_PIN[0]))
        self.session.clear()
        self.assertEqual(self.session.status().entered, 0)
        self.session.recalibrate()
        self.assertTrue(self.session.calibrating)
        self.assertEqual(self.session.status().state, V.CALIB)

    def test_hud_draws_every_phase(self):
        hud = SecurityHudRenderer()
        frame = self.scene.frame()
        out = hud.draw(frame, self.run_for(None, 0.1), 30.0)
        self.assertEqual(out.shape, frame.shape)
        self.calibrate()
        out = hud.draw(frame, self.run_for(self.key_center("1"), 0.3), 30.0)
        self.assertEqual(out.shape, frame.shape)


if __name__ == "__main__":
    unittest.main()
