"""
El estado de la clave gestual viaja a Unity en los paquetes UDP (campo "sec") y Unity no deja jugar
hasta recibir GRANTED. Desde vision/:  python -m unittest discover -s tests
"""

import json
import socket
import unittest

from wildwing_vision import config
from wildwing_vision.control.gestures import ControlOutput
from wildwing_vision.control.protocol import (
    MAX_PACKET_BYTES, PROTOCOL_VERSION, ControlPacketStream, ProtocolError, SecurityStatus,
    decode_packet, encode_packet,
)
from wildwing_vision.control.udp_sender import UdpControlSender, security_status_from
from wildwing_vision.security.security_fsm import SecuritySequenceDecoder, SecurityState


class FakeClock:
    """Reloj simulado a 30 FPS para la FSM (los tiempos de la clave van en segundos)."""
    def __init__(self, start: float = 1000.0, fps: float = 30.0):
        self.t, self.dt = start, 1.0 / fps

    def tick(self) -> float:
        self.t += self.dt
        return self.t


def _enter_digit(decoder: SecuritySequenceDecoder, digit: int, clock: FakeClock) -> None:
    """Mantiene el puntero sobre la tecla hasta pulsarla y luego lo retira."""
    n_hold = int(config.DIGIT_HOLD_SECONDS / clock.dt) + 2
    n_release = int(config.RELEASE_SECONDS / clock.dt) + 2
    for _ in range(n_hold):
        decoder.update(str(digit), clock.tick())
    for _ in range(n_release):
        decoder.update(None, clock.tick())


class SecurityFieldTests(unittest.TestCase):
    def test_round_trip(self):
        stream = ControlPacketStream(sid=3)
        status = SecurityStatus("HOLDING", entered=2, length=4, hold=0.5)
        packet = decode_packet(encode_packet(stream.next_packet(tracking=False, security=status)))
        self.assertEqual(packet.security, status)
        self.assertFalse(packet.tracking)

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


class DecoderStatusTests(unittest.TestCase):
    def test_wrong_pin_goes_back_to_initial_state(self):
        decoder, clock = SecuritySequenceDecoder(secret_pin=[3, 1, 4, 2]), FakeClock()
        for digit in (3, 1, 4, 1):
            _enter_digit(decoder, digit, clock)
        self.assertEqual(security_status_from(decoder), SecurityStatus("DENIED", 4, 4, 0.0))

        clock.t += config.DENIED_DISPLAY_SECONDS + 0.1   # ya se ha mostrado el error
        decoder.update(None, clock.tick())
        self.assertEqual(decoder.state, SecurityState.LOCKED)
        self.assertEqual(security_status_from(decoder), SecurityStatus("LOCKED", 0, 4, 0.0))

    def test_correct_pin_is_granted(self):
        decoder, clock = SecuritySequenceDecoder(secret_pin=[3, 1, 4, 2]), FakeClock()
        _enter_digit(decoder, 3, clock)
        decoder.update("1", clock.tick())
        decoder.update("1", clock.tick())
        status = security_status_from(decoder)
        self.assertEqual((status.state, status.entered), ("HOLDING", 1))
        self.assertGreater(status.hold, 0.0)
        for digit in (1, 4, 2):
            _enter_digit(decoder, digit, clock)
        self.assertEqual(security_status_from(decoder).state, "GRANTED")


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
