"""
WILDWING - Renderizador del HUD (Heads-Up Display) en Tiempo Real
Genera una interfaz gráfica moderna superpuesta sobre el stream de OpenCV con
retroalimentación visual de los dígitos, progreso de confirmación, Bounding Box,
círculo de la palma, puntas de dedos, Picture-in-Picture (PiP) de la máscara y FPS.
"""

from typing import Tuple
import cv2
import numpy as np

from .. import config
from .hand_detector import HandDetectionResult
from .security_fsm import SecuritySequenceDecoder, SecurityState


class SecurityHudRenderer:
    """Clase encargada de dibujar todos los elementos visuales del sistema de seguridad."""

    # Paleta de colores BGR
    COLOR_BG_DARK = (20, 20, 25)
    COLOR_PRIMARY = (235, 145, 0)      # Azul cian / acento
    COLOR_ACCENT = (0, 215, 255)       # Amarillo / dorado
    COLOR_SUCCESS = (50, 205, 50)      # Verde esmeralda
    COLOR_DANGER = (50, 50, 235)       # Rojo intenso
    COLOR_TEXT = (245, 245, 245)       # Blanco roto
    COLOR_MUTED = (140, 140, 140)      # Gris neutro

    def __init__(self):
        self.font = cv2.FONT_HERSHEY_SIMPLEX

    def draw(
        self,
        frame: np.ndarray,
        detection: HandDetectionResult,
        decoder: SecuritySequenceDecoder,
        fps: float
    ) -> np.ndarray:
        """Renderiza todas las capas del HUD sobre el fotograma."""
        h, w = frame.shape[:2]
        is_classical = "clas" in detection.mode.lower()

        # 1. En modo clásico con ROI, dibujar el marco táctico de detección
        if is_classical and detection.roi_rect is not None:
            self._draw_classical_roi(frame, detection.roi_rect)

        # 2. Dibujar anotaciones sobre la mano detectada (Bounding Box, esqueleto/contorno)
        self._draw_hand_overlays(frame, detection)

        # 3. Barra superior translúcida con metadatos y FPS
        self._draw_top_bar(frame, detection.mode, fps, w)

        # 4. Panel de dígitos del PIN (las 4 casillas de la clave)
        self._draw_pin_slots(frame, decoder, w)

        # 5. Estado de seguridad (Bloqueado, Acceso concedido o Error)
        self._draw_status_banner(frame, decoder.state, w, h)

        # 6. Barra de progreso de estabilización del gesto
        if decoder.state in (SecurityState.LOCKED, SecurityState.DIGIT_HOLDING):
            self._draw_gesture_feedback(frame, detection, decoder, h, w)

        # 7. Si es visión clásica, mostrar miniatura Picture-in-Picture (PiP) de la máscara
        if config.SHOW_MASK_PIP and is_classical and detection.skin_mask is not None:
            self._draw_mask_pip(frame, detection.skin_mask, h, w)

        # 8. Barra inferior con controles y atajos de teclado
        self._draw_footer_shortcuts(frame, h, w)

        return frame

    def _draw_classical_roi(self, frame: np.ndarray, roi_rect: Tuple[int, int, int, int]):
        """Dibuja el marco táctico de la zona de interacción de visión clásica."""
        rx, ry, rw, rh = roi_rect
        color = (0, 230, 255)

        # Marco con esquinas reforzadas de alta visibilidad
        cv2.rectangle(frame, (rx, ry), (rx + rw, ry + rh), (45, 65, 45), 1)
        k = 35
        thick = 3
        cv2.line(frame, (rx, ry), (rx + k, ry), color, thick)
        cv2.line(frame, (rx, ry), (rx, ry + k), color, thick)
        cv2.line(frame, (rx + rw, ry), (rx + rw - k, ry), color, thick)
        cv2.line(frame, (rx + rw, ry), (rx + rw, ry + k), color, thick)
        cv2.line(frame, (rx, ry + rh), (rx + k, ry + rh), color, thick)
        cv2.line(frame, (rx, ry + rh), (rx, ry + rh - k), color, thick)
        cv2.line(frame, (rx + rw, ry + rh), (rx + rw - k, ry + rh), color, thick)
        cv2.line(frame, (rx + rw, ry + rh), (rx + rw, ry + rh - k), color, thick)

        label = "[ ZONA CLASICA: COLOCA AQUI LA MANO ]"
        cv2.putText(frame, label, (rx + 8, ry - 12), self.font, 0.48, color, 1, cv2.LINE_AA)

        side_hint = "(Pulsa [T] para alternar lado Izq/Der)"
        cv2.putText(frame, side_hint, (rx + 8, ry + rh + 20), self.font, 0.38, self.COLOR_MUTED, 1, cv2.LINE_AA)

    def _draw_top_bar(self, frame: np.ndarray, mode: str, fps: float, w: int):
        """Dibuja la barra de información superior con título, modo y FPS."""
        overlay = frame.copy()
        cv2.rectangle(overlay, (0, 0), (w, 52), self.COLOR_BG_DARK, -1)
        cv2.addWeighted(overlay, 0.75, frame, 0.25, 0, frame)

        cv2.putText(frame, "WILDWING", (20, 34), self.font, 0.85, (0, 230, 255), 2, cv2.LINE_AA)
        cv2.putText(frame, "|  FASE DE SEGURIDAD", (180, 34), self.font, 0.65, self.COLOR_TEXT, 2, cv2.LINE_AA)

        is_mp = "mediapipe" in mode.lower()
        mode_text = f"DETECTOR: {'MEDIAPIPE' if is_mp else 'CLASICO HSV'}"
        mode_color = (255, 200, 50) if is_mp else (50, 255, 200)
        cv2.putText(frame, mode_text, (w - 410, 34), self.font, 0.55, mode_color, 2, cv2.LINE_AA)

        fps_text = f"FPS: {fps:04.1f}"
        cv2.putText(frame, fps_text, (w - 130, 34), self.font, 0.65, (0, 255, 128), 2, cv2.LINE_AA)

    def _draw_pin_slots(self, frame: np.ndarray, decoder: SecuritySequenceDecoder, w: int):
        """Renderiza las 4 casillas interactivas del código PIN."""
        num_slots = decoder.pin_length
        slot_w, slot_h = 75, 75
        spacing = 18
        total_w = (num_slots * slot_w) + ((num_slots - 1) * spacing)
        start_x = (w - total_w) // 2
        y = 68

        for i in range(num_slots):
            sx = start_x + i * (slot_w + spacing)
            is_filled = i < len(decoder.entered_pin)

            if decoder.state == SecurityState.ACCESS_GRANTED:
                border_color = self.COLOR_SUCCESS
                bg_color = (25, 60, 25)
            elif decoder.state == SecurityState.ACCESS_DENIED:
                border_color = self.COLOR_DANGER
                bg_color = (25, 25, 60)
            elif is_filled:
                border_color = (0, 230, 255)
                bg_color = (40, 40, 55)
            else:
                border_color = self.COLOR_MUTED
                bg_color = (25, 25, 30)

            cv2.rectangle(frame, (sx, y), (sx + slot_w, y + slot_h), bg_color, -1)
            cv2.rectangle(frame, (sx, y), (sx + slot_w, y + slot_h), border_color, 2)

            if is_filled:
                val = str(decoder.entered_pin[i])
                (tw, th), _ = cv2.getTextSize(val, self.font, 1.2, 3)
                tx = sx + (slot_w - tw) // 2
                ty = y + (slot_h + th) // 2
                cv2.putText(frame, val, (tx, ty), self.font, 1.2, self.COLOR_TEXT, 3, cv2.LINE_AA)
            else:
                cv2.circle(frame, (sx + slot_w // 2, y + slot_h // 2), 6, self.COLOR_MUTED, -1)

    def _draw_status_banner(self, frame: np.ndarray, state: SecurityState, w: int, h: int):
        """Muestra una franja de notificación con el estado del sistema."""
        y = 162
        if state == SecurityState.ACCESS_GRANTED:
            banner_text = "ACCESO PERMITIDO - CLAVE CORRECTA"
            color = self.COLOR_SUCCESS
        elif state == SecurityState.ACCESS_DENIED:
            banner_text = "CLAVE INCORRECTA - REINICIANDO BUFFER"
            color = self.COLOR_DANGER
        elif state == SecurityState.DIGIT_HOLDING:
            banner_text = "REGISTRANDO DIGITO... MANTEN LA MANO FIJA"
            color = self.COLOR_ACCENT
        else:
            banner_text = "SISTEMA BLOQUEADO - MUESTRA DEDOS (0 A 5)"
            color = (0, 180, 255)

        (tw, th), _ = cv2.getTextSize(banner_text, self.font, 0.65, 2)
        x = (w - tw) // 2

        overlay = frame.copy()
        cv2.rectangle(overlay, (x - 14, y - th - 8), (x + tw + 14, y + 8), self.COLOR_BG_DARK, -1)
        cv2.addWeighted(overlay, 0.7, frame, 0.3, 0, frame)
        cv2.rectangle(frame, (x - 14, y - th - 8), (x + tw + 14, y + 8), color, 1)
        cv2.putText(frame, banner_text, (x, y), self.font, 0.65, color, 2, cv2.LINE_AA)

    def _draw_gesture_feedback(
        self,
        frame: np.ndarray,
        detection: HandDetectionResult,
        decoder: SecuritySequenceDecoder,
        h: int,
        w: int
    ):
        """Dibuja la barra de progreso de confirmación de dígito."""
        bar_w = 420
        bar_h = 16
        bx = (w - bar_w) // 2
        by = h - 90

        progress = decoder.hold_progress

        cv2.rectangle(frame, (bx - 2, by - 2), (bx + bar_w + 2, by + bar_h + 2), (40, 40, 45), -1)

        fill_w = int(bar_w * progress)
        fill_color = self.COLOR_SUCCESS if progress >= 1.0 else (0, 215, 255)
        if fill_w > 0:
            cv2.rectangle(frame, (bx, by), (bx + fill_w, by + bar_h), fill_color, -1)

        cv2.rectangle(frame, (bx - 2, by - 2), (bx + bar_w + 2, by + bar_h + 2), self.COLOR_MUTED, 1)

        if decoder.candidate_digit is not None and decoder.candidate_digit >= 0:
            prompt = f"Digito detectado: [ {decoder.candidate_digit} ]  -  Confirmando: {int(progress * 100)}%"
            pcolor = (0, 240, 255)
        else:
            prompt = "Coloca tu mano mostrando un numero (0 a 5 dedos)"
            pcolor = self.COLOR_MUTED

        (tw, th), _ = cv2.getTextSize(prompt, self.font, 0.55, 1)
        cv2.putText(frame, prompt, ((w - tw) // 2, by - 12), self.font, 0.55, pcolor, 1, cv2.LINE_AA)

    def _draw_hand_overlays(self, frame: np.ndarray, detection: HandDetectionResult):
        """Superpone las anotaciones geométricas sobre la mano."""
        if detection.bbox is None:
            return

        x, y, bw, bh = detection.bbox

        # 1. Bounding Box dinámico
        cv2.rectangle(frame, (x, y), (x + bw, y + bh), (0, 220, 255), 1)
        corner_len = min(20, max(8, bw // 4), max(8, bh // 4))
        cv2.line(frame, (x, y), (x + corner_len, y), (0, 255, 255), 3)
        cv2.line(frame, (x, y), (x, y + corner_len), (0, 255, 255), 3)
        cv2.line(frame, (x + bw, y), (x + bw - corner_len, y), (0, 255, 255), 3)
        cv2.line(frame, (x + bw, y), (x + bw, y + corner_len), (0, 255, 255), 3)
        cv2.line(frame, (x, y + bh), (x + corner_len, y + bh), (0, 255, 255), 3)
        cv2.line(frame, (x, y + bh), (x, y + bh - corner_len), (0, 255, 255), 3)
        cv2.line(frame, (x + bw, y + bh), (x + bw - corner_len, y + bh), (0, 255, 255), 3)
        cv2.line(frame, (x + bw, y + bh), (x + bw, y + bh - corner_len), (0, 255, 255), 3)

        if detection.fingers >= 0:
            badge = f"Dedos: {detection.fingers}"
            cv2.rectangle(frame, (x, y - 26), (x + 110, y), (0, 220, 255), -1)
            cv2.putText(frame, badge, (x + 6, y - 7), self.font, 0.55, (10, 10, 15), 2, cv2.LINE_AA)

        # 2. Si es Visión Clásica:
        # Dibujar Círculo de la Palma (Distance Transform)
        if detection.palm_circle is not None:
            (pcx, pcy), pradius = detection.palm_circle
            cv2.circle(frame, (pcx, pcy), pradius, (0, 255, 200), 2)
            cv2.circle(frame, (pcx, pcy), 4, (0, 255, 200), -1)

        # Dibujar Puntas de Dedos extendidas identificadas
        if detection.finger_tips is not None:
            for tx, ty in detection.finger_tips:
                cv2.circle(frame, (tx, ty), 7, (0, 215, 255), -1)
                cv2.circle(frame, (tx, ty), 10, (255, 255, 255), 1)

        # Dibujar Contorno y Convex Hull
        if detection.contour is not None:
            cv2.drawContours(frame, [detection.contour], -1, (100, 220, 100), 1)

        if detection.hull_points is not None:
            cv2.drawContours(frame, [detection.hull_points], -1, (255, 0, 120), 1)

        if detection.defects_points is not None:
            for pt in detection.defects_points:
                cv2.circle(frame, pt, 5, (0, 0, 255), -1)

        # 3. Si es MediaPipe: dibujar esqueleto
        if detection.landmarks is not None:
            connections = [
                (0, 1), (1, 2), (2, 3), (3, 4),        # Pulgar
                (0, 5), (5, 6), (6, 7), (7, 8),        # Índice
                (0, 9), (9, 10), (10, 11), (11, 12),    # Corazón
                (0, 13), (13, 14), (14, 15), (15, 16), # Anular
                (0, 17), (17, 18), (18, 19), (19, 20), # Meñique
                (5, 9), (9, 13), (13, 17)              # Palma
            ]
            for p1_idx, p2_idx in connections:
                cv2.line(frame, detection.landmarks[p1_idx], detection.landmarks[p2_idx],
                         (0, 255, 150), 2, cv2.LINE_AA)

            for pt in detection.landmarks:
                cv2.circle(frame, pt, 4, (0, 150, 255), -1)

    def _draw_mask_pip(self, frame: np.ndarray, mask: np.ndarray, h: int, w: int):
        """Muestra una miniatura (PiP) de la máscara de piel binaria en la esquina inferior derecha."""
        pip_w, pip_h = 180, 135
        pip_x = w - pip_w - 20
        pip_y = h - pip_h - 45

        # Redimensionar la máscara binaria a 3 canales BGR
        resized_mask = cv2.resize(mask, (pip_w, pip_h))
        color_mask = cv2.cvtColor(resized_mask, cv2.COLOR_GRAY2BGR)

        # Marco y superposición
        frame[pip_y:pip_y+pip_h, pip_x:pip_x+pip_w] = color_mask
        cv2.rectangle(frame, (pip_x, pip_y), (pip_x + pip_w, pip_y + pip_h), (0, 230, 255), 2)
        cv2.putText(frame, "MASCARA PIEL (PIP)", (pip_x + 5, pip_y - 6), self.font, 0.42, (0, 230, 255), 1, cv2.LINE_AA)

    def _draw_footer_shortcuts(self, frame: np.ndarray, h: int, w: int):
        """Barra de atajos y ayuda en la parte inferior."""
        shortcuts = "[R] Reset PIN  |  [M] MediaPipe/Clasico  |  [T] Cambiar Lado ROI  |  [C] Camara  |  [Q] Salir"
        (tw, th), _ = cv2.getTextSize(shortcuts, self.font, 0.42, 1)
        x = (w - tw) // 2

        overlay = frame.copy()
        cv2.rectangle(overlay, (0, h - 35), (w, h), self.COLOR_BG_DARK, -1)
        cv2.addWeighted(overlay, 0.75, frame, 0.25, 0, frame)

        cv2.putText(frame, shortcuts, (x, h - 12), self.font, 0.42, self.COLOR_MUTED, 1, cv2.LINE_AA)
