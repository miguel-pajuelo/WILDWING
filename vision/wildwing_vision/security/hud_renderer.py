"""
WILDWING - Renderizador del HUD de Seguridad por Cuadrantes Tácticos
Diseño de interfaz gráfica interactiva de grado aeroespacial / militar:
- 4 paneles holográficos de cuadrantes tácticos con respuesta en tiempo real.
- Retícula de puntería cibernética sobre el centroide de la mano (cv2.moments).
- Barras de progreso circulares/lineales de confirmación de dígito.
- Cuatro casillas del código PIN con animaciones de estado.
- Miniatura Picture-in-Picture (PiP) de la máscara de movimiento y métricas de FPS.
"""

from typing import Tuple
import cv2
import numpy as np

from .. import config
from .hand_detector import HandDetectionResult
from .security_fsm import SecuritySequenceDecoder, SecurityState


class SecurityHudRenderer:
    """Renderiza todas las capas visuales del sistema de seguridad por cuadrantes."""

    # Paleta de colores táctica BGR
    COLOR_BG_DARK = (20, 20, 25)
    COLOR_PRIMARY = (235, 145, 0)      # Azul cian / acento
    COLOR_CYAN = (255, 220, 0)         # Cian brillante
    COLOR_ACCENT = (0, 215, 255)       # Dorado / ámbar de activación
    COLOR_SUCCESS = (50, 220, 50)      # Verde esmeralda de confirmación
    COLOR_DANGER = (50, 50, 235)       # Rojo intenso de error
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
        """Renderiza todas las capas del HUD sobre una copia del fotograma sin mutar el original."""
        canvas = frame.copy()
        h, w = canvas.shape[:2]
        is_classical = "clas" in detection.mode.lower() or "cuad" in detection.mode.lower()

        # 1. Si es modo clásico, dibujar los 4 cuadrantes tácticos holográficos
        if is_classical:
            self._draw_quadrants(canvas, detection, decoder)

        # 2. Retícula táctica sobre el centroide de la mano detectado con cv2.moments
        if detection.center is not None:
            self._draw_target_reticle(canvas, detection.center)

        # 3. Barra superior con metadatos, modo activo y FPS incrustados
        self._draw_top_bar(canvas, detection.mode, fps, w)

        # 4. Panel central superior con las 4 casillas del PIN
        self._draw_pin_slots(canvas, decoder, w)

        # 5. Notificación de estado (Bloqueado, Confirmando, Acceso Concedido o Error)
        self._draw_status_banner(canvas, decoder, detection, w)

        # 6. Miniatura Picture-in-Picture (PiP) de la máscara de movimiento/fondo
        if config.SHOW_MASK_PIP and is_classical and detection.skin_mask is not None:
            self._draw_mask_pip(canvas, detection.skin_mask, h, w)

        # 7. Barra inferior con controles y atajos de teclado
        self._draw_footer_shortcuts(canvas, h, w)

        return canvas

    def _draw_quadrants(
        self,
        frame: np.ndarray,
        detection: HandDetectionResult,
        decoder: SecuritySequenceDecoder
    ):
        """Dibuja los 4 cuadrantes interactivos en pantalla con respuesta dinámica."""
        active_q = detection.active_quadrant
        progress = decoder.hold_progress

        for q_id, q_data in config.QUADRANTS.items():
            qx, qy, qw, qh = q_data["rect"]
            is_active = (active_q == q_id)
            ratio = 0.0
            if detection.quadrant_ratios and q_id in detection.quadrant_ratios:
                ratio = detection.quadrant_ratios[q_id]

            # Fondo translúcido del panel
            overlay = frame.copy()
            if is_active:
                bg_color = (15, 60, 75) if progress < 1.0 else (15, 80, 20)
                alpha = 0.40
                border_color = self.COLOR_SUCCESS if progress >= 1.0 else self.COLOR_ACCENT
                thick = 3
            else:
                bg_color = (20, 25, 30)
                alpha = 0.20
                border_color = (80, 110, 120)
                thick = 1

            cv2.rectangle(overlay, (qx, qy), (qx + qw, qy + qh), bg_color, -1)
            cv2.addWeighted(overlay, alpha, frame, 1.0 - alpha, 0, frame)

            # Marco y esquinas reforzadas estilo holograma
            cv2.rectangle(frame, (qx, qy), (qx + qw, qy + qh), border_color, thick)
            k = 32
            k_color = border_color if is_active else (0, 220, 255)
            k_thick = 3 if is_active else 2
            cv2.line(frame, (qx, qy), (qx + k, qy), k_color, k_thick)
            cv2.line(frame, (qx, qy), (qx, qy + k), k_color, k_thick)
            cv2.line(frame, (qx + qw, qy), (qx + qw - k, qy), k_color, k_thick)
            cv2.line(frame, (qx + qw, qy), (qx + qw, qy + k), k_color, k_thick)
            cv2.line(frame, (qx, qy + qh), (qx + k, qy + qh), k_color, k_thick)
            cv2.line(frame, (qx, qy + qh), (qx, qy + qh - k), k_color, k_thick)
            cv2.line(frame, (qx + qw, qy + qh), (qx + qw - k, qy + qh), k_color, k_thick)
            cv2.line(frame, (qx + qw, qy + qh), (qx + qw, qy + qh - k), k_color, k_thick)

            # Número gigante del cuadrante en el centro
            num_str = str(q_id)
            num_color = self.COLOR_SUCCESS if (is_active and progress >= 1.0) else (self.COLOR_ACCENT if is_active else (180, 210, 220))
            (nw, nh), _ = cv2.getTextSize(num_str, self.font, 2.8, 5)
            num_x = qx + (qw - nw) // 2
            num_y = qy + (qh + nh) // 2 - 10
            cv2.putText(frame, num_str, (num_x, num_y), self.font, 2.8, num_color, 5, cv2.LINE_AA)

            # Título de posición (ARRIBA - IZQ, etc.)
            title = q_data["name"]
            cv2.putText(frame, title, (qx + 14, qy + 26), self.font, 0.48, k_color, 1, cv2.LINE_AA)

            # Barra de progreso de confirmación si este cuadrante está activo
            if is_active:
                bar_x = qx + 18
                bar_y = qy + qh - 32
                bar_w = qw - 36
                bar_h = 14

                # Fondo de la barra
                cv2.rectangle(frame, (bar_x, bar_y), (bar_x + bar_w, bar_y + bar_h), (25, 25, 30), -1)
                fill_w = int(bar_w * progress)
                fill_col = self.COLOR_SUCCESS if progress >= 1.0 else self.COLOR_ACCENT
                if fill_w > 0:
                    cv2.rectangle(frame, (bar_x, bar_y), (bar_x + fill_w, bar_y + bar_h), fill_col, -1)
                cv2.rectangle(frame, (bar_x, bar_y), (bar_x + bar_w, bar_y + bar_h), (100, 100, 110), 1)

                prog_txt = f"CONFIRMANDO: {int(progress * 100)}%"
                cv2.putText(frame, prog_txt, (bar_x, bar_y - 8), self.font, 0.40, fill_col, 1, cv2.LINE_AA)
            else:
                # Indicador tenue de presencia
                pct = int(min(1.0, ratio / config.QUADRANT_ACTIVATION_THRESHOLD) * 100)
                hint = f"Sensor: {pct}%"
                cv2.putText(frame, hint, (qx + 14, qy + qh - 14), self.font, 0.38, (120, 135, 140), 1, cv2.LINE_AA)

    def _draw_target_reticle(self, frame: np.ndarray, center: Tuple[int, int]):
        """Dibuja una retícula de seguimiento cibernética sobre el centroide."""
        cx, cy = center
        r = 22
        col = (0, 235, 255)
        cv2.circle(frame, (cx, cy), r, col, 2, cv2.LINE_AA)
        cv2.circle(frame, (cx, cy), 4, (0, 255, 0), -1, cv2.LINE_AA)
        # Líneas de mira en cruz
        cv2.line(frame, (cx - r - 8, cy), (cx - r + 4, cy), col, 2)
        cv2.line(frame, (cx + r - 4, cy), (cx + r + 8, cy), col, 2)
        cv2.line(frame, (cx, cy - r - 8), (cx, cy - r + 4), col, 2)
        cv2.line(frame, (cx, cy + r - 4), (cx, cy + r + 8), col, 2)
        cv2.putText(frame, "MANO", (cx + r + 6, cy + 5), self.font, 0.40, col, 1, cv2.LINE_AA)

    def _draw_top_bar(self, frame: np.ndarray, mode: str, fps: float, w: int):
        """Barra superior translúcida con metadatos y tasa de refresco (FPS)."""
        overlay = frame.copy()
        cv2.rectangle(overlay, (0, 0), (w, 52), self.COLOR_BG_DARK, -1)
        cv2.addWeighted(overlay, 0.80, frame, 0.20, 0, frame)

        cv2.putText(frame, "WILDWING", (20, 35), self.font, 0.85, (0, 230, 255), 2, cv2.LINE_AA)
        cv2.putText(frame, "|  FASE DE SEGURIDAD (PIN CUADRANTES)", (180, 35), self.font, 0.58, self.COLOR_TEXT, 2, cv2.LINE_AA)

        is_mp = "mediapipe" in mode.lower()
        mode_text = f"DETECTOR: {'MEDIAPIPE' if is_mp else 'CLASICO CUADRANTES'}"
        mode_col = (255, 200, 50) if is_mp else (50, 255, 200)
        cv2.putText(frame, mode_text, (w - 470, 35), self.font, 0.55, mode_col, 2, cv2.LINE_AA)

        fps_text = f"FPS: {fps:04.1f}"
        cv2.putText(frame, fps_text, (w - 130, 35), self.font, 0.65, (0, 255, 128), 2, cv2.LINE_AA)

    def _draw_pin_slots(self, frame: np.ndarray, decoder: SecuritySequenceDecoder, w: int):
        """Renderiza las 4 casillas interactivas del código PIN en la zona superior central."""
        num_slots = decoder.pin_length
        slot_w, slot_h = 70, 70
        spacing = 16
        total_w = (num_slots * slot_w) + ((num_slots - 1) * spacing)
        start_x = (w - total_w) // 2
        y = 66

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
                bg_color = (40, 45, 60)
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

    def _draw_status_banner(
        self,
        frame: np.ndarray,
        decoder: SecuritySequenceDecoder,
        detection: HandDetectionResult,
        w: int
    ):
        """Muestra una franja táctica con el estado de la autenticación e instrucciones."""
        y = 156
        state = decoder.state

        if state == SecurityState.ACCESS_GRANTED:
            banner_text = "ACCESO PERMITIDO - CLAVE CORRECTA"
            color = self.COLOR_SUCCESS
        elif state == SecurityState.ACCESS_DENIED:
            banner_text = "CLAVE INCORRECTA - REINICIANDO BUFFER"
            color = self.COLOR_DANGER
        elif state == SecurityState.DIGIT_HOLDING and detection.active_quadrant is not None:
            banner_text = f"MANTEN LA MANO EN EL CUADRANTE [ {detection.active_quadrant} ]"
            color = self.COLOR_ACCENT
        else:
            current_digit_idx = len(decoder.entered_pin) + 1
            banner_text = f"INTRODUCE EL DIGITO {current_digit_idx} DE {decoder.pin_length} (MUEVE LA MANO A UN CUADRANTE)"
            color = (0, 210, 255)

        (tw, th), _ = cv2.getTextSize(banner_text, self.font, 0.58, 2)
        x = (w - tw) // 2

        overlay = frame.copy()
        cv2.rectangle(overlay, (x - 14, y - th - 8), (x + tw + 14, y + 8), self.COLOR_BG_DARK, -1)
        cv2.addWeighted(overlay, 0.75, frame, 0.25, 0, frame)
        cv2.rectangle(frame, (x - 14, y - th - 8), (x + tw + 14, y + 8), color, 1)
        cv2.putText(frame, banner_text, (x, y), self.font, 0.58, color, 2, cv2.LINE_AA)

    def _draw_mask_pip(self, frame: np.ndarray, mask: np.ndarray, h: int, w: int):
        """Muestra una miniatura (PiP) de la máscara de movimiento y fondo en la parte inferior central."""
        pip_w, pip_h = 160, 90
        pip_x = (w - pip_w) // 2
        pip_y = h - pip_h - 45

        resized_mask = cv2.resize(mask, (pip_w, pip_h))
        color_mask = cv2.cvtColor(resized_mask, cv2.COLOR_GRAY2BGR)

        frame[pip_y:pip_y+pip_h, pip_x:pip_x+pip_w] = color_mask
        cv2.rectangle(frame, (pip_x, pip_y), (pip_x + pip_w, pip_y + pip_h), (0, 230, 255), 1)
        cv2.putText(frame, "SENSOR MOVIMIENTO", (pip_x + 5, pip_y - 6), self.font, 0.38, (0, 230, 255), 1, cv2.LINE_AA)

    def _draw_footer_shortcuts(self, frame: np.ndarray, h: int, w: int):
        """Barra de atajos y controles en la parte inferior."""
        shortcuts = "[R] Reset PIN   |   [B] Recalibrar Fondo   |   [M] Alternar MediaPipe   |   [C] Cambiar Camara   |   [Q] Salir"
        (tw, th), _ = cv2.getTextSize(shortcuts, self.font, 0.42, 1)
        x = (w - tw) // 2

        overlay = frame.copy()
        cv2.rectangle(overlay, (0, h - 35), (w, h), self.COLOR_BG_DARK, -1)
        cv2.addWeighted(overlay, 0.75, frame, 0.25, 0, frame)

        cv2.putText(frame, shortcuts, (x, h - 12), self.font, 0.42, self.COLOR_MUTED, 1, cv2.LINE_AA)
