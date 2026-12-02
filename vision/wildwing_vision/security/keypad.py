"""Teclado numérico virtual: geometría y detección de la tecla bajo el puntero."""

from typing import Dict, List, Optional, Tuple

from .. import config

Rect = Tuple[int, int, int, int]


class VirtualKeypad:
    """Rejilla de teclas centrada en un área de la imagen (fracciones de la imagen)."""

    def __init__(self, layout: List[List[str]] = config.KEYPAD_LAYOUT,
                 area: Tuple[float, float, float, float] = config.KEYPAD_AREA,
                 gap: float = config.KEYPAD_GAP,
                 sticky_margin: float = config.KEYPAD_STICKY_MARGIN,
                 max_aspect: float = config.KEYPAD_MAX_ASPECT):
        self.layout = [list(row) for row in layout]
        self.area = area
        self.gap = gap
        self.sticky_margin = sticky_margin
        self.max_aspect = max(1.0, max_aspect)
        self._cache: Dict[Tuple[int, int], Dict[str, Rect]] = {}

    def key_rects(self, width: int, height: int) -> Dict[str, Rect]:
        """Rectángulos (x, y, w, h) en píxeles de cada tecla, con hueco entre ellas."""
        cached = self._cache.get((width, height))
        if cached is not None:
            return cached
        ax, ay, aw, ah = config.frac_rect(self.area, width, height)
        rows = len(self.layout)
        cols = max(len(r) for r in self.layout)
        # Celdas lo más grandes posible dentro del área, sin pasar de max_aspect en ninguno de los dos sentidos
        cw, ch = aw / cols, ah / rows
        cw = min(cw, ch * self.max_aspect)
        ch = min(ch, cw * self.max_aspect)
        ox = ax + (aw - cw * cols) / 2.0
        oy = ay + (ah - ch * rows) / 2.0
        pad = min(cw, ch) * self.gap / 2.0
        rects: Dict[str, Rect] = {}
        for r, row in enumerate(self.layout):
            for c, key in enumerate(row):
                x0 = int(round(ox + c * cw + pad))
                y0 = int(round(oy + r * ch + pad))
                x1 = int(round(ox + (c + 1) * cw - pad))
                y1 = int(round(oy + (r + 1) * ch - pad))
                rects[key] = (x0, y0, x1 - x0, y1 - y0)
        self._cache[(width, height)] = rects
        return rects

    @staticmethod
    def _inside(point: Tuple[int, int], rect: Rect, margin: float = 0.0) -> bool:
        px, py = point
        x, y, w, h = rect
        return (x - margin <= px < x + w + margin) and (y - margin <= py < y + h + margin)

    def key_at(self, point: Optional[Tuple[int, int]], width: int, height: int,
               sticky: Optional[str] = None) -> Optional[str]:
        """Tecla bajo el punto (None en huecos o sin punto). La tecla `sticky` tiene prioridad
        con su rectángulo ampliado (histéresis ante el temblor en el borde)."""
        if point is None:
            return None
        rects = self.key_rects(width, height)
        if sticky in rects:
            rect = rects[sticky]
            if self._inside(point, rect, self.sticky_margin * min(rect[2], rect[3])):
                return sticky
        for key, rect in rects.items():
            if self._inside(point, rect):
                return key
        return None
