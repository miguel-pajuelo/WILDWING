# WILDWING

Simulador de vuelo de un pájaro en 3D desarrollado en **Unity 6 (URP, C#)**: física de vuelo propia, circuitos de aros, ríos y bosque generados al arrancar.

---

## Cómo jugar

Abre el proyecto con **Unity 6 (`6000.6.8f1`)**, carga [`Assets/Scenes/Wildwing.unity`](Assets/Scenes/Wildwing.unity) y pulsa **Play**. La partida empieza al momento: cruza el aro verde para iniciar el circuito.

---

## Estructura del repositorio

```text
WILDWING/
├── Assets/
│   ├── Scenes/Wildwing.unity                  # Escena principal de vuelo
│   ├── Resources/WildwingFX/                  # Configuración de la vegetación y los ríos
│   └── Scripts/
│       ├── Bird/                              # Física de vuelo (BirdController), animaciones, HUD y partículas
│       │   └── Input/                         # Entrada del jugador (teclado y ratón)
│       ├── Camera/                            # Seguimiento del pájaro, cabina y modo VR
│       ├── Environment/                       # Ríos y vegetación procedural, nido (BirdNest) y límites
│       ├── Rings/                             # Circuitos de aros y audio
│       └── Editor/                            # Herramientas de editor para rutas y nido
├── Packages/                                  # Dependencias de Unity (URP, Input System, OpenXR)
├── ProjectSettings/                           # Configuración del proyecto Unity
└── vision/                                    # Módulo de visión por ordenador (Python), ya entregado e independiente del juego
```

El módulo de `vision/` fue un trabajo de otra asignatura y **ya no está conectado al juego**. Su documentación está en [`vision/README.md`](vision/README.md).

---

## Controles

| Tecla | Acción |
| :--- | :--- |
| **`Espacio`** / **Clic izq.** | Dar un aletazo |
| **`W` / `↑`** | Planear |
| **`S` / `↓`** | Freno aerodinámico (*air-brake*) |
| **`A` / `D`** o **`←` / `→`** | Girar izquierda / derecha |
| **`Shift`** | Picado |
| **`C`** | Alternar vista en 3ª persona y cámara en cabina (1ª persona) |
| **`R`** | Recentrar la vista |
| **Clic der.** + ratón / **Rueda** | Mirar alrededor / acercar o alejar la cámara |
| **`F1`** / **`H`** | Mostrar u ocultar el HUD de telemetría |
| **`F2`** | Mostrar u ocultar la vegetación (para comparar FPS) |
| **`F3`** | Detectar un visor VR conectado |
| **`F4`** | Regenerar la vegetación tras cambiar su configuración |
| **`V`** | Pantalla dividida para gafas VR de móvil |
