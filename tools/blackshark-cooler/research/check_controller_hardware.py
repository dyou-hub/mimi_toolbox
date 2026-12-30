"""Administrator acceptance check for the copied controller and LCD monitor."""
import json
from pathlib import Path
import sys
import time
import traceback

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'src'))
from controller import Controller
from conflicts import vendor_processes, stop_vendor_processes, restore_vendor_processes
from paths import ROOT

report = {}
stopped, controller = [], None
try:
    stopped = stop_vendor_processes(vendor_processes())
    controller = Controller()
    controller.start()
    end = time.monotonic() + 25
    while time.monotonic() < end:
        state = controller.snapshot()
        if state.get('connected') and state.get('cpu') is not None and state.get('gpu') is not None:
            break
        time.sleep(.25)
    else:
        raise RuntimeError('USB or temperature sensors not ready: ' + str(state))
    controller.screen.request('settings', {'on': True, 'fields': ['cpu', 'gpu', 'rpm']})
    end = time.monotonic() + 5
    while time.monotonic() < end:
        if controller.screen.monitor:
            break
        time.sleep(.1)
    if not controller.screen.monitor:
        raise RuntimeError('LCD settings did not complete: ' + str(controller.snapshot()))
    time.sleep(2)
    state = controller.snapshot()
    if not state.get('connected') or time.monotonic() - controller.sensor_time > 8:
        raise RuntimeError('USB or temperatures became stale')
    report = {'passed': True, 'snapshot': state, 'monitorEnabled': controller.screen.monitor}
except Exception:
    report = {'passed': False, 'error': traceback.format_exc()}
finally:
    if controller:
        controller.stop()
        controller.join(timeout=20)
        report['controllerStopped'] = not controller.is_alive()
    try:
        restore_vendor_processes(stopped)
    except Exception:
        report['restoreVendorError'] = traceback.format_exc()
    (ROOT / 'controller-verification.json').write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf8')
