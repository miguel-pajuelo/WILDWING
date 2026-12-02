"""Puntero de color (calibración + seguimiento) con imágenes sintéticas.
Desde vision/:  python -m unittest discover -s tests -p test_color_tracker.py
"""

import time
import unittest

import cv2
import numpy as np

from wildwing_vision import config
from wildwing_vision.security.color_tracker import (
    ColorCalibrator, ColorMarkerTracker, HsvRange, MSG_BACKGROUND, MSG_PLACE,
)

FPS = 30.0
BLUE = (200, 80, 20)       # BGR
RED = (40, 20, 210)        # BGR, H ~ 177 (justo antes de la vuelta)
RED_WRAPPED = (20, 30, 210)  # BGR, H ~ 2 (justo después de la vuelta)

_BACKGROUNDS = {}


def hue_of(bgr):
    return int(cv2.cvtColor(np.uint8([[bgr]]), cv2.COLOR_BGR2HSV)[0, 0, 0])


def background(w=1280, h=720, noise=6.0, seed=0):
    """Fondo gris con ruido gaussiano (se cachea: generar ruido a 1280x720 cuesta)."""
    key = (w, h, noise, seed)
    if key not in _BACKGROUNDS:
        rng = np.random.default_rng(seed)
        img = 128.0 + rng.normal(0.0, noise, (h, w, 3))
        _BACKGROUNDS[key] = np.clip(img, 0, 255).astype(np.uint8)
    return _BACKGROUNDS[key].copy()


def with_box_object(color, w=1280, h=720, inset=0.12, frame=None):
    """Fotograma con un objeto de color que llena el recuadro de calibración (menos un margen)."""
    img = background(w, h) if frame is None else frame
    x, y, bw, bh = config.frac_rect(config.CALIB_BOX, w, h)
    dx, dy = int(bw * inset), int(bh * inset)
    cv2.rectangle(img, (x + dx, y + dy), (x + bw - dx, y + bh - dy), color, -1)
    return img


def run_calibration(frames, start=0.0):
    """Pasa una secuencia de fotogramas a 30 FPS; devuelve la lista de estados."""
    cal = ColorCalibrator()
    out = []
    for i, f in enumerate(frames):
        out.append(cal.update(f, start + i / FPS))
    return cal, out


class TestHsvRange(unittest.TestCase):
    def test_mask_wraps_red(self):
        hsv = np.zeros((1, 6, 3), np.uint8)
        hsv[0, :, 0] = [175, 178, 179, 0, 2, 90]
        hsv[0, :, 1:] = 200
        m = HsvRange(h_center=178, h_tol=5, s_min=100, v_min=60).mask(hsv)
        self.assertEqual(m.dtype, np.uint8)
        self.assertEqual(list(m[0]), [255, 255, 255, 255, 255, 0])

    def test_mask_wraps_from_low_side(self):
        hsv = np.zeros((1, 4, 3), np.uint8)
        hsv[0, :, 0] = [176, 0, 5, 20]
        hsv[0, :, 1:] = 200
        m = HsvRange(h_center=2, h_tol=6, s_min=100, v_min=60).mask(hsv)
        self.assertEqual(list(m[0]), [255, 255, 255, 0])

    def test_mask_respects_s_and_v(self):
        hsv = np.uint8([[[110, 200, 200], [110, 50, 200], [110, 200, 30]]])
        m = HsvRange(110, 10, 100, 60).mask(hsv)
        self.assertEqual(list(m[0]), [255, 0, 0])

    def test_bgr_has_the_hue(self):
        b, g, r = HsvRange(hue_of(BLUE), 10, 100, 60).bgr()
        self.assertGreater(b, r)
        self.assertLessEqual(abs(hue_of((b, g, r)) - hue_of(BLUE)), 2)


