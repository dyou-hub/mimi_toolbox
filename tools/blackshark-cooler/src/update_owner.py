"""Identify the long-running GUI, so host-managed updates wait for its real exit."""
import ctypes
import json
import os
from ctypes import wintypes


def creation_filetime():
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.GetCurrentProcess.restype = wintypes.HANDLE
    kernel.GetProcessTimes.argtypes = [wintypes.HANDLE] + [ctypes.POINTER(wintypes.FILETIME)] * 4
    kernel.GetProcessTimes.restype = wintypes.BOOL
    created, exited, system, user = (wintypes.FILETIME() for _ in range(4))
    if not kernel.GetProcessTimes(kernel.GetCurrentProcess(), ctypes.byref(created), ctypes.byref(exited), ctypes.byref(system), ctypes.byref(user)):
        raise ctypes.WinError(ctypes.get_last_error())
    return str((created.dwHighDateTime << 32) | created.dwLowDateTime)


def write_owner(directory):
    record = directory / "gui-process.json"
    temporary = directory / "gui-process.tmp"
    temporary.write_text(json.dumps({"pid": os.getpid(), "createdFileTime": creation_filetime()}), encoding="utf8")
    temporary.replace(record)


def clear_owner(directory):
    record = directory / "gui-process.json"
    try:
        if json.loads(record.read_text(encoding="utf8")).get("pid") == os.getpid():
            record.unlink()
    except (OSError, ValueError):
        pass
