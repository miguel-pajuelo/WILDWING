# WILDWING

Juego de vuelo y persecución en 3D desarrollado en **Unity 6 (URP, C#)**: eres un pájaro que roba los huevos de un nido protegido por cuatro halcones. Física de vuelo propia, enemigos con IA y tácticas distintas, rutas de huida procedurales y ríos y bosque generados al arrancar.

---

## Cómo jugar

Abre el proyecto con **Unity 6 (`6000.6.8f1`)**, carga [`Assets/Scenes/Wildwing.unity`](Assets/Scenes/Wildwing.unity) y pulsa **Play**. Una presentación de unos 50 segundos enseña de qué va el juego y acaba detrás de tu pájaro, ya volando; `Enter` la salta. Los controles básicos salen abajo y se marcan al usarlos.

1. **Sube** al nido de los halcones (columna de luz naranja). Se turnan para vigilarlo y los demás rondan cerca; en el relevo se queda solo unos segundos, y el marcador lo avisa. Si te ven sin huevo, tardan un poco en atacar: entra deprisa.
2. **Coge un huevo** pasando por encima. Pesa: vuelas algo peor.
3. **Huye por los aros.** Cada uno te acelera; vale cualquiera encendido (naranja, verde o dorado), en el orden que quieras. La ruta cambia en cada robo y está calculada para dejar atrás al halcón que te sigue, a veces por muy poco. Los otros tres te cortan el paso, te vienen de frente y se te pegan al ala: seguir los aros sin mirar no basta.
4. **Esquiva** girando en el último momento: una vez lanzados, los halcones casi no pueden girar.
5. **Escóndete** en una bandada de estorninos: te empuja, te acompaña unos segundos y los halcones te pierden de vista.
6. **Entrega** el huevo en tu nido (columna verde). Con cada entrega los halcones son más rápidos y atacan más seguido, y la huida es más larga. En cada partida los nidos aparecen en otra zona del mapa.

**Ganas** con los 4 huevos en tu nido. **Pierdes** con 3 golpes o si se acaban los 10 minutos. Si te golpean con un huevo, se te cae: el halcón más cercano lo coge (si te ha golpeado él, en el acto) y los demás lo escoltan de vuelta a su nido. Puedes quitárselo en el aire (arriesgado: los escoltas salen a por ti) o esperar y volver a robarlo en el nido.

### Los cuatro halcones

Cada uno caza a su manera, como los fantasmas del Pac-Man. Su nombre y su color salen en pantalla.

| Halcón | Cómo caza | Cómo librarse |
| --- | --- | --- |
| **Perseguidor** (rojo) | Va detrás de ti y gana altura hasta que tiene un buen picado. | Los aros lo dejan atrás. |
| **Interceptor** (rosa) | Calcula por qué punto de tu ruta de aros (o de camino a tu nido) puede pasar antes que tú, y te ataca de frente. | Sal de la línea de los aros justo antes de cruzarte con él. |
| **Embestidor** (azul) | Te adelanta, coge unos 300 m de ventaja, da media vuelta y viene hacia ti de frente. | Aguanta y apártate en el último momento. |
| **Acosador** (naranja) | Vuela a tu lado, a la vista y a tu velocidad, y se va arrimando. | Cuando se abre de golpe es que va a atacar: gira entonces. |

Cuanto más cerca tienes al que te persigue, más rápido se oye latir el corazón.

### Los estorninos

Seis bandadas recorren el mapa, pero solo se ve y se calcula la más cercana: 4000 pájaros. Se mueven con el algoritmo **boids** (Craig Reynolds, 1987): nadie dirige al conjunto, cada pájaro mira a sus vecinos y sigue tres reglas: no chocar, ir en su misma dirección y no alejarse. Una rejilla evita comparar a todos con todos, el cálculo se reparte entre los núcleos del procesador (Job System y Burst) y las alas se mueven en el shader. Después de esconderte, la bandada descansa 20 s.

---

## Estructura del repositorio

```text
WILDWING/
├── Assets/
│   ├── Scenes/Wildwing.unity                  # Escena principal de vuelo
│   ├── Resources/WildwingFX/                  # Configuración de la vegetación y los ríos
│   └── Scripts/
│       ├── Bird/                              # El pájaro (BirdController), HUD y partículas
│       │   ├── Flight/                        # Física de vuelo: velocidad, postura, aleteo, subida y gravedad
│       │   ├── Visuals/                       # Animación del cuerpo y las alas
│       │   └── Input/                         # Entrada del jugador (teclado y ratón) y teclas configurables
│       ├── Camera/                            # Seguimiento del pájaro y vista en cabina
│       ├── Environment/                       # Ríos (Water) y vegetación (Vegetation) procedurales, nido (BirdNest) y borde del mapa (Boundary)
│       ├── Core/                              # Máquina de estados y consultas al terreno
│       ├── Heist/                             # Partida: reglas, fases (State), marcador, interfaz (Hud), presentación (Intro) y menú de pausa (Menu)
│       ├── Falcon/                            # IA de los halcones: percepción, estados (States), tácticas de caza (Tactics), bandada y vuelo
│       ├── Starlings/                         # Bandadas de estorninos (boids) que esconden al jugador
│       ├── Escape/                            # Rutas de huida procedurales y su ajuste contra el perseguidor
│       ├── Rings/                             # Aros y audio
│       └── Editor/                            # Herramientas de editor para el nido
├── Packages/                                  # Dependencias de Unity (URP, Input System)
├── ProjectSettings/                           # Configuración del proyecto Unity
└── vision/                                    # Módulo de visión por ordenador (Python), ya entregado e independiente del juego
```

El módulo de `vision/` fue un trabajo de otra asignatura y **ya no está conectado al juego**. Su documentación está en [`vision/README.md`](vision/README.md).

---

## Controles

Las teclas de vuelo y de cámara se pueden cambiar en el menú de pausa; estas son las de serie.

| Tecla | Acción |
| :--- | :--- |
| **`Esc`** | Menú de pausa: cambiar los controles, reiniciar la ronda, empezar de cero o salir |
| **`Enter`** | Saltar la presentación / volver a jugar |
| **`Espacio`** / **Clic izq.** | Dar un aletazo |
| **`W` / `↑`** | Planear |
| **`S` / `↓`** | Freno aerodinámico (*air-brake*) |
| **`A` / `D`** o **`←` / `→`** | Girar izquierda / derecha |
| **`Mayús`** | Picado |
| **`C`** | Alternar vista en 3ª persona y cámara en cabina (1ª persona) |
| **`R`** | Recentrar la vista |
| **Clic der.** + ratón / **Rueda** | Mirar alrededor / acercar o alejar la cámara |
| **`F1`** / **`H`** | Mostrar u ocultar el HUD de telemetría |
| **`F2`** | Mostrar u ocultar la vegetación (para comparar FPS) |
| **`F4`** | Regenerar la vegetación tras cambiar su configuración |

---

## Créditos

- Halcón: modelo "Hawk Lp Rigged", de Sherkiz ([Poly Pizza](https://poly.pizza/m/RkN6MEbP6g), CC-BY 3.0), con la textura repintada como halcón peregrino.
