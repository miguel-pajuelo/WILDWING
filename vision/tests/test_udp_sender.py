"""El emisor real manda paquetes válidos y cuenta los aletazos. Desde vision/:  python -m unittest discover -s tests"""

import socket
import unittest

from wildwing_vision.control.gestures import ControlOutput
from wildwing_vision.control.protocol import ControlPacketReceiver, decode_packet
from wildwing_vision.control.udp_sender import UdpControlSender


class UdpSenderTests(unittest.TestCase):
    def test_sends_packets_that_unity_rules_accept(self):
        listener = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        listener.bind(("127.0.0.1", 0))
        listener.settimeout(1.0)
        sender = UdpControlSender("127.0.0.1", listener.getsockname()[1])
        receiver = ControlPacketReceiver()
        try:
            outputs = [
                ControlOutput(tracking=True, forward=1.0, gesture="GLIDE"),
                ControlOutput(tracking=True, flap=True, gesture="FLAP"),
                ControlOutput(tracking=True, turn=-0.5, flap=True, gesture="FLAP"),
                ControlOutput(tracking=False),
            ]
            flaps = 0
            packets = []
            for out in outputs:
                sender.send(out, capture_time=1.0, fps=30.04)
                packet = decode_packet(listener.recvfrom(1024)[0])
                packets.append(packet)
                flaps += receiver.accept(packet)
            self.assertEqual(flaps, 2)
            self.assertEqual(sender.flaps, 2)
            self.assertEqual(packets[2].turn, -0.5)
            self.assertFalse(packets[3].tracking)
            self.assertEqual(packets[3].fps, 30.0)  # los FPS llegan aunque no haya persona
        finally:
            sender.close()
            listener.close()

    def test_no_listener_does_not_crash(self):
        sender = UdpControlSender("127.0.0.1", 9)  # puerto sin nadie escuchando
        try:
            for _ in range(3):
                sender.send(ControlOutput(tracking=True))
        finally:
            sender.close()


if __name__ == "__main__":
    unittest.main()
