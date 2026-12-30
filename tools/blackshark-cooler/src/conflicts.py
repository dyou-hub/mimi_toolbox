"""Identify only the official BRB02 companion process before sharing its USB."""
import ctypes as c
from ctypes import wintypes as w
from pathlib import Path
import subprocess


class ProcessEntry(c.Structure):
    _fields_ = [('size', w.DWORD), ('usage', w.DWORD), ('pid', w.DWORD),
                ('heap', c.c_size_t), ('module', w.DWORD), ('threads', w.DWORD),
                ('parent', w.DWORD), ('priority', w.LONG), ('flags', w.DWORD),
                ('name', w.WCHAR * 260)]


def vendor_processes():
    kernel = c.WinDLL('kernel32', use_last_error=True)
    kernel.CreateToolhelp32Snapshot.argtypes = [w.DWORD, w.DWORD]
    kernel.CreateToolhelp32Snapshot.restype = w.HANDLE
    kernel.Process32FirstW.argtypes = [w.HANDLE, c.POINTER(ProcessEntry)]
    kernel.Process32NextW.argtypes = [w.HANDLE, c.POINTER(ProcessEntry)]
    kernel.OpenProcess.argtypes = [w.DWORD, w.BOOL, w.DWORD]
    kernel.OpenProcess.restype = w.HANDLE
    kernel.QueryFullProcessImageNameW.argtypes = [w.HANDLE, w.DWORD, w.LPWSTR, c.POINTER(w.DWORD)]
    kernel.CloseHandle.argtypes = [w.HANDLE]
    snapshot = kernel.CreateToolhelp32Snapshot(2, 0)
    if snapshot == c.c_void_p(-1).value:
        raise c.WinError(c.get_last_error())
    found = []
    try:
        entry = ProcessEntry()
        entry.size = c.sizeof(entry)
        success = kernel.Process32FirstW(snapshot, c.byref(entry))
        while success:
            if entry.name.lower() in ('brb02service.exe', 'blacksharkservice.exe'):
                handle = kernel.OpenProcess(0x1000, False, entry.pid)
                if not handle:
                    raise RuntimeError('无法读取官方后台路径，请以管理员权限启动')
                try:
                    name, size = c.create_unicode_buffer(32768), w.DWORD(32768)
                    if not kernel.QueryFullProcessImageNameW(handle, 0, name, c.byref(size)):
                        raise c.WinError(c.get_last_error())
                    path = Path(name.value)
                    if path.name.lower() != entry.name.lower() or not path.is_file():
                        raise RuntimeError('官方后台程序路径无法确认')
                    found.append((entry.pid, path))
                finally:
                    kernel.CloseHandle(handle)
            success = kernel.Process32NextW(snapshot, c.byref(entry))
    finally:
        kernel.CloseHandle(snapshot)
    # Stop the watchdog before its BRB02 worker.
    return sorted(found, key=lambda item: item[1].name.lower() != 'blacksharkservice.exe')


def stop_vendor_processes(processes):
    stopped = []
    try:
        # Refresh identities immediately before terminating the confirmed processes.
        live = dict(vendor_processes())
        for pid, path in processes:
            if live.get(pid) != path:
                continue
            result = subprocess.run(['taskkill.exe', '/PID', str(pid), '/F'],
                                    capture_output=True, creationflags=0x08000000, timeout=10)
            if result.returncode:
                raise RuntimeError('关闭官方后台失败，请从任务管理器退出 BRB02 后台后重试')
            stopped.append(path)
        return stopped
    except Exception:
        restore_vendor_processes(stopped)
        raise


def restore_vendor_processes(paths):
    # The watchdog sees an already-running worker and does not launch a duplicate.
    for path in sorted(set(paths), key=lambda item: item.name.lower() == 'blacksharkservice.exe'):
        subprocess.Popen([str(path)], cwd=path.parent, creationflags=0x08000000)
