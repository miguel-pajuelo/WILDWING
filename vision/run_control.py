"""
WILDWING - Control del pájaro con la cámara (envía las órdenes a Unity por UDP).

Flujo: cámara -> [seguridad: teclado virtual con un objeto de color] -> tracker corporal -> gestos -> UDP -> Unity.

Uso (desde vision/, con Unity en Play y UdpBirdInputSource en el pájaro):
  python run_control.py                    # primero pide la clave (teclado virtual), luego controla
  python run_control.py --skip-security    # directo al control (para probar)
  python run_control.py --camera 1 --port 5005 --model 1
Controles:
  [Q] o [ESC]  Salir
  [L]          Bloquear: vuelve al sistema de seguridad (deja de enviar)
  [R]          Reiniciar gestos (o borrar la clave en modo seguridad)
  [B]          En modo seguridad: volver a calibrar el color del puntero
"""

import argparse
import sys
import time
import traceback

import cv2

from run_security import get_working_camera
from wildwing_vision import config
from wildwing_vision.control.camera_stream import LatestFrameReader
from wildwing_vision.control.control_hud import ControlHudRenderer
from wildwing_vision.control.gestures import ArmFeatureExtractor, GestureClassifier
from wildwing_vision.control.parent_watchdog import ParentWatchdog
from wildwing_vision.control.pose_tracker import MEDIAPIPE_POSE_AVAILABLE, PoseTracker
from wildwing_vision.control.protocol import DEFAULT_HOST, DEFAULT_PORT
from wildwing_vision.control.stdin_commands import StdinCommandReader
from wildwing_vision.control.udp_sender import UdpControlSender
from wildwing_vision.control.video_sender import DEFAULT_VIDEO_PORT, VideoPreviewSender
from wildwing_vision.control.win_perf import boost_process
from wildwing_vision.security.hud_renderer import SecurityHudRenderer
from wildwing_vision.security.session import SecuritySession

WINDOW = "WILDWING - Control de vuelo"
UNLOCK_DELAY_S = 1.5   # tiempo mostrando "acceso concedido" antes de pasar al control


