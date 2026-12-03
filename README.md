# WILDWING

Simulador de vuelo de un pájaro en 3D desarrollado en **Unity 6 (URP)** con un sistema de **control gestual y seguridad por visión por ordenador** en Python (OpenCV + MediaPipe).

---

## Flujo del sistema (`Seguridad -> Control -> Juego`)

Al pulsar **Play** en Unity (`Assets/Scenes/Wildwing.unity`), el juego arranca automáticamente `vision/run_control.py` en segundo plano (`VisionProcessLauncher`) y bloquea la partida hasta completar las fases de acceso:

1. **Seguridad (Visión Clásica — OpenCV):** Calibración de un objeto/puntero de color (HSV + morfología + momentos) para introducir el PIN (`3 - 1 - 4 - 2`) sobre un teclado virtual en pantalla. Hasta que Python no confirma `GRANTED`, el juego permanece bloqueado.
2. **Espera al jugador (`VisionStartGate`):** Una vez desbloqueado, espera a detectar hombros y muñecas con la cámara (o pulsa `Enter` para jugar con teclado).
3. **Vuelo (`BirdController` + `UdpBirdInputSource`):** Control continuo por gestos desde Python por UDP (`127.0.0.1:5005`) con respaldo e intervención híbrida desde teclado.

---

## Estructura del repositorio

```text
WILDWING/
├── Assets/
│   ├── Scenes/Wildwing.unity                  # Escena principal de vuelo
│   ├── Resources/WildwingFX/                  # Configuraciones (VisionLaunchConfig, vegetación, ríos)
│   └── Scripts/
│       ├── Bird/                              # Física de vuelo (BirdController), animaciones, HUD y partículas
│       │   └── Input/                         # Entrada por teclado, receptor UDP, lanzador y gatekeeper
│       ├── Camera/                            # Seguimiento del pájaro y culling por distancia
│       ├── Environment/                       # Ríos y vegetación procedural, nido (BirdNest) y límites
│       ├── Rings/                             # Circuitos de aros, flecha guía y audio
│       └── Editor/                            # Herramientas de editor para rutas, nido y prefabs
├── Packages/                                  # Dependencias de Unity (URP, Input System, OpenXR)
├── ProjectSettings/                           # Configuración del proyecto Unity
└── vision/                                    # Módulo completo de visión por ordenador (Python)
    ├── run_control.py                         # Pipeline integrado: seguridad + control gestual → Unity
    ├── run_security.py                        # Prueba aislada del sistema de seguridad
    ├── run_calibration.py                     # Calibración de la cámara con damero
    ├── wildwing_vision/                       # Paquete Python (calibration/, security/, control/)
    ├── tests/                                 # Suite de pruebas unitarias (unittest)
    └── docs/                                  # Documentación técnica, protocolo UDP, guion y propuesta
```

Para toda la documentación técnica de visión, instalación y calibración, consulta [`vision/README.md`](vision/README.md):
- Contrato de mensajes UDP visión → Unity: [`vision/docs/protocolo_udp.md`](vision/docs/protocolo_udp.md)
- Calibración intrínseca de la cámara: [`vision/docs/calibracion.md`](vision/docs/calibracion.md)

---

## Controles

### Vuelo con cámara (MediaPipe Pose)
| Gesto | Movimiento | Acción en el pájaro |
| :--- | :--- | :--- |
| **Crucero** | Brazos relajados | Vuelo normal |
| **Aletazo** | Bajar rápido los brazos abiertos | Impulso proporcional al arco y postura de la mano |
| **Planeo** | Brazos en cruz a la altura de los hombros | Conserva velocidad (`forward`) |
| **Giro** | Inclinar una muñeca más baja que la otra | Giro proporcional (`turn`) |
| **Picado** | Brazos pegados al cuerpo hacia abajo | Descenso aerodinámico (`dive`) |
| **Freno** | Ambas manos por encima de los hombros | Frenado aerodinámico (`brake`) |

### Teclado y cámara en juego
| Tecla | Acción |
| :--- | :--- |
| **`Espacio`** / **Clic izq.** | Dar un aletazo |
| **`W` / `↑`** | Planear |
| **`S` / `↓`** | Freno aerodinámico (*air-brake*) |
| **`A` / `D`** o **`←` / `→`** | Girar izquierda / derecha |
| **`Shift`** | Picado |
| **`K`** | Alternar entre modo solo teclado e híbrido (gestos + teclado) |
| **`C`** | Alternar vista en 3ª persona y cámara en cabina (1ª persona) |
| **`R`** | En seguridad: borrar clave · En juego: recentrar vista · En OpenCV: reiniciar gestos |
| **`B`** | Recalibrar el color del puntero durante la fase de seguridad |
| **`F1`** / **`H`** | Mostrar u ocultar el HUD de telemetría |

---

## Instalación rápida y pruebas (Python)

En el entorno conda `voi-lab` (Python 3.8–3.12):

```bash
cd vision
pip install -r requirements.txt
python -m unittest discover -s tests
```

El proyecto de Unity se abre con **Unity 6 (`6000.6.x`)** ejecutando la escena [`Assets/Scenes/Wildwing.unity`](Assets/Scenes/Wildwing.unity).
