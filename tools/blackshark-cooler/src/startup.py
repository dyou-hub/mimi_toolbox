"""Current-user logon task, registered through the Windows Task Scheduler API."""
import json
import subprocess
from pathlib import Path
from paths import TOOL_ROOT, ENTRY

TASK = 'MiniToolboxBlackSharkCooler'
HELPER = Path(__file__).with_name('startup-task.ps1')


def task_action(action, *, task_name=TASK):
    if action not in ('query', 'enable', 'disable'):
        raise ValueError('无效自启动操作')
    process = subprocess.run(
        ['powershell.exe', '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass',
         '-File', str(HELPER), '-Action', action, '-TaskName', task_name,
         '-Executable', str(ENTRY), '-WorkingDirectory', str(TOOL_ROOT)],
        capture_output=True, creationflags=0x08000000, timeout=25)
    text = process.stdout.decode('utf-8-sig', errors='replace').strip()
    try:
        response = json.loads(text)
        if not isinstance(response, dict) or type(response.get('ok')) is not bool:
            raise ValueError('无效响应')
    except (ValueError, TypeError):
        details = process.stderr.decode('utf-8-sig', errors='replace').strip() or text
        raise RuntimeError('计划任务接口未返回有效结果（退出码 %s）：%s' %
                           (process.returncode, details or '系统没有返回错误文本'))
    if process.returncode or not response['ok']:
        raise RuntimeError(response.get('error') or '计划任务操作失败（退出码 %s）' % process.returncode)
    if type(response.get('enabled')) is not bool:
        raise RuntimeError('计划任务接口未返回启用状态')
    return response


def enabled():
    return task_action('query')['enabled']


def set_enabled(value):
    if type(value) is not bool:
        raise ValueError('自启动设置必须为布尔值')
    state = task_action('enable' if value else 'disable')
    if state['enabled'] != value:
        raise RuntimeError('计划任务状态与请求不一致')


if __name__ == '__main__':
    set_enabled(True)
