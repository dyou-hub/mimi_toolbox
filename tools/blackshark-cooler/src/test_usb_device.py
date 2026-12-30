import ctypes
import unittest
from unittest.mock import patch
import usb_device


class Kernel:
    def __init__(self):
        self.reads = 0
        self.cancels = 0
        self.closed = []
        self.events = 20
        self.waits = []
        self.frame = bytes(range(65))
        self.write_pending = False
        self.write_completed = True

    def CreateFileW(self, *args): return 10
    def CreateEventW(self, *args):
        self.events += 1
        return self.events
    def ResetEvent(self, event): return True
    def ReadFile(self, handle, buffer, size, count, over):
        self.reads += 1
        buffer.raw = self.frame
        return False
    def WriteFile(self, handle, buffer, size, count, over):
        count._obj.value = size
        return not self.write_pending
    def WaitForSingleObject(self, event, timeout): return self.waits.pop(0) if self.waits else 0
    def GetOverlappedResult(self, handle, over, count, wait):
        count._obj.value = 65
        return self.write_completed if over._obj.hEvent == 22 else True
    def CancelIoEx(self, *args): self.cancels += 1; return True
    def CloseHandle(self, handle): self.closed.append(handle); return True


class UsbTests(unittest.TestCase):
    def setUp(self):
        self.kernel = Kernel()
        self.patchers = [patch('usb_device.k', self.kernel), patch('usb_device.paths', lambda: iter(['test-device'])),
                         patch('usb_device.c.get_last_error', return_value=997)]
        for patcher in self.patchers: patcher.start()
        self.device = usb_device.Device()

    def tearDown(self):
        self.device.close()
        for patcher in reversed(self.patchers): patcher.stop()

    def test_timeout_keeps_read_until_ack_arrives(self):
        self.kernel.waits = [258, 258, 0]
        self.assertEqual(self.device.io(timeout=0), b'')
        self.assertEqual(self.device.io(timeout=10), b'')
        self.assertEqual(self.device.io(timeout=10), self.kernel.frame)
        self.assertEqual(self.kernel.reads, 1)
        self.assertEqual(self.kernel.cancels, 0)

    def test_write_queues_read_first_and_reuses_events(self):
        for _ in range(4): self.device.send(7, b'\0')
        self.assertEqual(self.kernel.reads, 1)
        self.assertEqual(self.kernel.events, 22)
        self.assertEqual(self.device.io(), self.kernel.frame)

    def test_close_drains_pending_read_and_is_idempotent(self):
        self.kernel.waits = [258]
        self.device.io(timeout=0)
        self.device.close()
        self.device.close()
        self.assertEqual(self.kernel.cancels, 1)
        self.assertEqual(self.kernel.closed, [21, 22, 10])

    def test_write_completed_at_timeout_boundary_is_not_lost(self):
        self.kernel.write_pending = True
        self.kernel.waits = [258]
        self.device.send(7, b'\0')
        self.assertEqual(self.kernel.cancels, 1)

    def test_cancelled_write_reports_timeout(self):
        self.kernel.write_pending = True
        self.kernel.write_completed = False
        self.kernel.waits = [258]
        with self.assertRaises(TimeoutError): self.device.send(7, b'\0')


if __name__ == '__main__': unittest.main()
