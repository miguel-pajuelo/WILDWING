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
├── run_control.py             # Punto de entrada: clave con puntero de color + control del pájaro con la cámara → Unity
├── run_security.py            # Solo el sistema de seguridad (puntero de color + teclado virtual)
├── run_calibration.py         # Calibración de la cámara con fotos de un damero
├── requirements.txt
├── calibration/
│   └── camera_intrinsics.json # Resultado: matriz K, distorsión y errores de nuestra webcam
├── wildwing_vision/           # Paquete Python
│   ├── config.py              # Parámetros comunes (cámara, calibración y seguimiento del color, teclado, clave y tiempos)
│   ├── calibration/           # Calibración: esquinas, calibrateCamera, elección de modelo, Undistorter
│   ├── security/              # Sistema de seguridad
│   │   ├── color_tracker.py   #   Calibración del color del puntero y seguimiento (HSV + contornos + momentos)
│   │   ├── keypad.py          #   Teclado numérico virtual: geometría y tecla bajo el puntero
│   │   ├── security_fsm.py    #   Máquina de estados de la clave (pulsación por permanencia)
│   │   ├── session.py         #   Sesión: calibración + puntero + teclado + FSM, un paso por fotograma
│   │   ├── view.py            #   Lo que hay que dibujar (contrato entre la sesión y el HUD)
│   │   └── hud_renderer.py    #   HUD del sistema de seguridad
│   └── control/               # Control del pájaro
│       ├── pose_tracker.py    #   MediaPipe Pose: hombros, codos, muñecas + bounding box
│       ├── gestures.py        #   Medidas de los brazos y reglas de gestos → forward/turn/dive/brake/aletazos
│       ├── camera_stream.py   #   Captura en otro hilo (siempre el fotograma más reciente)
│       ├── udp_sender.py      #   Envío a Unity
│       ├── parent_watchdog.py #   Se cierra solo si Unity (el proceso que lo lanzó) desaparece
│       ├── stdin_commands.py  #   Órdenes que manda Unity por la entrada estándar (una letra por línea)
│       ├── win_perf.py        #   Ajustes de rendimiento en Windows (desactiva el modo eficiencia del proceso)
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
| `Assets/Scripts/Bird/Input/` (Unity) | Lado del juego que recibe el control: `BirdInputSource` y `UdpBirdInputSource`. |

### Volar con la cámara

**Basta con darle a Play en Unity**: el juego engancha `UdpBirdInputSource` al pájaro y arranca solo
`run_control.py` con el Python del entorno conda `voi-lab` (`VisionProcessLauncher`). Al parar Play se cierra
(y si Unity se cierra de golpe, Python lo detecta con `--parent-pid` y libera la cámara). La salida de Python
aparece en la Console de Unity con el prefijo `[Visión]`.

Opciones en `Assets/Resources/WildwingFX/VisionLaunchConfig` (Inspector): arrancar o no al darle a Play,
ruta de Python, pedir la clave de seguridad, abrir también la ventana de OpenCV, índice de cámara y argumentos extra.

A mano (por ejemplo para probar sin Unity), desde `vision/` en el entorno `voi-lab`:

