# WILDWING · Guion de la voz en off

**Cómo grabarlo (importante para el montaje):**

- Un archivo de audio por bloque, en orden: `01`, `02`, `03`… Con la Grabadora de sonido de Windows basta con parar y empezar una grabación nueva en cada bloque; yo los ordeno por hora.
- Deja aproximadamente 1 segundo de silencio al principio y al final de cada grabación.
- Lee tranquilo: cada bloque dura entre 15 y 25 segundos. Si te equivocas, repite el bloque entero en una grabación nueva y avísame de cuál es la buena (o borra la mala).
- Las palabras entre corchetes no se leen: indican qué se ve en pantalla.
- Duración total aproximada: unos 3 minutos y medio de presentación más la demo.

---

### 01 · Portada
[Título WILDWING y autores]

> Hola, somos Jorge Ois y Miguel Pajuelo, y este es WILDWING: un simulador en el que controlas el vuelo de un pájaro con tu propio cuerpo, de pie delante de una webcam normal y sin ningún mando. Os vamos a contar cómo funciona la parte de visión por ordenador.

### 02 · Cómo funciona
[Diagrama de bloques]

> Todo empieza en la webcam. Un programa en Python, con OpenCV y MediaPipe, procesa cada fotograma en tiempo real. Primero hay un sistema de seguridad: hasta que no introduces la clave correcta, el juego no arranca. Después, un tracker sigue tu cuerpo, reconoce los gestos y envía las órdenes de vuelo al juego, hecho en Unity, por UDP.

### 03 · Calibración de la cámara
[Fotos del damero y resultados]

> Antes de nada calibramos la cámara. Tomamos diez fotos de un damero de seis por ocho esquinas, detectamos las esquinas con precisión subpíxel y aplicamos el método de Zhang. Con pocas fotos, el modelo completo de distorsión sobreajustaba, así que elegimos el modelo por validación cruzada. El resultado: un error de reproyección de solo 0,88 píxeles.

### 04 · Seguridad: el patrón
[Secuencia de transformación de la imagen]

> Para la seguridad usamos un objeto de un color vivo como puntero: un tapón, un pósit… Primero el sistema aprende su color en un recuadro. Después, en cada fotograma, reduce la imagen, la pasa a HSV, aplica un umbral sobre ese color y limpia la máscara con operaciones morfológicas. El centro de la mancha más grande es la posición del puntero.

### 05 · Seguridad: la clave
[Teclado virtual y máquina de estados]

> Ese puntero se mueve sobre un teclado virtual de cuatro teclas. Si lo mantienes 0,7 segundos sobre una tecla, se pulsa. Una máquina de estados memoriza hasta cuatro dígitos y los compara con la clave: si es correcta, el juego se desbloquea; si no, vuelve a empezar. Todo con visión clásica, sin redes neuronales.

### 06 · El tracker
[Esqueleto y caja envolvente]

> Una vez dentro, el tracker usa MediaPipe Pose para localizar quince puntos del cuerpo: hombros, codos, muñecas y manos, y dibuja una caja alrededor. Todo se mide en anchuras de hombro, así que da igual lo lejos que estés de la cámara, y unos filtros exponenciales eliminan el temblor.

### 07 · Las maniobras
[Tabla de gestos]

> Con esos puntos reconocemos cinco maniobras. Con los brazos en cruz, planeas. Si bates los brazos, aleteas, y la fuerza depende de lo amplio del movimiento. Inclinando los brazos, giras. Con los brazos pegados al cuerpo, picas. Y con las manos arriba, frenas.

### 08 · Salida de vídeo e integración
[HUD con FPS y vista previa en el juego]

> En todo momento se muestra un HUD con lo que ve el sistema y los fotogramas por segundo. Esa imagen también se envía al juego, que la muestra en una esquina e incluso dentro de unas gafas de realidad virtual. Y Unity lanza y cierra el programa de visión automáticamente.

### 09 · Resultados
[Cifras principales]

> En números: la seguridad procesa cada fotograma en unos cinco milisegundos, el control funciona a unos veinte fotogramas por segundo y el juego, a más de cien. Además, el código tiene ciento veintisiete pruebas automáticas. Pero lo mejor es verlo en acción.

### 10 · Demo
[Pasa a la demo]

> Vamos con la demo.

---

## Voz sobre la demo (opcional)

Si quieres comentar la demo, graba estas frases sueltas, una por archivo (`D1`, `D2`…). Yo las coloco en su momento. Si no las grabas, la demo va con su sonido original o con música de fondo.

- **D1 · Calibración del color** (segundos 0–28): «Primero, el sistema aprende el color del objeto que usaremos como puntero.»
- **D2 · Clave** (segundos 30–52): «Ahora introducimos la clave manteniendo el puntero sobre cada número.»
- **D3 · Desbloqueo** (segundos 53–58): «Clave correcta: el juego se desbloquea.»
- **D4 · Vuelo** (segundos 60–75): «Con los brazos en cruz, el pájaro planea; batiendo los brazos, aletea.»
- **D5 · Giro y picado** (segundos 80–100): «Inclinando los brazos gira, y pegándolos al cuerpo, pica.»

### 11 · Cierre
[Futuros desarrollos y gracias]

> Como siguientes pasos, queremos evaluar el sistema con más usuarios e iluminaciones y medir la latencia entre la cámara y el juego. Muchas gracias por vernos. Esto ha sido WILDWING.
