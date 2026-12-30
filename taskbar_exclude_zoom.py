"""
Standalone Taskbar-Excluding Zoom Backend for SmoothZoom.

Uses Windows DWM Windowed Magnification API (WC_MAGNIFIER) over the monitor's
work area (rcWork excluding Shell_TrayWnd / Shell_SecondaryTrayWnd) with
MagSetWindowFilterList(MW_FILTERMODE_EXCLUDE) so that:
  - Only the app / work area is zoomed smoothly at DWM VSync rate.
  - The Windows Taskbar remains 100% native, unzoomed, uncovered, and clickable.
  - Turning this mode OFF completely hides & resets the overlay without
    affecting SmoothZoom's default MagSetFullscreenTransform engine.
"""

import ctypes
import ctypes.wintypes as wintypes
from typing import List, Optional, Tuple

# Use private WinDLL instances so argtypes/restype NEVER collide with
# ctypes.windll.* configured by smooth_zoom.py or any other module.
user32 = ctypes.WinDLL("user32")
kernel32 = ctypes.WinDLL("kernel32")
mag = ctypes.WinDLL("Magnification")

LRESULT = ctypes.c_ssize_t

# Window styles & extended styles
WS_POPUP = 0x80000000
WS_CHILD = 0x40000000
WS_VISIBLE = 0x10000000
WS_CLIPCHILDREN = 0x02000000

WS_EX_TOPMOST = 0x00000008
WS_EX_TOOLWINDOW = 0x00000080
WS_EX_LAYERED = 0x00080000
WS_EX_TRANSPARENT = 0x00000020
WS_EX_NOACTIVATE = 0x08000000

SW_HIDE = 0
SW_SHOWNOACTIVATE = 4
LWA_ALPHA = 0x00000002

HWND_TOPMOST = ctypes.c_void_p(-1)
SWP_NOSIZE = 0x0001
SWP_NOMOVE = 0x0002
SWP_NOACTIVATE = 0x0010
SWP_SHOWWINDOW = 0x0040
SWP_NOOWNERZORDER = 0x0200

PM_REMOVE = 0x0001
MONITOR_DEFAULTTONEAREST = 2
MS_SHOWMAGNIFIEDCURSOR = 0x0001
MW_FILTERMODE_EXCLUDE = 0

_HOST_CLASS_NAME = "SmoothZoomExcludeTaskbarHost"


class _MONITORINFO(ctypes.Structure):
    _fields_ = [
        ("cbSize", wintypes.DWORD),
        ("rcMonitor", wintypes.RECT),
        ("rcWork", wintypes.RECT),
        ("dwFlags", wintypes.DWORD),
    ]


class _MAGTRANSFORM(ctypes.Structure):
    _fields_ = [("v", ctypes.c_float * 9)]


_WNDPROC = ctypes.WINFUNCTYPE(LRESULT, wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM)


class _WNDCLASSW(ctypes.Structure):
    _fields_ = [
        ("style", wintypes.UINT),
        ("lpfnWndProc", _WNDPROC),
        ("cbClsExtra", ctypes.c_int),
        ("cbWndExtra", ctypes.c_int),
        ("hInstance", wintypes.HINSTANCE),
        ("hIcon", wintypes.HICON),
        ("hCursor", wintypes.HANDLE),
        ("hbrBackground", wintypes.HBRUSH),
        ("lpszMenuName", wintypes.LPCWSTR),
        ("lpszClassName", wintypes.LPCWSTR),
    ]


