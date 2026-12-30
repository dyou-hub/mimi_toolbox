import ctypes as c
from ctypes import wintypes as w
class GUID(c.Structure): _fields_=[('a',w.DWORD),('b',w.WORD),('c',w.WORD),('d',c.c_ubyte*8)]
class IFACE(c.Structure): _fields_=[('size',w.DWORD),('guid',GUID),('flags',w.DWORD),('reserved',c.c_void_p)]
s=c.WinDLL('setupapi'); h=c.WinDLL('hid'); k=c.WinDLL('kernel32',use_last_error=True)
s.SetupDiGetClassDevsW.restype=c.c_void_p;s.SetupDiGetClassDevsW.argtypes=[c.c_void_p,w.LPCWSTR,c.c_void_p,w.DWORD]
s.SetupDiEnumDeviceInterfaces.argtypes=[c.c_void_p,c.c_void_p,c.c_void_p,w.DWORD,c.c_void_p]
s.SetupDiGetDeviceInterfaceDetailW.argtypes=[c.c_void_p,c.c_void_p,c.c_void_p,w.DWORD,c.c_void_p,c.c_void_p]
k.CreateFileW.restype=c.c_void_p;k.CreateFileW.argtypes=[w.LPCWSTR,w.DWORD,w.DWORD,c.c_void_p,w.DWORD,w.DWORD,c.c_void_p]
k.CloseHandle.argtypes=[c.c_void_p]
h.HidD_GetProductString.argtypes=[c.c_void_p,c.c_void_p,w.DWORD];h.HidD_GetManufacturerString.argtypes=h.HidD_GetProductString.argtypes
s.SetupDiDestroyDeviceInfoList.argtypes=[c.c_void_p]
g=GUID();h.HidD_GetHidGuid(c.byref(g))
