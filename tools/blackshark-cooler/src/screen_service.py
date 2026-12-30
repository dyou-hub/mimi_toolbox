"""All LCD I/O stays on the existing controller thread, alongside fan control."""
import json
import logging
import queue
import time
from collections import deque
from paths import ROOT
from screen_protocol import image_info, image_packet, layout_payload, telemetry_payload, CHUNK_BYTES, IMAGE_BYTES

PACKET_GAP_SECONDS = .002


class ScreenService:
    def __init__(self, controller):
        self.ctrl = controller
        self.requests = queue.Queue(maxsize=4)
        self.original_on = None
        self.upload = None
        self.index = 0
        self.pending_since = None
        self.next_send = 0
        self.started_at = None
        self.heartbeat_grace_until = 0
        self.acks = deque(maxlen=8)
        self.monitor = False
        self.last_telemetry = 0
        self.saved = {}
        try:
            self.saved = json.loads((ROOT / 'screen.json').read_text(encoding='utf8'))
        except (OSError, ValueError):
            pass

    def request(self, action, value=None):
        if action not in ('settings', 'image', 'cancel'):
            raise ValueError('未知屏幕操作')
        if action == 'settings':
            if not isinstance(value, dict) or type(value.get('on')) is not bool:
                raise ValueError('无效屏幕设置')
            layout_payload(value.get('fields', []))
        if action == 'image' and (not isinstance(value, bytes) or len(value) != IMAGE_BYTES):
            raise ValueError('无效屏幕图像')
        if action == 'cancel':
            # Cancellation must not wait behind queued uploads/settings.
            while True:
                try: self.requests.get_nowait()
                except queue.Empty: break
        try:
            self.requests.put_nowait((action, value))
        except queue.Full:
            raise ValueError('屏幕操作排队中，请等待完成')

    def connected(self):
        self.upload = None
        self.pending_since = None
        self.acks.clear()
        self.monitor = False
        self.ctrl.update(screen_message='屏幕已连接，等待操作', screen_busy=False)
        try:
            value = self.ctrl.query(0xc1)
            if value not in (b'\0', b'\1'):
                raise ValueError('屏幕开关响应格式不匹配')
            if self.original_on is None:
                self.original_on = value
            self.ctrl.update(screen_on=bool(value[0]))
            if self.saved:
                self.apply_settings(self.saved)
        except Exception as exc:
            self.ctrl.update(screen_message='屏幕读取失败：' + str(exc))

    def interrupt(self, reason):
        if self.upload is None:
            return
        self.upload = None
        self.pending_since = None
        self.acks.clear()
        self.heartbeat_grace_until = time.monotonic() + 5
        self.ctrl.update(screen_busy=False, screen_message='图片上传已中止：' + reason)

    def apply_settings(self, value):
        fields = value.get('fields', [])
        payload = layout_payload(fields)
        self.ctrl.query(0xc0, bytes([int(value['on'])]), True)
        self.ctrl.query(0xc2, payload, True)
        self.monitor = value['on'] and bool(fields)
        self.saved = {'on': value['on'], 'fields': fields}
        temp = ROOT / 'screen.tmp'
        temp.write_text(json.dumps(self.saved, ensure_ascii=False), encoding='utf8')
        temp.replace(ROOT / 'screen.json')
        self.ctrl.update(screen_on=value['on'], screen_message='屏幕设置已由设备确认')

    def tick(self):
        try:
            try:
                action, value = self.requests.get_nowait()
            except queue.Empty:
                action = None
            if action == 'cancel':
                self.upload = None
                self.pending_since = None
                self.acks.clear()
                self.ctrl.update(screen_busy=False, screen_message='已停止发送图片；重新上传可覆盖未完成传输')
            elif action == 'settings':
                if self.upload is not None:
                    raise ValueError('图片传输期间请先取消上传')
                self.apply_settings(value)
            elif action == 'image':
                if self.upload is not None:
                    raise ValueError('已有图片正在上传')
                self.ctrl.query(0xc4, image_info(value), True)
                self.upload, self.index = value, 0
                self.started_at = time.monotonic()
                self.pending_since = None
                self.next_send = time.monotonic() + .2
                self.acks.clear()
                self.ctrl.update(screen_busy=True, screen_progress=0, screen_message='正在上传图片…')
            if self.upload is not None:
                # A short burst yields to fan protection every control iteration.
                deadline = time.monotonic() + .08
                total = (len(self.upload) + CHUNK_BYTES - 1) // CHUNK_BYTES
                while time.monotonic() < deadline and not self.ctrl.stop_event.is_set():
                    if self.pending_since is None:
                        if time.monotonic() < self.next_send:
                            delay = self.next_send - time.monotonic()
                            if delay <= .01:
                                time.sleep(max(0, delay))
                                continue
                            self.ctrl.receive(10)
                            break
                        self.ctrl.dev.io(image_packet(self.upload, self.index))
                        self.pending_since = time.monotonic()
                    if not self.acks:
                        self.ctrl.receive(10)
                    if not self.acks:
                        limit = 5 if self.index == total - 1 else 1
                        if time.monotonic() - self.pending_since >= limit:
                            raise TimeoutError('图片分包未确认（第 %d/%d 包），已停止；请重新上传' % (self.index + 1, total))
                        break
                    response = self.acks.popleft()
                    if response != b'\0':
                        raise RuntimeError('设备拒绝图片分包：' + response.hex())
                    self.pending_since = None
                    self.index += 1
                    # Keep the verified MCU turnaround gap; there is no additional
                    # 10 ms polling delay or second USB wait outside this burst.
                    self.next_send = time.monotonic() + PACKET_GAP_SECONDS
                    if self.index == total:
                        self.upload = None
                        elapsed = time.monotonic() - self.started_at
                        self.heartbeat_grace_until = time.monotonic() + 5
                        logging.info('LCD upload completed: bytes=%d packets=%d elapsed=%.3fs', IMAGE_BYTES, total, elapsed)
                        self.ctrl.update(screen_busy=False, screen_progress=100, screen_elapsed_s=round(elapsed, 2), screen_message='图片上传完成 · %.1f 秒，设备已确认所有分包' % elapsed)
                        break
                if self.upload is not None:
                    self.ctrl.update(screen_progress=self.index * 100 // total)
            if self.monitor and self.upload is None and time.monotonic() - self.last_telemetry >= 1:
                state = self.ctrl.snapshot()
                if time.monotonic() - self.ctrl.sensor_time > 8:
                    state.update(cpu=None, gpu=None)
                self.ctrl.dev.send(7, telemetry_payload(state))
                self.last_telemetry = time.monotonic()
        except Exception as exc:
            self.upload = None
            self.pending_since = None
            logging.exception('LCD operation')
            self.ctrl.update(screen_busy=False, screen_message='屏幕操作失败：' + str(exc))

    def restore(self):
        if self.original_on is not None:
            self.ctrl.query(0xc0, self.original_on, True)
