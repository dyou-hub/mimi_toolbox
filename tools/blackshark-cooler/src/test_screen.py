import binascii
import io
import json
from pathlib import Path
import struct
import tempfile
import threading
import time
import unittest
from unittest.mock import patch
from PySide6.QtGui import QColor, QImage
from screen_protocol import (IMAGE_BYTES, WIDTH, HEIGHT, image_info, image_packet,
                             layout_payload, telemetry_payload)
from screen_media import fit_image, rgb565, read_image
from screen_service import ScreenService
from protocol import run, TOOL_ID


class FakeController:
    def __init__(self):
        self.status = {}
        self.calls = []
        self.writes = []
        self.stop_event = threading.Event()
        self.sensor_time = time.monotonic()
        self.dev = self
        self.reject = False
        self.acked_writes = 0

    def query(self, command, value=b'', ack=False):
        self.calls.append((command, value))
        if self.reject:
            raise TimeoutError('no ACK')
        return b'\1' if command == 0xc1 else b'\0'

    def update(self, **values): self.status.update(values)
    def snapshot(self): return dict(self.status)
    def io(self, data): self.writes.append(data)
    def send(self, command, value): self.calls.append((command, value))
    def receive(self, timeout):
        if self.acked_writes == len(self.writes): return None
        self.acked_writes += 1
        self.screen.acks.append(b'\0')
        return 0xc6, b'\0'


