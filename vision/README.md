# WILDWING · Visión por Ordenador

**Autores:** Jorge Ois y Miguel Pajuelo  
**Asignatura:** Visión por Ordenador I (3º Grado en Ingeniería Matemática, Grupo B) — ICAI Comillas  
**Tutor:** Luis Arias  

Toda la parte de visión por ordenador de WILDWING vive en esta carpeta, separada del juego de Unity
(que está en `Assets/`, `Packages/` y `ProjectSettings/`). Unity no importa nada de aquí: la cámara
se procesa en Python y el resultado se envía al juego.

---

## 🗂️ Estructura

```
vision/
├── run_control.py             # Punto de entrada: clave gestual + control del pájaro con la cámara → Unity
├── run_security.py            # Solo el sistema de seguridad (clave gestual)
├── run_calibration.py         # Calibración de la cámara con fotos de un damero
├── requirements.txt
├── calibration/
│   └── camera_intrinsics.json # Resultado: matriz K, distorsión y errores de nuestra webcam
├── wildwing_vision/           # Paquete Python
│   ├── config.py              # Parámetros comunes (cámara, piel, clave, MediaPipe)
│   ├── calibration/           # Calibración: esquinas, calibrateCamera, elección de modelo, Undistorter
│   ├── security/              # Sistema de seguridad
│   │   ├── hand_detector.py   #   Conteo de dedos (visión clásica o MediaPipe)
│   │   ├── security_fsm.py    #   Decodificador de la secuencia de 4 patrones
│   │   └── hud_renderer.py    #   HUD del sistema de seguridad
│   └── control/               # Control del pájaro
│       ├── pose_tracker.py    #   MediaPipe Pose: hombros, codos, muñecas + bounding box
│       ├── gestures.py        #   Medidas de los brazos y reglas de gestos → forward/turn/dive/brake/aletazos
│       ├── camera_stream.py   #   Captura en otro hilo (siempre el fotograma más reciente)
│       ├── udp_sender.py      #   Envío a Unity
│       ├── parent_watchdog.py #   Se cierra solo si Unity (el proceso que lo lanzó) desaparece
│       ├── video_sender.py    #   Vista previa de la cámara (con esqueleto) para el HUD de Unity
│       ├── control_hud.py     #   HUD: esqueleto, caja, gesto, ejes, FPS
│       └── protocol.py        #   Mensajes UDP visión → Unity (codificar, validar, contar aletazos)
├── tools/
│   └── fake_sender.py         # Manda controles a Unity sin cámara (probar la conexión)
├── tests/                     # python -m unittest discover -s tests   (desde vision/)
└── docs/
    ├── protocolo_udp.md       # Contrato visión → Unity (formato y reglas del mensaje)
    ├── calibracion.md         # Calibración de la cámara: método, resultados y uso
    ├── guion/                 # Guión y material del proyecto de la asignatura
    └── propuesta/             # Propuesta de proyecto (LaTeX, Overleaf, HTML)
```

| Dónde | Qué |
| :--- | :--- |
| `vision/` | Código Python de visión por ordenador y su documentación. |
| `Assets/Scripts/Bird/Input/` (Unity) | Lado del juego que recibe el control: `BirdInputSource` y el futuro `UdpBirdInputSource`. |

### Volar con la cámara

**Basta con darle a Play en Unity**: el juego engancha `UdpBirdInputSource` al pájaro y arranca solo
`run_control.py` con el Python del entorno conda `voi-lab` (`VisionProcessLauncher`). Al parar Play se cierra
(y si Unity se cierra de golpe, Python lo detecta con `--parent-pid` y libera la cámara). La salida de Python
aparece en la Console de Unity con el prefijo `[Visión]`.

Opciones en `Assets/Resources/WildwingFX/VisionLaunchConfig` (Inspector): arrancar o no al darle a Play,
ruta de Python, pedir la clave gestual, abrir también la ventana de OpenCV, índice de cámara y argumentos extra.

