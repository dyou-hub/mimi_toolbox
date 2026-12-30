import json
import subprocess
import unittest
from unittest.mock import patch
import startup


def response(data, code=0, stderr=b''):
    stdout = json.dumps(data, ensure_ascii=False).encode('utf8') if isinstance(data, dict) else data
    return subprocess.CompletedProcess([], code, stdout, stderr)


class StartupTests(unittest.TestCase):
    def test_status_comes_from_enabled_property(self):
        with patch('startup.subprocess.run', return_value=response({'ok': True, 'enabled': False, 'exists': True})):
            self.assertFalse(startup.enabled())

    def test_paths_passed_as_separate_arguments(self):
        with patch('startup.ENTRY', 'D:/中文 & tools/bin/BlackSharkCooler.exe'), patch('startup.subprocess.run', return_value=response({'ok': True, 'enabled': True})) as run:
            startup.set_enabled(True)
            args = run.call_args.args[0]
            self.assertEqual(args[args.index('-Executable') + 1], 'D:/中文 & tools/bin/BlackSharkCooler.exe')
            self.assertEqual(args[args.index('-Action') + 1], 'enable')
            self.assertNotIn('schtasks.exe', args)

    def test_utf8_system_error_is_preserved(self):
        with patch('startup.subprocess.run', return_value=response({'ok': False, 'enabled': False, 'error': '拒绝访问 [HRESULT -2147024891]'}, 1)):
            with self.assertRaisesRegex(RuntimeError, '拒绝访问.*HRESULT'):
                startup.set_enabled(True)

    def test_silent_failure_has_exit_code(self):
        with patch('startup.subprocess.run', return_value=response(b'', 4294967295)):
            with self.assertRaisesRegex(RuntimeError, '4294967295'):
                startup.set_enabled(True)

    def test_disable_uses_delete_action_and_checks_state(self):
        with patch('startup.subprocess.run', return_value=response({'ok': True, 'enabled': False})) as run:
            startup.set_enabled(False)
            self.assertEqual(run.call_args.args[0][run.call_args.args[0].index('-Action') + 1], 'disable')
        with patch('startup.subprocess.run', return_value=response({'ok': True, 'enabled': True})):
            with self.assertRaisesRegex(RuntimeError, '状态与请求不一致'):
                startup.set_enabled(False)

    def test_invalid_or_missing_result_rejected(self):
        for data in (b'null', b'[]', {'ok': True}, {'ok': 'true', 'enabled': True}):
            with self.subTest(data=data), patch('startup.subprocess.run', return_value=response(data)):
                with self.assertRaises(RuntimeError): startup.enabled()


if __name__ == '__main__': unittest.main()
