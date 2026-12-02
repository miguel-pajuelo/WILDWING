"""Pruebas del protocolo UDP. Ejecutar desde vision/:  python -m unittest discover -s tests"""

import json
import unittest

from wildwing_vision.control.protocol import (
    MAX_PACKET_BYTES, PROTOCOL_VERSION, U32,
    ControlPacket, ControlPacketReceiver, ControlPacketStream, ProtocolError,
    decode_packet, encode_packet, is_newer_seq,
)


def _message(**overrides):
    base = {"v": PROTOCOL_VERSION, "sid": 7, "seq": 0, "t": 1.0, "tracking": True,
            "forward": 0.5, "turn": 0.0, "dive": 0.0, "brake": 0.0, "flaps": 0, "gesture": "GLIDE"}
    base.update(overrides)
    return json.dumps(base).encode("utf-8")


class EncodeDecodeTests(unittest.TestCase):
    def test_round_trip(self):
        packet = ControlPacket(sid=42, seq=10, t=3.25, tracking=True, forward=1.0, turn=-0.42,
                               dive=0.1, brake=0.0, flaps=17, gesture="TURN")
        self.assertEqual(decode_packet(encode_packet(packet)), packet)

    def test_axes_are_clamped_and_rounded(self):
        packet = ControlPacket(sid=1, seq=0, t=0.0, tracking=True, forward=1.7, turn=-3.0,
                               dive=-0.2, brake=0.12345)
        decoded = decode_packet(encode_packet(packet))
        self.assertEqual((decoded.forward, decoded.turn, decoded.dive, decoded.brake), (1.0, -1.0, 0.0, 0.123))

    def test_no_tracking_zeroes_axes_but_keeps_flaps(self):
        packet = ControlPacket(sid=1, seq=0, t=0.0, tracking=False, forward=1.0, turn=1.0, flaps=5, gesture="TURN")
        decoded = decode_packet(encode_packet(packet))
        self.assertEqual((decoded.forward, decoded.turn, decoded.flaps, decoded.gesture), (0.0, 0.0, 5, "NONE"))

    def test_encoded_packet_is_compact_single_line(self):
        data = encode_packet(ControlPacket(sid=1, seq=0, t=0.0, tracking=True))
        self.assertNotIn(b"\n", data)
        self.assertNotIn(b" ", data)
        self.assertLessEqual(len(data), MAX_PACKET_BYTES)

    def test_unknown_gesture_cannot_be_sent(self):
        with self.assertRaises(ProtocolError):
            encode_packet(ControlPacket(sid=1, seq=0, t=0.0, tracking=True, gesture="LOOP"))

    def test_invalid_packets_are_rejected(self):
        bad = [
            b"not json",
            b"[1, 2]",
            _message(v=2),
            _message(tracking=1),
            _message(seq=-1),
            _message(flaps=True),
            _message(turn="left"),
            json.dumps({"v": 1, "sid": 1}).encode(),
            b"{" + b" " * MAX_PACKET_BYTES + b"}",
        ]
        for data in bad:
            with self.subTest(data=data[:40]):
                with self.assertRaises(ProtocolError):
                    decode_packet(data)

    def test_flap_power_and_aim_round_trip(self):
        packet = ControlPacket(sid=1, seq=0, t=0.0, tracking=True, flaps=3, flap_power=0.42, flap_aim=0.75)
        decoded = decode_packet(encode_packet(packet))
        self.assertEqual((decoded.flap_power, decoded.flap_aim), (0.42, 0.75))

    def test_flap_fields_are_optional(self):
        decoded = decode_packet(_message())
        self.assertEqual((decoded.flap_power, decoded.flap_aim), (1.0, -1.0))

    def test_flap_power_never_zero_and_aim_clamped(self):
        decoded = decode_packet(_message(flap_power=0.0, flap_aim=3.0))
        self.assertGreater(decoded.flap_power, 0.0)
        self.assertEqual(decoded.flap_aim, 1.0)
        self.assertEqual(decode_packet(_message(flap_aim=-0.5)).flap_aim, -1.0)

    def test_stream_remembers_last_flap_power(self):
        stream = ControlPacketStream(sid=1)
        stream.register_flap(strength=0.3)
        self.assertEqual(stream.next_packet(flap_aim=None).flap_power, 0.3)
        self.assertEqual(stream.next_packet(flap_aim=None).flap_aim, -1.0)

    def test_fps_round_trip_optional_and_clamped(self):
        packet = ControlPacket(sid=1, seq=0, t=0.0, tracking=False, fps=29.66)
        self.assertEqual(decode_packet(encode_packet(packet)).fps, 29.7)
        self.assertEqual(decode_packet(_message()).fps, 0.0)
        self.assertEqual(decode_packet(_message(fps=-5)).fps, 0.0)
        self.assertEqual(decode_packet(_message(fps=5000)).fps, 1000.0)
        with self.assertRaises(ProtocolError):
            decode_packet(_message(fps="fast"))

    def test_unknown_gesture_from_wire_is_ignored(self):
        self.assertEqual(decode_packet(_message(gesture="LOOP")).gesture, "NONE")


class SequenceTests(unittest.TestCase):
    def test_is_newer_with_wraparound(self):
        self.assertTrue(is_newer_seq(1, 0))
        self.assertTrue(is_newer_seq(0, U32 - 1))
        self.assertFalse(is_newer_seq(5, 5))
        self.assertFalse(is_newer_seq(4, 5))

    def test_stream_counts_packets_and_flaps(self):
        stream = ControlPacketStream(sid=3, clock=lambda: 9.0)
        first = stream.next_packet()
        stream.register_flap()
        stream.register_flap(2)
        second = stream.next_packet(forward=1.0)
        self.assertEqual((first.seq, second.seq), (0, 1))
        self.assertEqual((first.flaps, second.flaps), (0, 3))
        self.assertEqual(second.t, 9.0)


class ReceiverTests(unittest.TestCase):
    def setUp(self):
        self.stream = ControlPacketStream(sid=11)
        self.receiver = ControlPacketReceiver()

    def test_first_packet_never_fires_flaps(self):
        self.stream.register_flap(4)
        self.assertEqual(self.receiver.accept(self.stream.next_packet()), 0)

    def test_lost_packet_does_not_lose_flaps(self):
        self.receiver.accept(self.stream.next_packet())
        self.stream.register_flap()
        self.stream.next_packet()  # se pierde por el camino
        self.stream.register_flap()
        self.assertEqual(self.receiver.accept(self.stream.next_packet()), 2)

    def test_old_or_duplicate_packets_are_dropped(self):
        old = self.stream.next_packet()
        self.receiver.accept(old)
        self.receiver.accept(self.stream.next_packet())
        self.assertIsNone(self.receiver.accept(old))

    def test_sender_restart_resets_reference(self):
        self.stream.register_flap(10)
        self.receiver.accept(self.stream.next_packet())
        restarted = ControlPacketStream(sid=12)
        self.assertEqual(self.receiver.accept(restarted.next_packet()), 0)
        restarted.register_flap()
        self.assertEqual(self.receiver.accept(restarted.next_packet()), 1)

    def test_flap_counter_wraparound(self):
        self.stream.flaps = U32 - 1
        self.receiver.accept(self.stream.next_packet())
        self.stream.register_flap(2)
        self.assertEqual(self.receiver.accept(self.stream.next_packet()), 2)


if __name__ == "__main__":
    unittest.main()
