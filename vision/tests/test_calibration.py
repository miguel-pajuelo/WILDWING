"""Calibración de la cámara con damero. Desde vision/:  python -m unittest discover -s tests"""

import tempfile
import unittest
from pathlib import Path

import cv2
import numpy as np

from wildwing_vision.calibration import (
    Undistorter, board_object_points, calibrate_from_points, calibrate_images, find_board_corners,
    load_calibration, parse_pattern, save_calibration, scale_camera_matrix, select_model,
)

SIZE = (1280, 720)
K_TRUE = np.array([[1000.0, 0.0, 640.0], [0.0, 1000.0, 360.0], [0.0, 0.0, 1.0]])
DIST_TRUE = np.array([-0.12, 0.05, 0.0, 0.0, 0.0])
PATTERN = (6, 8)
SQUARE = 25.0


def synthetic_views(count=10, noise_px=0.05, seed=0):
    """Damero visto desde varias poses con una cámara conocida (esquinas proyectadas + ruido)."""
    rng = np.random.default_rng(seed)
    obj = board_object_points(PATTERN, SQUARE)
    center = obj.mean(axis=0)
    object_points, image_points = [], []
    for i in range(count):
        rvec = rng.uniform(-0.45, 0.45, 3)
        tvec = np.array([rng.uniform(-150, 150), rng.uniform(-80, 80), rng.uniform(500, 800)])
        tvec -= cv2.Rodrigues(rvec)[0] @ center   # el damero queda centrado en (tx, ty, tz)
        projected, _ = cv2.projectPoints(obj, rvec, tvec, K_TRUE, DIST_TRUE)
        projected += rng.normal(0, noise_px, projected.shape)
        object_points.append(obj)
        image_points.append(projected.astype(np.float32))
    return object_points, image_points


def render_board(squares=(7, 9), square_px=50, margin=80):
    """Imagen de un damero blanco y negro con margen blanco, un poco inclinado en perspectiva."""
    cols, rows = squares
    w, h = cols * square_px + 2 * margin, rows * square_px + 2 * margin
    board = np.full((h, w), 255, np.uint8)
    for r in range(rows):
        for c in range(cols):
            if (r + c) % 2 == 0:
                y, x = margin + r * square_px, margin + c * square_px
                board[y:y + square_px, x:x + square_px] = 0
    src = np.float32([[0, 0], [w, 0], [w, h], [0, h]])
    dst = np.float32([[30, 10], [w - 10, 40], [w - 40, h - 5], [5, h - 30]])
    warp = cv2.getPerspectiveTransform(src, dst)
    return cv2.warpPerspective(board, warp, (w, h), borderValue=255)


class PatternTests(unittest.TestCase):
    def test_parse_pattern(self):
        self.assertEqual(parse_pattern("6x8"), (6, 8))
        self.assertEqual(parse_pattern("9X6"), (9, 6))
        for bad in ("6", "6x", "1x8", "axb"):
            with self.assertRaises(ValueError):
                parse_pattern(bad)

    def test_object_points_follow_opencv_order(self):
        points = board_object_points((6, 8), 25.0)
        self.assertEqual(points.shape, (48, 3))
        np.testing.assert_allclose(points[0], [0, 0, 0])
        np.testing.assert_allclose(points[1], [25, 0, 0])    # primero avanza la columna
        np.testing.assert_allclose(points[6], [0, 25, 0])    # luego la fila
        np.testing.assert_allclose(points[-1], [125, 175, 0])
        self.assertTrue(np.all(points[:, 2] == 0))


class DetectionTests(unittest.TestCase):
    def test_finds_all_inner_corners_in_rendered_board(self):
        corners = find_board_corners(render_board(), PATTERN)
        self.assertIsNotNone(corners)
        self.assertEqual(corners.shape, (48, 1, 2))

    def test_returns_none_without_board(self):
        self.assertIsNone(find_board_corners(np.full((480, 640), 128, np.uint8), PATTERN))

    def test_calibrate_images_skips_photos_without_board(self):
        with tempfile.TemporaryDirectory() as tmp:
            blank = Path(tmp) / "blanco.png"
            cv2.imwrite(str(blank), np.full((480, 640), 200, np.uint8))
            with self.assertRaises(ValueError):   # 0 fotos válidas < 3
                calibrate_images([blank], PATTERN, SQUARE, model="k1_centro")


