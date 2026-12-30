"""Installed resources and mutable state have separate locations."""
from pathlib import Path

TOOL_ROOT = Path(__file__).resolve().parent.parent
ROOT = TOOL_ROOT / 'data'
ASSETS = Path(__file__).resolve().parent / 'assets'
SENSORS = TOOL_ROOT / 'bin' / 'sensors'
ENTRY = TOOL_ROOT / 'bin' / 'BlackSharkCooler.exe'
ROOT.mkdir(parents=True, exist_ok=True)
