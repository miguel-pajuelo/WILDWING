# Protocolo UDP visión → Unity (v1)

Contrato entre la parte de visión (Python, `vision/`) y el juego (Unity, `Assets/`).
Python **envía** y Unity **recibe**. Ninguno de los dos lados debe asumir nada que no esté aquí.

- Implementación de referencia (Python): [`wildwing_vision/control/protocol.py`](../wildwing_vision/control/protocol.py)
- Receptor (Unity): `Assets/Scripts/Bird/Input/UdpBirdInputSource.cs` (rellena un `BirdInput`)

## Transporte

| | |
| :--- | :--- |
| Protocolo | UDP (sin conexión: si se pierde un paquete no pasa nada, llega el siguiente) |
| Dirección | `127.0.0.1:5005` (mismo PC) |
| Frecuencia | Un paquete por fotograma procesado (~30 Hz). También se envía si no hay persona (`tracking: false`). |
| Formato | Un objeto JSON en UTF-8 por datagrama, sin saltos de línea, ≤ 512 bytes |

## Mensaje

```json
{"v":1,"sid":48213,"seq":812,"t":27.153,"tracking":true,"forward":1.0,"turn":-0.42,"dive":0.0,"brake":0.0,"flaps":17,"gesture":"TURN","flap_power":0.8,"flap_aim":0.5,"fps":29.7}
```

| Campo | Tipo | Rango | Significado |
| :--- | :--- | :--- | :--- |
| `v` | int | `1` | Versión del protocolo. Si no coincide, el receptor descarta el paquete. |
| `sid` | int | 0 … 2³¹−1 | Id de sesión, aleatorio al arrancar el emisor. Si cambia, el emisor se ha reiniciado. |
| `seq` | int | 0 … 2³²−1 | Contador de paquetes, +1 por paquete (vuelve a 0 al pasar de 2³²−1). |
| `t` | float | ≥ 0 | Segundos (reloj monotónico del emisor) al capturar el fotograma. Solo para medir latencia/depurar. |
| `tracking` | bool | | `true` si se está siguiendo a una persona. Con `false` todos los ejes van a 0. |
| `forward` | float | 0 … 1 | `BirdInput.Forward`: planear (brazos extendidos y quietos). |
| `turn` | float | −1 … 1 | `BirdInput.Turn`: −1 = el pájaro gira a la izquierda, 1 = a la derecha (el emisor ya corrige el espejo de la cámara). |
| `dive` | float | 0 … 1 | `BirdInput.Dive`: picado (brazos pegados al torso). |
| `brake` | float | 0 … 1 | `BirdInput.Brake`: freno (palmas hacia delante). |
| `flaps` | int | 0 … 2³²−1 | **Total** de aletazos detectados desde que arrancó el emisor (ver abajo). |
| `gesture` | string | ver abajo | Gesto dominante, solo informativo (HUD/depuración). Unity no lo usa para volar. |
| `flap_power` | float | 0.01 … 1 | *Opcional* (si falta, 1). Fuerza del último aletazo: amplitud del arco de los brazos. Teclado/ratón = siempre 1. |
| `flap_aim` | float | −1 ó 0 … 1 | *Opcional* (si falta, −1). Dirección del aletazo según la postura de las manos: 0 recto (todo avance), 0.5 diagonal (normal), 1 vertical (todo subida). −1 = no se ven las manos → aletazo normal. |
| `fps` | float | 0 … 1000 | *Opcional* (si falta, 0 = desconocido). Fotogramas por segundo que está procesando la visión; Unity los muestra encima del recuadro de la cámara. No afecta al control. |

| `sec` | string | ver abajo | *Opcional*. Estado de la clave (puntero de color + teclado virtual; sistema de seguridad). Si falta, el emisor no usa clave (`--skip-security`). |
| `sec_n` | int | 0 … `sec_len` | Con `sec`: dígitos de la clave ya introducidos. |
| `sec_len` | int | 1 … 8 | Con `sec`: longitud de la clave (4). |
| `sec_hold` | float | 0 … 1 | Con `sec` (*opcional*, si falta 0): progreso del dígito que se está manteniendo. |

Valores de `gesture`: `NONE`, `GLIDE`, `FLAP`, `TURN`, `DIVE`, `BRAKE`.

Valores de `sec`: `CALIB` (aprendiendo el color del objeto-puntero; `sec_hold` = progreso de la calibración),
`LOCKED` (esperando dígito), `HOLDING` (puntero quieto sobre una tecla; `sec_hold` = progreso de la pulsación),
`DENIED` (clave incorrecta: se borra y se vuelve al inicio) y `GRANTED` (clave correcta).

