"""
Figura del informe: diagrama de bloques del sistema de visión de WILDWING.

Uso (desde vision/):  python docs/informe/figuras/diagrama_bloques.py
"""

import os

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.patches import FancyBboxPatch

OUT = os.path.join(os.path.dirname(__file__), "diagrama_bloques.png")

PURPLE, ORANGE, BLUE, GREEN, DARK = "#6b4ea0", "#b5651d", "#2e6aa8", "#2e7d3a", "#333333"
BG = {PURPLE: "#efe9f6", ORANGE: "#fcefe3", BLUE: "#e6eff9", GREEN: "#e8f4ea"}


def group(ax, x, y, w, h, color, title):
    ax.add_patch(FancyBboxPatch((x, y), w, h, boxstyle="round,pad=0,rounding_size=0.12",
                                fc=BG[color], ec="none", zorder=0))
    ax.text(x + 0.12, y + h - 0.12, title, color=color, fontsize=10.5, fontweight="bold", va="top")


def box(ax, cx, cy, w, h, text, color, bold=False):
    ax.add_patch(FancyBboxPatch((cx - w / 2, cy - h / 2), w, h, boxstyle="round,pad=0,rounding_size=0.08",
                                fc="white", ec=color, lw=1.8, zorder=2))
    ax.text(cx, cy, text, ha="center", va="center", fontsize=8.8, zorder=3,
            fontweight="bold" if bold else "normal", linespacing=1.25)
    return cx, cy, w, h


def arrow(ax, p, q):
    ax.annotate("", xy=q, xytext=p, zorder=4,
                arrowprops=dict(arrowstyle="-|>", color="#444444", lw=1.4, shrinkA=0, shrinkB=0))


def right(b):
    return b[0] + b[2] / 2, b[1]


def left(b):
    return b[0] - b[2] / 2, b[1]


def main():
    fig, ax = plt.subplots(figsize=(12, 7.6))
    ax.set_xlim(0, 12)
    ax.set_ylim(0, 7.6)
    ax.axis("off")

    # Calibración (fuera de línea)
    group(ax, 0.1, 6.05, 11.8, 1.45, PURPLE, "Calibración de la cámara (fuera de línea, run_calibration.py)")
    c1 = box(ax, 1.15, 6.6, 1.9, 0.72, "10 fotos del damero\n6×8 esquinas, 25 mm", PURPLE)
    c2 = box(ax, 3.95, 6.6, 2.9, 0.72, "findChessboardCorners\n+ cornerSubPix", PURPLE)
    c3 = box(ax, 7.2, 6.6, 2.9, 0.72, "Zhang + Levenberg-Marquardt;\nmodelo por validación cruzada", PURPLE)
    c4 = box(ax, 10.45, 6.6, 2.5, 0.72, "camera_intrinsics.json\nK, k1 · RMS 0,88 px", PURPLE)
    for a, b in ((c1, c2), (c2, c3), (c3, c4)):
        arrow(ax, right(a), left(b))

    # Entrada
    cam = box(ax, 0.8, 3.55, 1.35, 1.0, "Webcam\n1280×720\n30 FPS", DARK, bold=True)
    cap = box(ax, 2.5, 3.55, 1.6, 1.15, "Captura en un\nhilo (último\nfotograma)\n+ espejo", DARK)
    arrow(ax, right(cam), left(cap))

    # Seguridad (visión clásica)
    group(ax, 3.6, 4.15, 8.3, 1.7, ORANGE, "Sistema de seguridad (visión clásica, OpenCV)")
    s1 = box(ax, 5.0, 4.75, 2.35, 0.9, "Calibración del color\ndel puntero: histograma\nde H en un recuadro", ORANGE)
    s2 = box(ax, 7.6, 4.75, 2.5, 0.9, "Seguimiento: HSV inRange\n+ apertura/cierre\n+ contorno + momentos", ORANGE)
    s3 = box(ax, 9.85, 4.75, 1.75, 0.9, "Teclado 2×2 +\nFSM (0,7 s por\ntecla, 4 dígitos)", ORANGE)
    s4 = box(ax, 11.35, 4.75, 0.9, 0.9, "Clave\ncorrecta", ORANGE, bold=True)
    for a, b in ((s1, s2), (s2, s3), (s3, s4)):
        arrow(ax, right(a), left(b))

    # Sistema propuesto
    group(ax, 3.6, 2.0, 8.3, 1.95, BLUE, "Sistema propuesto: tracker y gestos")
    t1 = box(ax, 4.85, 2.75, 2.1, 0.95, "Tracker: MediaPipe\nPose (modelo ligero)\n15 puntos + caja", BLUE)
    t2 = box(ax, 7.1, 2.75, 2.0, 0.95, "Rasgos en anchuras\nde hombro + filtros\nexponenciales", BLUE)
    t3 = box(ax, 9.2, 2.75, 1.8, 0.95, "Gestos: freno,\npicado, aletazo,\ngiro, planeo", BLUE)
    t4 = box(ax, 11.2, 2.75, 1.2, 0.95, "UDP JSON\n:5005\n→ Unity", DARK, bold=True)
    for a, b in ((t1, t2), (t2, t3), (t3, t4)):
        arrow(ax, right(a), left(b))

    # Captura -> seguridad y -> tracker
    arrow(ax, (cap[0] + cap[2] / 2, cap[1] + 0.25), left(s1))
    arrow(ax, (cap[0] + cap[2] / 2, cap[1] - 0.25), left(t1))
    # Clave correcta -> activa el tracker
    ax.plot([11.35, 11.35, 4.85], [4.3, 3.6, 3.6], color="#444444", lw=1.4, zorder=4)
    arrow(ax, (4.85, 3.6), (4.85, 3.225))
    ax.text(8.2, 3.35, "clave correcta: activa el control", fontsize=8.5, style="italic", color="#333333")

    # Salida de vídeo
    group(ax, 3.6, 0.1, 8.3, 1.7, GREEN, "Salida de vídeo")
    v1 = box(ax, 5.5, 0.8, 3.35, 0.85, "HUD OpenCV: teclado, puntero, máscara,\nesqueleto, caja, gesto y FPS", GREEN)
    v2 = box(ax, 8.35, 0.8, 2.1, 0.85, "Vista previa JPEG\npor UDP :5006", GREEN)
    v3 = box(ax, 10.75, 0.8, 1.9, 0.85, "HUD de Unity\n(pantalla y VR)", GREEN)
    arrow(ax, right(v1), left(v2))
    arrow(ax, right(v2), left(v3))
    arrow(ax, (5.6, 2.275), (5.6, 0.8 + 0.425))

    fig.savefig(OUT, dpi=200, bbox_inches="tight", facecolor="white")
    print("Figura guardada en", OUT)


if __name__ == "__main__":
    main()
