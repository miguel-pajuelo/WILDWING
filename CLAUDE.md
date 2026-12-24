# WILDWING: guía para Claude

Simulador de vuelo de un pájaro en Unity 6 (URP, C#), controlado con teclado y ratón.
Responde en español. Autores: Miguel Pajuelo y Jorge Ois; ambos suben cambios a `main`.

## Alcance actual: solo el juego

- El proyecto nació como trabajo conjunto de dos asignaturas: el juego (Paradigmas y Técnicas de Programación) y un módulo
  de visión por ordenador (`vision/`, Python). **La parte de visión ya se entregó y no se desarrolla más.**
- Desde diciembre de 2026 **solo se trabaja en el juego de Unity**. No propongas ni hagas cambios en `vision/`, y no la
  tengas en cuenta al planificar, salvo que el usuario lo pida expresamente.
- **Unity está desacoplado de la visión**: no lanza Python, no recibe UDP de gestos, no hay clave visual, ni ventana de
  cámara, ni espera al jugador. La partida empieza al dar a Play. No vuelvas a introducir esa dependencia.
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
- `Assets/Scripts/`: código propio (`Bird`, `Bird/Input`, `Camera`, `Environment`, `Rings`, `Rendering`, `Editor`).
- `Assets/ZNS3D` y `Assets/Zacxophone`: paquetes de terceros.
- `Docs/`: diagramas UML. `WildwingUML` está desfasado: incluye la parte de visión, `WaterBody` y `RingTargetArrow`, que ya
  no existen en el código. `WildwingUML_simplificado` es una versión más limpia, sin la parte de visión.
- `vision/`: módulo de visión entregado (archivado, no tocar).

## Ejecutar y probar

- Unity `6000.6.8f1`. Abre `Assets/Scenes/Wildwing.unity` y dale a Play.
- No hay tests automáticos del juego: los cambios en C#, escenas o materiales hay que comprobarlos en Unity.

## Cuidado con

- **Assets "sin uso":** `Assets/New Terrain.asset` es binario y guarda los GUID en binario, así que una búsqueda de texto
  no encuentra sus referencias. Así se borró por error `Assets/Terrenos/NewLayer 1.terrainlayer`, que el terreno necesita.
- **El nido no se borra:** `BirdNest`, `BirdNestEditor`, `WildwingNestSetup`, `Assets/Prefabs/RobinsNest.prefab` y
  `Assets/robin-nest-free-download` no están en la escena, pero el usuario ha decidido conservarlos.
- **Archivos `.meta`:** mueve, copia o borra cada asset junto con su `.meta`; si cambia el GUID, se rompen las referencias.
- **Materiales de los aros** (`Assets/Art/Rings/Materials`): deben conservar la palabra clave `_EMISSION`.
- **Vegetación:** los árboles no son GameObjects; los genera y dibuja `VegetationSystem` con GPU instancing. Los materiales
  de árboles, arbustos y hierba deben conservar "Enable GPU Instancing" (sin él, la build puede descartar esas variantes de shader) y los FBX de
  `Oak_Tree`, `Pine_Tree`, `Plane_Tree` y `Shrub`, "Generate Mesh LODs" (de ahí salen sus niveles de detalle).
- **Git LFS:** el repositorio lo usa para archivos binarios.

## Git

- Haz commit o push solo cuando el usuario lo pida. Haz `git fetch` antes, porque Jorge también sube cambios.
- Estilo de los commits: `tipo(ámbito): descripción en español`, por ejemplo `fix(unity): ...` o `feat(unity): ...`.
