"""BRB02 3.0.3 LCD packets, independently implemented from local USB format.

The screen stores one 428 x 142 big-endian RGB565 image. Upload is not a
video transport: never repeatedly write animation frames to device storage.
"""
import binascii
import math
import struct
import time

WIDTH, HEIGHT = 428, 142
IMAGE_BYTES = WIDTH * HEIGHT * 2
CHUNK_BYTES = 58
FIELDS = {'cpu': 0, 'gpu': 1, 'rpm': 4, 'clock': 7}


def checked_frame(body):
    return b'\0' + body + bytes([sum(body) & 255])


def image_info(data, image_id=None):
    if len(data) != IMAGE_BYTES:
        raise ValueError('屏幕图片必须是 428 × 142 RGB565')
    image_id = int(time.time()) if image_id is None else image_id
    return struct.pack('<IIHB', image_id, len(data), binascii.crc_hqx(data, 0), 0)


def image_packet(data, index):
    if len(data) != IMAGE_BYTES:
        raise ValueError('无效屏幕图像长度')
    total = math.ceil(len(data) / CHUNK_BYTES)
    if not 0 <= index < total:
        raise ValueError('无效图片分包序号')
    chunk = data[index * CHUNK_BYTES:(index + 1) * CHUNK_BYTES]
    remaining = total - index | (0x8000 if index == 0 else 0)
    return checked_frame(bytes([0xa4, len(chunk) + 6]) + struct.pack('<HB', remaining, 0xc6) + chunk)


def layout_payload(fields):
    if len(fields) > 3 or len(set(fields)) != len(fields) or any(f not in FIELDS for f in fields):
        raise ValueError('小屏幕最多显示三个不同指标')
    return bytes([0, 0, len(fields)]) + b''.join(
        struct.pack('<BHB', FIELDS[f], x, 100)
        for f, x in zip(fields, (10, 143, 276)))


def telemetry_payload(snapshot, now=None):
    values = []
    for field in ('cpu', 'gpu'):
        value = snapshot.get(field)
        if isinstance(value, (int, float)) and not isinstance(value, bool) and math.isfinite(value) and 0 < value <= 120:
            values.append((FIELDS[field], round(value)))
    now = time.localtime() if now is None else now
    values.append((7, now.tm_hour * 60 + now.tm_min))
    return bytes([len(values)]) + b''.join(struct.pack('<BH', key, value) for key, value in values)
