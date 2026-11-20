# Módulo de Seguridad y Contraseña Gestual — WILDWING

**Autores:** Jorge Ois y Miguel Pajuelo  
**Asignatura:** Visión por Ordenador I (3º Grado en Ingeniería Matemática, Grupo B) — ICAI Comillas  
**Tutor:** Luis Arias  

---

## 📌 Descripción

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

Puedes modificarla fácilmente en cualquier momento en el archivo [`vision/config.py`](config.py).