def main() -> int:
    parser = argparse.ArgumentParser(description="WILDWING - Control del pájaro con la cámara")
    parser.add_argument("--camera", type=int, default=config.DEFAULT_CAMERA_INDEX)
    parser.add_argument("--host", default=DEFAULT_HOST)
    parser.add_argument("--port", type=int, default=DEFAULT_PORT)
    parser.add_argument("--model", type=int, default=0, choices=(0, 1, 2),
                        help="complejidad de MediaPipe Pose: 0 = rápido, 2 = preciso")
    parser.add_argument("--skip-security", action="store_true", help="saltar la clave de seguridad (puntero de color + teclado virtual)")
    parser.add_argument("--video-fps", type=float, default=12.0,
                        help="FPS máximos de la vista previa enviada a Unity (cada imagen se decodifica en el hilo "
                             "principal de Unity: más FPS = más carga para el juego y el visor VR)")
    parser.add_argument("--high-priority", action="store_true",
                        help="subir la prioridad de este proceso (puede restar FPS al juego)")
    parser.add_argument("--video-port", type=int, default=DEFAULT_VIDEO_PORT,
                        help="puerto de la vista previa de la cámara en Unity (0 = no enviar)")
    parser.add_argument("--no-window", action="store_true",
                        help="no abrir la ventana de OpenCV (se ve todo dentro de Unity; salir con Ctrl+C)")
    parser.add_argument("--parent-pid", type=int, default=0,
                        help="PID de Unity: si se cierra, este programa también (lo pasa Unity al lanzarlo)")
    parser.add_argument("--stdin-commands", action="store_true",
                        help="leer teclas por la entrada estándar, una por línea (R y B): así Unity "
                             "reenvía el teclado cuando no hay ventana de OpenCV")
    args = parser.parse_args()
    watchdog = ParentWatchdog(args.parent_pid) if args.parent_pid > 0 else None
    commands = StdinCommandReader() if args.stdin_commands else None

    # Unity nos lanza sin ventana y en 2º plano: evitar que Windows lo frene (modo eficiencia)
    tweaks = boost_process(raise_priority=args.high_priority)
    if tweaks:
        print(f"[Control] Rendimiento Windows: {', '.join(tweaks)}.")

    if not MEDIAPIPE_POSE_AVAILABLE:
        print("[ERROR] MediaPipe Pose no está disponible: pip install mediapipe==0.10.14 (Python 3.8-3.12)")
        return 1

    cap, cam_index = get_working_camera(args.camera)
    if cap is None:
        print("[ERROR] No hay ninguna cámara disponible (índices 0 y 1).")
        return 1
    camera = LatestFrameReader(cap)

    tracker = PoseTracker(model_complexity=args.model)
    extractor = ArmFeatureExtractor()
    classifier = GestureClassifier()
    sender = UdpControlSender(args.host, args.port)
    video = VideoPreviewSender(args.host, args.video_port, max_fps=args.video_fps) if args.video_port > 0 else None
    control_hud = ControlHudRenderer()

    security = security_hud = None
    if not args.skip_security:
        security = SecuritySession(config.SECRET_PIN, shortcuts=(
            "[R] Borrar clave   |   [B] Calibrar el color otra vez" if args.no_window else
            "[R] Borrar clave   |   [B] Calibrar el color otra vez   |   [Q] Salir"))
        security_hud = SecurityHudRenderer()
    secure_mode = not args.skip_security
    granted_at = None

    if not args.no_window:
        cv2.namedWindow(WINDOW, cv2.WINDOW_NORMAL)
        cv2.resizeWindow(WINDOW, config.FRAME_WIDTH, config.FRAME_HEIGHT)
    print(f"[Control] Cámara {cam_index}. Enviando a {args.host}:{args.port}"
          f"{f' (vídeo :{args.video_port})' if video else ''}. "
          f"{'Introduce la clave para empezar.' if secure_mode else 'Control activo.'}")

    fps, last_loop, frame_id = 0.0, time.monotonic(), -1
    stats_t0, stats_loops, stats_first_id = time.monotonic(), 0, None
    try:
        while True:
            # Cada 5 s: FPS reales de la cámara y del procesado (salen en la Console de Unity como [Visión])
            stats_now = time.monotonic()
            if stats_now - stats_t0 >= 5.0:
                span = stats_now - stats_t0
                cam_fps = (frame_id - stats_first_id) / span if stats_first_id is not None and frame_id >= 0 else 0.0
                print(f"[Control] Rendimiento: cámara {cam_fps:.1f} FPS, procesado {stats_loops / span:.1f} FPS")
                stats_t0, stats_loops, stats_first_id = stats_now, 0, (frame_id if frame_id >= 0 else None)
            stats_loops += 1
            if stats_first_id is None and frame_id >= 0:
                stats_first_id = frame_id

            if watchdog and not watchdog.alive(time.monotonic()):
                print("[Control] Unity se ha cerrado: fin.")
                break
            frame, captured_at, frame_id = camera.read(frame_id)
            if frame is None:
                if camera.failures > 30:
                    print("[ERROR] La cámara ha dejado de enviar imagen.")
                    break
                continue
            if config.MIRROR_VIEW:
                frame = cv2.flip(frame, 1)
            else:
                frame = frame.copy()

            now = time.monotonic()
            dt, last_loop = now - last_loop, now
            if dt > 0:
                fps = 1.0 / dt if fps == 0.0 else 0.9 * fps + 0.1 / dt

            if secure_mode:
                view = security.process(frame, now)
                # Unity mantiene el juego en pausa con el panel de seguridad hasta recibir GRANTED.
                sender.set_security(security.status())
                sender.send_locked(captured_at, fps=fps)
                # El panel solo se dibuja si alguien lo va a ver (la vista previa sale a --video-fps)
                if not args.no_window or (video and video.due(now)):
                    output_frame = security_hud.draw(frame, view, fps)
                    if video:
                        video.send(output_frame, now)
                if security.is_unlocked:
                    granted_at = granted_at or now
                    if now - granted_at >= UNLOCK_DELAY_S:
                        secure_mode = False
                        extractor.reset()
                        classifier.reset()
                        print("[Control] Acceso concedido: control de vuelo activo.")
            else:
                pose = tracker.process(frame)
                features = extractor.update(pose.points, pose.visibility, captured_at)
                output = classifier.update(features, captured_at)
                sender.send(output, captured_at, fps=fps)
                control_hud.draw_overlay(frame, pose, features, output)
                if video:
                    video.send(frame, now)   # vista previa para Unity: imagen + esqueleto, sin el panel
                if not args.no_window:
                    # sin ventana de OpenCV no se dibuja su panel (~12 ms por fotograma a 720p)
                    output_frame = control_hud.draw_panel(frame, features, output, fps, sender.flaps, sender.address)

            # Teclas: las que reenvía Unity por stdin y, si hay ventana de OpenCV, las de esa ventana.
            keys = commands.poll_keys() if commands else []
            if not args.no_window:
                cv2.imshow(WINDOW, output_frame)
                key = cv2.waitKey(1) & 0xFF
                if cv2.getWindowProperty(WINDOW, cv2.WND_PROP_VISIBLE) < 1 or key in (ord("q"), ord("Q"), 27):
                    break
                if key != 0xFF:
                    keys.append(key)
            for key in keys:
                secure_mode, granted_at = handle_key(key, secure_mode, granted_at, security, extractor, classifier,
                                                     sender, args)
    except KeyboardInterrupt:
        pass
    except Exception as exc:  # noqa: BLE001 - mostrar cualquier fallo del bucle antes de liberar la cámara
        print(f"[ERROR] {exc}")
        traceback.print_exc()
    finally:
        camera.release()
        tracker.close()
        sender.close()
        if video:
            video.close()
        cv2.destroyAllWindows()
        print(f"[Control] Fin: {sender.sent} paquetes enviados, {sender.flaps} aletazos.")
    return 0


def handle_key(key, secure_mode, granted_at, security, extractor, classifier, sender, args):
    """Atajos de teclado (ventana de OpenCV o reenviados por Unity). Devuelve el estado que cambia."""
    if key in (ord("r"), ord("R")):
        if secure_mode:
            security.clear()
        else:
            extractor.reset()
            classifier.reset()
    elif key in (ord("b"), ord("B"), 32) and secure_mode:
        security.recalibrate()
    elif key in (ord("l"), ord("L")) and not secure_mode and not args.skip_security:
        # Bloquear: Unity vuelve a mostrar el panel de seguridad (el color aprendido se conserva).
        security.relock()
        secure_mode, granted_at = True, None
        sender.set_security(security.status())
        print("[Control] Bloqueado: introduce la clave para volver a volar.")
    return secure_mode, granted_at


if __name__ == "__main__":
    sys.exit(main())
