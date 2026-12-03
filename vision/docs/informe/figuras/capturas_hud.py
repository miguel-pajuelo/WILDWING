"""
Figura del informe: capturas de la salida de vídeo (HUD) tomadas del vídeo de la demo (1920x1080).

Uso (desde vision/):
    python docs/informe/figuras/capturas_hud.py RUTA_VIDEO_DEMO.mp4
    python docs/informe/figuras/capturas_hud.py captura_50s.png captura_75s.png   # fotogramas sueltos
"""

import os
import sys

import cv2
import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt

OUT = os.path.join(os.path.dirname(__file__), "capturas_hud.png")

SHOTS = [
    # (segundo, recorte x, y, ancho, alto, título)
    (50.0, (593, 158, 721, 406), "Seguridad: pulsando la tecla 1 (anillo de progreso,\npuntero, máscara de color y FPS)"),
    (75.0, (0, 0, 1920, 1080), "Vuelo: vista previa de la cámara con esqueleto,\ncaja del tracker y gesto detectado (arriba a la derecha)"),
]


def read_shot(sources, i, t):
    """Fotograma i: del vídeo (un único argumento) o de la imagen i-ésima (un PNG por captura)."""
    if len(sources) == 1:
        cap = cv2.VideoCapture(sources[0])
        cap.set(cv2.CAP_PROP_POS_FRAMES, int(round(t * cap.get(cv2.CAP_PROP_FPS))))
        ok, im = cap.read()
    else:
        im = cv2.imread(sources[i])
        ok = im is not None
    if not ok:
        raise SystemExit(f"No se pudo leer la captura {i + 1} ({t} s)")
    return im


def main(sources):
    fig, axes = plt.subplots(1, 2, figsize=(12, 3.6), gridspec_kw={"wspace": 0.04})
    for i, (ax, (t, (x, y, w, h), title)) in enumerate(zip(axes, SHOTS)):
        im = read_shot(sources, i, t)
        ax.imshow(cv2.cvtColor(im[y:y + h, x:x + w], cv2.COLOR_BGR2RGB))
        ax.set_title(title, fontsize=10)
        ax.axis("off")
    fig.savefig(OUT, dpi=200, bbox_inches="tight")
    print("Figura guardada en", OUT)


if __name__ == "__main__":
    if len(sys.argv) not in (2, 1 + len(SHOTS)):
        raise SystemExit(__doc__)
    main(sys.argv[1:])
