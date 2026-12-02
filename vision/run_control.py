"""
WILDWING - Control del pájaro con la cámara (envía las órdenes a Unity por UDP).

Flujo: cámara -> [sistema de seguridad: clave de 4 patrones] -> tracker corporal -> gestos -> UDP -> Unity.

Uso (desde vision/, con Unity en Play y UdpBirdInputSource en el pájaro):
  python run_control.py                    # primero pide la clave gestual, luego controla
  python run_control.py --skip-security    # directo al control (para probar)
  python run_control.py --camera 1 --port 5005 --model 1
Controles:
  [Q] o [ESC]  Salir
  [L]          Bloquear: vuelve al sistema de seguridad (deja de enviar)
  [R]          Reiniciar gestos (o el buffer de la clave en modo seguridad)
  [M] / [T]    En modo seguridad: cambiar detector / lado de la caja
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
from wildwing_vision.control.udp_sender import UdpControlSender, security_status_from
from wildwing_vision.control.video_sender import DEFAULT_VIDEO_PORT, VideoPreviewSender
from wildwing_vision.security.hand_detector import HandDetectorManager
from wildwing_vision.security.hud_renderer import SecurityHudRenderer
from wildwing_vision.security.security_fsm import SecuritySequenceDecoder, SecurityState

WINDOW = "WILDWING - Control de vuelo"
UNLOCK_DELAY_S = 1.5   # tiempo mostrando "acceso concedido" antes de pasar al control


def main() -> int:
    parser = argparse.ArgumentParser(description="WILDWING - Control del pájaro con la cámara")
    parser.add_argument("--camera", type=int, default=config.DEFAULT_CAMERA_INDEX)
    parser.add_argument("--host", default=DEFAULT_HOST)
    parser.add_argument("--port", type=int, default=DEFAULT_PORT)
    parser.add_argument("--model", type=int, default=0, choices=(0, 1, 2),
                        help="complejidad de MediaPipe Pose: 0 = rápido, 2 = preciso")
    parser.add_argument("--skip-security", action="store_true", help="saltar la clave gestual")
    parser.add_argument("--video-port", type=int, default=DEFAULT_VIDEO_PORT,
                        help="puerto de la vista previa de la cámara en Unity (0 = no enviar)")
    parser.add_argument("--no-window", action="store_true",
                        help="no abrir la ventana de OpenCV (se ve todo dentro de Unity; salir con Ctrl+C)")
    parser.add_argument("--parent-pid", type=int, default=0,
                        help="PID de Unity: si se cierra, este programa también (lo pasa Unity al lanzarlo)")
    args = parser.parse_args()
    watchdog = ParentWatchdog(args.parent_pid) if args.parent_pid > 0 else None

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
    video = VideoPreviewSender(args.host, args.video_port) if args.video_port > 0 else None
    control_hud = ControlHudRenderer()

    detector = decoder = security_hud = None
    if not args.skip_security:
        detector = HandDetectorManager(preferred_mode=config.DEFAULT_DETECTOR_MODE)
        decoder = SecuritySequenceDecoder(secret_pin=config.SECRET_PIN)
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
    try:
        while True:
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
                detection = detector.detect(frame)
                state = decoder.update(detection.fingers)
                # Unity mantiene el juego en pausa con el panel de seguridad hasta recibir GRANTED.
                sender.set_security(security_status_from(decoder))
                sender.send_locked(captured_at)
                output_frame = security_hud.draw(frame, detection, decoder, fps)
                if video:
                    video.send(output_frame, now)
                if state == SecurityState.ACCESS_GRANTED:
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
                sender.send(output, captured_at)
                control_hud.draw_overlay(frame, pose, features, output)
                if video:
                    video.send(frame, now)   # vista previa para Unity: imagen + esqueleto, sin el panel
                output_frame = control_hud.draw_panel(frame, features, output, fps, sender.flaps, sender.address)

            if args.no_window:
                continue
            cv2.imshow(WINDOW, output_frame)
            key = cv2.waitKey(1) & 0xFF
            if cv2.getWindowProperty(WINDOW, cv2.WND_PROP_VISIBLE) < 1 or key in (ord("q"), ord("Q"), 27):
                break
            if key in (ord("r"), ord("R")):
                if secure_mode:
                    decoder.reset_buffer(reason="Tecla R")
                else:
                    extractor.reset()
                    classifier.reset()
            elif key in (ord("l"), ord("L")) and not secure_mode and not args.skip_security:
                # Bloquear: Unity deja de recibir y vuelve al control de respaldo.
                decoder = SecuritySequenceDecoder(secret_pin=config.SECRET_PIN)
                secure_mode, granted_at = True, None
                sender.set_security(security_status_from(decoder))
                print("[Control] Bloqueado: introduce la clave para volver a volar.")
            elif secure_mode and key in (ord("m"), ord("M")):
                detector.toggle_mode()
            elif secure_mode and key in (ord("b"), ord("B"), 32):
                detector.recalibrate_background(frame)
            elif secure_mode and key in (ord("t"), ord("T")):
                detector.toggle_roi_position()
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


if __name__ == "__main__":
    sys.exit(main())
