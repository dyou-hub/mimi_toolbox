"""Exercise the production upload/controller, preserving the device's current pixels."""
import binascii
import json
from pathlib import Path
import struct
import sys
import time
import traceback

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'src'))
from conflicts import vendor_processes, stop_vendor_processes, restore_vendor_processes
from controller import Controller
from usb_device import Device
from control import parse_report
from paths import ROOT
from screen_protocol import IMAGE_BYTES, CHUNK_BYTES


def read_image():
    device = Device()
    try:
        device.send(0xc5)
        end = time.monotonic() + 3
        while time.monotonic() < end:
            response = parse_report(device.io(timeout=100))
            if response and response[0] == 0xc5:
                info = response[1]
                break
        else: raise TimeoutError('Image metadata missing')
        image_id, size, crc, status = struct.unpack('<IIHB', info)
        if size != IMAGE_BYTES or status != 0:
            raise ValueError('Unexpected screen metadata')
        device.send(0xc7)
        remaining = (size + CHUNK_BYTES - 1) // CHUNK_BYTES
        pixels = bytearray()
        while remaining:
            raw = device.io(timeout=1500)
            if len(raw) >= 7 and raw[1] == 0xa4 and raw[5] == 0xc8:
                number = int.from_bytes(raw[3:5], 'little') & 0x7fff
                if number != remaining:
                    raise ValueError('Unexpected readback packet order')
                pixels.extend(raw[6:raw[2]])
                device.send(0xc8, b'\0')
                remaining -= 1
            elif not parse_report(raw):
                raise TimeoutError('Image data missing')
        if len(pixels) != size:
            raise ValueError('Incomplete screen readback')
        return bytes(pixels), binascii.crc_hqx(pixels, 0) == crc
    finally:
        device.close()


report = {'passed': False}
controller = None
stopped = []
try:
    stopped = stop_vendor_processes(vendor_processes())
    if '--reuse-backup' in sys.argv:
        pixels = (ROOT / 'upload-benchmark-original.rgb565').read_bytes()
        original_crc_valid = None
    else:
        pixels, original_crc_valid = read_image()
        (ROOT / 'upload-benchmark-original.rgb565').write_bytes(pixels)
    report['originalCrcValid'] = original_crc_valid
    controller = Controller()
    samples, disconnects = [], []
    update = controller.update
    def observe(**values):
        if 'target' in values and 'message' in values:
            samples.append(time.monotonic())
        if values.get('connected') is False:
            disconnects.append(values.get('message'))
        update(**values)
    controller.update = observe
    controller.start()
    end = time.monotonic() + 25
    while time.monotonic() < end:
        state = controller.snapshot()
        if state['connected'] and state.get('cpu') is not None and state.get('gpu') is not None:
            break
        time.sleep(.1)
    else: raise RuntimeError('Controller/sensors not ready: ' + str(state))
    controller.screen.request('image', pixels)
    begin = time.monotonic()
    active = False
    while time.monotonic() - begin < 60:
        state = controller.snapshot()
        active |= bool(state.get('screen_busy'))
        if active and not state.get('screen_busy'):
            break
        if '失败' in state.get('screen_message', ''):
            raise RuntimeError(state['screen_message'])
        time.sleep(.005)
    else: raise TimeoutError('Upload did not complete')
    if state.get('screen_progress') != 100 or disconnects:
        raise RuntimeError('Upload failed or reconnected: ' + str(state) + str(disconnects))
    report.update(uploadSeconds=state['screen_elapsed_s'], packets=controller.screen.index,
                  maxControlGapSeconds=round(max((b-a for a, b in zip(samples, samples[1:])), default=0), 3),
                  temperatureAgeSeconds=round(time.monotonic() - controller.sensor_time, 3),
                  controlSamples=len(samples), disconnects=list(disconnects))
    # Outlast the post-upload heartbeat grace to verify ordinary RPM monitoring resumes.
    time.sleep(6)
    if not controller.snapshot().get('connected'):
        raise RuntimeError('Controller disconnected after upload')
    report['postUploadRpmAgeSeconds'] = round(time.monotonic() - controller.last_heartbeat, 3)
    if report['postUploadRpmAgeSeconds'] > 5:
        raise RuntimeError('RPM notifications failed to resume')
    controller.stop()
    controller.join(timeout=20)
    if controller.is_alive():
        raise RuntimeError('Controller failed to stop')
    after, crc_valid = read_image()
    if after != pixels or not crc_valid:
        raise ValueError('Uploaded image readback/CRC mismatch')
    report.update(passed=True, pixelsUnchanged=True, finalCrcValid=True)
except Exception:
    report['error'] = traceback.format_exc()
finally:
    if controller and controller.is_alive():
        controller.stop()
        controller.join(timeout=20)
    try:
        restore_vendor_processes(stopped)
    except Exception:
        report['restoreVendorError'] = traceback.format_exc()
    (ROOT / 'upload-benchmark.json').write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf8')
