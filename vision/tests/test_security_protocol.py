"""
El estado de la clave viaja a Unity en los paquetes UDP (campo "sec") y Unity no deja jugar
hasta recibir GRANTED. Desde vision/:  python -m unittest discover -s tests
"""

import json
import socket
import unittest

from wildwing_vision.control.gestures import ControlOutput
from wildwing_vision.control.protocol import (
    MAX_PACKET_BYTES, PROTOCOL_VERSION, SECURITY_STATES, ControlPacketStream, ProtocolError, SecurityStatus,
    decode_packet, encode_packet,
)
from wildwing_vision.control.udp_sender import UdpControlSender


class SecurityFieldTests(unittest.TestCase):
    def test_round_trip(self):
        stream = ControlPacketStream(sid=3)
        status = SecurityStatus("HOLDING", entered=2, length=4, hold=0.5)
        packet = decode_packet(encode_packet(stream.next_packet(tracking=False, security=status)))
        self.assertEqual(packet.security, status)
        self.assertFalse(packet.tracking)

    def test_calib_is_a_known_state(self):
        self.assertIn("CALIB", SECURITY_STATES)
        status = SecurityStatus("CALIB", 0, 4, 0.5)
        packet = decode_packet(encode_packet(ControlPacketStream(sid=7).next_packet(tracking=False, security=status)))
        self.assertEqual(packet.security, status)

    def test_without_security_field_is_still_valid(self):
        data = json.dumps({"v": PROTOCOL_VERSION, "sid": 1, "seq": 0, "t": 0.0, "tracking": True,
                           "forward": 0.0, "turn": 0.0, "dive": 0.0, "brake": 0.0, "flaps": 0}).encode()
        self.assertIsNone(decode_packet(data).security)

    def test_rejects_unknown_state_and_bad_progress(self):
        with self.assertRaises(ProtocolError):
            SecurityStatus("OPEN")
        with self.assertRaises(ProtocolError):
            SecurityStatus("LOCKED", entered=5, length=4)
        base = {"v": PROTOCOL_VERSION, "sid": 1, "seq": 0, "t": 0.0, "tracking": False,
                "forward": 0.0, "turn": 0.0, "dive": 0.0, "brake": 0.0, "flaps": 0}
        for extra in ({"sec": "OPEN", "sec_n": 0, "sec_len": 4},
                      {"sec": "LOCKED", "sec_n": 5, "sec_len": 4},
                      {"sec": "LOCKED", "sec_n": 0}):
            with self.assertRaises(ProtocolError):
                decode_packet(json.dumps({**base, **extra}).encode())

    def test_full_packet_fits(self):
        stream = ControlPacketStream(sid=2**31 - 1)
        packet = stream.next_packet(forward=1, turn=-1, dive=1, brake=1, gesture="BRAKE", t=1e9, flap_aim=0.5,
                                    security=SecurityStatus("GRANTED", 8, 8, 1.0))
        self.assertLessEqual(len(encode_packet(packet)), MAX_PACKET_BYTES)


class SenderSecurityTests(unittest.TestCase):
    def test_locked_packets_then_control_packets_carry_status(self):
        listener = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        listener.bind(("127.0.0.1", 0))
        listener.settimeout(1.0)
        sender = UdpControlSender("127.0.0.1", listener.getsockname()[1])
        try:
            sender.send(ControlOutput(tracking=True))
            self.assertIsNone(decode_packet(listener.recvfrom(1024)[0]).security)

            sender.set_security(SecurityStatus("LOCKED", 1, 4))
            sender.send_locked(2.0)
            locked = decode_packet(listener.recvfrom(1024)[0])
            self.assertFalse(locked.tracking)
            self.assertEqual(locked.security.state, "LOCKED")

            sender.set_security(SecurityStatus("GRANTED", 4, 4, 1.0))
            sender.send(ControlOutput(tracking=True, forward=1.0, gesture="GLIDE"))
            control = decode_packet(listener.recvfrom(1024)[0])
            self.assertTrue(control.tracking)
            self.assertEqual(control.security.state, "GRANTED")
        finally:
            sender.close()
            listener.close()


if __name__ == "__main__":
    unittest.main()
