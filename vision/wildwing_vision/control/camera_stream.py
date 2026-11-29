"""
Captura en un hilo aparte con búfer de un solo fotograma: el bucle principal siempre procesa
la imagen más reciente y nunca espera a la cámara ni acumula retraso.
"""

from __future__ import annotations

import threading
import time
from typing import Optional, Tuple

import numpy as np


class LatestFrameReader:
    def __init__(self, capture):
        self._cap = capture
        self._lock = threading.Lock()
        self._frame: Optional[np.ndarray] = None
        self._frame_time = 0.0
        self._frame_id = 0
        self._failures = 0
        self._running = True
        self._thread = threading.Thread(target=self._loop, name="LatestFrameReader", daemon=True)
        self._thread.start()

    def _loop(self) -> None:
        while self._running:
            ok, frame = self._cap.read()
            now = time.monotonic()
            with self._lock:
                if ok and frame is not None:
                    self._frame, self._frame_time = frame, now
                    self._frame_id += 1
                    self._failures = 0
                else:
                    self._failures += 1
            if not ok:
                time.sleep(0.01)

    @property
    def failures(self) -> int:
        with self._lock:
            return self._failures

    def read(self, last_id: int = -1, timeout: float = 1.0) -> Tuple[Optional[np.ndarray], float, int]:
        """Devuelve (fotograma, instante de captura, id). Espera a uno más nuevo que last_id."""
        deadline = time.monotonic() + timeout
        while True:
            with self._lock:
                if self._frame is not None and self._frame_id != last_id:
                    return self._frame.copy(), self._frame_time, self._frame_id
            if time.monotonic() >= deadline:
                return None, 0.0, last_id
            time.sleep(0.002)

    def release(self) -> None:
        self._running = False
        self._thread.join(timeout=1.0)
        self._cap.release()