class TestColorCalibrator(unittest.TestCase):
    def test_box_uses_config(self):
        self.assertEqual(ColorCalibrator().box(1280, 720), config.frac_rect(config.CALIB_BOX, 1280, 720))

    def test_blue_object_calibrates(self):
        frames = [with_box_object(BLUE) for _ in range(45)]
        _, st = run_calibration(frames)
        done_idx = next(i for i, s in enumerate(st) if s.done)
        hold_frames = int(round(config.CALIB_HOLD_SECONDS * FPS))
        self.assertTrue(hold_frames - 1 <= done_idx <= hold_frames + 1, done_idx)
        # Antes de terminar: progreso creciente, mensaje de mantener
        self.assertTrue(all(s.ok and not s.done for s in st[:done_idx]))
        self.assertLess(st[0].progress, 0.1)
        self.assertGreater(st[done_idx - 1].progress, 0.9)
        rng = st[done_idx].hsv_range
        self.assertIsNotNone(rng)
        self.assertLessEqual(abs(rng.h_center - hue_of(BLUE)), 2)
        self.assertGreaterEqual(rng.h_tol, config.CALIB_HUE_TOLERANCE)
        self.assertGreaterEqual(rng.s_min, config.CALIB_MIN_SATURATION - 20)
        # Una vez terminado se queda terminado
        self.assertTrue(st[-1].done)
        self.assertEqual(st[-1].hsv_range, rng)

    def test_works_at_640x480(self):
        frames = [with_box_object(BLUE, 640, 480) for _ in range(40)]
        _, st = run_calibration(frames)
        self.assertTrue(st[-1].done)
        self.assertLessEqual(abs(st[-1].hsv_range.h_center - hue_of(BLUE)), 2)

    def test_empty_box_does_not_progress(self):
        _, st = run_calibration([background() for _ in range(60)])
        self.assertTrue(all(s.progress == 0.0 and not s.done for s in st))
        self.assertEqual(st[-1].message, MSG_PLACE)
        self.assertTrue(st[-1].ok)

    def test_removed_object_resets_progress(self):
        frames = [with_box_object(BLUE) for _ in range(15)] + [background()] + \
                 [with_box_object(BLUE) for _ in range(20)]
        _, st = run_calibration(frames)
        self.assertGreater(st[14].progress, 0.3)
        self.assertEqual(st[15].progress, 0.0)
        self.assertFalse(any(s.done for s in st))
        self.assertLess(st[-1].progress, 0.8)

    def test_hue_change_resets_progress(self):
        green = (40, 200, 40)
        frames = [with_box_object(BLUE) for _ in range(20)] + [with_box_object(green) for _ in range(5)]
        _, st = run_calibration(frames)
        self.assertGreater(st[19].progress, 0.5)
        self.assertLess(st[20].progress, 0.05)
        self.assertFalse(any(s.done for s in st))

    def test_red_object_across_wrap(self):
        frames = [with_box_object(RED) for _ in range(40)]
        _, st = run_calibration(frames)
        self.assertTrue(st[-1].done)
        rng = st[-1].hsv_range
        self.assertLessEqual(min(abs(rng.h_center - hue_of(RED)), 180 - abs(rng.h_center - hue_of(RED))), 2)
        # La máscara acepta rojos a los dos lados de 0/179 y rechaza el azul
        img = background(320, 180)
        cv2.rectangle(img, (20, 20), (80, 80), RED, -1)
        cv2.rectangle(img, (120, 20), (180, 80), RED_WRAPPED, -1)
        cv2.rectangle(img, (220, 20), (280, 80), BLUE, -1)
        m = rng.mask(cv2.cvtColor(img, cv2.COLOR_BGR2HSV))
        self.assertGreater(m[50, 50], 0)
        self.assertGreater(m[50, 150], 0)
        self.assertEqual(m[50, 250], 0)
        self.assertLess(hue_of(RED_WRAPPED), 10)
        self.assertGreater(hue_of(RED), 170)

    def test_background_with_same_color_is_rejected(self):
        bg = background()
        cv2.rectangle(bg, (0, 20), (1279, 120), BLUE, -1)   # franja grande del mismo color, lejos del recuadro
        frames = [with_box_object(BLUE, frame=bg.copy()) for _ in range(75)]
        _, st = run_calibration(frames)
        self.assertFalse(any(s.done for s in st))
        rejected = [s for s in st if not s.ok]
        self.assertTrue(rejected)
        self.assertEqual(rejected[0].message, MSG_BACKGROUND)
        self.assertEqual(rejected[0].progress, 0.0)
        self.assertIsNone(rejected[0].hsv_range)
        # Mientras el fondo siga así, se sigue avisando (sin volver a cargar la barra)
        self.assertFalse(st[-1].ok)

    def test_background_cleared_allows_retry(self):
        bg = background()
        cv2.rectangle(bg, (0, 20), (1279, 120), BLUE, -1)
        frames = [with_box_object(BLUE, frame=bg.copy()) for _ in range(40)] + \
                 [with_box_object(BLUE) for _ in range(40)]
        _, st = run_calibration(frames)
        self.assertFalse(any(s.done for s in st[:40]))
        self.assertTrue(st[-1].done)

    def test_object_sticking_out_of_box_is_not_background(self):
        # Un rotulador que sobresale del recuadro sigue siendo el objeto, no fondo
        img = with_box_object(BLUE)
        x, y, bw, bh = config.frac_rect(config.CALIB_BOX, 1280, 720)
        cv2.rectangle(img, (x + bw // 3, y - 120), (x + 2 * bw // 3, y + bh + 120), BLUE, -1)
        _, st = run_calibration([img.copy() for _ in range(40)])
        self.assertTrue(st[-1].done)

    def test_pale_skin_does_not_calibrate(self):
        skin = (160, 180, 220)   # S ~ 70 < CALIB_MIN_SATURATION
        _, st = run_calibration([with_box_object(skin, inset=0.0) for _ in range(60)])
        self.assertFalse(any(s.done for s in st))
        self.assertTrue(all(s.progress == 0.0 for s in st))

    def test_saturated_skin_does_not_calibrate(self):
        skin = (110, 140, 200)   # S ~ 115: supera el umbral, pero es tono piel
        _, st = run_calibration([with_box_object(skin, inset=0.0) for _ in range(60)])
        self.assertFalse(any(s.done for s in st))
        self.assertFalse(st[-1].ok)

    def test_reset_forgets(self):
        cal, st = run_calibration([with_box_object(BLUE) for _ in range(40)])
        self.assertTrue(st[-1].done)
        cal.reset()
        s = cal.update(background(), 10.0)
        self.assertFalse(s.done)
        self.assertEqual(s.progress, 0.0)


def blue_range():
    return HsvRange(h_center=hue_of(BLUE), h_tol=config.CALIB_HUE_TOLERANCE, s_min=100, v_min=60)


def frame_with_dots(dots, w=1280, h=720, color=BLUE):
    img = background(w, h)
    for (cx, cy, r) in dots:
        cv2.circle(img, (cx, cy), r, color, -1)
    return img


class TestColorMarkerTracker(unittest.TestCase):
    def assertNear(self, p, q, tol=4):
        self.assertIsNotNone(p)
        self.assertLessEqual(abs(p[0] - q[0]), tol, (p, q))
        self.assertLessEqual(abs(p[1] - q[1]), tol, (p, q))

    def test_follows_object_1280x720(self):
        tr = ColorMarkerTracker(blue_range())
        t = 0.0
        for pos in [(200, 150), (640, 360), (1100, 600), (900, 200), (300, 650)]:
            img = frame_with_dots([(pos[0], pos[1], 30)])
            for _ in range(12):
                res = tr.track(img, t)
                t += 1 / FPS
            self.assertTrue(res.found)
            self.assertNear(res.raw_center, pos)
            self.assertNear(res.center, pos)
            self.assertAlmostEqual(res.area, np.pi * 30 ** 2 / (1280 * 720), delta=0.0008)
        self.assertEqual(res.mask.shape, (180, 320))
        self.assertEqual(res.mask.dtype, np.uint8)

    def test_follows_object_640x480(self):
        tr = ColorMarkerTracker(blue_range())
        t = 0.0
        for pos in [(100, 100), (320, 240), (560, 400)]:
            img = frame_with_dots([(pos[0], pos[1], 20)], 640, 480)
            for _ in range(12):
                res = tr.track(img, t)
                t += 1 / FPS
            self.assertTrue(res.found)
            self.assertNear(res.center, pos, tol=3)
        self.assertEqual(res.mask.shape[1], config.PROCESS_WIDTH)

    def test_smoothing_lags_small_moves(self):
        tr = ColorMarkerTracker(blue_range())
        tr.track(frame_with_dots([(600, 360, 30)]), 0.0)
        res = tr.track(frame_with_dots([(700, 360, 30)]), 1 / FPS)
        self.assertNear(res.raw_center, (700, 360))
        # Paso pequeño (< 25 % del ancho): el suavizado deja el centro entre las dos posiciones
        self.assertGreater(res.center[0], 610)
        self.assertLess(res.center[0], 690)

    def test_big_jump_not_smoothed(self):
        tr = ColorMarkerTracker(blue_range())
        tr.track(frame_with_dots([(150, 360, 30)]), 0.0)
        res = tr.track(frame_with_dots([(1100, 360, 30)]), 1 / FPS)
        self.assertNear(res.center, (1100, 360))

    def test_small_noise_ignored(self):
        tr = ColorMarkerTracker(blue_range())
        rng = np.random.default_rng(1)
        noise = [(int(x), int(y), 5) for x, y in zip(rng.integers(20, 1260, 25), rng.integers(20, 700, 25))]
        self.assertLess(np.pi * 5 ** 2, config.MARKER_MIN_AREA * 1280 * 720)
        res = tr.track(frame_with_dots(noise), 0.0)
        self.assertFalse(res.found)
        self.assertIsNone(res.center)
        self.assertIsNone(res.raw_center)
        res = tr.track(frame_with_dots(noise + [(800, 300, 30)]), 0.1)
        self.assertTrue(res.found)
        self.assertNear(res.center, (800, 300))

    def test_not_found_without_object(self):
        res = ColorMarkerTracker(blue_range()).track(background(), 0.0)
        self.assertFalse(res.found)
        self.assertIsNone(res.center)
        self.assertEqual(res.area, 0.0)
        self.assertEqual(res.mask.shape, (180, 320))
        # Otro color no cuenta
        res = ColorMarkerTracker(blue_range()).track(frame_with_dots([(640, 360, 40)], color=(40, 200, 40)), 0.0)
        self.assertFalse(res.found)

    def test_continuity_with_two_blobs(self):
        tr = ColorMarkerTracker(blue_range())
        a, b = (300, 360), (1000, 360)
        for i in range(5):
            res = tr.track(frame_with_dots([(a[0], a[1], 30)]), i / FPS)
        self.assertNear(res.center, a)
        # Aparece lejos otra mancha algo mayor; la nuestra tiene >= 60 % de su área: se mantiene
        two = frame_with_dots([(a[0], a[1], 30), (b[0], b[1], 34)])
        for i in range(5, 10):
            res = tr.track(two, i / FPS)
        self.assertNear(res.center, a)
        # Sin historia se elige la mayor
        res = ColorMarkerTracker(blue_range()).track(two, 0.0)
        self.assertNear(res.center, b)
        # Si la nuestra es mucho más pequeña (< 60 %), gana la mayor
        tr2 = ColorMarkerTracker(blue_range())
        tr2.track(frame_with_dots([(a[0], a[1], 20)]), 0.0)
        res = tr2.track(frame_with_dots([(a[0], a[1], 20), (b[0], b[1], 40)]), 1 / FPS)
        self.assertNear(res.raw_center, b)

    def test_lost_resets_smoothing(self):
        tr = ColorMarkerTracker(blue_range())
        tr.track(frame_with_dots([(600, 360, 30)]), 0.0)
        self.assertFalse(tr.track(background(), 0.1).found)
        res = tr.track(frame_with_dots([(700, 360, 30)]), 0.6)   # perdido 0.6 s > 0.3 s
        self.assertNear(res.center, (700, 360))
        # Pérdida breve: el suavizado se mantiene
        tr.track(background(), 0.65)
        res = tr.track(frame_with_dots([(800, 360, 30)]), 0.7)
        self.assertLess(res.center[0], 790)

    def test_reset(self):
        tr = ColorMarkerTracker(blue_range())
        tr.track(frame_with_dots([(600, 360, 30)]), 0.0)
        tr.reset()
        res = tr.track(frame_with_dots([(700, 360, 30)]), 0.01)
        self.assertNear(res.center, (700, 360))

    def test_performance_1280x720(self):
        tr = ColorMarkerTracker(blue_range())
        img = frame_with_dots([(640, 360, 30), (200, 200, 5), (1000, 500, 5)])
        tr.track(img, 0.0)
        n = 60
        t0 = time.perf_counter()
        for i in range(n):
            tr.track(img, i / FPS)
        mean_ms = (time.perf_counter() - t0) / n * 1000
        print(f"\n[rendimiento] track() 1280x720: {mean_ms:.2f} ms de media")
        self.assertLess(mean_ms, 30.0)


if __name__ == "__main__":
    unittest.main()
