"""Administrator acceptance check, then enable the requested production logon task.

Does not run the task, restart Windows, or interrupt the active cooler controller.
"""
import json
from pathlib import Path
import sys
import traceback
import uuid

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'src'))
import startup
from paths import ROOT

name = startup.TASK + '.Test-' + uuid.uuid4().hex
report = {}
try:
    before = startup.task_action('query', task_name=name)
    assert not before['exists'] and not before['enabled']
    enabled = startup.task_action('enable', task_name=name)
    queried = startup.task_action('query', task_name=name)
    for state in (enabled, queried):
        assert state['enabled'] and state['arguments'] == '--tray'
        assert state['runLevel'] == 1 and state['triggerType'] == 9
        assert state['executionTimeLimit'] == 'PT0S' and state['delay'] == 'PT15S'
        assert Path(state['executable']) == startup.ENTRY
    disabled = startup.task_action('disable', task_name=name)
    assert not disabled['exists'] and not disabled['enabled']
    report['createQueryDeletePassed'] = True
    production = startup.task_action('enable')
    assert production['enabled']
    report['production'] = production
    assert startup.enabled()
    report['passed'] = True
except Exception:
    report['passed'] = False
    report['error'] = traceback.format_exc()
finally:
    try:
        startup.task_action('disable', task_name=name)
    except Exception:
        report['cleanupError'] = traceback.format_exc()
    (ROOT / 'startup-verification.json').write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf8')
