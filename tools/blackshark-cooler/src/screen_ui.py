from pathlib import Path
from PySide6.QtCore import Qt
from PySide6.QtGui import QPixmap
from PySide6.QtWidgets import (QWidget, QVBoxLayout, QHBoxLayout, QLabel, QPushButton,
    QCheckBox, QFileDialog, QSpinBox, QProgressBar, QMessageBox)
from screen_media import read_image, rgb565


class ScreenPanel(QWidget):
    def __init__(self, controller, preview=False):
        super().__init__()
        self.ctrl, self.preview_mode, self.path, self.image = controller, preview, None, None
        layout = QVBoxLayout(self)
        layout.setContentsMargins(24, 24, 24, 24)
        title = QLabel('小屏幕 · 实时监控与自定义图片')
        title.setStyleSheet('font-size:20px;font-weight:600')
        layout.addWidget(title)
        self.on = QCheckBox('开启散热器小屏幕')
        self.on.setChecked(controller.screen.saved.get('on', True))
        layout.addWidget(self.on)
        row = QHBoxLayout()
        self.fields = {}
        saved = controller.screen.saved.get('fields', ['cpu', 'gpu', 'rpm'])
        for key, name in [('cpu', 'CPU 温度'), ('gpu', 'GPU 温度'), ('rpm', '风扇转速'), ('clock', '时间')]:
            box = QCheckBox(name)
            box.setChecked(key in saved)
            self.fields[key] = box
            row.addWidget(box)
        layout.addLayout(row)
        hint = QLabel('最多显示三个指标；取消全部勾选只显示背景图片。温度每秒更新，转速由散热器固件显示。')
        hint.setWordWrap(True)
        layout.addWidget(hint)
        apply = QPushButton('保存并应用屏幕设置')
        apply.clicked.connect(self.apply)
        layout.addWidget(apply)
        self.preview = QLabel('428 × 142 · 选择图片后预览')
        self.preview.setAlignment(Qt.AlignCenter)
        self.preview.setMinimumSize(428, 142)
        self.preview.setMaximumHeight(160)
        self.preview.setStyleSheet('background:#000;border:1px solid #33465f')
        layout.addWidget(self.preview)
        row = QHBoxLayout()
        choose = QPushButton('选择图片 / GIF')
        choose.clicked.connect(self.choose)
        row.addWidget(choose)
        row.addWidget(QLabel('GIF 静态帧'))
        self.frame = QSpinBox()
        self.frame.setButtonSymbols(QSpinBox.NoButtons)
        self.frame.setRange(1, 1)
        self.frame.valueChanged.connect(self.load)
        row.addWidget(self.frame)
        self.upload = QPushButton('上传到散热器')
        self.upload.setEnabled(False)
        self.upload.clicked.connect(self.send_image)
        row.addWidget(self.upload)
        layout.addLayout(row)
        self.filename = QLabel('支持 PNG / JPG / BMP；GIF 可选择任意一帧作为屏幕背景。')
        self.filename.setWordWrap(True)
        layout.addWidget(self.filename)
        note = QLabel('当前 BRB02 / 3.0.3 的已确认接口保存单张 RGB565 图片，尚无原生 GIF 动画播放接口。这里不会把静态首帧标为动画，也不会循环写入设备存储。上传会替换设备当前背景；退出仅恢复风扇、灯光与屏幕开关。')
        note.setWordWrap(True)
        note.setStyleSheet('color:#9aacc4')
        layout.addWidget(note)
        self.progress = QProgressBar()
        self.progress.setRange(0, 100)
        self.progress.setStyleSheet('QProgressBar{border:1px solid #33465f;border-radius:5px;background:#11151d;text-align:center;min-height:16px} QProgressBar::chunk{background:#2867a5;border-radius:4px}')
        layout.addWidget(self.progress)
        cancel = QPushButton('取消图片上传')
        cancel.clicked.connect(lambda: self.request('cancel'))
        layout.addWidget(cancel)
        self.status = QLabel('等待设备连接')
        self.status.setWordWrap(True)
        layout.addWidget(self.status)
        layout.addStretch()
        if preview:
            apply.setEnabled(False)
            cancel.setEnabled(False)

    def request(self, action, value=None):
        if self.preview_mode:
            return
        try:
            self.ctrl.screen.request(action, value)
            self.status.setText('操作已排队，等待设备确认…')
        except Exception as exc:
            QMessageBox.warning(self, '屏幕操作未提交', str(exc))

    def apply(self):
        self.request('settings', {'on': self.on.isChecked(), 'fields': [key for key, box in self.fields.items() if box.isChecked()]})

    def choose(self):
        path, _ = QFileDialog.getOpenFileName(self, '选择屏幕背景', '', '图片 (*.png *.jpg *.jpeg *.bmp *.gif)')
        if path:
            self.path = Path(path)
            self.frame.blockSignals(True)
            self.frame.setValue(1)
            self.frame.blockSignals(False)
            self.load()

    def load(self):
        if self.path is None:
            return
        try:
            self.image, count = read_image(self.path, self.frame.value() - 1)
            self.frame.setMaximum(count)
            self.preview.setPixmap(QPixmap.fromImage(self.image))
            self.filename.setText(f'{self.path.name} · 第 {self.frame.value()} / {count} 帧 · 等比例缩放，黑色补边')
            self.upload.setEnabled(not self.preview_mode)
        except Exception as exc:
            self.image = None
            self.upload.setEnabled(False)
            self.status.setText(str(exc))

    def send_image(self):
        if self.image is not None:
            self.request('image', rgb565(self.image))

    def refresh(self, state):
        self.status.setText(state.get('screen_message', '等待设备连接'))
        self.progress.setValue(state.get('screen_progress', 0))
        self.upload.setEnabled(self.image is not None and not self.preview_mode and state.get('connected', False) and not state.get('screen_busy', False))
