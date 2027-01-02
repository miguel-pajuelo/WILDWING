# WILDWING: guía para Claude

Juego de vuelo y persecución en Unity 6 (URP, C#), con teclado y ratón: el jugador roba los huevos de un nido protegido por cuatro halcones.
Responde en español. Autores: Miguel Pajuelo y Jorge Ois; ambos suben cambios a `main`.

## Alcance actual: solo el juego

- El proyecto nació como trabajo conjunto de dos asignaturas: el juego (Paradigmas y Técnicas de Programación) y un módulo
  de visión por ordenador (`vision/`, Python). **La parte de visión ya se entregó y no se desarrolla más.**
- Desde diciembre de 2026 **solo se trabaja en el juego de Unity**. No propongas ni hagas cambios en `vision/`, y no la
  tengas en cuenta al planificar, salvo que el usuario lo pida expresamente.
- **Unity está desacoplado de la visión**: no lanza Python, no recibe UDP de gestos, no hay clave visual, ni ventana de
  cámara. La partida empieza sola tras la presentación (Enter la salta). No vuelvas a introducir esa dependencia.
- Prioridades: rendimiento (FPS), código limpio y jugabilidad.

## Carpeta de trabajo

- Trabaja **solo en esta copia**, la de OneDrive (la carpeta que contiene este archivo).
- `C:\Users\migue\Bird SImulation` es una copia antigua del mismo repositorio. No la edites ni la borres: tiene 3 stashes
  de git que solo existen allí. `C:\WILDWING` ya no existe.
- Antes de empezar, comprueba dónde estás con `git rev-parse --show-toplevel` y mira `git status`.

## Dónde está cada cosa

- `README.md`: visión general, flujo del juego y controles. Léelo primero.
- `Assets/Scenes/Wildwing.unity`: escena principal.
- `Assets/Resources/WildwingFX/`: configuración de vegetación (`VegetationConfig`) y ríos (`RiverConfig`).
- `Assets/Scripts/`: código propio (`Bird` con `Flight`, `Input` y `Visuals`, `Camera`, `Core`, `Environment`, `Escape`, `Falcon`, `Heist`, `Rings`, `Starlings`,
  `Rendering`, `Editor`).
- `Assets/Settings/HeistConfig.asset`: reglas de la partida y dificultad por huevo.
- `Assets/ZNS3D` y `Assets/Zacxophone`: paquetes de terceros.
- `Docs/`: diagramas UML, hechos con draw.io. `WildwingUML` es el actual: una sola hoja, sencilla a propósito (no la compliques).
  `WildwingUML_simplificado` es el de la entrega 1. `WildwingUML.cd` (Visual Studio) está desfasado.
- `vision/`: módulo de visión entregado (archivado, no tocar).

## Ejecutar y probar

- Unity `6000.6.8f1`. Abre `Assets/Scenes/Wildwing.unity` y dale a Play.
- No hay tests automáticos del juego: los cambios en C#, escenas o materiales hay que comprobarlos en Unity.

## Cuidado con

- **Assets "sin uso":** `Assets/New Terrain.asset` es binario y guarda los GUID en binario, así que una búsqueda de texto
  no encuentra sus referencias. Así se borró por error `Assets/Terrenos/NewLayer 1.terrainlayer`, que el terreno necesita.
- **El nido no se borra:** `BirdNest`, `BirdNestEditor`, `WildwingNestSetup`, `Assets/Prefabs/RobinsNest.prefab` y
  `Assets/robin-nest-free-download`. La escena usa dos: el del halcón y el del jugador.
- **Archivos `.meta`:** mueve, copia o borra cada asset junto con su `.meta`; si cambia el GUID, se rompen las referencias.
- **Materiales de los aros** (`Assets/Art/Rings/Materials`): deben conservar la palabra clave `_EMISSION`.
- **Vegetación:** los árboles no son GameObjects; los coordina `VegetationSystem`: `Models` lee los prefabs, `Planting`
  decide dónde crecen, `Rendering` los dibuja con GPU instancing e `Impostors` hace los lejanos. No cambies el orden de los números
  aleatorios en `VegetationPlanter`/`PlantSower`: cambiaría todo el bosque. Los materiales
  de árboles, arbustos y hierba deben conservar "Enable GPU Instancing" (sin él, la build puede descartar esas variantes de shader) y los FBX de
  `Oak_Tree`, `Pine_Tree`, `Plane_Tree` y `Shrub`, "Generate Mesh LODs" (de ahí salen sus niveles de detalle).
- **Git LFS:** el repositorio lo usa para archivos binarios.

## Partida, halcones y rutas

- `HeistGame` guarda el marcador y conecta las piezas; cada fase es un estado (`Heist/States`). La IA (`FalconController`) usa
  la misma `StateMachine` (`Falcon/States`).
- Presentación (`IntroState` + `Heist/Intro`): se rueda en vivo con la propia partida, no es un vídeo. Cada plano es un `IntroShot`;
  `CinematicCamera` mueve la cámara después de `BirdCameraFollow` y la devuelve sin cortes, y `AutoPilot` maneja el pájaro con los mandos
  normales (`BirdController.Pilot`). Los nidos cambian de sitio: comprueba cualquier plano nuevo en varias montañas.
  Solo hay estorninos en los planos con `HasStarlings`: la cámara nunca debe meterse en una bandada. El usuario no quiere
  pantallas de instrucciones: los controles se enseñan volando (`ControlHints`), y las frases han de sonar naturales.
- Pausa (`Heist/Menu`): `GamePause` desactiva los componentes de su lista `stopped`; si un componente nuevo lee teclas o ratón,
  añádelo ahí. Las teclas salen siempre de `KeyBindings`: no leas teclas fijas ni las escribas en los textos.
- Cámara: `BirdCameraFollow` solo coordina; cada efecto (zoom, rumbo, altura, colisión, mirada, FOV) tiene su clase en `Camera/`.
- `FalconFlock` crea los halcones y los coordina (turnos de vigilancia, turnos de ataque, avisos entre ellos). `HeistGame` habla
  con la bandada, nunca con un halcón suelto. Para probar con menos halcones basta con quitar elementos de su lista `styles`.
- Todos los halcones comparten estados, visión y vuelo; solo cambia su `HuntTactic` (`Falcon/Tactics`, patrón Strategy). Un
  halcón nuevo = una táctica nueva + un valor de `HuntStyle`; no añadas `if` por tipo de halcón en los estados.
- El Embestidor y el Acosador están pensados para dar miedo **a la vista** (de frente y pegado al ala). No los cambies por ataques
  que el jugador no pueda ver venir, como un picado desde muy arriba: el usuario los descartó.
- Interceptor y Embestidor apuntan a la ruta de aros (`IPreyForecast`) a propósito: castigan a quien la sigue a ciegas.
  El resultado no se decide con dados: el azar solo cambia la situación (rutas, aros, turnos, reacción).
- Convoy: al caerse un huevo, `FalconFlock.Carrier` es el más cercano: va a por él y lo lleva (`Falcon/States/ConvoyStates.cs`); los demás
  escoltan. Mientras hay convoy, el "territorio" es una zona alrededor de `Carrier`, no del nido.
- Aros (`EscapeRings`): vale cualquiera encendido, en cualquier orden. No vuelvas a exigir que se crucen en orden.
- Estorninos (`Starlings/`): `StarlingSky` elige la bandada visible y avisa de la cobertura; no sabe nada de la partida, `HeistGame`
  la conecta (`PlayerThief.IsHidden` + impulso). Los pájaros no son GameObjects: `Murmuration` los calcula con jobs de Burst y los
  dibuja con `Graphics.RenderMeshInstanced`. `Starling.mat` debe conservar "Enable GPU Instancing".
- El usuario no quiere bordes rojos en la pantalla: el peligro se transmite con el latido (`HeistTension`).
- `FalconFlightModel` lo usan los halcones de la escena **y** `EscapeRouteValidator`, que simula la persecución y ajusta el
  impulso de los aros. Solo cuenta con el Perseguidor (el líder); de los demás se libra el jugador. Si cambias cómo vuela el halcón o el impulso de los aros, cambia en los dos: no lo dupliques.
- Los halcones no hacen trampas: estados y tácticas solo usan lo que sabe `FalconPerception`, no la posición real del jugador
  (salvo para detectar el golpe) y, si la está siguiendo, su ruta de aros, que está a la vista.
- `NestSites` elige al azar, en cada partida, una de 7 montañas para el halcón y uno de 9 cerros más bajos para el jugador
  (a 900-1450 m y con 140 m de desnivel como mínimo). Los sitios son objetos vacíos de la escena, en `[HEIST]/Sitios de nidos`.
  Dentro de una partida no cambian. El terreno no se ha modificado: avisa al usuario antes de tocarlo.
- `ReturnState`: al acabar una huida, los halcones vuelven al nido más rápido que el jugador a propósito, para que siempre lo
  encuentre vigilado.
- `Editor/FalconUnderwing.cs` prepara `Falcon.fbx` al importarlo (cara inferior de las alas, silueta). El modelo necesita dos
  materiales, en este orden: `Falcon` y `Falcon_Under`.

## Git

- Haz commit o push solo cuando el usuario lo pida. Haz `git fetch` antes, porque Jorge también sube cambios.
- Estilo de los commits: `tipo(ámbito): descripción en español`, por ejemplo `fix(unity): ...` o `feat(unity): ...`.
