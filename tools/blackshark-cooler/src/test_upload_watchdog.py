import unittest
from types import SimpleNamespace
from unittest.mock import patch
from controller import Controller


class WatchdogTests(unittest.TestCase):
    def controller(self, upload, response_age, grace=0):
        return SimpleNamespace(screen=SimpleNamespace(upload=upload, heartbeat_grace_until=grace),
                               last_heartbeat=80, last_device_response=100-response_age)

    def test_image_ack_keeps_link_alive_without_rpm_heartbeat(self):
        with patch('controller.time.monotonic', return_value=100):
            Controller.check_heartbeat(self.controller(b'image', .01))

    def test_missing_ack_still_times_out_during_upload(self):
        with patch('controller.time.monotonic', return_value=100):
            with self.assertRaises(TimeoutError):
                Controller.check_heartbeat(self.controller(b'image', 6))

    def test_short_grace_ends_and_normal_rpm_watchdog_resumes(self):
        state = self.controller(None, .01, grace=101)
        with patch('controller.time.monotonic', return_value=100):
            Controller.check_heartbeat(state)
        with patch('controller.time.monotonic', return_value=102):
            with self.assertRaises(TimeoutError): Controller.check_heartbeat(state)

    def test_routine_fan_changes_wait_for_upload(self):
        state = self.controller(b'image', 0)
        self.assertFalse(Controller.may_adjust_cooling(state, False, 2000))
        self.assertFalse(Controller.may_adjust_cooling(state, True, 4800))
        state.screen.upload = None
        self.assertTrue(Controller.may_adjust_cooling(state, False, 2000))

    def test_emergency_preempts_upload_before_changing_fan(self):
        state = self.controller(b'image', 0)
        interrupted = []
        state.screen.interrupt = interrupted.append
        self.assertTrue(Controller.may_adjust_cooling(state, True, 2000))
        self.assertEqual(len(interrupted), 1)


if __name__ == '__main__': unittest.main()
