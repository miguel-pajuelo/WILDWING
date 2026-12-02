"""
Ajustes de rendimiento del proceso en Windows.

Unity lanza run_control.py sin ventana y en segundo plano. Windows 11 puede meter ese proceso en
"modo eficiencia" (EcoQoS / power throttling): lo pasa a los núcleos lentos y baja su frecuencia
mientras Unity y SteamVR están en primer plano, y el seguimiento cae a muy pocos FPS.
Aquí se desactiva ese ahorro para este proceso y se pide resolución de temporizador de 1 ms.
Subir la prioridad es opcional (--high-priority): por defecto no, para no quitarle CPU al juego. En otros sistemas no hace nada.
"""

from __future__ import annotations

import sys

_PROCESS_POWER_THROTTLING = 4               # PROCESS_INFORMATION_CLASS.ProcessPowerThrottling
_THROTTLING_CURRENT_VERSION = 1
_THROTTLING_EXECUTION_SPEED = 0x1
_ABOVE_NORMAL_PRIORITY_CLASS = 0x00008000


def boost_process(raise_priority: bool = False) -> list[str]:
    """Aplica los ajustes y devuelve qué se ha podido aplicar (para mostrarlo en el log)."""
    if sys.platform != "win32":
        return []

    import ctypes
    from ctypes import wintypes

    applied: list[str] = []
    kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel32.GetCurrentProcess.restype = wintypes.HANDLE   # pseudo-handle de 64 bits: no truncarlo a int
    kernel32.SetPriorityClass.argtypes = [wintypes.HANDLE, wintypes.DWORD]
    kernel32.SetPriorityClass.restype = wintypes.BOOL
    process = kernel32.GetCurrentProcess()

    # 1) Fuera del modo eficiencia (EcoQoS): ControlMask = velocidad de ejecución, StateMask = 0 (desactivado)
    class PowerThrottlingState(ctypes.Structure):
        _fields_ = [("Version", wintypes.ULONG),
                    ("ControlMask", wintypes.ULONG),
                    ("StateMask", wintypes.ULONG)]

    try:
        state = PowerThrottlingState(_THROTTLING_CURRENT_VERSION, _THROTTLING_EXECUTION_SPEED, 0)
        set_info = kernel32.SetProcessInformation
        set_info.argtypes = [wintypes.HANDLE, ctypes.c_int, ctypes.c_void_p, wintypes.DWORD]
        set_info.restype = wintypes.BOOL
        if set_info(process, _PROCESS_POWER_THROTTLING, ctypes.byref(state), ctypes.sizeof(state)):
            applied.append("sin modo eficiencia")
    except (AttributeError, OSError):
        pass  # Windows antiguo: no existe esta API

    # 2) Prioridad: opcional y desactivada por defecto, para no quitarle CPU a Unity / SteamVR / iVRy
    if raise_priority:
        try:
            if kernel32.SetPriorityClass(process, _ABOVE_NORMAL_PRIORITY_CLASS):
                applied.append("prioridad alta")
        except OSError:
            pass

    # 3) Temporizador a 1 ms: las esperas cortas (sleep, waitKey) no se redondean a 15,6 ms
    try:
        if ctypes.WinDLL("winmm").timeBeginPeriod(1) == 0:
            applied.append("temporizador 1 ms")
    except OSError:
        pass

    return applied