# Explicit 64-bit-safe Win32 signatures (module-scoped)
def _configure_api():
    user32.DefWindowProcW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]
    user32.DefWindowProcW.restype = LRESULT

    user32.CreateWindowExW.argtypes = [
        wintypes.DWORD, wintypes.LPCWSTR, wintypes.LPCWSTR, wintypes.DWORD,
        ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int,
        wintypes.HWND, wintypes.HMENU, wintypes.HINSTANCE, wintypes.LPVOID,
    ]
    user32.CreateWindowExW.restype = wintypes.HWND

    user32.DestroyWindow.argtypes = [wintypes.HWND]
    user32.DestroyWindow.restype = wintypes.BOOL

    user32.ShowWindow.argtypes = [wintypes.HWND, ctypes.c_int]
    user32.ShowWindow.restype = wintypes.BOOL

    user32.SetWindowPos.argtypes = [
        wintypes.HWND, ctypes.c_void_p,
        ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int,
        wintypes.UINT,
    ]
    user32.SetWindowPos.restype = wintypes.BOOL

    user32.MoveWindow.argtypes = [
        wintypes.HWND, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int, wintypes.BOOL
    ]
    user32.MoveWindow.restype = wintypes.BOOL

    user32.SetLayeredWindowAttributes.argtypes = [wintypes.HWND, wintypes.COLORREF, wintypes.BYTE, wintypes.DWORD]
    user32.SetLayeredWindowAttributes.restype = wintypes.BOOL

    user32.UpdateWindow.argtypes = [wintypes.HWND]
    user32.UpdateWindow.restype = wintypes.BOOL

    user32.RegisterClassW.argtypes = [ctypes.POINTER(_WNDCLASSW)]
    user32.RegisterClassW.restype = wintypes.ATOM

    user32.GetMonitorInfoW.argtypes = [wintypes.HMONITOR, ctypes.POINTER(_MONITORINFO)]
    user32.GetMonitorInfoW.restype = wintypes.BOOL

    user32.MonitorFromPoint.argtypes = [wintypes.POINT, wintypes.DWORD]
    user32.MonitorFromPoint.restype = wintypes.HMONITOR

    user32.FindWindowW.argtypes = [wintypes.LPCWSTR, wintypes.LPCWSTR]
    user32.FindWindowW.restype = wintypes.HWND

    user32.FindWindowExW.argtypes = [wintypes.HWND, wintypes.HWND, wintypes.LPCWSTR, wintypes.LPCWSTR]
    user32.FindWindowExW.restype = wintypes.HWND

    user32.GetWindowRect.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.RECT)]
    user32.GetWindowRect.restype = wintypes.BOOL

    user32.IsWindowVisible.argtypes = [wintypes.HWND]
    user32.IsWindowVisible.restype = wintypes.BOOL

    user32.PeekMessageW.argtypes = [ctypes.POINTER(wintypes.MSG), wintypes.HWND, wintypes.UINT, wintypes.UINT, wintypes.UINT]
    user32.PeekMessageW.restype = wintypes.BOOL

    user32.TranslateMessage.argtypes = [ctypes.POINTER(wintypes.MSG)]
    user32.TranslateMessage.restype = wintypes.BOOL

    user32.DispatchMessageW.argtypes = [ctypes.POINTER(wintypes.MSG)]
    user32.DispatchMessageW.restype = LRESULT

    kernel32.GetModuleHandleW.argtypes = [wintypes.LPCWSTR]
    kernel32.GetModuleHandleW.restype = wintypes.HMODULE

    mag.MagSetWindowFilterList.argtypes = [wintypes.HWND, wintypes.DWORD, ctypes.c_int, ctypes.POINTER(wintypes.HWND)]
    mag.MagSetWindowFilterList.restype = wintypes.BOOL

    mag.MagSetWindowTransform.argtypes = [wintypes.HWND, ctypes.POINTER(_MAGTRANSFORM)]
    mag.MagSetWindowTransform.restype = wintypes.BOOL

    mag.MagSetWindowSource.argtypes = [wintypes.HWND, wintypes.RECT]
    mag.MagSetWindowSource.restype = wintypes.BOOL


_configure_api()

_class_registered = False
_wndproc_ref = None


def _ensure_host_class():
    global _class_registered, _wndproc_ref
    if _class_registered:
        return
    hinst = kernel32.GetModuleHandleW(None)

    def _wnd_proc(hwnd, msg, wparam, lparam):
        return user32.DefWindowProcW(hwnd, msg, wparam, lparam)

    _wndproc_ref = _WNDPROC(_wnd_proc)
    wc = _WNDCLASSW()
    wc.lpfnWndProc = _wndproc_ref
    wc.hInstance = hinst
    wc.lpszClassName = _HOST_CLASS_NAME
    atom = user32.RegisterClassW(ctypes.byref(wc))
    if atom or kernel32.GetLastError() == 1410:  # ERROR_CLASS_ALREADY_EXISTS
        _class_registered = True


