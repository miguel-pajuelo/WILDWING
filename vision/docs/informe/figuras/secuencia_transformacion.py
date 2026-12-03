"""
Figura del informe: secuencia de transformación de la imagen en el sistema de seguridad.

Usa el código real del paquete (ColorCalibrator, HsvRange, ColorMarkerTracker, VirtualKeypad) sobre
fotogramas del vídeo de la demo. De cada fotograma se recorta la imagen de la cámara que aparece
dentro del panel de seguridad (en la grabación a 1920x1080).

Uso (desde vision/):
    python docs/informe/figuras/secuencia_transformacion.py RUTA_VIDEO_DEMO.mp4
"""

import os
import sys

import cv2
import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt
import numpy as np

sys.path.insert(0, os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "..")))
from wildwing_vision import config                                       # noqa: E402
from wildwing_vision.security import color_tracker as ct                 # noqa: E402
from wildwing_vision.security.keypad import VirtualKeypad                # noqa: E402

# Imagen de la cámara dentro del panel de seguridad en la grabación de 1920x1080
CAM_ROI = (595, 160, 717, 402)            # x, y, ancho, alto
CALIB_TIME = 27.0                              # el jugador sostiene el objeto en el recuadro
TRACK_TIME = 33.0                              # puntero junto a la tecla 2

OUT = os.path.join(os.path.dirname(__file__), "secuencia_transformacion.png")


def grab(cap, t):
    cap.set(cv2.CAP_PROP_POS_FRAMES, int(round(t * cap.get(cv2.CAP_PROP_FPS))))
    ok, im = cap.read()
    if not ok:
        raise SystemExit(f"No se pudo leer el fotograma {t:.2f} s")
    x, y, w, h = CAM_ROI
    return im[y:y + h, x:x + w].copy()


def main(video):
    cap = cv2.VideoCapture(video)

    # 1) Calibración del color con el código real. El vídeo de la demo está editado y no conserva el
    #    segundo seguido con el objeto quieto, así que se usa el fotograma con el recuadro más lleno y se
    #    le pasa dos veces al calibrador (t = 0 y t = CALIB_HOLD_SECONDS), como si el objeto no se moviera.
    calib = ct.ColorCalibrator()
    calib_frame = grab(cap, CALIB_TIME)
    calib.update(calib_frame, 0.0)
    st = calib.update(calib_frame, config.CALIB_HOLD_SECONDS)
    if not st.done:
        raise SystemExit(f"La calibración no terminó: {st.message}")
    rng = st.hsv_range
    print(f"Rango aprendido: H={rng.h_center}±{rng.h_tol}, S>={rng.s_min}, V>={rng.v_min}")

    # 2) Seguimiento sobre un fotograma con el puntero en el teclado (mismos pasos que ColorMarkerTracker)
    frame = grab(cap, TRACK_TIME)
    small = ct._downscale(frame)
    blur = cv2.GaussianBlur(small, ct._BLUR_KSIZE, 0)
    hsv = cv2.cvtColor(blur, cv2.COLOR_BGR2HSV)
    raw_mask = rng.mask(hsv)
    opened = cv2.morphologyEx(raw_mask, cv2.MORPH_OPEN, ct._KERNEL_OPEN)
    clean = cv2.morphologyEx(opened, cv2.MORPH_CLOSE, ct._KERNEL_CLOSE)
    tracker = ct.ColorMarkerTracker(rng)
    res = tracker.track(frame, TRACK_TIME)

    # Canal H en falso color, sólo donde hay color (S y V altos); el resto en gris oscuro
    h, s, v = cv2.split(hsv)
    hue_vis = cv2.applyColorMap((h.astype(np.float32) * 255 / 179).astype(np.uint8), cv2.COLORMAP_HSV)
    colorful = (s >= config.CALIB_MIN_SATURATION) & (v >= config.CALIB_MIN_VALUE)
    hue_vis[~colorful] = (40, 40, 40)

    # Resultado: contorno, centroide y tecla
    out = frame.copy()
    fh, fw = out.shape[:2]
    pad = VirtualKeypad()
    rects = pad.key_rects(fw, fh)
    key = pad.key_at(res.center, fw, fh)
    for k, (x, y, w, hh) in rects.items():
        color = (0, 200, 255) if k == key else (255, 255, 255)
        cv2.rectangle(out, (x, y), (x + w, y + hh), color, 3 if k == key else 1)
        cv2.putText(out, k, (x + w // 2 - 10, y + hh // 2 + 10), cv2.FONT_HERSHEY_SIMPLEX, 1.0, color, 2)
    scale = fw / small.shape[1]
    cnts = cv2.findContours(clean, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)[-2]
    if cnts:
        c = max(cnts, key=cv2.contourArea)
        cv2.drawContours(out, [np.round(c * scale).astype(np.int32)], -1, (0, 255, 0), 2)
    if res.center:
        cv2.drawMarker(out, res.center, (0, 255, 0), cv2.MARKER_CROSS, 24, 3)

    # Fotograma de calibración con el recuadro
    cal = calib_frame.copy()
    bx, by, bw, bh = calib.box(cal.shape[1], cal.shape[0])
    cv2.rectangle(cal, (bx, by), (bx + bw, by + bh), (0, 255, 255), 2)

    panels = [
        (cal, "1. Calibración: el tono del objeto se\naprende en el recuadro (histograma de H)"),
        (blur, "2. Fotograma durante la clave: 320 px\n(INTER_AREA) + desenfoque gaussiano 5×5"),
        (hue_vis, "3. Conversión a HSV: canal H\n(gris: S < 80 o V < 50)"),
        (raw_mask, f"4. Umbral inRange: H = {rng.h_center}±{rng.h_tol},\nS ≥ {rng.s_min}, V ≥ {rng.v_min}"),
        (clean, "5. Apertura 3×3 + cierre 5×5\n(quita puntos sueltos y huecos)"),
        (out, f"6. Contorno mayor + centroide (momentos)\n→ tecla bajo el puntero: {key or 'ninguna (fuera de las teclas)'}"),
    ]
    fig, axes = plt.subplots(2, 3, figsize=(12, 5.6), gridspec_kw={"hspace": 0.32, "wspace": 0.04})
    for ax, (img, title) in zip(axes.ravel(), panels):
        if img.ndim == 2:
            ax.imshow(img, cmap="gray", vmin=0, vmax=255)
        else:
            ax.imshow(cv2.cvtColor(img, cv2.COLOR_BGR2RGB))
        ax.set_title(title, fontsize=10)
        ax.axis("off")
    fig.savefig(OUT, dpi=200, bbox_inches="tight")
    print("Figura guardada en", OUT)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit(__doc__)
    main(sys.argv[1])
