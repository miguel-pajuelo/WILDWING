"""
Figura del informe: las fotos del damero usadas en la calibración, con las esquinas detectadas
(find_board_corners del paquete) y el error de reproyección de cada foto (camera_intrinsics.json).

Uso (desde vision/):
    python docs/informe/figuras/fotos_calibracion.py CARPETA_DE_LAS_FOTOS
"""

import json
import os
import sys

import cv2
import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt

HERE = os.path.dirname(os.path.abspath(__file__))
VISION = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
sys.path.insert(0, VISION)
from wildwing_vision.calibration.camera_calibration import find_board_corners  # noqa: E402

INTRINSICS = os.path.join(VISION, "calibration", "camera_intrinsics.json")
OUT = os.path.join(HERE, "fotos_calibracion.png")


def main(folder):
    calib = json.load(open(INTRINSICS, encoding="utf-8"))
    pattern = (calib["pattern_inner_corners"]["cols"], calib["pattern_inner_corners"]["rows"])
    views = calib["views"]

    fig, axes = plt.subplots(2, 5, figsize=(12, 3.1), gridspec_kw={"wspace": 0.03, "hspace": 0.22})
    for i, (ax, view) in enumerate(zip(axes.ravel(), views)):
        img = cv2.imread(os.path.join(folder, view["image"]))
        if img is None:
            raise SystemExit(f"No se encuentra {view['image']} en {folder}")
        corners = find_board_corners(cv2.cvtColor(img, cv2.COLOR_BGR2GRAY), pattern)
        if corners is not None:
            cv2.drawChessboardCorners(img, pattern, corners.reshape(-1, 1, 2), True)
        ax.imshow(cv2.cvtColor(img, cv2.COLOR_BGR2RGB))
        ax.set_title(f"Foto {i + 1}: {view['error_px']:.2f} px".replace(".", ","), fontsize=9,
                     color="#b00000" if view["error_px"] > 1.0 else "black")
        ax.axis("off")
    fig.savefig(OUT, dpi=200, bbox_inches="tight")
    print("Figura guardada en", OUT)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit(__doc__)
    main(sys.argv[1])
