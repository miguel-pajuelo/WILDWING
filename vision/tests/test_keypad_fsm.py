"""Tests del teclado virtual y de la máquina de estados de seguridad (reloj simulado a 30 FPS)."""

import contextlib
import io
import unittest

from wildwing_vision import config
from wildwing_vision.security.keypad import VirtualKeypad
from wildwing_vision.security.security_fsm import SecurityState, SecuritySequenceDecoder

DT = 1.0 / 30.0


class Clock:
    """Reloj simulado que alimenta el decodificador a 30 FPS."""

    def __init__(self, fsm):
        self.fsm = fsm
        self.t = 100.0

    def feed(self, key, seconds):
        for _ in range(max(1, int(round(seconds * 30)))):
            self.t += DT
            with contextlib.redirect_stdout(io.StringIO()):
                self.fsm.update(key, self.t)
        return self.fsm.state

    def press(self, key):
        """Mantiene la tecla el tiempo necesario y la suelta el tiempo necesario."""
        self.feed(key, config.DIGIT_HOLD_SECONDS + 0.2)
        self.feed(None, config.RELEASE_SECONDS + 0.2)


class KeypadGeometryTests(unittest.TestCase):
    def check(self, w, h):
        kp = VirtualKeypad()
        rects = kp.key_rects(w, h)
        self.assertEqual(len(rects), 4)
        self.assertEqual(set(rects), set("1234"))
        ax, ay, aw, ah = config.frac_rect(config.KEYPAD_AREA, w, h)
        items = list(rects.items())
        for k, (x, y, rw, rh) in items:
            self.assertGreater(rw, 0)
            self.assertGreater(rh, 0)
            self.assertLessEqual(max(rw, rh) / min(rw, rh), config.KEYPAD_MAX_ASPECT * 1.1, "proporción (celda + hueco)")
            self.assertGreater(min(rw, rh), 0.25 * h, "teclas grandes")
            self.assertGreaterEqual(x, ax)
            self.assertGreaterEqual(y, ay)
            self.assertLessEqual(x + rw, ax + aw)
            self.assertLessEqual(y + rh, ay + ah)
            self.assertEqual(kp.key_at((x + rw // 2, y + rh // 2), w, h), k)
        for i, (_, a) in enumerate(items):
            for _, b in items[i + 1:]:
                separados = (a[0] + a[2] <= b[0] or b[0] + b[2] <= a[0]
                             or a[1] + a[3] <= b[1] or b[1] + b[3] <= a[1])
                self.assertTrue(separados, f"solape {a} {b}")

    def test_720p(self):
        self.check(1280, 720)

    def test_480p(self):
        self.check(640, 480)

    def test_gaps_and_outside_return_none(self):
        kp = VirtualKeypad()
        w, h = 1280, 720
        r = kp.key_rects(w, h)
        x1, y1, w1, h1 = r["1"]
        x2 = r["2"][0]
        self.assertIsNone(kp.key_at(((x1 + w1 + x2) // 2, y1 + h1 // 2), w, h))  # hueco entre 1 y 2
        self.assertIsNone(kp.key_at((5, 5), w, h))
        self.assertIsNone(kp.key_at(None, w, h))

    def test_sticky_extends_key(self):
        kp = VirtualKeypad()
        w, h = 1280, 720
        x, y, rw, rh = kp.key_rects(w, h)["1"]
        punto = (x + rw + 2, y + rh // 2)  # justo fuera de la tecla, dentro del hueco
        self.assertIsNone(kp.key_at(punto, w, h))
        self.assertEqual(kp.key_at(punto, w, h, sticky="1"), "1")
        lejos = (x + rw + int(rw * 0.5), y + rh // 2)
        self.assertNotEqual(kp.key_at(lejos, w, h, sticky="1"), "1")

    def test_cache(self):
        kp = VirtualKeypad()
        self.assertIs(kp.key_rects(640, 480), kp.key_rects(640, 480))


class SecurityFsmTests(unittest.TestCase):
    def setUp(self):
        self.fsm = SecuritySequenceDecoder()
        self.clk = Clock(self.fsm)

    def enter(self, digits):
        for d in digits:
            self.clk.press(str(d))

    def test_correct_pin_grants(self):
        self.enter(config.SECRET_PIN)
        self.assertEqual(self.fsm.state, SecurityState.ACCESS_GRANTED)
        self.assertTrue(self.fsm.is_unlocked)
        self.clk.feed("1", 5)  # permanente
        self.assertTrue(self.fsm.is_unlocked)

    def test_wrong_pin_denied_then_resets(self):
        wrong = [(config.SECRET_PIN[0] + 1) % 10] + config.SECRET_PIN[1:]
        self.enter(wrong)
        self.assertEqual(self.fsm.state, SecurityState.ACCESS_DENIED)
        self.clk.feed(None, config.DENIED_DISPLAY_SECONDS + 0.3)
        self.assertEqual(self.fsm.state, SecurityState.LOCKED)
        self.assertEqual(self.fsm.entered_pin, [])
        self.assertFalse(self.fsm.is_unlocked)

    def test_stationary_pointer_counts_once(self):
        self.clk.feed("5", 3.0)
        self.assertEqual(self.fsm.entered_pin, [5])

    def test_repeated_digit_after_leaving(self):
        self.clk.press("1")
        self.clk.press("1")
        self.assertEqual(self.fsm.entered_pin, [1, 1])

    def test_return_before_release_does_not_repeat(self):
        self.clk.feed("1", config.DIGIT_HOLD_SECONDS + 0.2)
        self.assertEqual(self.fsm.entered_pin, [1])
        self.clk.feed(None, config.RELEASE_SECONDS / 2)
        self.clk.feed("1", 2.0)
        self.assertEqual(self.fsm.entered_pin, [1])

    def test_other_key_can_be_pressed_right_away(self):
        self.clk.feed("1", config.DIGIT_HOLD_SECONDS + 0.2)
        self.clk.feed("2", config.DIGIT_HOLD_SECONDS + 0.2)
        self.assertEqual(self.fsm.entered_pin, [1, 2])

    def test_clear_and_backspace(self):
        self.clk.press("1")
        self.clk.press("2")
        self.clk.press("<")
        self.assertEqual(self.fsm.entered_pin, [1])
        self.clk.press("<")
        self.clk.press("<")  # sin dígitos: no falla
        self.assertEqual(self.fsm.entered_pin, [])
        self.clk.press("3")
        self.clk.press("4")
        self.clk.press("C")
        self.assertEqual(self.fsm.entered_pin, [])
        self.assertEqual(self.fsm.last_pressed, "C")

    def test_short_dropout_keeps_count(self):
        self.clk.feed("5", 0.4)
        self.clk.feed(None, config.HOLD_DROPOUT_SECONDS / 2)
        self.clk.feed("5", 0.2)  # total ~0.6 s efectivos + hueco < 0.7 s sin hueco... aún no
        self.assertEqual(self.fsm.entered_pin, [])
        self.clk.feed("5", 0.2)
        self.assertEqual(self.fsm.entered_pin, [5])

    def test_long_dropout_resets_count(self):
        self.clk.feed("5", 0.5)
        self.clk.feed(None, config.HOLD_DROPOUT_SECONDS + 0.2)
        self.clk.feed("5", 0.5)
        self.assertEqual(self.fsm.entered_pin, [])
        self.clk.feed("5", 0.5)
        self.assertEqual(self.fsm.entered_pin, [5])

    def test_timeout_clears_pin(self):
        self.clk.press("1")
        self.assertEqual(self.fsm.entered_pin, [1])
        self.clk.feed(None, config.TIMEOUT_SECONDS + 0.5)
        self.assertEqual(self.fsm.entered_pin, [])
        self.assertEqual(self.fsm.state, SecurityState.LOCKED)

    def test_hold_progress_grows(self):
        self.assertEqual(self.fsm.hold_progress, 0.0)
        prev = -1.0
        for _ in range(int(config.DIGIT_HOLD_SECONDS * 30) - 2):
            self.clk.feed("7", DT)
            self.assertGreaterEqual(self.fsm.hold_progress, prev)
            prev = self.fsm.hold_progress
        self.assertEqual(self.fsm.state, SecurityState.DIGIT_HOLDING)
        self.assertGreater(prev, 0.8)
        self.assertLessEqual(prev, 1.0)

    def test_display_pin_hides_digits(self):
        self.assertEqual(self.fsm.get_display_pin(), " ".join("_" * self.fsm.pin_length))
        self.clk.press("9")
        s = self.fsm.get_display_pin()
        self.assertTrue(s.startswith("*"))
        self.assertFalse(any(c.isdigit() for c in s))

    def test_reset_buffer(self):
        self.clk.press("1")
        with contextlib.redirect_stdout(io.StringIO()):
            self.fsm.reset_buffer("test", self.clk.t)
        self.assertEqual(self.fsm.entered_pin, [])
        self.assertEqual(self.fsm.state, SecurityState.LOCKED)


if __name__ == "__main__":
    unittest.main()
