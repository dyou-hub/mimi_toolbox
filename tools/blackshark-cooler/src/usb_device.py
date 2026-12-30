"""Overlapped HID transport with a persistent read across polling timeouts."""
import ctypes as c
from ctypes import wintypes as w
from detect_hid import s, h, k, g, IFACE


class OVER(c.Structure):
    _fields_ = [('Internal', c.c_size_t), ('InternalHigh', c.c_size_t),
                ('Offset', w.DWORD), ('OffsetHigh', w.DWORD), ('hEvent', c.c_void_p)]


k.CreateEventW.restype = c.c_void_p
k.CreateEventW.argtypes = [c.c_void_p, w.BOOL, w.BOOL, w.LPCWSTR]
k.ResetEvent.argtypes = [c.c_void_p]
k.ReadFile.argtypes = [c.c_void_p, c.c_void_p, w.DWORD, c.c_void_p, c.c_void_p]
k.WriteFile.argtypes = k.ReadFile.argtypes
k.WaitForSingleObject.argtypes = [c.c_void_p, w.DWORD]
k.CancelIoEx.argtypes = [c.c_void_p, c.c_void_p]
k.GetOverlappedResult.argtypes = [c.c_void_p, c.c_void_p, c.c_void_p, w.BOOL]


def paths():
    dev = s.SetupDiGetClassDevsW(c.byref(g), None, None, 18)
    try:
        i = 0
        while True:
            interface = IFACE()
            interface.size = c.sizeof(interface)
            if not s.SetupDiEnumDeviceInterfaces(dev, None, c.byref(g), i, c.byref(interface)):
                break
            i += 1
            size = w.DWORD()
            s.SetupDiGetDeviceInterfaceDetailW(dev, c.byref(interface), None, 0, c.byref(size), None)
            buffer = c.create_string_buffer(size.value)
            c.cast(buffer, c.POINTER(w.DWORD))[0] = 8
            if s.SetupDiGetDeviceInterfaceDetailW(dev, c.byref(interface), buffer, size, None, None):
                path = c.wstring_at(c.addressof(buffer) + 4)
                if 'vid_e2b7&pid_7001' in path:
                    yield path
    finally:
        s.SetupDiDestroyDeviceInfoList(dev)


class Device:
    def __init__(self):
        path = next(paths(), None)
        if path is None:
            raise FileNotFoundError('未找到 BRB02 USB 设备')
        self.handle = k.CreateFileW(path, 0xc0000000, 3, None, 3, 0x40000000, None)
        if self.handle == c.c_void_p(-1).value:
            raise OSError(c.get_last_error(), 'USB open')
        self._read_pending = False
        self._read_ready = None
        self._read_event = k.CreateEventW(None, True, False, None)
        self._write_event = k.CreateEventW(None, True, False, None)
        if not self._read_event or not self._write_event:
            self.close()
            raise OSError(c.get_last_error(), 'USB event')
        self._read_buffer = c.create_string_buffer(65)
        self._read_count = w.DWORD()
        self._read_over = OVER()

    def _queue_read(self):
        if self._read_pending or self._read_ready is not None:
            return
        k.ResetEvent(self._read_event)
        self._read_over = OVER()
        self._read_over.hEvent = self._read_event
        self._read_count = w.DWORD()
        if k.ReadFile(self.handle, self._read_buffer, 65, c.byref(self._read_count), c.byref(self._read_over)):
            self._read_ready = self._read_buffer.raw[:self._read_count.value]
        elif c.get_last_error() == 997:  # ERROR_IO_PENDING
            self._read_pending = True
        else:
            raise OSError(c.get_last_error(), 'USB read')

    def _read(self, timeout):
        self._queue_read()
        if self._read_ready is not None:
            data, self._read_ready = self._read_ready, None
            return data
        result = k.WaitForSingleObject(self._read_event, timeout)
        if result == 258:  # WAIT_TIMEOUT: keep this read alive for the next poll.
            return b''
        if result != 0:
            raise OSError(c.get_last_error(), 'USB read wait')
        count = w.DWORD()
        ok = k.GetOverlappedResult(self.handle, c.byref(self._read_over), c.byref(count), False)
        self._read_pending = False
        if not ok:
            raise OSError(c.get_last_error(), 'USB read result')
        return self._read_buffer.raw[:count.value]

    def _write(self, data, timeout):
        if len(data) > 65:
            raise ValueError('HID report exceeds 65 bytes')
        # Have a live read before writing so an immediate ACK is never missed.
        self._queue_read()
        buffer = c.create_string_buffer(data, 65)
        k.ResetEvent(self._write_event)
        over = OVER()
        over.hEvent = self._write_event
        count = w.DWORD()
        ok = k.WriteFile(self.handle, buffer, 65, c.byref(count), c.byref(over))
        if not ok:
            if c.get_last_error() != 997:
                raise OSError(c.get_last_error(), 'USB write')
            result = k.WaitForSingleObject(self._write_event, timeout)
            if result != 0:
                # Drain cancellation before releasing the write buffer; a write may
                # have completed at the timeout boundary and is then a success.
                k.CancelIoEx(self.handle, c.byref(over))
                completed = k.GetOverlappedResult(self.handle, c.byref(over), c.byref(count), True)
                if not completed:
                    if result == 258:
                        raise TimeoutError('USB write timeout')
                    raise OSError(c.get_last_error(), 'USB write wait')
            elif not k.GetOverlappedResult(self.handle, c.byref(over), c.byref(count), False):
                raise OSError(c.get_last_error(), 'USB write result')
        if count.value != 65:
            raise OSError('Incomplete USB write: %d/65 bytes' % count.value)
        return buffer.raw

    def io(self, data=None, timeout=500):
        if self.handle is None:
            raise OSError('USB device is closed')
        return self._read(timeout) if data is None else self._write(data, timeout)

    def send(self, cmd, payload=b''):
        if len(payload) > 60:
            raise ValueError('HID command payload exceeds report length')
        body = bytes([0xa5, len(payload) + 4, cmd]) + payload
        self.io(b'\0' + body + bytes([sum(body) & 255]))

    def close(self):
        if self.handle is None:
            return
        if self._read_pending:
            k.CancelIoEx(self.handle, c.byref(self._read_over))
            count = w.DWORD()
            k.GetOverlappedResult(self.handle, c.byref(self._read_over), c.byref(count), True)
            self._read_pending = False
        for event in (self._read_event, self._write_event):
            if event:
                k.CloseHandle(event)
        k.CloseHandle(self.handle)
        self.handle = None


if __name__ == '__main__':
    device = Device()
    try:
        device.send(1)
        for _ in range(12):
            report = device.io(timeout=500)
            if report:
                print('RX', report.hex(), flush=True)
    finally:
        device.close()
