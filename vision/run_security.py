"""
WILDWING - Ejecutable Principal del Módulo de Seguridad y Contraseña
Autores: Jorge Ois y Miguel Pajuelo (Grupo B)
Asignatura: Visión por Ordenador I - ICAI

Uso:
  python run_security.py
  python run_security.py --camera 1   (para seleccionar cámara secundaria o externa)
Funcionamiento: se calibra el color de un objeto (tapón de boli, pósit...) poniéndolo en el
recuadro y luego se usa como puntero sobre un teclado numérico dibujado en la imagen
(visión clásica: HSV + morfología + contornos + momentos).
Controles:
  [Q] o [ESC]: Salir
  [R]: Borrar los dígitos introducidos
  [B]: Calibrar el color del puntero otra vez
  [C]: Cambiar entre índice de cámara (0 y 1)
"""

import sys
import time
import argparse
import traceback
import cv2

from wildwing_vision import config
from wildwing_vision.security.hud_renderer import SecurityHudRenderer
from wildwing_vision.security.session import SecuritySession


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
        actual_fps = cap.get(cv2.CAP_PROP_FPS)
        fourcc = int(cap.get(cv2.CAP_PROP_FOURCC))
        fourcc_txt = "".join(chr((fourcc >> 8 * i) & 0xFF) for i in range(4)) if fourcc > 0 else "?"
        print(f"[Cámara] Dispositivo {index} activo y verificado: {int(actual_w)}x{int(actual_h)} px, "
              f"{actual_fps:.0f} FPS, formato {fourcc_txt}")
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
    parser = argparse.ArgumentParser(description="WILDWING - Módulo de Seguridad (teclado virtual)")
    parser.add_argument("--camera", type=int, default=config.DEFAULT_CAMERA_INDEX,
                        help="Índice de la cámara (por defecto: 0, o 1 si la 0 no transmite)")
    args = parser.parse_args()

    print("=" * 72)
    print("  WILDWING :: MÓDULO DE SEGURIDAD (TECLADO VIRTUAL CON PUNTERO DE COLOR)")
    print("  3º Grado en Ingeniería Matemática (Grupo B) - Comillas ICAI")
    print(f"  Clave configurada: {config.PIN_LENGTH} dígitos (no se muestra)")
    print("=" * 72)

    cap, current_cam_index = get_working_camera(args.camera)
    if cap is None:
        print("\n[ERROR CRÍTICO] No se ha detectado ninguna cámara web funcional en los índices 0 ni 1.")
        print("Asegúrate de que la cámara no esté siendo utilizada por otra aplicación (Zoom, Teams, etc.).")
        return

    shortcuts = "[R] Borrar clave   |   [B] Calibrar el color otra vez   |   [C] Cambiar camara   |   [Q] Salir"
    session = SecuritySession(config.SECRET_PIN, shortcuts=shortcuts)
    hud = SecurityHudRenderer()

    window_name = "WILDWING - Sistema de Seguridad y Autenticacion"
    cv2.namedWindow(window_name, cv2.WINDOW_NORMAL)
    cv2.resizeWindow(window_name, config.FRAME_WIDTH, config.FRAME_HEIGHT)

    prev_time = time.monotonic()
    fps = 30.0
    consecutive_empty_frames = 0

    print("\n[Sistema] Pon un objeto de color (tapón de boli, pósit...) en el recuadro para calibrarlo.")
    print("Después deja el puntero sobre cada número del teclado hasta que se llene el círculo.")
    print("Atajos: [Q]=Salir  [R]=Borrar clave  [B]=Calibrar color  [C]=Cambiar cámara\n")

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

            # Espejo horizontal: el puntero se mueve hacia donde se mueve la mano
            if config.MIRROR_VIEW:
                frame = cv2.flip(frame, 1)

            now = time.monotonic()
            dt, prev_time = now - prev_time, now
            if dt > 0:
                fps = 0.9 * fps + 0.1 / dt

            view = session.process(frame, now)
            cv2.imshow(window_name, hud.draw(frame, view, fps))

            if cv2.getWindowProperty(window_name, cv2.WND_PROP_VISIBLE) < 1:
                print("[Usuario] Ventana cerrada.")
                break

            key = cv2.waitKey(1) & 0xFF
            if key in (ord('q'), ord('Q'), 27):
                print("[Usuario] Finalizando ejecución...")
                break
            elif key in (ord('r'), ord('R')):
                session.clear()
            elif key in (ord('b'), ord('B'), 32):
                session.recalibrate()
            elif key in (ord('c'), ord('C')):
                old_index = current_cam_index
                cap.release()
                cap, current_cam_index = get_working_camera(1 if old_index == 0 else 0)
                if cap is None:
                    break
                session.recalibrate()   # otra cámara: otra luz, el color se aprende de nuevo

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
