"""
WILDWING - Ejecutable Principal del Módulo de Seguridad y Contraseña
Autores: Jorge Ois y Miguel Pajuelo (Grupo B)
Asignatura: Visión por Ordenador I - ICAI

Uso:
  python run_security.py
  python run_security.py --camera 1   (para seleccionar cámara secundaria o externa)
Controles:
  [Q] o [ESC]: Salir
  [R]: Resetear la secuencia de dígitos introducida
  [M]: Alternar entre detector MediaPipe y Visión Clásica (HSV + Convex Hull)
  [C]: Cambiar entre índice de cámara (0 y 1)
"""

import sys
import time
import argparse
import traceback
import cv2

from wildwing_vision import config
from wildwing_vision.security.hand_detector import HandDetectorManager
from wildwing_vision.security.security_fsm import SecuritySequenceDecoder, SecurityState
from wildwing_vision.security.hud_renderer import SecurityHudRenderer


def open_camera(index: int, width: int = config.FRAME_WIDTH, height: int = config.FRAME_HEIGHT):
    """
    Inicializa y verifica la cámara. Usa CAP_DSHOW en Windows para evitar bloqueos
    y prueba la captura de un fotograma de test.
    """
    print(f"[Cámara] Probando índice {index}...")
    cap = cv2.VideoCapture(index, cv2.CAP_DSHOW)
    if not cap.isOpened():
        print(f"[Cámara] CAP_DSHOW falló en índice {index}. Probando backend genérico...")
        cap = cv2.VideoCapture(index)

    if cap.isOpened():
        cap.set(cv2.CAP_PROP_FRAME_WIDTH, width)
        cap.set(cv2.CAP_PROP_FRAME_HEIGHT, height)

        # Verificar si la cámara realmente transmite fotogramas válidos
        ret, test_frame = cap.read()
        if not ret or test_frame is None:
            print(f"[Cámara] El dispositivo {index} se abrió pero no devuelve imagen.")
            cap.release()
            return None

        actual_w = cap.get(cv2.CAP_PROP_FRAME_WIDTH)
        actual_h = cap.get(cv2.CAP_PROP_FRAME_HEIGHT)
        print(f"[Cámara] Dispositivo {index} activo y verificado: {int(actual_w)}x{int(actual_h)} px")
        return cap

    return None


def get_working_camera(preferred_index: int = 0):
    """Intenta abrir la cámara indicada; si falla, prueba automáticamente el índice alternativo."""
    cap = open_camera(preferred_index)
    if cap is not None:
        return cap, preferred_index

    alt_index = 1 if preferred_index == 0 else 0
    print(f"[Cámara] Intentando índice alternativo {alt_index}...")
    cap = open_camera(alt_index)
    if cap is not None:
        return cap, alt_index

    return None, preferred_index


