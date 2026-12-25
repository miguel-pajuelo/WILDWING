# WILDWING

Juego de vuelo y persecución en 3D desarrollado en **Unity 6 (URP, C#)**: eres un pájaro que roba los huevos del nido de un halcón. Física de vuelo propia, un enemigo con IA, rutas de huida procedurales y ríos y bosque generados al arrancar.

---

## Cómo jugar

Abre el proyecto con **Unity 6 (`6000.6.8f1`)**, carga [`Assets/Scenes/Wildwing.unity`](Assets/Scenes/Wildwing.unity) y pulsa **Play**; `Enter` empieza la partida.

1. **Sube** al nido del halcón (columna de luz naranja). Vigila pegado al nido y, cada pocos segundos, sale de ronda: el marcador dice cuándo está el nido sin vigilar.
2. **Coge un huevo** pasando por encima. Pesa: vuelas algo peor.
3. **Huye por los aros.** Cada uno te acelera. La ruta cambia en cada robo, y siempre se comprueba que siguiéndola puedes escapar; recto a casa es más corto, pero el halcón es más rápido.
4. **Esquiva** girando en el último momento: en picado, el halcón casi no puede girar.
5. **Entrega** el huevo en tu nido (columna verde). Con cada entrega el halcón es más rápido, y la huida más larga. En cada partida los nidos aparecen en otra zona del mapa.

**Ganas** con los 4 huevos en tu nido. **Pierdes** con 3 golpes o si se acaban los 10 minutos. Si te golpean con un huevo, se te cae: tienes 25 s para recuperarlo.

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
│       ├── Core/                              # Máquina de estados y consultas al terreno
│       ├── Heist/                             # Partida: reglas, fases (State), marcador e interfaz
│       ├── Falcon/                            # IA del halcón: percepción, estados y modelo de vuelo
│       ├── Escape/                            # Rutas de huida procedurales y su validación
│       ├── Rings/                             # Aros y audio
│       └── Editor/                            # Herramientas de editor para el nido
├── Packages/                                  # Dependencias de Unity (URP, Input System, OpenXR)
├── ProjectSettings/                           # Configuración del proyecto Unity
└── vision/                                    # Módulo de visión por ordenador (Python), ya entregado e independiente del juego
```

El módulo de `vision/` fue un trabajo de otra asignatura y **ya no está conectado al juego**. Su documentación está en [`vision/README.md`](vision/README.md).

---

## Controles

| Tecla | Acción |
| :--- | :--- |
| **`Enter`** | Empezar la partida / volver a jugar |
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

---

## Créditos

- Halcón: modelo "Hawk Lp Rigged", de Sherkiz ([Poly Pizza](https://poly.pizza/m/RkN6MEbP6g), CC-BY 3.0), con la textura repintada como halcón peregrino.
