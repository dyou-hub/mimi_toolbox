"""Optional bounded Mini Tool 1.0 status task; the GUI uses ordinary-tool mode."""
import json
import sys
import time
from paths import ROOT

TOOL_ID = 'dev.blackshark.cooler.status'


def run(stdin, stdout):
    run_id = ''
    def emit(kind, **values):
        stdout.write(json.dumps(dict(type=kind, runId=run_id, **values), ensure_ascii=False, allow_nan=False) + '\n')
        stdout.flush()
    try:
        line = stdin.readline(1_048_577)
        if len(line.encode('utf8')) > 1_048_576:
            raise ValueError('请求超过 1 MiB')
        request = json.loads(line)
        if not isinstance(request, dict):
            raise ValueError('请求必须为对象')
        if not isinstance(request.get('runId'), str) or not request['runId']:
            raise ValueError('缺少 runId')
        run_id = request['runId']
        if request.get('protocolVersion') != '1.0' or request.get('toolId') != TOOL_ID:
            raise ValueError('协议版本或工具 ID 不匹配')
        if request.get('parameters') != {}:
            raise ValueError('此状态任务不接收参数')
        if not isinstance(request.get('context'), dict):
            raise ValueError('缺少 context')
        emit('ready', protocolVersion='1.0')
        path = ROOT / 'runtime-status.json'
        if path.exists():
            if path.stat().st_size > 65536:
                raise ValueError('状态文件过大')
            state = json.loads(path.read_text(encoding='utf8'))
            age = max(0, time.time() - path.stat().st_mtime)
            emit('result', data={'fresh': age <= 10, 'ageSeconds': round(age, 1), 'snapshot': state,
                                 'message': '后台状态快照' if age <= 10 else '后台状态已过期，请启动 GUI 工具'})
        else:
            emit('result', data={'fresh': False, 'snapshot': None, 'message': 'GUI 工具尚未生成状态，请导入 bin/BlackSharkCooler.exe 启动'})
        return 0
    except Exception as exc:
        emit('error', code='INVALID_REQUEST_OR_STATE', message=str(exc))
        return 2


if __name__ == '__main__':
    sys.stdin.reconfigure(encoding='utf8')
    sys.stdout.reconfigure(encoding='utf8')
    sys.exit(run(sys.stdin, sys.stdout))
