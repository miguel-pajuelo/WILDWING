"""
Emisor de prueba: manda a Unity paquetes de control SIN cámara, para probar la conexión de punta a punta.

Ejecutar desde vision/ con Unity en Play:
    python -m tools.fake_sender                 # guion automático: planeo, giros, aletazos, picado, freno
    python -m tools.fake_sender --keys          # teclado de la consola (Windows): W A S D, Espacio, F (picado), Q
    python -m tools.fake_sender --lose 0.2      # simula un 20 % de paquetes perdidos

En Unity, el recuadro de UdpBirdInputSource (abajo a la izquierda) debe pasar a "CÁMARA".
"""

from __future__ import annotations

import argparse
import random
import socket
import sys
import time

from wildwing_vision.control.protocol import (
    DEFAULT_HOST, DEFAULT_PORT, ControlPacketStream, encode_packet,
)

# Guion automático: (segundos, nombre, forward, turn, dive, brake, aletazos por segundo, tracking)
SCRIPT = [
    (3.0, "CRUCERO", 0.0, 0.0, 0.0, 0.0, 0.0, True),
    (3.0, "ALETEO", 0.0, 0.0, 0.0, 0.0, 2.0, True),
    (3.0, "PLANEO", 1.0, 0.0, 0.0, 0.0, 0.0, True),
    (3.0, "GIRO IZQ", 0.6, -0.8, 0.0, 0.0, 0.0, True),
    (3.0, "GIRO DER", 0.6, 0.8, 0.0, 0.0, 0.0, True),
    (2.0, "PICADO", 0.0, 0.0, 1.0, 0.0, 0.0, True),
    (2.0, "FRENO", 0.0, 0.0, 0.0, 1.0, 0.0, True),
    (2.0, "SIN PERSONA", 0.0, 0.0, 0.0, 0.0, 0.0, False),
]

GESTURE_FOR = {"ALETEO": "FLAP", "PLANEO": "GLIDE", "GIRO IZQ": "TURN", "GIRO DER": "TURN",
               "PICADO": "DIVE", "FRENO": "BRAKE"}


def scripted(stream: ControlPacketStream, elapsed: float, dt: float, state: dict):
    total = sum(step[0] for step in SCRIPT)
    t = elapsed % total
    for duration, name, fwd, turn, dive, brake, flap_rate, tracking in SCRIPT:
        if t < duration:
            break
        t -= duration
    if flap_rate > 0:
        state["flap_acc"] = state.get("flap_acc", 0.0) + flap_rate * dt
        while state["flap_acc"] >= 1.0:
            stream.register_flap()
            state["flap_acc"] -= 1.0
    return name, dict(forward=fwd, turn=turn, dive=dive, brake=brake, tracking=tracking,
                      gesture=GESTURE_FOR.get(name, "NONE"))


def keyboard(stream: ControlPacketStream, dt: float, state: dict):
    """Consola de Windows: cada tecla fija un objetivo durante 0.3 s (la consola no avisa al soltar)."""
    import msvcrt

    now = time.monotonic()
    while msvcrt.kbhit():
        key = msvcrt.getwch().lower()
        if key == " ":
            stream.register_flap()
            state["last"] = "FLAP"
        elif key == "q":
            raise KeyboardInterrupt
        elif key in "wasdf":
            state.setdefault("held", {})[key] = now + 0.3
    held = {k for k, until in state.get("held", {}).items() if until > now}
    controls = dict(
        forward=1.0 if "w" in held else 0.0,
        turn=(-1.0 if "a" in held else 0.0) + (1.0 if "d" in held else 0.0),
        dive=1.0 if "f" in held else 0.0,
        brake=1.0 if "s" in held else 0.0,
        tracking=True,
    )
    controls["gesture"] = ("DIVE" if controls["dive"] else "BRAKE" if controls["brake"] else
                           "TURN" if controls["turn"] else "GLIDE" if controls["forward"] else
                           state.pop("last", "NONE"))
    return "TECLADO " + ("".join(sorted(held)) or "-"), controls


def main() -> int:
    parser = argparse.ArgumentParser(description="Emisor UDP de prueba para UdpBirdInputSource (sin cámara).")
    parser.add_argument("--host", default=DEFAULT_HOST)
    parser.add_argument("--port", type=int, default=DEFAULT_PORT)
    parser.add_argument("--rate", type=float, default=30.0, help="paquetes por segundo")
    parser.add_argument("--keys", action="store_true", help="control con el teclado de la consola (Windows)")
    parser.add_argument("--lose", type=float, default=0.0, help="fracción de paquetes que se descartan (0..1)")
    parser.add_argument("--duration", type=float, default=0.0, help="segundos de envío (0 = hasta Ctrl+C)")
    args = parser.parse_args()

    if args.keys and sys.platform != "win32":
        parser.error("--keys solo funciona en la consola de Windows")

    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    stream = ControlPacketStream()
    state: dict = {}
    period = 1.0 / args.rate
    start = last = time.monotonic()
    sent = dropped = 0
    last_label = None
    print(f"Enviando a {args.host}:{args.port} a {args.rate:.0f} Hz (sid {stream.sid}). Ctrl+C para salir.")

    try:
        while True:
            now = time.monotonic()
            dt, last = now - last, now
            if args.duration and now - start >= args.duration:
                break
            if args.keys:
                label, controls = keyboard(stream, dt, state)
            else:
                label, controls = scripted(stream, now - start, dt, state)
            if label != last_label:
                print(f"  {now - start:6.1f}s  {label}")
                last_label = label

            data = encode_packet(stream.next_packet(**controls))
            if random.random() < args.lose:
                dropped += 1
            else:
                sock.sendto(data, (args.host, args.port))
                sent += 1
            time.sleep(max(0.0, period - (time.monotonic() - now)))
    except KeyboardInterrupt:
        pass
    finally:
        sock.close()
    print(f"Fin: {sent} paquetes enviados, {dropped} descartados a propósito, {stream.flaps} aletazos.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