A mano (por ejemplo para probar sin Unity), desde `vision/` en el entorno `voi-lab`:

```bash
python run_control.py                  # pide la clave gestual y después controla el pájaro
python run_control.py --skip-security  # directo al control
```

Ponte de frente a la cámara, con los hombros y las dos muñecas a la vista:

| Gesto | Movimiento | En el pájaro |
| :--- | :--- | :--- |
| Crucero | Brazos relajados | Vuela aleteando a velocidad de crucero |
| Planeo | Brazos en cruz, a la altura de los hombros y quietos | `forward` |
| Giro | Bajar la mano del lado al que giras: el giro es proporcional a la diferencia de altura entre las muñecas | `turn` |
| Aletazo | Bajar rápido los brazos abiertos (y volver a subirlos para el siguiente). Fuerza = lo largo que es el arco | `Flap` + fuerza (0, 1] |
| Dirección del aletazo | Mano plana, palma abajo → **vertical** · intermedio → **diagonal** · palma de cara a la cámara (pulgar y meñique separados) → **recto** | dirección 0..1 |
| Picado | Manos abajo, pegadas al cuerpo | `dive` |
| Freno | Las dos manos por encima de los hombros, delante del cuerpo | `brake` |

Dentro del juego, arriba a la derecha, se ve la cámara con tu esqueleto y debajo la acción que estás haciendo
(`VisionHud`, lo añade `UdpBirdInputSource` automáticamente). Con `--no-window` no se abre la ventana de OpenCV
y todo se ve en Unity (se sale con Ctrl+C).

Teclas: `Q` salir · `L` bloquear (vuelve a pedir la clave) · `R` reiniciar gestos. Los umbrales están en
`GestureConfig` (`wildwing_vision/control/gestures.py`), medidos en anchuras de hombros.

### Probar la conexión con Unity (sin cámara)

1. En Unity, el pájaro necesita el componente `UdpBirdInputSource` asignado en el campo *Input Source* de `BirdController`
   (el `KeyboardBirdInput` del mismo objeto queda como respaldo mientras no lleguen datos).
2. Dale a Play y, desde `vision/`:

```bash
python -m tools.fake_sender            # guion: crucero, aleteo, planeo, giros, picado, freno, sin persona
python -m tools.fake_sender --keys     # W A S D, Espacio = aletazo, F = picado, Q = salir
```

El recuadro de abajo a la izquierda en Unity pasa de `RESPALDO` a `CÁMARA` y muestra los valores recibidos.

### Calibrar la cámara

Con unas cuantas fotos de un damero de 7 × 9 cuadros (6 × 8 esquinas interiores) hechas con la webcam a 1280 × 720:

```bash
python run_calibration.py --images RUTA_A_LAS_FOTOS --square-mm 25 --debug-dir calibration/debug
```

Guarda `calibration/camera_intrinsics.json`. El modelo de distorsión se elige solo por validación cruzada.
Para nuestra webcam: fx = fy ≈ 1099 px (60° de campo horizontal), k1 = 0.155 y 0.68 px de error en fotos no vistas.
Explicación completa en [`docs/calibracion.md`](docs/calibracion.md).

### Seguir solo los cambios de visión

```bash
git log --oneline -- vision/          # historial solo de visión
git diff main -- vision/              # cambios de visión sin ver los del juego
```

Los commits de esta parte llevan el prefijo `feat(vision):` / `fix(vision):` y no deben mezclar archivos de `Assets/`.

---

## 🔐 Sistema de seguridad

Este módulo implementa la **puerta de acceso condicional (*gatekeeper*)** previa al simulador de vuelo en Unity. Exige que el usuario introduzca una secuencia de 4 patrones visuales consecutivos basados en el número de dedos alzados con la mano ($0 \le d \le 5$).

### 🚀 Características Técnicas

