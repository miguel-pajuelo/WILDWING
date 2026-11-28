# Calibración de la cámara

Módulo **Calibración** del proyecto. Se estiman los parámetros intrínsecos de la webcam del portátil
(matriz **K**) y la distorsión de su lente a partir de fotos de un damero impreso.

| Archivo | Qué hace |
| :--- | :--- |
| `run_calibration.py` | Script: lee las fotos, calibra, elige el modelo de distorsión y guarda el resultado |
| `wildwing_vision/calibration/camera_calibration.py` | Detección de esquinas, calibración, validación cruzada, guardado/carga, corrección (`Undistorter`) |
| `calibration/camera_intrinsics.json` | Resultado de la calibración de nuestra cámara |
| `tests/test_calibration.py` | Pruebas con una cámara sintética de parámetros conocidos |

## Cómo se ejecuta

1. Imprime un damero y mide con una regla el lado de un cuadro. El nuestro tiene **7 × 9 cuadros**, es decir
   **6 × 8 esquinas interiores**, y cuadros de unos 25 mm.
2. Haz unas 10–20 fotos con la app Cámara de Windows a la **misma resolución que usa la visión (1280 × 720)**.
   Mueve el damero por toda la imagen (esquinas y bordes incluidos), a distintas distancias y con inclinaciones claras.
3. Desde `vision/`, en el entorno `voi-lab`:

```bash
python run_calibration.py                                   # fotos del Camera Roll de Windows
python run_calibration.py --images RUTA --pattern 6x8 --square-mm 25
python run_calibration.py --debug-dir calibration/debug     # guarda las esquinas detectadas y un antes/después
python run_calibration.py --model completo                  # fuerza un modelo de distorsión concreto
python run_calibration.py --max-error 1.5                   # descarta las fotos que encajan mal y recalibra
```

Las fotos no están en el repositorio porque salen personas. `calibration/debug/` tampoco se sube.

## Método

Modelo de cámara pinhole con distorsión de Brown-Conrady:

```
s·[u, v, 1]ᵀ = K·[R | t]·[X, Y, Z, 1]ᵀ        K = | fx  0  cx |
                                                  |  0 fy  cy |
                                                  |  0  0   1 |

x_d = x·(1 + k1·r² + k2·r⁴ + k3·r⁶) + 2·p1·x·y + p2·(r² + 2x²)      (y_d igual, con p1 y p2 cambiados)
```

1. **Detección de esquinas.** `cv2.findChessboardCorners`, con umbral adaptativo y normalización de la imagen,
   encuentra las 48 esquinas interiores. `cv2.cornerSubPix` las refina a precisión subpíxel buscando el punto
   donde el gradiente de la vecindad es ortogonal a la dirección hacia la esquina. Si el detector clásico falla,
   se prueba `cv2.findChessboardCornersSB`.
2. **Correspondencias 3D-2D.** Cada esquina tiene una posición conocida en el plano del damero, Z = 0, en mm.
3. **Calibración (Zhang, 2000).** Cada foto aporta una homografía plano → imagen. Con varias homografías se
   obtiene una solución cerrada de K, que después se refina junto con la distorsión y la pose (R, t) de cada foto.
   El refinamiento usa Levenberg-Marquardt, minimizando el error de reproyección. Se usa
   `cv2.calibrateCameraExtended`, que además da la desviación típica de cada parámetro.
4. **Elección del modelo de distorsión con validación cruzada.** Con pocas fotos, todas a una distancia parecida
   y con el damero casi de frente, el modelo completo (k1, k2, p1, p2, k3) **sobreajusta**. Baja el error en las
   propias fotos, pero los términos tangenciales p1 y p2 "se comen" el centro óptico: con el modelo completo salía
   cx ≈ 730 y cy ≈ 310, en vez de cerca de 640 y 360.

   Para decidirlo con datos se usa validación cruzada dejando una foto fuera. Para cada foto:
   - se calibra con las otras nueve;
   - se estima la pose de la foto apartada con `cv2.solvePnP`;
   - se mide cuánto se equivoca al reproyectar su damero.

   Gana el modelo que mejor predice las fotos que no ha visto; si hay empate, el más sencillo.

