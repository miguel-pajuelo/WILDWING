"""Pruebas de los gestos con poses sintéticas (sin cámara). Desde vision/:  python -m unittest discover -s tests"""

import math
import unittest

from wildwing_vision.control.gestures import ArmFeatureExtractor, GestureClassifier

FPS = 30.0


def pose(left, right, shoulder_px=120.0, center=(640.0, 300.0), visible=True, hand_ratio=None,
         wrist_vis=(1.0, 1.0), elbows=None, elbow_vis=(1.0, 1.0)):
    """Pose en píxeles a partir de las muñecas en anchuras de hombros (x a la derecha, y hacia arriba).
    left/right = muñeca a la izquierda/derecha de la pantalla.
    hand_ratio: si se da, añade pulgar/índice/meñique con |pulgar-meñique| = ratio * |muñeca-índice|."""
    cx, cy = center

    def px(p):
        return (cx + p[0] * shoulder_px, cy - p[1] * shoulder_px)

    points = {
        "left_shoulder": px((-0.5, 0.0)), "right_shoulder": px((0.5, 0.0)),
        "left_wrist": px(left), "right_wrist": px(right),
    }
    if elbows is not None:
        points["left_elbow"] = px(elbows[0])
        points["right_elbow"] = px(elbows[1])
    if hand_ratio is not None:
        hand_len = 0.35  # sw
        for side, wrist, direction in (("left", left, -1.0), ("right", right, 1.0)):
            index = (wrist[0] + direction * hand_len, wrist[1])
            points[f"{side}_index"] = px(index)
            mid = (wrist[0] + direction * hand_len * 0.6, wrist[1])
            half = hand_ratio * hand_len / 2.0
            points[f"{side}_thumb"] = px((mid[0], mid[1] + half))
            points[f"{side}_pinky"] = px((mid[0], mid[1] - half))
    vis = {name: (1.0 if visible else 0.1) for name in points}
    if visible:
        vis["left_wrist"], vis["right_wrist"] = wrist_vis
        if elbows is not None:
            vis["left_elbow"], vis["right_elbow"] = elbow_vis
    return points, vis


class Rig:
    def __init__(self):
        self.extractor = ArmFeatureExtractor()
        self.classifier = GestureClassifier()
        self.t = 0.0
        self.flaps = []

    def step(self, left, right, **kw):
        points, vis = pose(left, right, **kw)
        features = self.extractor.update(points, vis, self.t)
        out = self.classifier.update(features, self.t)
        self.t += 1.0 / FPS
        if out.flap:
            self.flaps.append(out.flap_strength)
        return features, out

    def hold(self, left, right, seconds, **kw):
        out = features = None
        for _ in range(int(seconds * FPS)):
            features, out = self.step(left, right, **kw)
        return features, out

    def flap_cycles(self, cycles, period, amplitude=0.8, **kw):
        """Brazos abiertos subiendo y bajando entre +amplitude y -amplitude sw (coseno)."""
        steps = int(period * FPS)
        for _ in range(cycles):
            for i in range(steps):
                h = amplitude * math.cos(2 * math.pi * i / steps)
                self.step((-2.0, h), (2.0, h), **kw)


T_POSE = ((-2.0, 0.0), (2.0, 0.0))


class TrackingAndGlideTests(unittest.TestCase):
    def test_lost_tracking_sends_nothing(self):
        rig = Rig()
        _, out = rig.hold(*T_POSE, 0.5)
        self.assertTrue(out.tracking)
        _, out = rig.step(*T_POSE, visible=False)
        self.assertFalse(out.tracking)
        self.assertEqual((out.forward, out.turn, out.dive, out.brake, out.flap), (0.0, 0.0, 0.0, 0.0, False))

    def test_still_t_pose_glides(self):
        _, out = Rig().hold(*T_POSE, 1.0)
        self.assertGreater(out.forward, 0.9)
        self.assertAlmostEqual(out.turn, 0.0, places=2)
        self.assertEqual(out.gesture, "GLIDE")

    def test_relaxed_arms_is_cruise(self):
        _, out = Rig().hold((-0.9, -1.2), (0.9, -1.2), 1.0)
        self.assertEqual(out.gesture, "NONE")
        self.assertLess(out.forward, 0.1)