1. **Doble Motor de Detección (Intercambiable en Tiempo Real):**
   * **Visión Clásica Optimizada (`HSV + YCrCb + Kovac + Distance Transform + Convex Hull`):**
     * **Región de Interés Táctica (ROI):** Aísla la mano de la cara, cuello y cuerpo (conmutable Izquierda/Derecha con tecla `T`).
     * **Inmunidad a Madera (Regla de Kovac):** Cruce espectral $HSV + YCrCb$ con la regla fotométrica de Kovac $(R - G \ge 12)$ que suprime drásticamente paredes, paneles y muebles de pino/abeto donde $R \approx G$.
     * **Estimación de Palma por Transformada de Distancia:** Localiza el punto maximal inscrito (`cv2.distanceTransform`) para determinar centro y radio de la palma con precisión submétrica.
     * **Conteo Geométrico Híbrido:** Detección de puntas sobresalientes del círculo de la palma y defectos de convexidad interdigitales (`cv2.convexityDefects`) con análisis trigonométrico del teorema del coseno ($\gamma < 85^\circ$).
   * **MediaPipe Hands:**
     * Estimación de 21 landmarks tridimensionales con análisis cinemático de articulaciones PIP/MCP.

2. **Decodificador Secuencial y Máquina de Estados Finitos (FSM):**
   * **Filtro de estabilidad temporal (antirrebote):** Requiere mantener el gesto inmóvil durante 15 fotogramas ($\sim 0.5\text{ s}$) antes de confirmar cada dígito.
   * **Cooldown inter-dígitos:** Impide que mantener la misma mano rellene automáticamente las 4 casillas.
   * **Timeout de inactividad:** Si transcurren más de 5 segundos sin introducir un nuevo dígito, el buffer se limpia automáticamente.
   * **Lógica de reset y error:** Si los 4 dígitos introducidos no coinciden con la clave maestra, el sistema emite un aviso visual en rojo y resetea el buffer.

3. **HUD Interactivo de Grado Aeroespacial:**
   * 4 casillas dinámicas para el código PIN.
   * Barra de progreso de confirmación en tiempo real.
   * Bounding box táctico sobre la mano, círculo de la palma, puntas de dedos y contorno superpuesto.
   * Miniatura Picture-in-Picture (PiP) de la máscara binaria en directo.
   * **Medición de FPS instantánea incrustada en pantalla** (requisito del laboratorio).

---

## 💻 Instalación y Ejecución

### 1. Instalar dependencias en el entorno conda (voi-lab)
```bash
pip install opencv-python numpy
pip install mediapipe==0.10.14
```
> [!NOTE]
> Se fija `mediapipe==0.10.14` porque versiones más recientes de MediaPipe ($\ge 0.10.31$) eliminaron el subespacio `mp.solutions.hands`. Con la versión 0.10.14, ambos detectores (MediaPipe y Clásico) funcionan al 100%.

### 2. Ejecutar el módulo
```bash
python vision/run_security.py
```

---

## 🎮 Controles y Atajos en Vivo

| Tecla | Acción |
| :---: | :--- |
| **`Q`** o **`ESC`** | Salir de la aplicación y liberar la cámara. |
| **`R`** | **Resetear buffer:** Limpia los dígitos introducidos y reinicia la contraseña. |
| **`M`** | **Alternar modo:** Cambia en caliente entre `MediaPipe` y `Visión Clásica HSV`. |
| **`T`** | **Alternar lado ROI:** Cambia la caja de interacción entre el lado izquierdo y el derecho. |
| **`C`** | **Cambiar cámara:** Alterna entre el índice de cámara `0` y `1`. |

---

## 🔑 Clave por Defecto

La clave configurada por defecto es:
$$\mathbf{PIN} = [3, \, 1, \, 4, \, 2]$$

Puedes modificarla fácilmente en cualquier momento en el archivo [`vision/wildwing_vision/config.py`](wildwing_vision/config.py).