def _find_taskbar_hwnds() -> List[int]:
    """Return HWNDs of primary and secondary Windows taskbars."""
    hwnds: List[int] = []
    primary = user32.FindWindowW("Shell_TrayWnd", None)
    if primary:
        hwnds.append(int(primary))
    sec = None
    while True:
        sec = user32.FindWindowExW(None, sec, "Shell_SecondaryTrayWnd", None)
        if not sec:
            break
        hwnds.append(int(sec))
    return hwnds


def _rects_overlap(a: Tuple[int, int, int, int], b: Tuple[int, int, int, int]) -> bool:
    return not (a[2] <= b[0] or a[0] >= b[2] or a[3] <= b[1] or a[1] >= b[3])


def _subtract_taskbar_edge(
    work: Tuple[int, int, int, int],
    tb: Tuple[int, int, int, int],
) -> Tuple[int, int, int, int]:
    """Clip work area along the edge occupied by a visible docked taskbar."""
    wl, wt, wr, wb = work
    tl, tt, tr, tb_b = tb
    if not _rects_overlap(work, tb):
        return work
    ww, wh = wr - wl, wb - wt
    tw, th = tr - tl, tb_b - tt
    # Horizontal taskbar (bottom or top)
    if tw >= th:
        mid_tb = (tt + tb_b) / 2.0
        mid_w = (wt + wb) / 2.0
        if mid_tb >= mid_w:
            wb = min(wb, tt)
        else:
            wt = max(wt, tb_b)
    else:
        # Vertical taskbar (left or right)
        mid_tb = (tl + tr) / 2.0
        mid_w = (wl + wr) / 2.0
        if mid_tb >= mid_w:
            wr = min(wr, tl)
        else:
            wl = max(wl, tr)
    if wr - wl < max(100, ww // 4) or wb - wt < max(100, wh // 4):
        return work
    return (wl, wt, wr, wb)


def compute_work_area(anchor_pt: Optional[Tuple[int, int]] = None) -> Tuple[int, int, int, int]:
    """
    Compute the exact physical monitor rectangle excluding the taskbar.
    Returns (left, top, right, bottom).
    """
    pt = wintypes.POINT(0, 0)
    if anchor_pt is not None:
        pt.x, pt.y = int(anchor_pt[0]), int(anchor_pt[1])
    hmon = user32.MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST)
    mi = _MONITORINFO()
    mi.cbSize = ctypes.sizeof(_MONITORINFO)
    if not user32.GetMonitorInfoW(hmon, ctypes.byref(mi)):
        sw = user32.GetSystemMetrics(0)
        sh = user32.GetSystemMetrics(1)
        return (0, 0, max(1, sw), max(1, sh))

    wl = int(mi.rcWork.left)
    wt = int(mi.rcWork.top)
    wr = int(mi.rcWork.right)
    wb = int(mi.rcWork.bottom)
    mon_rect = (int(mi.rcMonitor.left), int(mi.rcMonitor.top), int(mi.rcMonitor.right), int(mi.rcMonitor.bottom))
    work = (wl, wt, wr, wb)

    # Extra safeguard: if rcWork equals rcMonitor (e.g. non-auto-hide quirks or newly docked taskbar),
    # clip against any visible taskbar intersecting this monitor (skip if taskbar looks auto-hidden off-edge).
    for hwnd in _find_taskbar_hwnds():
        if not user32.IsWindowVisible(hwnd):
            continue
        rc = wintypes.RECT()
        if user32.GetWindowRect(hwnd, ctypes.byref(rc)):
            tb_rect = (int(rc.left), int(rc.top), int(rc.right), int(rc.bottom))
            if not _rects_overlap(mon_rect, tb_rect):
                continue
            # Skip tiny hidden strip (auto-hide taskbar peeking 1-2px)
            if (tb_rect[2] - tb_rect[0]) < 10 or (tb_rect[3] - tb_rect[1]) < 10:
                continue
            work = _subtract_taskbar_edge(work, tb_rect)

    if work[2] <= work[0] or work[3] <= work[1]:
        return (int(mi.rcMonitor.left), int(mi.rcMonitor.top), int(mi.rcMonitor.right), int(mi.rcMonitor.bottom))
    return work


