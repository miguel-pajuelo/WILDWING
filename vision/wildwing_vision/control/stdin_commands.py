"""Órdenes que manda Unity por la entrada estándar (una letra por línea, p. ej. "R" o "B").

Cuando Unity lanza run_control.py no hay ventana de OpenCV que reciba el teclado, así que Unity
reenvía las teclas del panel de seguridad escribiéndolas en el stdin del proceso.
"""

from __future__ import annotations

import queue
import sys
import threading
from typing import List, Optional, TextIO


class StdinCommandReader:
    """Lee líneas del stream en un hilo aparte (readline bloquea) y las deja en una cola."""

    def __init__(self, stream: Optional[TextIO] = None):
        self._stream = stream if stream is not None else sys.stdin
        self._queue: "queue.Queue[str]" = queue.Queue()
        self._thread = threading.Thread(target=self._run, name="stdin-commands", daemon=True)
        self._thread.start()

    def _run(self) -> None:
        try:
            for line in iter(self._stream.readline, ""):   # línea a línea, sin esperar a llenar un búfer
                command = line.strip().upper()
                if command:
                    self._queue.put(command)
        except (OSError, ValueError):
            pass  # stdin cerrado (Unity ha terminado): no hay más órdenes

    def poll(self) -> List[str]:
        """Órdenes recibidas desde la última llamada (sin bloquear)."""
        commands = []
        while True:
            try:
                commands.append(self._queue.get_nowait())
            except queue.Empty:
                return commands

    def poll_keys(self) -> List[int]:
        """Igual que poll() pero como códigos de tecla (la primera letra de cada orden)."""
        return [ord(command[0]) for command in self.poll()]
