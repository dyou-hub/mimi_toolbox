from PySide6.QtCore import Qt
from PySide6.QtGui import QColor, QImage, QImageReader, QPainter
from screen_protocol import WIDTH, HEIGHT


def read_image(path, frame=0):
    reader = QImageReader(str(path))
    size = reader.size()
    if size.width() <= 0 or size.height() <= 0 or size.width() * size.height() > 32_000_000:
        raise ValueError('图片无法识别或超过 3200 万像素')
    count = max(1, reader.imageCount())
    if not 0 <= frame < count or frame > 499:
        raise ValueError('GIF 帧序号超出范围（最多选择前 500 帧）')
    image = reader.read()
    for _ in range(frame):
        image = reader.read()
        if image.isNull():
            break
    if image.isNull():
        raise ValueError('图片解码失败：' + reader.errorString())
    return fit_image(image), min(count, 500)


def fit_image(image):
    canvas = QImage(WIDTH, HEIGHT, QImage.Format_RGB32)
    canvas.fill(QColor('#000000'))
    scaled = image.scaled(WIDTH, HEIGHT, Qt.KeepAspectRatio, Qt.SmoothTransformation)
    painter = QPainter(canvas)
    painter.drawImage((WIDTH - scaled.width()) // 2, (HEIGHT - scaled.height()) // 2, scaled)
    painter.end()
    return canvas


def rgb565(image):
    image = image.convertToFormat(QImage.Format_RGB32)
    if image.width() != WIDTH or image.height() != HEIGHT:
        raise ValueError('图片尺寸必须为 428 × 142')
    result = bytearray()
    for y in range(HEIGHT):
        for x in range(WIDTH):
            pixel = image.pixel(x, y)
            value = ((pixel >> 19 & 31) << 11) | ((pixel >> 10 & 63) << 5) | (pixel >> 3 & 31)
            result.extend(value.to_bytes(2, 'big'))
    return bytes(result)