```bash
python run_control.py                  # pide la clave (puntero de color + teclado virtual) y después controla el pájaro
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

Teclas (ventana de OpenCV): `Q` salir · `L` bloquear (vuelve a pedir la clave) · `R` reiniciar gestos. Los umbrales están en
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

## 🔐 Sistema de seguridad (puntero de color + teclado virtual)

Es la **puerta de acceso (*gatekeeper*)** previa al simulador de vuelo en Unity. El jugador maneja un
**teclado numérico dibujado sobre la imagen de la cámara** con un **objeto de color** (tapón de boli, pósit,
rotulador...) que hace de puntero. Es visión clásica pura (OpenCV): umbral en HSV, morfología, contornos y momentos.

### Flujo (`security/session.py`)

1. **Calibración del color** (`CALIB`): se pone el objeto dentro del recuadro de la pantalla (a la derecha de la cara)
   y se mantiene quieto `CALIB_HOLD_SECONDS` = 1 s. Se aprende su tono con un histograma de H (solo píxeles saturados,
   tolerancia ±10). Si ese color también aparece en el resto de la imagen (más del 1 %) se pide otro objeto.
2. **Cuenta atrás** de `KEYPAD_START_DELAY` = 3 s: se ve el teclado y el puntero, pero no se pulsa nada.
3. **Introducir la clave** (`LOCKED` / `HOLDING`): el puntero (centroide de la mancha de color, suavizado) se deja sobre
   cada tecla `DIGIT_HOLD_SECONDS` = 0.7 s hasta que se llena el anillo. Hay que salir de la tecla `RELEASE_SECONDS` = 0.2 s
   antes de repetirla y se toleran pérdidas breves del puntero (`HOLD_DROPOUT_SECONDS` = 0.2 s). Las casillas
   superiores muestran puntos, no los dígitos.
4. **Resultado**: clave correcta → `GRANTED`. Clave incorrecta → `DENIED` durante `DENIED_DISPLAY_SECONDS` = 1.8 s y se
   vuelve al estado inicial (0 dígitos; el color aprendido se conserva). Si hay dígitos y el puntero no aparece durante
   `TIMEOUT_SECONDS` = 10 s, se borran.

Teclado por defecto (`KEYPAD_LAYOUT`), una rejilla 2×2 de teclas grandes:

| | | 
| :---: | :---: |
| `1` | `2` |
| `3` | `4` |

La máquina de estados también entiende `C` (borrar todo) y `<` (borrar el último) si se añaden al teclado.
Todo se calcula sobre la imagen reducida a 320 px de ancho y los rectángulos van en fracciones de la imagen, así que
valen para cualquier cámara. El HUD muestra además los FPS (requisito del laboratorio).

---

## 💻 Instalación y Ejecución

### 1. Instalar dependencias en el entorno conda (voi-lab)
```bash
pip install opencv-python numpy
pip install mediapipe==0.10.14
```

### 2. Ejecutar la seguridad
```bash
python run_security.py
```

### 3. Ejecutar el sistema completo (Seguridad + Vuelo con MediaPipe Pose hacia Unity)
```bash
python run_control.py
```

### 4. Desde Unity (lo normal)
Al darle a **Play**, Unity lanza `run_control.py` solo y muestra el **panel de seguridad** a pantalla completa
(cámara con el teclado virtual + casillas de la clave). El juego queda en pausa y **no se puede empezar** (ni con
Enter ni si falla la cámara) hasta que Python confirma la clave correcta (`sec: "GRANTED"` en el protocolo UDP,
ver `docs/protocolo_udp.md`). Si la clave es incorrecta se borra y se vuelve al estado inicial (el color del puntero se conserva). Para pruebas sin
cámara, activar `skipSecurity` en `Assets/Resources/WildwingFX/VisionLaunchConfig`.

Como Python no abre ventana propia, Unity le reenvía las teclas del panel por la entrada estándar
(`--stdin-commands`): **`R`** borra la clave y **`B`** vuelve a calibrar el color del puntero.

---

## 🎮 Controles y Atajos en Vivo

| Tecla | Acción |
| :---: | :--- |
| **`Q`** o **`ESC`** | Salir y liberar la cámara (ventana de OpenCV). |
| **`B`** o **`ESPACIO`** | **Recalibrar el color del puntero** (durante la seguridad). |
| **`R`** | Durante la seguridad: borrar los dígitos introducidos. Durante el vuelo: reiniciar los gestos. |
| **`L`** | Volver a bloquear (pide la clave otra vez, conservando el color). Solo con ventana de OpenCV, durante el vuelo. |
| **`C`** | Cambiar entre las cámaras `0` y `1`. Solo en `run_security.py`. |

Desde Unity (`--stdin-commands`) solo se reenvían `R` y `B`.

---

## 🔑 Clave por Defecto

La clave configurada por defecto es `SECRET_PIN = [3, 1, 4, 2]`:

1. Pon el objeto de color en el recuadro y espera a que se aprenda el color (~1 s).
2. Espera la cuenta atrás (3 s) y lleva el puntero a la tecla **3**; mantenla ~0.7 s hasta que se llene el anillo.
3. Repite con **1**, **4** y **2** (saliendo de la tecla entre pulsaciones).
4. ¡Sistema desbloqueado!

Puedes modificar la clave y los tiempos en [`wildwing_vision/config.py`](wildwing_vision/config.py).