class TurnTests(unittest.TestCase):
    def _turn(self, diff, span=4.0):
        half = span / 2.0
        _, out = Rig().hold((-half, diff / 2.0), (half, -diff / 2.0), 1.0)
        return out.turn

    def test_lower_right_hand_turns_right_and_left_turns_left(self):
        self.assertGreater(self._turn(1.2), 0.95)
        self.assertLess(self._turn(-1.2), -0.95)

    def test_turn_is_proportional_to_wrist_height_difference(self):
        small, medium, large = self._turn(0.3), self._turn(0.6), self._turn(0.9)
        self.assertLess(small, medium)
        self.assertLess(medium, large)
        # lineal entre la zona muerta (0.12) y el máximo (1.0)
        self.assertAlmostEqual(medium, (0.6 - 0.12) / (1.0 - 0.12), delta=0.03)

    def test_same_difference_same_turn_whatever_the_arm_span(self):
        self.assertAlmostEqual(self._turn(0.5, span=4.0), self._turn(0.5, span=2.0), delta=0.02)

    def test_small_difference_is_dead_zone(self):
        self.assertAlmostEqual(self._turn(0.08), 0.0, places=2)


class FlapTests(unittest.TestCase):
    def test_each_fast_downstroke_is_one_flap(self):
        rig = Rig()
        rig.hold(*T_POSE, 0.3)
        rig.flap_cycles(cycles=4, period=0.6)
        self.assertEqual(len(rig.flaps), 4)

    def test_slow_arm_movement_is_not_a_flap(self):
        rig = Rig()
        rig.hold(*T_POSE, 0.3)
        rig.flap_cycles(cycles=2, period=4.0)
        self.assertEqual(rig.flaps, [])

    def test_strength_grows_with_arc_and_is_never_zero(self):
        strengths = {}
        for amplitude in (0.45, 0.8, 1.2):
            rig = Rig()
            rig.hold(*T_POSE, 0.3)
            rig.flap_cycles(cycles=3, period=0.6, amplitude=amplitude)
            self.assertEqual(len(rig.flaps), 3, amplitude)
            strengths[amplitude] = sum(rig.flaps) / len(rig.flaps)
        self.assertGreater(strengths[0.45], 0.0)
        self.assertLess(strengths[0.45], strengths[0.8])
        self.assertLess(strengths[0.8], strengths[1.2])
        self.assertGreaterEqual(strengths[1.2], 0.99)  # arco de 2.4 sw -> fuerza 1
        # arco ~1.6 sw -> ~0.8
        self.assertAlmostEqual(strengths[0.8], 0.8, delta=0.12)

    def test_aim_from_hand_posture(self):
        flat = Rig().hold(*T_POSE, 0.5, hand_ratio=0.1)[1].flap_aim
        middle = Rig().hold(*T_POSE, 0.5, hand_ratio=0.45)[1].flap_aim
        open_palm = Rig().hold(*T_POSE, 0.5, hand_ratio=0.9)[1].flap_aim
        self.assertAlmostEqual(flat, 1.0, places=2)       # mano plana -> vertical
        self.assertAlmostEqual(middle, 0.5, delta=0.05)   # diagonal
        self.assertAlmostEqual(open_palm, 0.0, places=2)  # palma a la cámara -> recto

    def test_no_hands_visible_means_default_aim(self):
        self.assertIsNone(Rig().hold(*T_POSE, 0.5)[1].flap_aim)


