"""
HUD del sistema de seguridad: dibuja sobre el fotograma la calibración del color, el teclado virtual,
las casillas de la clave, el puntero y los avisos. Solo texto ASCII (las fuentes Hershey de OpenCV
no pintan tildes ni eñes). Los tamaños se escalan con el ancho del fotograma (base 1280 px).
"""

from typing import Optional, Tuple

import cv2
import numpy as np

from wildwing_vision.security.view import CALIB, DENIED, GRANTED, HOLDING, SecurityView

Color = Tuple[int, int, int]

WHITE: Color = (255, 255, 255)
BLACK: Color = (0, 0, 0)
GREEN: Color = (90, 220, 110)
RED: Color = (70, 70, 235)
AMBER: Color = (40, 180, 250)
BLUE: Color = (235, 170, 70)
KEY_COLOR: Color = (70, 60, 50)
KEY_HOVER: Color = (200, 160, 70)
KEY_ACTION: Color = (60, 110, 200)      # "C" y "<" (ambar/rojo suave en BGR)
KEY_ALPHA = 0.40
FLASH_SECONDS = 0.35
BASE_WIDTH = 1280.0

_FONT = cv2.FONT_HERSHEY_SIMPLEX


class SecurityHudRenderer:
    """Dibuja el estado de seguridad (SecurityView) sobre una copia del fotograma."""

    def draw(self, frame: np.ndarray, view: SecurityView, fps: float) -> np.ndarray:
        out = frame.copy()
        h, w = out.shape[:2]
        self._k = max(0.35, w / BASE_WIDTH)
        accent = self._accent(view)

        if view.state == CALIB:
            self._draw_calibration(out, view)
        else:
            self._draw_keypad(out, view)
        self._draw_top_bar(out, fps, accent)
        self._draw_slots(out, view, accent)
        self._draw_banner(out, view, accent)
        self._draw_pointer(out, view)
        self._draw_mask(out, view)
        self._draw_footer(out, view)
        return out

    # ------------------------------------------------------------------ utilidades

    def _s(self, value: float) -> int:
        return max(1, int(round(value * self._k)))

    @staticmethod
    def _accent(view: SecurityView) -> Color:
        return {GRANTED: GREEN, DENIED: RED, HOLDING: AMBER, CALIB: AMBER}.get(view.state, BLUE)

    @staticmethod
    def _clip(img: np.ndarray, x0: int, y0: int, x1: int, y1: int):
        h, w = img.shape[:2]
        return max(0, x0), max(0, y0), min(w, x1), min(h, y1)

    def _blend_rect(self, img: np.ndarray, x0: int, y0: int, x1: int, y1: int, color: Color, alpha: float) -> None:
        """Mezcla translucida de un color solo sobre el ROI (sin copiar el fotograma entero)."""
        x0, y0, x1, y1 = self._clip(img, x0, y0, x1, y1)
        if x1 <= x0 or y1 <= y0:
            return
        roi = img[y0:y1, x0:x1]
        overlay = np.full_like(roi, color)
        cv2.addWeighted(overlay, alpha, roi, 1.0 - alpha, 0.0, dst=roi)

    def _text(self, img: np.ndarray, text: str, center: Tuple[int, int], scale: float, color: Color = WHITE,
              thickness: int = 2, anchor: str = "center") -> Tuple[int, int]:
        """Texto con contorno oscuro para que se lea sobre cualquier fondo. Devuelve (ancho, alto)."""
        th = max(1, int(round(thickness * self._k)))
        sc = scale * self._k
        (tw, tht), base = cv2.getTextSize(text, _FONT, sc, th)
        x, y = center
        if anchor == "center":
            x -= tw // 2
        elif anchor == "right":
            x -= tw
        y += tht // 2
        cv2.putText(img, text, (x, y), _FONT, sc, BLACK, th + max(2, th), cv2.LINE_AA)
        cv2.putText(img, text, (x, y), _FONT, sc, color, th, cv2.LINE_AA)
        return tw, tht + base

    # ------------------------------------------------------------------ bloques

    def _draw_top_bar(self, img: np.ndarray, fps: float, accent: Color) -> None:
        h, w = img.shape[:2]
        bar = self._s(54)
        self._blend_rect(img, 0, 0, w, bar, (20, 20, 20), 0.55)
        cv2.line(img, (0, bar), (w, bar), accent, self._s(3))
        self._text(img, "WILDWING | CONTROL DE SEGURIDAD", (self._s(20), bar // 2), 0.85, WHITE, 2, "left")
        self._text(img, "%d FPS" % int(round(fps)), (w - self._s(20), bar // 2), 0.8, (200, 200, 200), 2, "right")

    def _draw_calibration(self, img: np.ndarray, view: SecurityView) -> None:
        h, w = img.shape[:2]
        box = view.calib_box
        if box is None:
            self._blend_rect(img, 0, 0, w, h, (0, 0, 0), 0.35)
            return
        bx, by, bw, bh = box
        # Oscurecer todo menos el recuadro (cuatro bandas alrededor)
        dark, a = (0, 0, 0), 0.45
        self._blend_rect(img, 0, 0, w, by, dark, a)
        self._blend_rect(img, 0, by + bh, w, h, dark, a)
        self._blend_rect(img, 0, by, bx, by + bh, dark, a)
        self._blend_rect(img, bx + bw, by, w, by + bh, dark, a)

        if view.calib_progress > 0:
            color = GREEN
        elif not view.calib_ok:
            color = RED
        else:
            color = WHITE
        # Esquinas marcadas
        t = self._s(5)
        L = max(self._s(24), int(min(bw, bh) * 0.22))
        for cx, cy, dx, dy in ((bx, by, 1, 1), (bx + bw, by, -1, 1), (bx, by + bh, 1, -1), (bx + bw, by + bh, -1, -1)):
            cv2.line(img, (cx, cy), (cx + dx * L, cy), color, t, cv2.LINE_AA)
            cv2.line(img, (cx, cy), (cx, cy + dy * L), color, t, cv2.LINE_AA)
        cv2.rectangle(img, (bx, by), (bx + bw, by + bh), color, max(1, t // 3), cv2.LINE_AA)

        # Barra de progreso bajo el recuadro
        p = float(np.clip(view.calib_progress, 0.0, 1.0))
        bar_h = self._s(14)
        y0 = min(h - bar_h - 1, by + bh + self._s(14))
        self._blend_rect(img, bx, y0, bx + bw, y0 + bar_h, (30, 30, 30), 0.6)
        if p > 0:
            self._blend_rect(img, bx, y0, bx + int(bw * p), y0 + bar_h, GREEN, 0.9)
        cv2.rectangle(img, (bx, y0), (bx + bw, y0 + bar_h), WHITE, 1, cv2.LINE_AA)

        # Anillo de progreso en el centro del recuadro
        if p > 0:
            c = (bx + bw // 2, by + bh // 2)
            r = max(self._s(18), int(min(bw, bh) * 0.18))
            cv2.circle(img, c, r, (40, 40, 40), self._s(6), cv2.LINE_AA)
            cv2.ellipse(img, c, (r, r), -90, 0, 360 * p, GREEN, self._s(6), cv2.LINE_AA)

        if view.message:
            self._text(img, view.message, (w // 2, by - self._s(36) if by > self._s(110) else y0 + bar_h + self._s(40)),
                       1.0, color if color != WHITE else WHITE, 2)

    def _key_label(self, key: str) -> str:
        return key

    def _draw_keypad(self, img: np.ndarray, view: SecurityView) -> None:
        pressed_flash = view.pressed_key is not None and view.pressed_age < FLASH_SECONDS
        for key, rect in view.keypad_rects.items():
            x, y, kw, kh = rect
            if key == view.hover_key:
                base = KEY_HOVER
            elif key in ("C", "<"):
                base = KEY_ACTION
            else:
                base = KEY_COLOR
            alpha = KEY_ALPHA
            if pressed_flash and key == view.pressed_key:
                base, alpha = (255, 255, 255), 0.75 * (1.0 - view.pressed_age / FLASH_SECONDS) + 0.25
            elif key == view.hover_key:
                alpha = 0.55
            self._blend_rect(img, x, y, x + kw, y + kh, base, alpha)
            border = AMBER if key in ("C", "<") else WHITE
            cv2.rectangle(img, (x, y), (x + kw, y + kh), border, self._s(2), cv2.LINE_AA)
            scale = max(0.5, min(kw, kh) / (self._k * 52.0))
            self._text(img, self._key_label(key), (x + kw // 2, y + kh // 2), scale, WHITE, 3)

            if key == view.hover_key and view.hold_progress > 0:
                p = float(np.clip(view.hold_progress, 0.0, 1.0))
                c = (x + kw // 2, y + kh // 2)
                r = max(4, int(min(kw, kh) * 0.44))
                cv2.circle(img, c, r, (40, 40, 40), self._s(5), cv2.LINE_AA)
                cv2.ellipse(img, c, (r, r), -90, 0, 360 * p, GREEN if p >= 1.0 else AMBER, self._s(6), cv2.LINE_AA)

    def _draw_slots(self, img: np.ndarray, view: SecurityView, accent: Color) -> None:
        h, w = img.shape[:2]
        n = max(1, view.length)
        slot = self._s(46)
        gap = self._s(16)
        total = n * slot + (n - 1) * gap
        x0 = (w - total) // 2
        y0 = self._s(54) + self._s(16)
        self._blend_rect(img, x0 - self._s(14), y0 - self._s(8), x0 + total + self._s(14), y0 + slot + self._s(8),
                         (20, 20, 20), 0.5)
        for i in range(n):
            x = x0 + i * (slot + gap)
            filled = i < view.entered
            cv2.rectangle(img, (x, y0), (x + slot, y0 + slot), accent if filled else WHITE, self._s(3), cv2.LINE_AA)
            if filled:
                cv2.circle(img, (x + slot // 2, y0 + slot // 2), max(3, slot // 4), accent, -1, cv2.LINE_AA)

    def _draw_banner(self, img: np.ndarray, view: SecurityView, accent: Color) -> None:
        if view.state == CALIB:
            return      # el mensaje de calibracion ya va junto al recuadro
        h, w = img.shape[:2]
        if view.state == DENIED:
            text = "CLAVE INCORRECTA - VUELVES AL INICIO"
        elif view.state == GRANTED:
            text = "ACCESO CONCEDIDO"
        else:
            text = view.message
        if not text:
            return
        y = self._s(54) + self._s(16) + self._s(46) + self._s(48)
        tw, tht = self._text(img, text, (w // 2, y), 0.9, accent if view.state in (DENIED, GRANTED) else WHITE, 2)
        # Subrayado de color del estado
        cv2.line(img, ((w - tw) // 2, y + tht), ((w + tw) // 2, y + tht), accent, self._s(3), cv2.LINE_AA)

    def _draw_pointer(self, img: np.ndarray, view: SecurityView) -> None:
        if view.pointer is None:
            return
        px, py = int(view.pointer[0]), int(view.pointer[1])
        r = self._s(14)
        color = tuple(int(c) for c in view.pointer_color_bgr)
        cv2.circle(img, (px, py), r + self._s(4), BLACK, -1, cv2.LINE_AA)
        cv2.circle(img, (px, py), r + self._s(2), WHITE, -1, cv2.LINE_AA)
        cv2.circle(img, (px, py), r, color, -1, cv2.LINE_AA)
        arm = r + self._s(12)
        for col, th in ((BLACK, self._s(4)), (WHITE, self._s(2))):
            cv2.line(img, (px - arm, py), (px + arm, py), col, th, cv2.LINE_AA)
            cv2.line(img, (px, py - arm), (px, py + arm), col, th, cv2.LINE_AA)

    def _draw_mask(self, img: np.ndarray, view: SecurityView) -> None:
        if view.mask is None:
            return
        h, w = img.shape[:2]
        mw = max(40, w // 5)
        mh = max(30, int(mw * 0.75))
        margin = self._s(14)
        x0, y0 = margin, h - margin - mh - (self._s(34) if view.shortcuts else 0)
        if x0 + mw > w or y0 < 0:
            return
        m = view.mask
        if m.ndim == 3:
            m = cv2.cvtColor(m, cv2.COLOR_BGR2GRAY)
        thumb = cv2.resize(m, (mw, mh), interpolation=cv2.INTER_NEAREST)
        img[y0:y0 + mh, x0:x0 + mw] = cv2.cvtColor(thumb, cv2.COLOR_GRAY2BGR)
        cv2.rectangle(img, (x0, y0), (x0 + mw, y0 + mh), WHITE, 1, cv2.LINE_AA)
        self._text(img, "MASCARA COLOR", (x0 + 4, y0 - self._s(12)), 0.5, WHITE, 1, "left")

    def _draw_footer(self, img: np.ndarray, view: SecurityView) -> None:
        if not view.shortcuts:
            return
        h, w = img.shape[:2]
        fh = self._s(34)
        self._blend_rect(img, 0, h - fh, w, h, (20, 20, 20), 0.55)
        self._text(img, view.shortcuts, (w // 2, h - fh // 2), 0.6, (230, 230, 230), 1)