### Sistema de seguridad

Mientras la clave no es correcta, `run_control.py` manda un paquete por fotograma con `tracking: false` y el
campo `sec`. Unity (`VisionStartGate`) deja el juego en pausa con el panel de seguridad y **no deja empezar**
(ni con Enter ni si la cámara falla) hasta recibir `sec: "GRANTED"`. A partir de ahí los paquetes de control
siguen llevando `sec: "GRANTED"`; si vuelve a llegar otro estado (tecla `L` en la ventana de OpenCV), Unity
vuelve a pausar el juego hasta que se introduzca la clave otra vez.

Funcionamiento (visión clásica, sin sustracción de fondo): el jugador usa un **objeto de color** (tapón de
boli, pósit...) como puntero.

1. **`CALIB`**: se pone el objeto en el recuadro que dibuja Python para aprender su color
   (`sec_hold` = progreso de la calibración).
2. **Teclado virtual** de 4 teclas grandes (1-4, rejilla 2x2) que se activa tras una cuenta atrás de 3 s, dibujado sobre la imagen que Python envía
   por el puerto de vídeo. Una tecla se pulsa dejando el puntero encima hasta que se llena un anillo
   (`HOLDING`, con `sec_hold` como progreso). La clave tiene 4 dígitos; Unity solo recibe cuántos van
   (`sec_n`), nunca los valores.
3. Si la clave es incorrecta: `DENIED` y se vuelve al inicio. Si es correcta: `GRANTED`.

Teclas del panel de Unity (se reenvían a Python por stdin con `--stdin-commands`): `R` = borrar la clave,
`B` = volver a calibrar el color.

Si no hay ningún gesto (todo a 0), el pájaro hace lo mismo que con el teclado sin pulsar nada:
vuela aleteando a velocidad de crucero.

## Reglas del emisor (Python)

1. `seq` sube 1 en cada paquete enviado.
2. `flaps` sube 1 por cada aletazo detectado y **nunca baja** (salvo al dar la vuelta en 2³²).
3. Los ejes se envían ya filtrados (suavizados) y recortados a su rango, con 3 decimales.
4. Con `tracking: false` se envían `forward`, `turn`, `dive` y `brake` a 0 (los aletazos no se pierden: `flaps` mantiene su valor).

## Reglas del receptor (Unity)

1. **Paquetes inválidos** (JSON roto, `v` distinto, faltan campos): se ignoran.
2. **Orden**: si `sid` es el mismo y `seq` no es más nuevo que el último aceptado, se ignora
   (es más nuevo si `(seq − último) mod 2³²` está entre 1 y 2³¹).
3. **Reinicio del emisor**: si llega un `sid` nuevo, se acepta y se olvida el estado anterior.
4. **Aletazos**: `nuevos = (flaps − último_flaps) mod 2³²`.
   - En el primer paquete de una sesión **no** se dispara ningún aletazo (solo se toma `flaps` como referencia).
   - Los aletazos nuevos se acumulan (como mucho 3 en cola, para que un corte no provoque una ráfaga)
     y `ReadInput()` devuelve `Flap = true` **una vez por aletazo** (uno por llamada).
   - Así un paquete perdido nunca hace perder un aletazo: el siguiente trae el total.
5. **Ejes**: se recortan otra vez a su rango por seguridad.
6. **Sin datos**: si pasan más de 0.5 s sin paquetes válidos, se devuelve `BirdInput.None`
   (o el control por teclado, si se ha configurado como respaldo).

## Canal de vídeo (vista previa en el juego)

Aparte del control, `run_control.py` envía la imagen de la cámara (con el esqueleto y la caja del tracker ya
dibujados) para que Unity la muestre arriba a la derecha (`VisionHud.cs`). Es solo visual: el control no depende de ella.

| | |
| :--- | :--- |
| Dirección | `127.0.0.1:5006` (`run_control.py --video-port`, 0 = no enviar) |
| Frecuencia | Como mucho 20 imágenes/s |
| Datagrama | `"WWV"` + versión (1 byte, `1`) + nº de secuencia (uint32 big-endian) + JPEG (640 px de ancho) |
| Tamaño | ≤ 60 000 bytes (si no cabe, el emisor baja la calidad del JPEG) |

El receptor descarta datagramas con otra cabecera y fotogramas más viejos que el último mostrado.

## Cambios del protocolo

Cualquier cambio incompatible sube `v` y se actualiza a la vez este documento, `protocol.py` y el receptor de Unity.
