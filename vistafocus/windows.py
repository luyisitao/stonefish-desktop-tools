import ctypes
from ctypes import wintypes
from dataclasses import dataclass


class MonitorInfo(ctypes.Structure):
    _fields_ = [
        ("cbSize", wintypes.DWORD), ("monitor", wintypes.RECT),
        ("work", wintypes.RECT), ("flags", wintypes.DWORD),
    ]


MONITORENUMPROC = ctypes.WINFUNCTYPE(
    wintypes.BOOL, wintypes.HMONITOR, wintypes.HDC, ctypes.POINTER(wintypes.RECT),
    wintypes.LPARAM,
)


@dataclass(frozen=True)
class Display:
    left: int
    top: int
    width: int
    height: int
    primary: bool


def enable_per_monitor_dpi():
    user = ctypes.WinDLL("user32")
    dpi_context = user.SetProcessDpiAwarenessContext
    dpi_context.argtypes = [ctypes.c_void_p]
    dpi_context.restype = wintypes.BOOL
    dpi_context(ctypes.c_void_p(-4))  # DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2


class WindowsDisplays:
    def __init__(self):
        self.user = ctypes.WinDLL("user32")
        self.user.EnumDisplayMonitors.argtypes = [
            wintypes.HDC, ctypes.POINTER(wintypes.RECT), MONITORENUMPROC, wintypes.LPARAM,
        ]
        self.user.EnumDisplayMonitors.restype = wintypes.BOOL
        self.user.GetMonitorInfoW.argtypes = [wintypes.HMONITOR, ctypes.POINTER(MonitorInfo)]
        self.user.GetMonitorInfoW.restype = wintypes.BOOL
        self.user.GetAncestor.argtypes = [wintypes.HWND, wintypes.UINT]
        self.user.GetAncestor.restype = wintypes.HWND
        self.user.SetWindowPos.argtypes = [
            wintypes.HWND, wintypes.HWND, ctypes.c_int, ctypes.c_int,
            ctypes.c_int, ctypes.c_int, wintypes.UINT,
        ]
        self.user.SetWindowPos.restype = wintypes.BOOL

    def displays(self):
        monitors = []

        @MONITORENUMPROC
        def visit(handle, _dc, _rect, _data):
            info = MonitorInfo(cbSize=ctypes.sizeof(MonitorInfo))
            if self.user.GetMonitorInfoW(handle, ctypes.byref(info)):
                rect = info.monitor
                monitors.append(Display(rect.left, rect.top, rect.right - rect.left,
                                        rect.bottom - rect.top, bool(info.flags & 1)))
            return True

        self.user.EnumDisplayMonitors(None, None, visit, 0)
        return monitors

    def wide_secondary(self):
        return next((m for m in self.displays()
                     if not m.primary and (m.width, m.height) == (1920, 480)), None)

    def place(self, window, display):
        handle = self.user.GetAncestor(window.winfo_id(), 2) or window.winfo_id()
        # Keep the existing Z order and focus while moving to virtual-screen coordinates.
        return bool(self.user.SetWindowPos(handle, None, display.left, display.top,
                                           display.width, display.height, 0x0004 | 0x0010))


class LastInput(ctypes.Structure):
    _fields_ = [("cbSize", wintypes.UINT), ("dwTime", wintypes.DWORD)]


class SessionInfoLevel1(ctypes.Structure):
    _fields_ = [
        ("session_id", wintypes.ULONG),
        ("connect_state", ctypes.c_int),
        ("flags", wintypes.LONG),
        ("station_name", wintypes.WCHAR * 33),
        ("user_name", wintypes.WCHAR * 21),
        ("domain_name", wintypes.WCHAR * 18),
        ("logon_time", ctypes.c_longlong),
        ("connect_time", ctypes.c_longlong),
        ("disconnect_time", ctypes.c_longlong),
        ("last_input_time", ctypes.c_longlong),
        ("current_time", ctypes.c_longlong),
        ("counters", wintypes.DWORD * 6),
    ]


class SessionInfo(ctypes.Structure):
    _fields_ = [("level", wintypes.DWORD), ("data", SessionInfoLevel1)]


class WindowsActions:
    CONTINUOUS = 0x80000000
    SYSTEM_REQUIRED = 0x1
    DISPLAY_REQUIRED = 0x2
    WTS_CURRENT_SESSION = 0xFFFFFFFF
    WTS_INFO_EX = 25

    def __init__(self):
        self.kernel = ctypes.WinDLL("kernel32")
        self.user = ctypes.WinDLL("user32")
        self.wts = ctypes.WinDLL("wtsapi32")
        self.kernel.SetThreadExecutionState.argtypes = [wintypes.DWORD]
        self.kernel.SetThreadExecutionState.restype = wintypes.DWORD
        self.kernel.GetTickCount.restype = wintypes.DWORD
        self.user.GetLastInputInfo.argtypes = [ctypes.POINTER(LastInput)]
        self.user.GetLastInputInfo.restype = wintypes.BOOL
        self.user.LockWorkStation.restype = wintypes.BOOL
        self.wts.WTSQuerySessionInformationW.argtypes = [
            wintypes.HANDLE, wintypes.DWORD, ctypes.c_int,
            ctypes.POINTER(ctypes.c_void_p), ctypes.POINTER(wintypes.DWORD),
        ]
        self.wts.WTSQuerySessionInformationW.restype = wintypes.BOOL
        self.wts.WTSFreeMemory.argtypes = [ctypes.c_void_p]
        self.wts.WTSFreeMemory.restype = None
        self.flags = self.CONTINUOUS

    def session_locked(self):
        buffer = ctypes.c_void_p()
        length = wintypes.DWORD()
        success = self.wts.WTSQuerySessionInformationW(
            None, self.WTS_CURRENT_SESSION, self.WTS_INFO_EX,
            ctypes.byref(buffer), ctypes.byref(length),
        )
        if not success:
            return None
        try:
            if not buffer.value or length.value < ctypes.sizeof(SessionInfo):
                return None
            info = ctypes.cast(buffer, ctypes.POINTER(SessionInfo)).contents
            if info.level != 1 or info.data.flags not in (0, 1):
                return None
            return info.data.flags == 0
        finally:
            self.wts.WTSFreeMemory(buffer)

    def power(self, system=False, display=False):
        flags = self.CONTINUOUS
        if system:
            flags |= self.SYSTEM_REQUIRED
        if display:
            flags |= self.DISPLAY_REQUIRED
        if flags == self.flags:
            return True
        if self.kernel.SetThreadExecutionState(flags):
            self.flags = flags
            return True
        return False

    def idle_seconds(self):
        data = LastInput(cbSize=ctypes.sizeof(LastInput))
        if not self.user.GetLastInputInfo(ctypes.byref(data)):
            return 0.0
        return ((self.kernel.GetTickCount() - data.dwTime) & 0xFFFFFFFF) / 1000

    def lock(self):
        return bool(self.user.LockWorkStation())
