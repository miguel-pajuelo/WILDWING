"""
Vigila el proceso que lanzó este script (Unity): si desaparece, avisa para cerrar y liberar la cámara.

En Windows se usa la API del sistema (OpenProcess + WaitForSingleObject): os.kill(pid, 0) en Windows
NO comprueba, sino que mata el proceso.
"""

from __future__ import annotations

import os
import sys


def process_alive(pid: int) -> bool:
    if pid <= 0:
        return False
    if sys.platform == "win32":
        import ctypes
        from ctypes import wintypes

        SYNCHRONIZE = 0x00100000
        WAIT_TIMEOUT = 0x00000102
        kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
        kernel32.OpenProcess.restype = wintypes.HANDLE
        kernel32.OpenProcess.argtypes = (wintypes.DWORD, wintypes.BOOL, wintypes.DWORD)
        kernel32.WaitForSingleObject.argtypes = (wintypes.HANDLE, wintypes.DWORD)
        kernel32.CloseHandle.argtypes = (wintypes.HANDLE,)
        handle = kernel32.OpenProcess(SYNCHRONIZE, False, pid)
        if not handle:
            return False
        try:
            return kernel32.WaitForSingleObject(handle, 0) == WAIT_TIMEOUT
        finally:
            kernel32.CloseHandle(handle)
    try:
        os.kill(pid, 0)
    except ProcessLookupError:
        return False
    except PermissionError:
        return True
    return True


class ParentWatchdog:
    """alive() devuelve False cuando el proceso padre ha terminado (se comprueba como mucho cada 'interval' s)."""

    def __init__(self, pid: int, interval: float = 1.0):
        self.pid = pid
        self.interval = interval
        self._next_check = 0.0
        self._alive = True

    def alive(self, now: float) -> bool:
        if self._alive and now >= self._next_check:
            self._next_check = now + self.interval
            self._alive = process_alive(self.pid)
        return self._alive