class TaskbarExcludeZoomBackend:
    """
    Self-contained windowed Magnifier backend that zooms the app/work area
    while leaving the Windows Taskbar completely excluded and unzoomed.

    Must be used on the same thread that called mag.MagInitialize().
    """

    def __init__(self, owns_mag_init: bool = False):
        self._owns_mag_init = owns_mag_init
        self._mag_inited = False
        self._host_hwnd: Optional[int] = None
        self._mag_hwnd: Optional[int] = None
        self._is_active = False
        self._last_work: Optional[Tuple[int, int, int, int]] = None
        self._last_filter_ids: Tuple[int, ...] = ()
        self._last_zoom = 1.0
        self._last_src: Optional[Tuple[int, int, int, int]] = None

    @property
    def is_active(self) -> bool:
        return self._is_active

    @property
    def host_hwnd(self) -> int:
        return int(self._host_hwnd or 0)

    @property
    def mag_hwnd(self) -> int:
        return int(self._mag_hwnd or 0)

    @property
    def last_work_area(self) -> Optional[Tuple[int, int, int, int]]:
        return self._last_work

    def get_work_area(self, anchor_pt: Optional[Tuple[int, int]] = None) -> Tuple[int, int, int, int]:
        return compute_work_area(anchor_pt)

    def _ensure_windows(self, work: Tuple[int, int, int, int]) -> bool:
        if self._owns_mag_init and not self._mag_inited:
            self._mag_inited = bool(mag.MagInitialize())
            if not self._mag_inited:
                return False

        if self._host_hwnd and self._mag_hwnd:
            return True

        _ensure_host_class()
        hinst = kernel32.GetModuleHandleW(None)
        wl, wt, wr, wb = work
        ww, wh = max(1, wr - wl), max(1, wb - wt)

        ex_style = (
            WS_EX_TOPMOST
            | WS_EX_TOOLWINDOW
            | WS_EX_LAYERED
            | WS_EX_TRANSPARENT
            | WS_EX_NOACTIVATE
        )
        host = user32.CreateWindowExW(
            ex_style,
            _HOST_CLASS_NAME,
            "SmoothZoomWorkArea",
            WS_POPUP | WS_CLIPCHILDREN,
            wl, wt, ww, wh,
            None, None, hinst, None,
        )
        if not host:
            return False

        user32.SetLayeredWindowAttributes(host, 0, 255, LWA_ALPHA)

        mag_child = user32.CreateWindowExW(
            0,
            "Magnifier",
            "SmoothZoomMag",
            WS_CHILD | WS_VISIBLE | MS_SHOWMAGNIFIEDCURSOR,
            0, 0, ww, wh,
            host, None, hinst, None,
        )
        if not mag_child:
            user32.DestroyWindow(host)
            return False

        self._host_hwnd = int(host)
        self._mag_hwnd = int(mag_child)
        self._last_work = work
        self._last_filter_ids = ()
        self._update_filter_list()
        return True

    def _update_filter_list(self):
        if not self._host_hwnd or not self._mag_hwnd:
            return
        ids = [self._host_hwnd] + _find_taskbar_hwnds()
        # Windows Magnification API caps exclusion list at 25 windows
        ids = ids[:25]
        key = tuple(ids)
        if key == self._last_filter_ids:
            return
        arr = (wintypes.HWND * len(ids))(*ids)
        if mag.MagSetWindowFilterList(self._mag_hwnd, MW_FILTERMODE_EXCLUDE, len(ids), arr):
            self._last_filter_ids = key

    def _pump_messages(self):
        msg = wintypes.MSG()
        count = 0
        while count < 16 and user32.PeekMessageW(ctypes.byref(msg), None, 0, 0, PM_REMOVE):
            user32.TranslateMessage(ctypes.byref(msg))
            user32.DispatchMessageW(ctypes.byref(msg))
            count += 1

    def apply(
        self,
        zoom: float,
        view_x_off: float,
        view_y_off: float,
        work_area: Optional[Tuple[int, int, int, int]] = None,
    ) -> bool:
        """
        Apply zoom strictly inside the work area (excluding taskbar).
        view_x_off / view_y_off are offsets relative to work_area (left, top).
        """
        work = work_area if work_area is not None else self.get_work_area((0, 0))
        wl, wt, wr, wb = work
        ww = max(1, wr - wl)
        wh = max(1, wb - wt)

        if zoom <= 1.002:
            self.reset()
            return True

        if not self._ensure_windows(work):
            return False

        # Resize/reposition host if work area changed (e.g. taskbar moved/resized or display change)
        if self._last_work != work:
            user32.SetWindowPos(
                self._host_hwnd, HWND_TOPMOST,
                wl, wt, ww, wh,
                SWP_NOACTIVATE | SWP_NOOWNERZORDER,
            )
            user32.MoveWindow(self._mag_hwnd, 0, 0, ww, wh, True)
            self._last_work = work
            self._last_src = None

        self._update_filter_list()

        # Update magnification transform matrix only when changed meaningfully
        zf = float(zoom)
        if not self._is_active or abs(zf - self._last_zoom) > 0.0005:
            mt = _MAGTRANSFORM()
            mt.v[0] = zf
            mt.v[4] = zf
            mt.v[8] = 1.0
            if not mag.MagSetWindowTransform(self._mag_hwnd, ctypes.byref(mt)):
                return False
            self._last_zoom = zf

        # Source rect strictly clamped inside work area (never captures taskbar pixels)
        src_w = max(1, int(round(ww / zf)))
        src_h = max(1, int(round(wh / zf)))
        max_ox = max(0, ww - src_w)
        max_oy = max(0, wh - src_h)
        ox = int(round(max(0.0, min(float(max_ox), view_x_off))))
        oy = int(round(max(0.0, min(float(max_oy), view_y_off))))
        src_tuple = (wl + ox, wt + oy, wl + ox + src_w, wt + oy + src_h)

        if not self._is_active or src_tuple != self._last_src:
            rc = wintypes.RECT(*src_tuple)
            if not mag.MagSetWindowSource(self._mag_hwnd, rc):
                return False
            self._last_src = src_tuple

        if not self._is_active:
            user32.ShowWindow(self._host_hwnd, SW_SHOWNOACTIVATE)
            user32.SetWindowPos(
                self._host_hwnd, HWND_TOPMOST,
                wl, wt, ww, wh,
                SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_NOOWNERZORDER,
            )
            user32.UpdateWindow(self._host_hwnd)
            self._is_active = True

        self._pump_messages()
        return True

    def reset(self):
        """Hide the overlay and restore identity state cleanly."""
        if self._mag_hwnd and self._is_active:
            try:
                mt = _MAGTRANSFORM()
                mt.v[0] = 1.0
                mt.v[4] = 1.0
                mt.v[8] = 1.0
                mag.MagSetWindowTransform(self._mag_hwnd, ctypes.byref(mt))
            except Exception:
                pass
        if self._host_hwnd and (self._is_active or user32.IsWindowVisible(self._host_hwnd)):
            try:
                user32.ShowWindow(self._host_hwnd, SW_HIDE)
            except Exception:
                pass
            self._pump_messages()
        self._is_active = False
        self._last_zoom = 1.0
        self._last_src = None

    def dispose(self):
        """Fully tear down overlay windows (safe to call multiple times)."""
        self.reset()
        if self._mag_hwnd:
            try:
                user32.DestroyWindow(self._mag_hwnd)
            except Exception:
                pass
            self._mag_hwnd = None
        if self._host_hwnd:
            try:
                user32.DestroyWindow(self._host_hwnd)
            except Exception:
                pass
            self._host_hwnd = None
        if self._owns_mag_init and self._mag_inited:
            try:
                mag.MagUninitialize()
            except Exception:
                pass
            self._mag_inited = False