class CalibrationTests(unittest.TestCase):
    def test_recovers_known_camera(self):
        obj, img = synthetic_views()
        result = calibrate_from_points(obj, img, SIZE, PATTERN, SQUARE, model="k1k2")
        self.assertLess(result.rms_px, 0.2)
        self.assertAlmostEqual(result.fx, 1000.0, delta=15)
        self.assertAlmostEqual(result.fy, 1000.0, delta=15)
        self.assertAlmostEqual(result.cx, 640.0, delta=15)
        self.assertAlmostEqual(result.cy, 360.0, delta=15)
        self.assertAlmostEqual(result.dist_coeffs[0], -0.12, delta=0.03)
        self.assertEqual(len(result.view_errors_px), len(img))
        self.assertTrue(all(s > 0 for s in result.std_fx_fy_cx_cy))

    def test_fixed_principal_point_model_keeps_image_center(self):
        obj, img = synthetic_views()
        result = calibrate_from_points(obj, img, SIZE, PATTERN, SQUARE, model="k1_centro")
        self.assertAlmostEqual(result.cx, (SIZE[0] - 1) / 2, delta=0.6)
        self.assertAlmostEqual(result.cy, (SIZE[1] - 1) / 2, delta=0.6)
        self.assertAlmostEqual(result.fx, result.fy, places=6)
        self.assertEqual(result.std_fx_fy_cx_cy[2:], (0.0, 0.0))

    def test_model_selection_prefers_model_that_generalizes(self):
        obj, img = synthetic_views(count=8)
        best, scores = select_model(obj, img, SIZE)
        self.assertIn(best, scores)
        self.assertEqual(scores[best], min(scores.values()))
        self.assertLess(scores[best], 0.3)   # el ruido es de 0.05 px: el mejor modelo debe acercarse

    def test_needs_three_views(self):
        obj, img = synthetic_views(count=2)
        with self.assertRaises(ValueError):
            calibrate_from_points(obj, img, SIZE, PATTERN, SQUARE)

    def test_unknown_model_is_rejected(self):
        obj, img = synthetic_views(count=4)
        with self.assertRaises(ValueError):
            calibrate_from_points(obj, img, SIZE, PATTERN, SQUARE, model="inventado")


class PersistenceTests(unittest.TestCase):
    def test_json_round_trip_without_full_paths(self):
        obj, img = synthetic_views()
        result = calibrate_from_points(obj, img, SIZE, PATTERN, SQUARE, [f"foto_{i}.jpg" for i in range(10)], "k1k2")
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "sub" / "camara.json"
            save_calibration(result, path)
            k, dist, size = load_calibration(path)
            text = path.read_text(encoding="utf-8")
        np.testing.assert_allclose(k, result.camera_matrix, atol=1e-5)
        np.testing.assert_allclose(dist, result.dist_coeffs, atol=1e-7)
        self.assertEqual(size, SIZE)
        self.assertIn("foto_0.jpg", text)
        self.assertNotIn(tmp, text)


class UndistortTests(unittest.TestCase):
    def test_scale_camera_matrix(self):
        scaled = scale_camera_matrix(K_TRUE, (1280, 720), (640, 360))
        np.testing.assert_allclose(scaled, [[500, 0, 320], [0, 500, 180], [0, 0, 1]])
        self.assertEqual(K_TRUE[0, 0], 1000.0)   # no modifica la original

    def test_zero_distortion_is_identity(self):
        frame = np.random.default_rng(1).integers(0, 256, (360, 640, 3), dtype=np.uint8)
        undistort = Undistorter(K_TRUE, np.zeros(5), SIZE)
        out = undistort(frame)
        self.assertEqual(out.shape, frame.shape)
        self.assertLess(np.mean(np.abs(out.astype(int) - frame.astype(int))[5:-5, 5:-5]), 1.0)

    def test_straightens_distorted_points(self):
        """Un punto deformado por la lente vuelve a su posición ideal tras corregir."""
        undistort = Undistorter(K_TRUE, DIST_TRUE, SIZE, alpha=0.0)
        frame = np.zeros((SIZE[1], SIZE[0]), np.uint8)
        ideal = np.array([[[1100.0, 600.0]]])
        normalized = cv2.undistortPoints(ideal, K_TRUE, None)            # sin lente
        pts3d = np.dstack([normalized, np.ones((1, 1))]).reshape(-1, 3)
        distorted, _ = cv2.projectPoints(pts3d, np.zeros(3), np.zeros(3), K_TRUE, DIST_TRUE)
        x, y = np.round(distorted.reshape(2)).astype(int)
        cv2.circle(frame, (int(x), int(y)), 4, 255, -1)
        out = undistort(frame)
        ys, xs = np.nonzero(out > 100)
        expected = cv2.perspectiveTransform(
            ideal, undistort.new_camera_matrix @ np.linalg.inv(K_TRUE)).reshape(2)
        self.assertAlmostEqual(xs.mean(), expected[0], delta=2.0)
        self.assertAlmostEqual(ys.mean(), expected[1], delta=2.0)


if __name__ == "__main__":
    unittest.main()