def main():
    parser = argparse.ArgumentParser(description="WILDWING - Módulo de Seguridad y Contraseña")
    parser.add_argument("--camera", type=int, default=config.DEFAULT_CAMERA_INDEX,
                        help="Índice de la cámara (por defecto: 0, o 1 si la 0 no transmite)")
    args = parser.parse_args()

    print("=" * 72)
    print("  WILDWING :: MÓDULO DE SEGURIDAD Y AUTENTICACIÓN GESTUAL")
    print("  3º Grado en Ingeniería Matemática (Grupo B) - Comillas ICAI")
    print(f"  Clave secreta configurada: {config.SECRET_PIN} ({config.PIN_LENGTH} patrones)")
    print("=" * 72)

    current_cam_index = args.camera
    cap, current_cam_index = get_working_camera(current_cam_index)

    if cap is None:
        print("\n[ERROR CRÍTICO] No se ha detectado ninguna cámara web funcional en los índices 0 ni 1.")
        print("Asegúrate de que la cámara no esté siendo utilizada por otra aplicación (Zoom, Teams, etc.).")
        return

    # Inicializar componentes
    detector = HandDetectorManager(preferred_mode=config.DEFAULT_DETECTOR_MODE)
    decoder = SecuritySequenceDecoder(secret_pin=config.SECRET_PIN)
    hud = SecurityHudRenderer()

    window_name = "WILDWING - Sistema de Seguridad y Autenticacion"
    cv2.namedWindow(window_name, cv2.WINDOW_NORMAL)
    cv2.resizeWindow(window_name, config.FRAME_WIDTH, config.FRAME_HEIGHT)

    prev_time = time.time()
    fps = 30.0
    unlocked_start_time = None
    consecutive_empty_frames = 0

    print("\n[Sistema] Bucle de visión iniciado correctamente.")
    print("Muestra tu mano frente a la cámara para introducir la clave (0 a 5 dedos).")
    print("Atajos: [Q]=Salir  [R]=Resetear  [M]=Cambiar Detector  [C]=Cambiar Cámara\n")

    try:
        while True:
            ret, frame = cap.read()
            if not ret or frame is None:
                consecutive_empty_frames += 1
                if consecutive_empty_frames > 20:
                    print("[Error] Pérdida continuada de señal de vídeo.")
                    break
                time.sleep(0.01)
                continue
            consecutive_empty_frames = 0

            # Espejo horizontal para interacción ergonómica
            if config.MIRROR_VIEW:
                frame = cv2.flip(frame, 1)

            # Fotograma limpio de cámara aislado de cualquier renderizado HUD
            clean_frame = frame.copy()

            # Cálculo de la tasa de refresco (FPS)
            current_time = time.time()
            dt = current_time - prev_time
            prev_time = current_time
            if dt > 0:
                current_fps = 1.0 / dt
                fps = 0.9 * fps + 0.1 * current_fps

            # 1. Detección de mano y centroide (utiliza exclusivamente el fotograma limpio)
            detection = detector.detect(clean_frame)

            # 2. Actualización de la FSM decodificadora
            state = decoder.update(detection.fingers)

            # 3. Renderizado del HUD en tiempo real sobre un nuevo canvas
            output_frame = hud.draw(clean_frame, detection, decoder, fps)

            # Notificación tras desbloqueo exitoso
            if state == SecurityState.ACCESS_GRANTED:
                if unlocked_start_time is None:
                    unlocked_start_time = time.time()
                if time.time() - unlocked_start_time > 2.5:
                    cv2.putText(
                        output_frame,
                        "LISTO PARA CONECTAR CON UNITY (BIRDCONTROLLER)",
                        (config.FRAME_WIDTH // 2 - 390, config.FRAME_HEIGHT // 2 + 110),
                        cv2.FONT_HERSHEY_SIMPLEX, 0.8, (0, 255, 0), 2, cv2.LINE_AA
                    )

            # Mostrar ventana
            cv2.imshow(window_name, output_frame)

            # Comprobar si el usuario cerró la ventana pulsando la X
            if cv2.getWindowProperty(window_name, cv2.WND_PROP_VISIBLE) < 1:
                print("[Usuario] Ventana cerrada.")
                break

            # Gestión de atajos de teclado
            key = cv2.waitKey(1) & 0xFF

            if key in (ord('q'), ord('Q'), 27):  # Q o ESC
                print("[Usuario] Finalizando ejecución...")
                break

            elif key in (ord('r'), ord('R')):   # R: Resetear buffer
                decoder.reset_buffer(reason="Tecla R presionada por el usuario")

            elif key in (ord('b'), ord('B'), 32):   # B o ESPACIO: Recalibrar fondo
                detector.recalibrate_background(clean_frame)

            elif key in (ord('m'), ord('M')):   # M: Alternar detector clásico / MediaPipe
                detector.toggle_mode()

            elif key in (ord('t'), ord('T')):   # T: Alternar lado del ROI (Izquierda / Derecha)
                detector.toggle_roi_position() # type: ignore

            elif key in (ord('c'), ord('C')):   # C: Cambiar índice de cámara
                current_cam_index = 1 if current_cam_index == 0 else 0
                cap.release()
                new_cap, current_cam_index = get_working_camera(current_cam_index)
                if new_cap is not None:
                    cap = new_cap

    except KeyboardInterrupt:
        print("\n[Interrupción] Programa detenido por el usuario.")
    except Exception as e:
        print(f"\n[ERROR EN BUCLE] Excepción: {e}")
        traceback.print_exc()
    finally:
        if cap is not None:
            cap.release()
        cv2.destroyAllWindows()
        print("[Sistema] Recursos de cámara liberados correctamente.")


if __name__ == "__main__":
    main()