## Resultados (webcam del portátil, 1280 × 720, 10 fotos)

Las 10 fotos se usaron todas: en todas se detectó el damero completo.

| Modelo | Parámetros de distorsión | Error dejando una foto fuera |
| :--- | :--- | ---: |
| `completo` | k1, k2, p1, p2, k3, centro libre | 0.857 px |
| `k1k2_tangencial` | k1, k2, p1, p2, centro libre | 0.812 px |
| `k1k2` | k1, k2, centro libre | 0.741 px |
| `k1k2_centro` | k1, k2, centro en el centro de la imagen | 0.691 px |
| **`k1_centro`** | **k1, centro en el centro de la imagen, fx = fy** | **0.676 px** |

Modelo elegido: `k1_centro`.

```
K = | 1098.5     0    639.5 |      fx = fy = 1098.5 ± 28.9 px
    |    0    1098.5  359.5 |      campo de visión: 60.4° horizontal × 36.3° vertical
    |    0       0      1   |      k1 = 0.155 (k2 = p1 = p2 = k3 = 0)

Error RMS de reproyección: 0.88 px · error dejando una foto fuera: 0.68 px
```

**Cómo se interpreta:**
- **Distancia focal.** Unos 1100 px equivalen a un campo de visión horizontal de unos 60°, lo típico de la
  webcam de un portátil.
- **Distorsión.** Es pequeña. k1 > 0 es una ligera distorsión en cojín. Seguramente el propio driver de la
  cámara ya corrige parte de la distorsión de barril de la lente.
- **Error por foto.** Casi todas las fotos quedan por debajo de 0.7 px. La peor (`WIN_20261127_17_56_02_Pro.jpg`,
  con 2.3 px) es una en la que el folio está más inclinado y probablemente doblado.

**Cómo mejorarla:**
- Pegar el damero a un cartón rígido.
- Hacer más fotos con el damero en las esquinas de la imagen y más inclinado. Esto permitiría estimar con
  fiabilidad el centro óptico y más términos de distorsión.

## Uso en el código

```python
from wildwing_vision.calibration import Undistorter, load_calibration

K, dist, size = load_calibration("calibration/camera_intrinsics.json")
undistort = Undistorter.from_file("calibration/camera_intrinsics.json", alpha=0.0)
frame_corregido = undistort(frame)      # mapas precalculados + cv2.remap, se adapta a otra resolución
```

Si se usa otra resolución con el mismo encuadre, `scale_camera_matrix` reescala K. La distorsión no cambia,
porque se expresa en coordenadas normalizadas.

El control del pájaro **no corrige la distorsión de cada fotograma**:
- con k1 = 0.155 las líneas se desplazan como mucho unos pocos píxeles en los bordes;
- los gestos se miden en proporciones del cuerpo (anchuras de hombros), no en distancias absolutas;
- así se ahorra el `remap` en cada fotograma.

La calibración da la base para cualquier medida métrica, por ejemplo estimar la distancia del piloto a la cámara
con `solvePnP`.

## Bibliografía

- Z. Zhang, "A flexible new technique for camera calibration", *IEEE TPAMI* 22(11), 2000.
- D. C. Brown, "Decentering distortion of lenses", *Photogrammetric Engineering* 32(3), 1966.
- OpenCV, *Camera Calibration* (tutorial `calib3d`) y documentación de `calibrateCamera`, `findChessboardCorners`,
  `cornerSubPix`, `solvePnP`.
- R. Hartley y A. Zisserman, *Multiple View Geometry in Computer Vision*, 2.ª ed., Cambridge University Press, 2004.