class PoseGestureTests(unittest.TestCase):
    def test_dive_with_arms_tucked(self):
        _, out = Rig().hold((-0.4, -1.0), (0.4, -1.0), 1.0)
        self.assertEqual(out.gesture, "DIVE")
        self.assertGreater(out.dive, 0.9)
        self.assertLess(out.forward, 0.05)

    def test_dive_can_turn_both_ways(self):
        _, level = Rig().hold((-0.4, -1.0), (0.4, -1.0), 1.0)
        self.assertAlmostEqual(level.turn, 0.0, places=2)
        _, one = Rig().hold((-0.4, -0.5), (0.4, -1.1), 1.0)
        _, other = Rig().hold((-0.4, -1.1), (0.4, -0.5), 1.0)
        for out in (one, other):
            self.assertEqual(out.gesture, "DIVE")
            self.assertGreater(out.dive, 0.9)
            self.assertGreater(abs(out.turn), 0.9)
        self.assertLess(one.turn * other.turn, 0.0)  # sentidos opuestos
        # mismo sentido que el giro normal con los brazos abiertos
        _, flight = Rig().hold((-2.0, 0.3), (2.0, -0.3), 1.0)
        self.assertGreater(flight.turn * one.turn, 0.0)

    def test_brake_with_hands_up_in_front(self):
        _, out = Rig().hold((-0.6, 0.9), (0.6, 0.9), 1.0)
        self.assertEqual(out.gesture, "BRAKE")
        self.assertGreater(out.brake, 0.9)

    def test_raised_spread_arms_are_not_brake(self):
        _, out = Rig().hold((-2.0, 1.2), (2.0, 1.2), 1.0)
        self.assertNotEqual(out.gesture, "BRAKE")

    def test_distance_to_camera_does_not_matter(self):
        near, _ = Rig().hold((-2.0, 0.3), (2.0, -0.3), 0.5, shoulder_px=200.0, hand_ratio=0.4)
        far, _ = Rig().hold((-2.0, 0.3), (2.0, -0.3), 0.5, shoulder_px=60.0, hand_ratio=0.4)
        self.assertAlmostEqual(near.span, far.span, places=3)
        self.assertAlmostEqual(near.height_diff, far.height_diff, places=3)
        self.assertAlmostEqual(near.hand_ratio, far.hand_ratio, places=3)

    def test_wrist_labels_do_not_matter(self):
        """Si MediaPipe intercambia izquierda/derecha, el resultado es el mismo (se usa la pantalla)."""
        rig_a, rig_b = Rig(), Rig()
        for _ in range(15):
            fa, _ = rig_a.step((-2.0, 0.5), (2.0, -0.5))
            points, vis = pose((-2.0, 0.5), (2.0, -0.5))
            points["left_wrist"], points["right_wrist"] = points["right_wrist"], points["left_wrist"]
            fb = rig_b.extractor.update(points, vis, rig_b.t)
            rig_b.t += 1.0 / FPS
        self.assertAlmostEqual(fa.height_diff, fb.height_diff, places=6)

    def test_dive_persists_when_both_wrists_leave_bottom_with_tucked_elbows(self):
        rig = Rig()
        rig.hold((-0.5, -0.9), (0.5, -0.9), 0.5, elbows=((-0.6, -0.6), (0.6, -0.6)))
        _, out = rig.hold((-0.5, -1.2), (0.5, -1.2), 3.0, wrist_vis=(0.1, 0.1), elbows=((-0.6, -0.6), (0.6, -0.6)))
        self.assertTrue(out.tracking)
        self.assertEqual(out.gesture, "DIVE")
        self.assertGreater(out.dive, 0.9)

    def test_dive_persists_when_one_wrist_leaves_bottom(self):
        rig = Rig()
        rig.hold((-0.45, -0.8), (0.45, -0.8), 0.5)
        _, out = rig.hold((-0.45, -0.85), (0.45, -1.2), 1.0, wrist_vis=(1.0, 0.1))
        self.assertTrue(out.tracking)
        self.assertEqual(out.gesture, "DIVE")
        self.assertGreater(out.dive, 0.9)

    def test_dive_hold_releases_when_elbows_spread_or_lift(self):
        rig = Rig()
        rig.hold((-0.45, -0.8), (0.45, -0.8), 0.5, elbows=((-0.6, -0.6), (0.6, -0.6)))
        _, out = rig.hold((-0.45, -1.2), (0.45, -1.2), 0.5, wrist_vis=(0.1, 0.1), elbows=((-0.6, -0.6), (0.6, -0.6)))
        self.assertEqual(out.gesture, "DIVE")
        _, out = rig.step((-0.45, -1.2), (0.45, -1.2), wrist_vis=(0.1, 0.1), elbows=((-1.3, 0.0), (1.3, 0.0)))
        self.assertFalse(out.tracking)
        self.assertEqual(out.dive, 0.0)

    def test_glide_wrist_dropout_does_not_trigger_dive(self):
        rig = Rig()
        rig.hold(*T_POSE, 0.5)
        _, out = rig.step(*T_POSE, wrist_vis=(0.1, 0.1))
        self.assertFalse(out.tracking)
        self.assertEqual(out.dive, 0.0)

    def test_dive_hysteresis_resists_small_edge_jitter(self):
        rig = Rig()
        _, out = rig.hold((-0.5, -0.9), (0.5, -0.9), 0.5)
        self.assertEqual(out.gesture, "DIVE")
        _, out = rig.hold((-0.84, -0.25), (0.84, -0.25), 0.4)
        self.assertEqual(out.gesture, "DIVE")
        self.assertGreater(out.dive, 0.9)


if __name__ == "__main__":
    unittest.main()
