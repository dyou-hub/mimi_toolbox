"""Explicit hardware acceptance check: back up and re-upload identical pixels.

Does not start a second fan controller or send fan/light commands.
"""
import binascii
import json
from pathlib import Path
import struct
import sys
import time

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'src'))
from usb_device import Device
from control import parse_report
from screen_protocol import IMAGE_BYTES, CHUNK_BYTES, image_packet
from paths import ROOT


def main():
    device = Device()
    def query(command, payload=b''):
        device.send(command, payload)
        end = time.monotonic() + 3
        while time.monotonic() < end:
            response = parse_report(device.io(timeout=100))
            if response and response[0] == command:
                return response[1]
        raise TimeoutError(hex(command))
    original = None
    report = {}
    try:
        report['firmware'] = query(1).decode('ascii')
        if report['firmware'] != '3.0.3':
            raise ValueError('Unverified firmware')
        original = query(0xc1)
        info = query(0xc5)
        image_id, size, checksum, status = struct.unpack('<IIHB', info)
        if size != IMAGE_BYTES or status != 0:
            raise ValueError('Unexpected image metadata')
        reuse = '--restore-backup' in sys.argv
        if reuse:
            info = bytes.fromhex(json.loads((ROOT / 'screen-original-info.json').read_text())['metadata'])
            image_id, size, checksum, status = struct.unpack('<IIHB', info)
            image = bytearray((ROOT / 'screen-original.rgb565').read_bytes())
        else:
            image = bytearray()
            device.send(0xc7)
        expected = 0 if reuse else (size + CHUNK_BYTES - 1) // CHUNK_BYTES
        while expected:
            raw = device.io(timeout=1000)
            if len(raw) < 7 or raw[1] != 0xa4:
                if parse_report(raw): continue
                raise TimeoutError('Missing image data')
            length = raw[2]
            frame = raw[1:1 + length]
            # Firmware 3.0.3 has stale packet checksum bytes; whole-image CRC is checked below.
            if raw[5] != 0xc8:
                raise ValueError('Corrupt image response')
            remaining = int.from_bytes(raw[3:5], 'little') & 0x7fff
            if remaining != expected:
                raise ValueError('Image packet order mismatch')
            image.extend(raw[6:length])
            device.send(0xc8, b'\0')
            expected -= 1
        if len(image) != size or binascii.crc_hqx(image, 0) != checksum:
            raise ValueError('Image CRC mismatch')
        if not reuse:
            (ROOT / 'screen-original.rgb565').write_bytes(image)
            (ROOT / 'screen-original-info.json').write_text(json.dumps({'metadata': info.hex(), 'screenOn': original.hex()}), encoding='utf8')
        report['backupBytes'] = len(image)
        print('Backed up original image:', len(image), flush=True)
        # Re-upload exactly the same image, preserving its existing ID and pixels.
        if query(0xc4, info) != b'\0':
            raise ValueError('Metadata rejected')
        total = (len(image) + CHUNK_BYTES - 1) // CHUNK_BYTES
        started = time.monotonic()
        time.sleep(.2)
        for index in range(total):
            time.sleep(.01)
            device.io(image_packet(image, index))
            if index % 500 == 0: print('Uploading packet', index, flush=True)
            end = time.monotonic() + (5 if index == total - 1 else 2)
            while True:
                response = parse_report(device.io(timeout=50))
                if response and response[0] == 0xc6:
                    if response[1] != b'\0':
                        raise ValueError('Image packet rejected: ' + response[1].hex())
                    break
                if time.monotonic() >= end:
                    raise TimeoutError('Image upload ACK timeout at packet ' + str(index))
        report['uploadPackets'] = total
        report['uploadSeconds'] = round(time.monotonic() - started, 2)
        if query(0xc5) != info:
            raise ValueError('Image metadata readback mismatch')
        if query(0xc0, bytes([1 - original[0]])) != b'\0':
            raise ValueError('Switch rejected')
        if query(0xc1) != bytes([1 - original[0]]):
            raise ValueError('Switch readback mismatch')
        report['screenSwitchRoundtrip'] = True
        report['sameImageReadback'] = True
        print(json.dumps(report, ensure_ascii=False), flush=True)
        (ROOT / 'hardware-verification.json').write_text(json.dumps(report, indent=2), encoding='utf8')
    finally:
        if original is not None:
            try: query(0xc0, original)
            except Exception: pass
        device.close()


if __name__ == '__main__':
    main()
