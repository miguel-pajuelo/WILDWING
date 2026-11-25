"""HUD del modo de control: esqueleto, bounding box del tracker, gesto, ejes enviados y FPS."""

from __future__ import annotations

from typing import Tuple

import cv2
import numpy as np

from .gestures import ArmFeatures, ControlOutput
from .pose_tracker import SKELETON, PoseFrame

GREEN = (80, 220, 80)
CYAN = (230, 200, 40)
WHITE = (240, 240, 240)
GREY = (150, 150, 150)
RED = (60, 60, 230)
ORANGE = (40, 160, 255)
PANEL = (25, 25, 25)

GESTURE_COLORS = {
    "NONE": GREY, "GLIDE": CYAN, "FLAP": GREEN, "TURN": ORANGE, "DIVE": (200, 120, 255), "BRAKE": RED,
}
GESTURE_TEXT = {
    "NONE": "CRUCERO", "GLIDE": "PLANEO", "FLAP": "ALETEO", "TURN": "GIRO", "DIVE": "PICADO", "BRAKE": "FRENO",
}


def _pt(p) -> Tuple[int, int]:
    return int(round(p[0])), int(round(p[1]))


def _text(img, text, org, scale=0.6, color=WHITE, thickness=1):
    cv2.putText(img, text, org, cv2.FONT_HERSHEY_SIMPLEX, scale, (0, 0, 0), thickness + 2, cv2.LINE_AA)
    cv2.putText(img, text, org, cv2.FONT_HERSHEY_SIMPLEX, scale, color, thickness, cv2.LINE_AA)


def _bar(img, x, y, w, h, label, value, signed=False, color=CYAN):
    cv2.rectangle(img, (x, y), (x + w, y + h), (70, 70, 70), 1)
    if signed:
        mid = x + w // 2
        end = int(mid + value * (w // 2))
        cv2.rectangle(img, (min(mid, end), y + 1), (max(mid, end), y + h - 1), color, -1)
        cv2.line(img, (mid, y), (mid, y + h), GREY, 1)
    else:
        cv2.rectangle(img, (x + 1, y + 1), (x + int(value * (w - 2)), y + h - 1), color, -1)
    _text(img, f"{label} {value:+.2f}" if signed else f"{label} {value:.2f}", (x + w + 10, y + h - 3), 0.5)


class ControlHudRenderer:
    def draw(self, frame: np.ndarray, pose: PoseFrame, features: ArmFeatures, output: ControlOutput,
             fps: float, flaps: int, target: Tuple[str, int]) -> np.ndarray:
        self.draw_overlay(frame, pose, features, output)
        return self.draw_panel(frame, features, output, fps, flaps, target)

    def draw_overlay(self, frame: np.ndarray, pose: PoseFrame, features: ArmFeatures,
                     output: ControlOutput) -> np.ndarray:
        """Esqueleto y bounding box del tracker (es lo que se ve también en la vista previa de Unity)."""
        img = frame
        if pose.detected:
            for a, b in SKELETON:
                if pose.visible(a) and pose.visible(b):
                    cv2.line(img, _pt(pose.points[a]), _pt(pose.points[b]), GREEN, 3, cv2.LINE_AA)
            for name in ("left_wrist", "right_wrist", "left_elbow", "right_elbow"):
                if pose.visible(name):
                    cv2.circle(img, _pt(pose.points[name]), 7, CYAN, -1, cv2.LINE_AA)
            if features.tracking and pose.visible("left_wrist") and pose.visible("right_wrist"):
                cv2.line(img, _pt(pose.points["left_wrist"]), _pt(pose.points["right_wrist"]), ORANGE, 2, cv2.LINE_AA)
        if pose.bbox is not None:
            x0, y0, x1, y1 = pose.bbox
            color = GESTURE_COLORS.get(output.gesture, GREY) if output.tracking else GREY
            cv2.rectangle(img, (x0, y0), (x1, y1), color, 2)
            _text(img, "PILOTO", (x0 + 6, max(18, y0 - 8)), 0.55, color)
        return img

    def draw_panel(self, frame: np.ndarray, features: ArmFeatures, output: ControlOutput,
                   fps: float, flaps: int, target: Tuple[str, int]) -> np.ndarray:
        """Panel inferior con los ejes que se envían a Unity, y los FPS."""
        img = frame
        height, width = img.shape[:2]
        panel_h = 150
        overlay = img.copy()
        cv2.rectangle(overlay, (0, height - panel_h), (width, height), PANEL, -1)
        cv2.addWeighted(overlay, 0.6, img, 0.4, 0, img)

        x, y = 20, height - panel_h + 22
        if output.tracking:
            label = GESTURE_TEXT.get(output.gesture, output.gesture)
            _text(img, label, (x, y + 10), 1.1, GESTURE_COLORS.get(output.gesture, WHITE), 2)
        else:
            _text(img, "SIN PERSONA - ponte de frente con los brazos visibles", (x, y + 10), 0.8, RED, 2)

        bx, by = x, y + 32
        _bar(img, bx, by, 220, 16, "turn", output.turn, signed=True, color=ORANGE)
        _bar(img, bx, by + 24, 220, 16, "forward", output.forward)
        _bar(img, bx, by + 48, 220, 16, "dive", output.dive, color=(200, 120, 255))
        _bar(img, bx, by + 72, 220, 16, "brake", output.brake, color=RED)

        mx = 460
        aim = "--" if output.flap_aim is None else f"{output.flap_aim:.2f}"
        _text(img, f"aletazos: {flaps}   fuerza {output.flap_strength:.2f}   direccion {aim} (0 recto, 1 vertical)",
              (mx, by + 12), 0.55)
        if features.tracking:
            hand = "--" if features.hand_ratio is None else f"{features.hand_ratio:.2f}"
            _text(img, f"apertura {features.span:.2f} sw   altura {features.height:+.2f} sw   pulgar-menique {hand}",
                  (mx, by + 38), 0.5, GREY)
            _text(img, f"desnivel munecas {features.height_diff:+.2f} sw   vel. vertical {features.vertical_speed:+.1f} sw/s",
                  (mx, by + 62), 0.5, GREY)
        _text(img, f"UDP -> {target[0]}:{target[1]}", (mx, by + 86), 0.5, GREY)

        # FPS (requisito: incrustado en el vídeo)
        _text(img, f"FPS: {fps:5.1f}", (width - 170, 36), 0.9, GREEN, 2)
        _text(img, "[Q] salir  [L] bloquear  [R] reiniciar gestos", (width - 470, height - 12), 0.5, GREY)
        return img
