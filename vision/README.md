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
├── run_security.py            # Punto de entrada: sistema de seguridad (clave gestual)
├── requirements.txt
├── wildwing_vision/           # Paquete Python
│   ├── config.py              # Parámetros comunes (cámara, piel, clave, MediaPipe)
│   ├── security/              # Sistema de seguridad
│   │   ├── hand_detector.py   #   Conteo de dedos (visión clásica o MediaPipe)
│   │   ├── security_fsm.py    #   Decodificador de la secuencia de 4 patrones
│   │   └── hud_renderer.py    #   HUD del sistema de seguridad
│   └── control/               # Control del pájaro (tracker, gestos de vuelo, envío a Unity) — en desarrollo
│       └── protocol.py        #   Mensajes UDP visión → Unity (codificar, validar, contar aletazos)
├── tools/
│   └── fake_sender.py         # Manda controles a Unity sin cámara (probar la conexión)
├── tests/                     # python -m unittest discover -s tests   (desde vision/)
└── docs/
    ├── protocolo_udp.md       # Contrato visión → Unity (formato y reglas del mensaje)
    ├── guion/                 # Guión y material del proyecto de la asignatura
    └── propuesta/             # Propuesta de proyecto (LaTeX, Overleaf, HTML)
```

| Dónde | Qué |
| :--- | :--- |
| `vision/` | Código Python de visión por ordenador y su documentación. |
| `Assets/Scripts/Bird/Input/` (Unity) | Lado del juego que recibe el control: `BirdInputSource` y el futuro `UdpBirdInputSource`. |

### Probar la conexión con Unity (sin cámara)

1. En Unity, el pájaro necesita el componente `UdpBirdInputSource` asignado en el campo *Input Source* de `BirdController`
   (el `KeyboardBirdInput` del mismo objeto queda como respaldo mientras no lleguen datos).
2. Dale a Play y, desde `vision/`:

```bash
python -m tools.fake_sender            # guion: crucero, aleteo, planeo, giros, picado, freno, sin persona
python -m tools.fake_sender --keys     # W A S D, Espacio = aletazo, F = picado, Q = salir
```

El recuadro de abajo a la izquierda en Unity pasa de `RESPALDO` a `CÁMARA` y muestra los valores recibidos.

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