class ScreenTests(unittest.TestCase):
    def test_image_metadata_crc_and_size(self):
        data = b'\x12\x34' * (WIDTH * HEIGHT)
        identifier, size, crc, reserved = struct.unpack('<IIHB', image_info(data, 123))
        self.assertEqual((identifier, size, crc, reserved), (123, 121552, binascii.crc_hqx(data, 0), 0))
        with self.assertRaises(ValueError): image_info(b'bad')

    def test_long_packets_reassemble_and_checksum(self):
        data = bytes(range(256)) * (IMAGE_BYTES // 256) + bytes(range(IMAGE_BYTES % 256))
        total = (IMAGE_BYTES + 57) // 58
        rebuilt = bytearray()
        for index in range(total):
            packet = image_packet(data, index)
            self.assertLessEqual(len(packet), 65)
            self.assertEqual(packet[:2], b'\0\xa4')
            self.assertEqual(packet[2], len(packet) - 1)
            self.assertEqual(sum(packet[1:-1]) & 255, packet[-1])
            remaining = int.from_bytes(packet[3:5], 'little')
            self.assertEqual(remaining & 0x7fff, total - index)
            self.assertEqual(bool(remaining & 0x8000), index == 0)
            self.assertEqual(packet[5], 0xc6)
            rebuilt.extend(packet[6:-1])
        self.assertEqual(rebuilt, data)
        with self.assertRaises(ValueError): image_packet(data, total)

    def test_native_layout(self):
        self.assertEqual(layout_payload(['cpu', 'gpu', 'rpm']).hex(), '000003000a0064018f006404140164')
        self.assertEqual(layout_payload([]), b'\0\0\0')
        for fields in (['cpu'] * 2, ['unknown'], ['cpu', 'gpu', 'rpm', 'clock']):
            with self.assertRaises(ValueError): layout_payload(fields)

    def test_telemetry_skips_missing_temperature(self):
        now = time.struct_time((2026, 1, 1, 12, 34, 0, 0, 1, -1))
        self.assertEqual(telemetry_payload({'cpu': 65.4, 'gpu': float('nan')}, now), b'\2' + struct.pack('<BH', 0, 65) + struct.pack('<BH', 7, 754))

    def test_rgb565_big_endian_primary_colors(self):
        image = QImage(WIDTH, HEIGHT, QImage.Format_RGB32)
        image.fill(QColor('red'))
        image.setPixelColor(1, 0, QColor('green'))
        image.setPixelColor(2, 0, QColor('blue'))
        result = rgb565(image)
        self.assertEqual(result[:6], bytes.fromhex('f8000400001f'))
        self.assertEqual(len(result), IMAGE_BYTES)

    def test_letterboxing_and_file_decode(self):
        image = QImage(10, 10, QImage.Format_RGB32)
        image.fill(QColor('white'))
        scaled = fit_image(image)
        self.assertEqual(scaled.pixelColor(0, 0).name(), '#000000')
        self.assertEqual(scaled.pixelColor(WIDTH // 2, HEIGHT // 2).name(), '#ffffff')
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / '中文 image.png'
            image.save(str(path))
            decoded, count = read_image(path)
            self.assertEqual((decoded.width(), decoded.height(), count), (WIDTH, HEIGHT, 1))
            with self.assertRaises(ValueError): read_image(path, 1)

    def test_settings_saved_only_after_device_ack(self):
        with tempfile.TemporaryDirectory() as directory, patch('screen_service.ROOT', Path(directory)):
            controller = FakeController()
            service = ScreenService(controller)
            controller.screen = service
            service.request('settings', {'on': True, 'fields': ['cpu', 'gpu', 'rpm']})
            service.tick()
            self.assertTrue(service.monitor)
            self.assertTrue((Path(directory) / 'screen.json').exists())
            controller.reject = True
            service.request('settings', {'on': False, 'fields': []})
            with self.assertLogs(level='ERROR'):
                service.tick()
            self.assertTrue(json.loads((Path(directory) / 'screen.json').read_text())['on'])
            self.assertIn('no ACK', controller.status['screen_message'])

    def test_upload_complete_and_cancel_queue(self):
        with tempfile.TemporaryDirectory() as directory, patch('screen_service.ROOT', Path(directory)):
            controller = FakeController()
            service = ScreenService(controller)
            controller.screen = service
            service.request('image', bytes(IMAGE_BYTES))
            for _ in range(3000):
                service.tick()
                service.next_send = 0
                if service.upload is None: break
            self.assertEqual(controller.status['screen_progress'], 100)
            self.assertFalse(controller.status['screen_busy'])
            self.assertEqual(len(controller.writes), (IMAGE_BYTES + 57) // 58)
            service.request('image', bytes(IMAGE_BYTES))
            service.request('cancel')
            service.tick()
            self.assertIsNone(service.upload)
            self.assertTrue(service.requests.empty())

    def test_acknowledged_packets_continue_within_same_burst(self):
        with tempfile.TemporaryDirectory() as directory, patch('screen_service.ROOT', Path(directory)):
            controller = FakeController()
            service = ScreenService(controller)
            controller.screen = service
            service.request('image', bytes(IMAGE_BYTES))
            service.tick()
            service.next_send = 0
            service.tick()
            self.assertGreater(service.index, 1)

    def test_pending_ack_yields_and_timeout_stops_upload(self):
        with tempfile.TemporaryDirectory() as directory, patch('screen_service.ROOT', Path(directory)):
            controller = FakeController()
            controller.receive = lambda timeout: None
            service = ScreenService(controller)
            service.request('image', bytes(IMAGE_BYTES))
            service.tick()
            service.next_send = 0
            service.tick()
            self.assertEqual(len(controller.writes), 1)
            self.assertEqual(service.index, 0)
            # An ACK seen by a fan query is retained for the next LCD tick.
            service.acks.append(b'\0')
            service.tick()
            self.assertEqual(service.index, 1)
            service.next_send = 0
            service.tick()
            service.pending_since = time.monotonic() - 2
            with self.assertLogs(level='ERROR'):
                service.tick()
            self.assertIsNone(service.upload)
            self.assertFalse(controller.status['screen_busy'])
            self.assertIn('未确认', controller.status['screen_message'])

    def test_protocol_valid_and_invalid_requests(self):
        request = {'protocolVersion': '1.0', 'runId': '中文-id', 'toolId': TOOL_ID, 'parameters': {}, 'context': {}}
        with tempfile.TemporaryDirectory() as directory, patch('protocol.ROOT', Path(directory)):
            out = io.StringIO()
            self.assertEqual(run(io.StringIO(json.dumps(request) + '\n'), out), 0)
            events = [json.loads(line) for line in out.getvalue().splitlines()]
            self.assertEqual([e['type'] for e in events], ['ready', 'result'])
            self.assertTrue(all(e['runId'] == request['runId'] for e in events))
            self.assertFalse(events[-1]['data']['fresh'])
            request['parameters'] = {'unexpected': True}
            out = io.StringIO()
            self.assertEqual(run(io.StringIO(json.dumps(request)), out), 2)
            self.assertEqual(json.loads(out.getvalue())['type'], 'error')


if __name__ == '__main__': unittest.main()
