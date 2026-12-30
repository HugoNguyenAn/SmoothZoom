import configparser
import ctypes
import ctypes.wintypes as wintypes
import json
import math
import os
import socket
import subprocess
import sys
import threading
import time
import uuid

# Optional standalone module: Zoom inside apps excluding the Windows Taskbar.
# Keeping it isolated guarantees zero impact on the core engine when disabled.
try:
    from taskbar_exclude_zoom import TaskbarExcludeZoomBackend
except Exception:
    TaskbarExcludeZoomBackend = None

# --- DPI Awareness & Unique AppUserModelID ---
try:
    ctypes.windll.user32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))
except Exception:
    pass
try:
    ctypes.windll.shell32.SetCurrentProcessExplicitAppUserModelID("SmoothZoom.App")
except Exception:
    pass

user32 = ctypes.windll.user32
mag = ctypes.windll.Magnification
kernel32 = ctypes.windll.kernel32
shell32 = ctypes.windll.shell32
hid = ctypes.windll.hid
gdi32 = ctypes.windll.gdi32
dwmapi = ctypes.windll.dwmapi
winmm = ctypes.windll.winmm

# --- Constants ---
WM_DESTROY = 0x0002
WM_NULL = 0x0000
WM_DISPLAYCHANGE = 0x007E
WM_INPUT = 0x00FF
WM_TIMER = 0x0113
WM_USER = 0x0400
WM_TRAYICON = WM_USER + 1
WM_OPEN_MENU = WM_USER + 2
WM_OPEN_SLIDERS = WM_USER + 3
WM_LBUTTONDOWN = 0x0201
WM_LBUTTONUP = 0x0202
WM_RBUTTONDOWN = 0x0204
WM_RBUTTONUP = 0x0205
WM_LBUTTONDBLCLK = 0x0203
MSGFLT_ALLOW = 1
ERROR_ALREADY_EXISTS = 183
ID_TIMER_TRAY_RETRY = 9001
ID_TIMER_TRAY_WATCHDOG = 9002
SMOOTHZOOM_TRAY_GUID_STR = "{7E9C4A12-5B3E-4D8F-9A11-62C8E4B20A01}"

SM_CXSCREEN = 0
SM_CYSCREEN = 1

WH_KEYBOARD_LL = 13
WH_MOUSE_LL = 14
WM_KEYDOWN = 0x0100
WM_SYSKEYDOWN = 0x0104
WM_MOUSEWHEEL = 0x020A
VK_LBUTTON = 0x01
VK_CONTROL = 0x11
VK_MENU = 0x12
VK_ESCAPE = 0x1B
VK_0 = 0x30
VK_M = 0x4D
VK_Z = 0x5A

RID_INPUT = 0x10000003
RIM_TYPEHID = 2
RIDEV_INPUTSINK = 0x00000100
RIDI_PREPARSEDDATA = 0x20000005

HID_USAGE_PAGE_GENERIC = 0x01
HID_USAGE_GENERIC_X = 0x30
HID_USAGE_GENERIC_Y = 0x31
HID_USAGE_PAGE_DIGITIZER = 0x0D
HID_USAGE_DIGITIZER_TOUCH_PAD = 0x05
HID_USAGE_DIGITIZER_TIP_SWITCH = 0x42
HID_USAGE_DIGITIZER_CONTACT_ID = 0x51
HIDP_STATUS_SUCCESS = 0x00110000
HidP_Input = 0

NIM_ADD = 0x00000000
NIM_MODIFY = 0x00000001
NIM_DELETE = 0x00000002
NIF_MESSAGE = 0x00000001
NIF_ICON = 0x00000002
NIF_TIP = 0x00000004
NIF_GUID = 0x00000020
GA_ROOT = 2

IDI_APPLICATION = 32512
TPM_RIGHTBUTTON = 0x0002
TPM_RETURNCMD = 0x0100
MF_STRING = 0x0000
MF_GRAYED = 0x0001
MF_CHECKED = 0x0008
MF_POPUP = 0x0010
MF_SEPARATOR = 0x0800

ID_MENU_ZOOM_STATUS = 1000
ID_MENU_SELECT_APP = 1001
ID_MENU_OPEN_APPS = 1002
ID_MENU_GLOBAL_MODE = 1006
ID_MENU_OPEN_CONFIG = 1005
ID_MENU_RESET_ZOOM = 1003
ID_MENU_EXIT = 1004
ID_MENU_TOGGLE_FOCUS_RESET = 1007
ID_MENU_TOGGLE_ESC_RESET = 1008
ID_MENU_TOGGLE_CURSOR_PAN = 1009
ID_MENU_SPEED_SLIDERS = 1010
ID_MENU_TOGGLE_ENABLED = 1011
ID_MENU_TOGGLE_STARTUP = 1012
ID_MENU_TOGGLE_STRAIGHT_MODE = 1013
ID_MENU_EXCLUDE_TASKBAR = 1014

PAN_SPEED_PRESETS = [0.2, 0.3, 0.5, 0.7, 0.9, 1.0]
EDGE_SPEED_PRESETS = [0.5, 0.8, 1.0, 1.5, 2.0]
STARTUP_TASK_NAME = "SmoothZoom_AdminStartup"
BASE_EDGE_SPEED_PX = 1400.0
ID_PAN_BASE = 2000
ID_EDGE_X_BASE = 2100
ID_EDGE_Y_BASE = 2200

PROCESS_QUERY_LIMITED_INFORMATION = 0x1000
DWMWA_CLOAKED = 14
GWL_EXSTYLE = -20
WS_EX_TOOLWINDOW = 0x00000080
EXCLUDED_SYSTEM_EXES = {
    "applicationframehost.exe",
    "textinputhost.exe",
    "shellexperiencehost.exe",
    "startmenuexperiencehost.exe",
    "searchhost.exe",
    "lockapp.exe",
}

APP_VERSION = "2.1.0"
BASE_DIR = os.path.dirname(os.path.abspath(__file__))
APPS_FILE = os.path.join(BASE_DIR, "apps.txt")
CONFIG_FILE = os.path.join(BASE_DIR, "config.ini")
NATIVE_UI_EXE = os.path.join(BASE_DIR, "SmoothZoom.exe")


class POINT(ctypes.Structure):
    _fields_ = [("x", ctypes.c_long), ("y", ctypes.c_long)]


class MSLLHOOKSTRUCT(ctypes.Structure):
    _fields_ = [
        ("pt", POINT),
        ("mouseData", wintypes.DWORD),
        ("flags", wintypes.DWORD),
        ("time", wintypes.DWORD),
        ("dwExtraInfo", ctypes.POINTER(ctypes.c_ulong)),
    ]


class KBDLLHOOKSTRUCT(ctypes.Structure):
    _fields_ = [
        ("vkCode", wintypes.DWORD),
        ("scanCode", wintypes.DWORD),
        ("flags", wintypes.DWORD),
        ("time", wintypes.DWORD),
        ("dwExtraInfo", ctypes.POINTER(ctypes.c_ulong)),
    ]


class RAWINPUTDEVICE(ctypes.Structure):
    _fields_ = [
        ("usUsagePage", wintypes.USHORT),
        ("usUsage", wintypes.USHORT),
        ("dwFlags", wintypes.DWORD),
        ("hwndTarget", wintypes.HWND),
    ]


class RAWINPUTHEADER(ctypes.Structure):
    _fields_ = [
        ("dwType", wintypes.DWORD),
        ("dwSize", wintypes.DWORD),
        ("hDevice", wintypes.HANDLE),
        ("wParam", wintypes.WPARAM),
    ]


class RAWHID(ctypes.Structure):
    _fields_ = [
        ("dwSizeHid", wintypes.DWORD),
        ("dwCount", wintypes.DWORD),
    ]


class HIDP_CAPS(ctypes.Structure):
    _fields_ = [
        ("Usage", wintypes.USHORT),
        ("UsagePage", wintypes.USHORT),
        ("InputReportByteLength", wintypes.USHORT),
        ("OutputReportByteLength", wintypes.USHORT),
        ("FeatureReportByteLength", wintypes.USHORT),
        ("Reserved", wintypes.USHORT * 17),
        ("NumberLinkCollectionNodes", wintypes.USHORT),
        ("NumberInputButtonCaps", wintypes.USHORT),
        ("NumberInputValueCaps", wintypes.USHORT),
        ("NumberInputDataIndices", wintypes.USHORT),
        ("NumberOutputButtonCaps", wintypes.USHORT),
        ("NumberOutputValueCaps", wintypes.USHORT),
        ("NumberOutputDataIndices", wintypes.USHORT),
        ("NumberFeatureButtonCaps", wintypes.USHORT),
        ("NumberFeatureValueCaps", wintypes.USHORT),
        ("NumberFeatureDataIndices", wintypes.USHORT),
    ]


class HIDP_VALUE_CAPS(ctypes.Structure):
    _fields_ = [
        ("UsagePage", wintypes.USHORT),
        ("ReportID", ctypes.c_ubyte),
        ("IsAlias", ctypes.c_ubyte),
        ("BitField", wintypes.USHORT),
        ("LinkCollection", wintypes.USHORT),
        ("LinkUsage", wintypes.USHORT),
        ("LinkUsagePage", wintypes.USHORT),
        ("IsRange", ctypes.c_ubyte),
        ("IsStringRange", ctypes.c_ubyte),
        ("IsDesignatorRange", ctypes.c_ubyte),
        ("IsAbsolute", ctypes.c_ubyte),
        ("HasNull", ctypes.c_ubyte),
        ("Reserved", ctypes.c_ubyte),
        ("BitSize", wintypes.USHORT),
        ("ReportCount", wintypes.USHORT),
        ("Reserved2", wintypes.USHORT * 5),
        ("UnitsExp", wintypes.ULONG),
        ("Units", wintypes.ULONG),
        ("LogicalMin", ctypes.c_long),
        ("LogicalMax", ctypes.c_long),
        ("PhysicalMin", ctypes.c_long),
        ("PhysicalMax", ctypes.c_long),
        ("UsageMin", wintypes.USHORT),
        ("UsageMax", wintypes.USHORT),
        ("StringMin", wintypes.USHORT),
        ("StringMax", wintypes.USHORT),
        ("DesignatorMin", wintypes.USHORT),
        ("DesignatorMax", wintypes.USHORT),
        ("DataIndexMin", wintypes.USHORT),
        ("DataIndexMax", wintypes.USHORT),
    ]


WNDPROC = ctypes.WINFUNCTYPE(ctypes.c_longlong, wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM)
HOOKPROC = ctypes.WINFUNCTYPE(ctypes.c_longlong, ctypes.c_int, wintypes.WPARAM, wintypes.LPARAM)


class WNDCLASSW(ctypes.Structure):
    _fields_ = [
        ("style", wintypes.UINT),
        ("lpfnWndProc", WNDPROC),
        ("cbClsExtra", ctypes.c_int),
        ("cbWndExtra", ctypes.c_int),
        ("hInstance", wintypes.HINSTANCE),
        ("hIcon", wintypes.HICON),
        ("hCursor", wintypes.HANDLE),
        ("hbrBackground", wintypes.HBRUSH),
        ("lpszMenuName", wintypes.LPCWSTR),
        ("lpszClassName", wintypes.LPCWSTR),
    ]


class ICONINFO(ctypes.Structure):
    _fields_ = [
        ("fIcon", wintypes.BOOL),
        ("xHotspot", wintypes.DWORD),
        ("yHotspot", wintypes.DWORD),
        ("hbmMask", wintypes.HBITMAP),
        ("hbmColor", wintypes.HBITMAP),
    ]


class BITMAPINFOHEADER(ctypes.Structure):
    _fields_ = [
        ("biSize", wintypes.DWORD),
        ("biWidth", ctypes.c_long),
        ("biHeight", ctypes.c_long),
        ("biPlanes", wintypes.WORD),
        ("biBitCount", wintypes.WORD),
        ("biCompression", wintypes.DWORD),
        ("biSizeImage", wintypes.DWORD),
        ("biXPelsPerMeter", ctypes.c_long),
        ("biYPelsPerMeter", ctypes.c_long),
        ("biClrUsed", wintypes.DWORD),
        ("biClrImportant", wintypes.DWORD),
    ]


class NOTIFYICONDATAW(ctypes.Structure):
    _fields_ = [
        ("cbSize", wintypes.DWORD),
        ("hWnd", wintypes.HWND),
        ("uID", wintypes.UINT),
        ("uFlags", wintypes.UINT),
        ("uCallbackMessage", wintypes.UINT),
        ("hIcon", wintypes.HICON),
        ("szTip", wintypes.WCHAR * 128),
        ("dwState", wintypes.DWORD),
        ("dwStateMask", wintypes.DWORD),
        ("szInfo", wintypes.WCHAR * 256),
        ("uVersion", wintypes.UINT),
        ("szInfoTitle", wintypes.WCHAR * 64),
        ("dwInfoFlags", wintypes.DWORD),
        ("guidItem", ctypes.c_byte * 16),
        ("hBalloonIcon", wintypes.HICON),
    ]


# --- Proper 64-bit Win32 Signatures ---
mag.MagInitialize.restype = wintypes.BOOL
mag.MagUninitialize.restype = wintypes.BOOL
mag.MagSetFullscreenTransform.argtypes = [ctypes.c_float, ctypes.c_int, ctypes.c_int]
mag.MagSetFullscreenTransform.restype = wintypes.BOOL

kernel32.GetModuleHandleW.argtypes = [wintypes.LPCWSTR]
kernel32.GetModuleHandleW.restype = wintypes.HMODULE
kernel32.OpenProcess.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
kernel32.OpenProcess.restype = wintypes.HANDLE
kernel32.QueryFullProcessImageNameW.argtypes = [wintypes.HANDLE, wintypes.DWORD, wintypes.LPWSTR, ctypes.POINTER(wintypes.DWORD)]
kernel32.QueryFullProcessImageNameW.restype = wintypes.BOOL
kernel32.CloseHandle.argtypes = [wintypes.HANDLE]
kernel32.CloseHandle.restype = wintypes.BOOL

user32.DefWindowProcW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]
user32.DefWindowProcW.restype = ctypes.c_longlong
user32.RegisterClassW.argtypes = [ctypes.POINTER(WNDCLASSW)]
user32.RegisterClassW.restype = wintypes.ATOM
user32.CreateWindowExW.argtypes = [
    wintypes.DWORD, wintypes.LPCWSTR, wintypes.LPCWSTR, wintypes.DWORD,
    ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int,
    wintypes.HWND, wintypes.HMENU, wintypes.HINSTANCE, wintypes.LPVOID
]
user32.CreateWindowExW.restype = wintypes.HWND
user32.LoadIconW.argtypes = [wintypes.HINSTANCE, wintypes.LPCWSTR]
user32.LoadIconW.restype = wintypes.HICON
user32.CreatePopupMenu.restype = wintypes.HMENU
user32.AppendMenuW.argtypes = [wintypes.HMENU, wintypes.UINT, ctypes.c_size_t, wintypes.LPCWSTR]
user32.AppendMenuW.restype = wintypes.BOOL
user32.TrackPopupMenu.argtypes = [wintypes.HMENU, wintypes.UINT, ctypes.c_int, ctypes.c_int, ctypes.c_int, wintypes.HWND, ctypes.c_void_p]
user32.TrackPopupMenu.restype = wintypes.BOOL
user32.DestroyMenu.argtypes = [wintypes.HMENU]
user32.DestroyMenu.restype = wintypes.BOOL
user32.SetForegroundWindow.argtypes = [wintypes.HWND]
user32.SetForegroundWindow.restype = wintypes.BOOL
user32.PostMessageW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]
user32.PostMessageW.restype = wintypes.BOOL
user32.GetForegroundWindow.restype = wintypes.HWND
user32.GetWindowThreadProcessId.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.DWORD)]
user32.GetWindowThreadProcessId.restype = wintypes.DWORD
user32.SetWindowsHookExW.argtypes = [ctypes.c_int, HOOKPROC, wintypes.HINSTANCE, wintypes.DWORD]
user32.SetWindowsHookExW.restype = wintypes.HHOOK
user32.UnhookWindowsHookEx.argtypes = [wintypes.HHOOK]
user32.UnhookWindowsHookEx.restype = wintypes.BOOL
user32.CallNextHookEx.argtypes = [wintypes.HHOOK, ctypes.c_int, wintypes.WPARAM, wintypes.LPARAM]
user32.CallNextHookEx.restype = ctypes.c_longlong
user32.GetAsyncKeyState.argtypes = [ctypes.c_int]
user32.GetAsyncKeyState.restype = ctypes.c_short
user32.GetCursorPos.argtypes = [ctypes.POINTER(POINT)]
user32.GetCursorPos.restype = wintypes.BOOL
user32.GetSystemMetrics.argtypes = [ctypes.c_int]
user32.GetSystemMetrics.restype = ctypes.c_int
user32.GetMessageW.argtypes = [ctypes.POINTER(wintypes.MSG), wintypes.HWND, wintypes.UINT, wintypes.UINT]
user32.GetMessageW.restype = wintypes.BOOL
user32.TranslateMessage.argtypes = [ctypes.POINTER(wintypes.MSG)]
user32.DispatchMessageW.argtypes = [ctypes.POINTER(wintypes.MSG)]
user32.IsWindowVisible.argtypes = [wintypes.HWND]
user32.IsWindowVisible.restype = wintypes.BOOL
user32.GetWindowTextLengthW.argtypes = [wintypes.HWND]
user32.GetWindowTextLengthW.restype = ctypes.c_int
user32.WindowFromPoint.argtypes = [POINT]
user32.WindowFromPoint.restype = wintypes.HWND
user32.GetAncestor.argtypes = [wintypes.HWND, wintypes.UINT]
user32.GetAncestor.restype = wintypes.HWND
user32.GetClassNameW.argtypes = [wintypes.HWND, wintypes.LPWSTR, ctypes.c_int]
user32.GetClassNameW.restype = ctypes.c_int
user32.AttachThreadInput.argtypes = [wintypes.DWORD, wintypes.DWORD, wintypes.BOOL]
user32.AttachThreadInput.restype = wintypes.BOOL
user32.RegisterWindowMessageW.argtypes = [wintypes.LPCWSTR]
user32.RegisterWindowMessageW.restype = wintypes.UINT
user32.ChangeWindowMessageFilterEx.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.DWORD, ctypes.c_void_p]
user32.ChangeWindowMessageFilterEx.restype = wintypes.BOOL
user32.SetTimer.argtypes = [wintypes.HWND, ctypes.c_size_t, wintypes.UINT, ctypes.c_void_p]
user32.SetTimer.restype = ctypes.c_size_t
user32.KillTimer.argtypes = [wintypes.HWND, ctypes.c_size_t]
user32.KillTimer.restype = wintypes.BOOL
kernel32.CreateMutexW.argtypes = [ctypes.c_void_p, wintypes.BOOL, wintypes.LPCWSTR]
kernel32.CreateMutexW.restype = wintypes.HANDLE
kernel32.GetLastError.restype = wintypes.DWORD
kernel32.GetCurrentThreadId.restype = wintypes.DWORD

user32.RegisterRawInputDevices.argtypes = [ctypes.POINTER(RAWINPUTDEVICE), wintypes.UINT, wintypes.UINT]
user32.RegisterRawInputDevices.restype = wintypes.BOOL
user32.GetRawInputData.argtypes = [wintypes.HANDLE, wintypes.UINT, ctypes.c_void_p, ctypes.POINTER(wintypes.UINT), wintypes.UINT]
user32.GetRawInputData.restype = wintypes.UINT
user32.GetRawInputDeviceInfoW.argtypes = [wintypes.HANDLE, wintypes.UINT, ctypes.c_void_p, ctypes.POINTER(wintypes.UINT)]
user32.GetRawInputDeviceInfoW.restype = wintypes.UINT

hid.HidP_GetCaps.argtypes = [ctypes.c_void_p, ctypes.POINTER(HIDP_CAPS)]
hid.HidP_GetCaps.restype = ctypes.c_long
hid.HidP_GetValueCaps.argtypes = [ctypes.c_int, ctypes.POINTER(HIDP_VALUE_CAPS), ctypes.POINTER(wintypes.USHORT), ctypes.c_void_p]
hid.HidP_GetValueCaps.restype = ctypes.c_long
hid.HidP_GetUsages.argtypes = [ctypes.c_int, wintypes.USHORT, wintypes.USHORT, ctypes.POINTER(wintypes.USHORT), ctypes.POINTER(wintypes.ULONG), ctypes.c_void_p, ctypes.c_void_p, wintypes.ULONG]
hid.HidP_GetUsages.restype = ctypes.c_long
hid.HidP_GetUsageValue.argtypes = [ctypes.c_int, wintypes.USHORT, wintypes.USHORT, wintypes.USHORT, ctypes.POINTER(wintypes.ULONG), ctypes.c_void_p, ctypes.c_void_p, wintypes.ULONG]
hid.HidP_GetUsageValue.restype = ctypes.c_long

shell32.Shell_NotifyIconW.argtypes = [wintypes.DWORD, ctypes.POINTER(NOTIFYICONDATAW)]
shell32.Shell_NotifyIconW.restype = wintypes.BOOL

dwmapi.DwmFlush.restype = ctypes.c_long
gdi32.CreateDIBSection.argtypes = [wintypes.HDC, ctypes.c_void_p, wintypes.UINT, ctypes.POINTER(ctypes.c_void_p), wintypes.HANDLE, wintypes.DWORD]
gdi32.CreateDIBSection.restype = wintypes.HBITMAP
gdi32.CreateBitmap.argtypes = [ctypes.c_int, ctypes.c_int, wintypes.UINT, wintypes.UINT, ctypes.c_void_p]
gdi32.CreateBitmap.restype = wintypes.HBITMAP
gdi32.DeleteObject.argtypes = [wintypes.HGDIOBJ]
gdi32.DeleteObject.restype = wintypes.BOOL
user32.CreateIconIndirect.argtypes = [ctypes.POINTER(ICONINFO)]
user32.CreateIconIndirect.restype = wintypes.HICON
user32.DestroyIcon.argtypes = [wintypes.HICON]
user32.DestroyIcon.restype = wintypes.BOOL


def create_magnifier_icon(enabled: bool = True) -> wintypes.HICON:
    """Create a crisp 32x32 edge-to-edge magnifying glass HICON in memory."""
    size = 32
    bmi = BITMAPINFOHEADER()
    bmi.biSize = ctypes.sizeof(BITMAPINFOHEADER)
    bmi.biWidth = size
    bmi.biHeight = -size  # top-down
    bmi.biPlanes = 1
    bmi.biBitCount = 32
    bmi.biCompression = 0  # BI_RGB

    bits = ctypes.c_void_p()
    hbm_color = gdi32.CreateDIBSection(None, ctypes.byref(bmi), 0, ctypes.byref(bits), None, 0)
    buf = (ctypes.c_uint32 * (size * size))()

    cx, cy = 12.2, 12.2
    r_outer = 11.8
    r_inner = 7.8

    rim_col = 0xFFFFFFFF if enabled else 0xFFB0B0B0
    glint_col = 0xDD80E5FF if enabled else 0x99888888
    lens_col = 0xAA0096FF if enabled else 0x77555555
    handle_hi = 0xFFE6F4FF if enabled else 0xFF999999
    handle_lo = 0xFF0078D4 if enabled else 0xFF666666

    for y in range(size):
        for x in range(size):
            px, py = x + 0.5, y + 0.5
            d = math.hypot(px - cx, py - cy)
            col = 0x00000000

            if d <= r_outer:
                if d >= r_inner:
                    col = rim_col
                else:
                    col = glint_col if (px - cx) + (py - cy) < -4.0 else lens_col
            else:
                hx0, hy0 = 19.5, 19.5
                hx1, hy1 = 30.2, 30.2
                vx, vy = hx1 - hx0, hy1 - hy0
                t = ((px - hx0) * vx + (py - hy0) * vy) / (vx * vx + vy * vy)
                if 0.0 <= t <= 1.0:
                    proj_x = hx0 + t * vx
                    proj_y = hy0 + t * vy
                    dist_line = math.hypot(px - proj_x, py - proj_y)
                    if dist_line <= 2.6:
                        col = handle_hi if dist_line <= 1.6 else handle_lo

            buf[y * size + x] = col

    ctypes.memmove(bits, buf, ctypes.sizeof(buf))
    hbm_mask = gdi32.CreateBitmap(size, size, 1, 1, None)

    ii = ICONINFO()
    ii.fIcon = True
    ii.xHotspot = 0
    ii.yHotspot = 0
    ii.hbmMask = hbm_mask
    ii.hbmColor = hbm_color
    hicon = user32.CreateIconIndirect(ctypes.byref(ii))

    gdi32.DeleteObject(hbm_color)
    gdi32.DeleteObject(hbm_mask)
    return hicon


def is_startup_enabled() -> bool:
    try:
        res = subprocess.run(
            ["schtasks", "/Query", "/TN", STARTUP_TASK_NAME],
            capture_output=True,
            creationflags=0x08000000,
        )
        return res.returncode == 0
    except Exception:
        return False


def set_startup_enabled(enable: bool) -> bool:
    try:
        if enable:
            if os.path.exists(NATIVE_UI_EXE):
                cmd = NATIVE_UI_EXE
                args = ""
            else:
                pyw = os.path.join(os.path.dirname(sys.executable), "pythonw.exe")
                if not os.path.exists(pyw):
                    pyw = sys.executable
                cmd = pyw
                args = f'"{os.path.abspath(__file__)}"'
            xml = f"""<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <Principals>
    <Principal id="Author">
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>false</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
    </LogonTrigger>
  </Triggers>
  <Actions Context="Author">
    <Exec>
      <Command>{cmd}</Command>
      <Arguments>{args}</Arguments>
    </Exec>
  </Actions>
</Task>"""
            tmp_xml = os.path.join(os.environ.get("TEMP", BASE_DIR), "smoothzoom_task.xml")
            with open(tmp_xml, "w", encoding="utf-16") as f:
                f.write(xml)
            try:
                res = subprocess.run(
                    ["schtasks", "/Create", "/TN", STARTUP_TASK_NAME, "/XML", tmp_xml, "/F"],
                    capture_output=True,
                    creationflags=0x08000000,
                )
            finally:
                try:
                    os.remove(tmp_xml)
                except Exception:
                    pass
            return res.returncode == 0
        else:
            res = subprocess.run(
                ["schtasks", "/Delete", "/TN", STARTUP_TASK_NAME, "/F"],
                capture_output=True,
                creationflags=0x08000000,
            )
            return res.returncode == 0
    except Exception:
        return False


class ConfigManager:
    def __init__(self):
        self._mtime = 0.0
        self._lock = threading.Lock()
        self.data = {
            "min_zoom": 1.0,
            "max_zoom": 8.0,
            "straight_zoom_mode": True,
            "global_zoom_mode": False,
            "exclude_taskbar_mode": False,
            "cursor_pan_enabled": False,
            "zoom_sensitivity": 1.0,
            "zoom_smoothing": 22.0,
            "pan_smoothing": 28.0,
            "pan_speed_scale": 0.30,
            "use_vsync": True,
            "one_euro_min_cutoff": 1.2,
            "one_euro_beta": 0.04,
            "pan_deadzone_px": 0.6,
            "snap_off_threshold": 1.02,
            "render_fps": 120.0,
            "reset_on_focus_lost": True,
            "pinch_engage_threshold": 0.12,
            "min_pinch_delta": 55.0,
            "min_pinch_purity": 0.55,
            "parallel_dot_max": 0.15,
            "min_pinch_frames": 4,
            "min_finger_dist": 15.0,
            "double_tap_max_duration": 0.25,
            "double_tap_max_interval": 0.38,
            "double_tap_max_move": 35.0,
            "edge_margin_left": 160.0,
            "edge_margin_right": 160.0,
            "edge_margin_tb": 120.0,
            "edge_pan_speed_x_scale": 1.00,
            "edge_pan_speed_y_scale": 0.80,
            "esc_to_reset": True,
            "alt_zero_to_reset": True,
            "sliders_geometry": "",
        }
        self.reload()

    def reload(self):
        if not os.path.exists(CONFIG_FILE):
            return
        mtime = os.path.getmtime(CONFIG_FILE)
        if mtime == self._mtime:
            return
        cp = configparser.ConfigParser()
        try:
            cp.read(CONFIG_FILE, encoding="utf-8")
            with self._lock:
                self.data["min_zoom"] = cp.getfloat("Zoom", "min_zoom", fallback=1.0)
                self.data["max_zoom"] = cp.getfloat("Zoom", "max_zoom", fallback=8.0)
                self.data["straight_zoom_mode"] = cp.getint("Zoom", "straight_zoom_mode", fallback=1) != 0
                self.data["global_zoom_mode"] = cp.getint("Zoom", "global_zoom_mode", fallback=0) != 0
                self.data["exclude_taskbar_mode"] = cp.getint("Zoom", "exclude_taskbar_mode", fallback=0) != 0
                self.data["cursor_pan_enabled"] = cp.getint("Zoom", "cursor_pan_enabled", fallback=0) != 0
                self.data["zoom_sensitivity"] = cp.getfloat("Zoom", "zoom_sensitivity", fallback=1.0)
                self.data["zoom_smoothing"] = cp.getfloat("Zoom", "zoom_smoothing", fallback=22.0)
                self.data["pan_smoothing"] = cp.getfloat("Zoom", "pan_smoothing", fallback=28.0)
                self.data["pan_speed_scale"] = cp.getfloat("Zoom", "pan_speed_scale", fallback=0.30)
                self.data["use_vsync"] = cp.getint("Zoom", "use_vsync", fallback=1) != 0
                self.data["one_euro_min_cutoff"] = cp.getfloat("Zoom", "one_euro_min_cutoff", fallback=1.2)
                self.data["one_euro_beta"] = cp.getfloat("Zoom", "one_euro_beta", fallback=0.04)
                self.data["pan_deadzone_px"] = cp.getfloat("Zoom", "pan_deadzone_px", fallback=0.6)
                self.data["snap_off_threshold"] = cp.getfloat("Zoom", "snap_off_threshold", fallback=1.02)
                self.data["render_fps"] = max(30.0, cp.getfloat("Zoom", "render_fps", fallback=120.0))
                self.data["reset_on_focus_lost"] = cp.getint("Zoom", "reset_on_focus_lost", fallback=1) != 0

                self.data["pinch_engage_threshold"] = cp.getfloat("Touchpad", "pinch_engage_threshold", fallback=0.12)
                self.data["min_pinch_delta"] = cp.getfloat("Touchpad", "min_pinch_delta", fallback=55.0)
                self.data["min_pinch_purity"] = cp.getfloat("Touchpad", "min_pinch_purity", fallback=0.55)
                self.data["parallel_dot_max"] = cp.getfloat("Touchpad", "parallel_dot_max", fallback=0.15)
                self.data["min_pinch_frames"] = cp.getint("Touchpad", "min_pinch_frames", fallback=4)
                self.data["min_finger_dist"] = cp.getfloat("Touchpad", "min_finger_dist", fallback=15.0)
                self.data["double_tap_max_duration"] = cp.getfloat("Touchpad", "double_tap_max_duration", fallback=0.25)
                self.data["double_tap_max_interval"] = cp.getfloat("Touchpad", "double_tap_max_interval", fallback=0.38)
                self.data["double_tap_max_move"] = cp.getfloat("Touchpad", "double_tap_max_move", fallback=35.0)

                self.data["edge_margin_left"] = cp.getfloat("EdgePan", "edge_margin_left", fallback=160.0)
                self.data["edge_margin_right"] = cp.getfloat("EdgePan", "edge_margin_right", fallback=160.0)
                self.data["edge_margin_tb"] = cp.getfloat("EdgePan", "edge_margin_tb", fallback=120.0)
                self.data["edge_pan_speed_x_scale"] = cp.getfloat("EdgePan", "edge_pan_speed_x_scale", fallback=1.00)
                self.data["edge_pan_speed_y_scale"] = cp.getfloat("EdgePan", "edge_pan_speed_y_scale", fallback=0.80)

                self.data["esc_to_reset"] = cp.getint("Hotkeys", "esc_to_reset", fallback=1) != 0
                self.data["alt_zero_to_reset"] = cp.getint("Hotkeys", "alt_zero_to_reset", fallback=1) != 0
                self.data["sliders_geometry"] = cp.get("UI", "sliders_geometry", fallback="")
                self._mtime = mtime
        except Exception:
            pass

    def get(self, key: str):
        self.reload()
        with self._lock:
            return self.data[key]

    def set_value(self, section: str, key: str, value: str, data_key: str, parsed_val):
        self.reload()
        with self._lock:
            self.data[data_key] = parsed_val
        if os.path.exists(CONFIG_FILE):
            cp = configparser.ConfigParser()
            cp.read(CONFIG_FILE, encoding="utf-8")
            if not cp.has_section(section):
                cp.add_section(section)
            cp.set(section, key, value)
            with open(CONFIG_FILE, "w", encoding="utf-8") as f:
                cp.write(f)
            self._mtime = os.path.getmtime(CONFIG_FILE)

    def toggle_bool(self, section: str, key: str, data_key: str) -> bool:
        new_val = not self.get(data_key)
        self.set_value(section, key, "1" if new_val else "0", data_key, new_val)
        return new_val

    def toggle_global_mode(self) -> bool:
        return self.toggle_bool("Zoom", "global_zoom_mode", "global_zoom_mode")


class AppListManager:
    def __init__(self):
        self._apps = set()
        self._mtime = 0.0
        self._lock = threading.Lock()
        self.reload()

    def reload(self):
        if not os.path.exists(APPS_FILE):
            with open(APPS_FILE, "w", encoding="utf-8") as f:
                f.write("# Danh sach app bat pinch 2 ngon khong can Alt\nAntigravity.exe\n")
        mtime = os.path.getmtime(APPS_FILE)
        if mtime != self._mtime:
            apps = set()
            with open(APPS_FILE, "r", encoding="utf-8") as f:
                for line in f:
                    s = line.strip()
                    if s and not s.startswith("#"):
                        apps.add(s.lower())
            with self._lock:
                self._apps = apps
                self._mtime = mtime

    def get_all(self):
        self.reload()
        with self._lock:
            return set(self._apps)

    def save_all(self, apps):
        with self._lock:
            self._apps = {a.lower() for a in apps if a}
            lines = ["# Danh sach app bat pinch 2 ngon khong can Alt\n"]
            for a in sorted(self._apps):
                lines.append(f"{a}\n")
            with open(APPS_FILE, "w", encoding="utf-8") as f:
                f.writelines(lines)
            self._mtime = os.path.getmtime(APPS_FILE)

    def contains(self, proc_name: str) -> bool:
        self.reload()
        with self._lock:
            return proc_name in self._apps


def get_foreground_process_name() -> str:
    hwnd = user32.GetForegroundWindow()
    if not hwnd:
        return ""
    pid = wintypes.DWORD(0)
    user32.GetWindowThreadProcessId(hwnd, ctypes.byref(pid))
    if not pid.value:
        return ""
    h_proc = kernel32.OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, False, pid.value)
    if not h_proc:
        return ""
    try:
        buf = ctypes.create_unicode_buffer(260)
        size = wintypes.DWORD(260)
        if kernel32.QueryFullProcessImageNameW(h_proc, 0, buf, ctypes.byref(size)):
            return os.path.basename(buf.value).lower()
    finally:
        kernel32.CloseHandle(h_proc)
    return ""


def is_cursor_on_taskbar() -> bool:
    pt = POINT()
    if not user32.GetCursorPos(ctypes.byref(pt)):
        return False
    hwnd = user32.WindowFromPoint(pt)
    if not hwnd:
        return False
    root = user32.GetAncestor(hwnd, GA_ROOT) or hwnd
    buf = ctypes.create_unicode_buffer(64)
    if user32.GetClassNameW(root, buf, 64) > 0:
        return buf.value in ("Shell_TrayWnd", "Shell_SecondaryTrayWnd")
    return False


def _apply_magnifier_window_icon(root, enabled: bool = True):
    """Apply SmoothZoom's magnifier HICON to a Tk window's title bar & taskbar button."""
    try:
        root.update_idletasks()
        hwnd = user32.GetParent(root.winfo_id()) or root.winfo_id()
        hicon = create_magnifier_icon(enabled)
        if hicon:
            WM_SETICON = 0x0080
            user32.SendMessageW(hwnd, WM_SETICON, 0, hicon)  # ICON_SMALL
            user32.SendMessageW(hwnd, WM_SETICON, 1, hicon)  # ICON_BIG
            root._sz_hicon = hicon
    except Exception:
        pass


def open_speed_sliders(cfg: ConfigManager, engine):
    import tkinter as tk

    root = tk.Tk()
    root.title(f"SmoothZoom v{APP_VERSION} - Điều chỉnh tốc độ & Vùng mép")
    _apply_magnifier_window_icon(root, True)
    saved_geo = cfg.get("sliders_geometry")
    if saved_geo:
        try:
            root.geometry(saved_geo)
        except Exception:
            root.geometry("470x560")
    else:
        root.geometry("470x560")
    root.attributes("-topmost", True)

    zoom_lbl = tk.Label(root, text=f"Mức Zoom hiện tại: {engine.get_zoom_percent()}%", fg="#0078D4", font=("Segoe UI", 10, "bold"), pady=4)
    zoom_lbl.pack(fill="x", padx=12)

    def refresh_zoom_lbl():
        try:
            zoom_lbl.config(text=f"Mức Zoom hiện tại: {engine.get_zoom_percent()}%")
            root.after(120, refresh_zoom_lbl)
        except Exception:
            pass

    root.after(120, refresh_zoom_lbl)

    controls = []
    entries = set()

    def add_control(title, note, section, key, data_key, from_v, to_v, res, fmt, presets, default_v):
        box = tk.LabelFrame(root, text=title, padx=8, pady=4)
        box.pack(fill="x", padx=12, pady=3)

        if note:
            tk.Label(box, text=note, fg="#555555", font=("Segoe UI", 8), anchor="w").pack(fill="x")

        top_row = tk.Frame(box)
        top_row.pack(fill="x", pady=2)

        entry_var = tk.StringVar(value=fmt.format(cfg.get(data_key)))
        entry = tk.Entry(top_row, textvariable=entry_var, width=8, justify="center")
        entry.pack(side="left")
        entries.add(entry)

        slider_var = tk.DoubleVar(value=cfg.get(data_key))

        def apply_val(v: float, update_entry=True):
            v = max(from_v, min(to_v, v))
            slider_var.set(v)
            if update_entry:
                entry_var.set(fmt.format(v))
            cfg.set_value(section, key, fmt.format(v), data_key, v)

        def on_entry_commit(_evt=None):
            try:
                v = float(entry_var.get().strip().replace("x", ""))
                apply_val(v, update_entry=True)
            except ValueError:
                entry_var.set(fmt.format(cfg.get(data_key)))

        entry.bind("<Return>", on_entry_commit)
        entry.bind("<FocusOut>", on_entry_commit)

        for p in presets:
            tk.Button(
                top_row,
                text=fmt.format(p),
                width=5,
                command=lambda pv=p: apply_val(pv),
            ).pack(side="left", padx=2)

        scale = tk.Scale(
            box,
            from_=from_v,
            to=to_v,
            resolution=res,
            orient="horizontal",
            showvalue=False,
            variable=slider_var,
            command=lambda val: apply_val(float(val), update_entry=True),
        )
        scale.pack(fill="x")
        controls.append((apply_val, default_v))

    add_control(
        "Tốc độ rê chuột (Pan Speed)",
        "Áp dụng khi bật Cursor Pan (mặc định 0.30x)",
        "Zoom", "pan_speed_scale", "pan_speed_scale",
        0.05, 1.00, 0.05, "{:.2f}", [0.20, 0.30, 0.50, 0.80], 0.30,
    )
    add_control(
        "Tốc độ trượt mép NGANG (Edge X 0.x)",
        "Tự bù tỉ lệ đều ở mọi mức zoom (1.00x = 1400 visual px/s)",
        "EdgePan", "edge_pan_speed_x_scale", "edge_pan_speed_x_scale",
        0.20, 3.00, 0.05, "{:.2f}", [0.50, 1.00, 1.50, 2.00], 1.00,
    )
    add_control(
        "Tốc độ trượt mép DỌC (Edge Y 0.x)",
        "Tự bù tỉ lệ đều ở mọi mức zoom (mặc định 0.80x)",
        "EdgePan", "edge_pan_speed_y_scale", "edge_pan_speed_y_scale",
        0.20, 3.00, 0.05, "{:.2f}", [0.50, 0.80, 1.20, 1.80], 0.80,
    )
    add_control(
        "Vùng mép TRÁI (px)",
        "Số LỚN = Gần (rê nhẹ đã trượt) | Số NHỎ = Xa (ra sát mép)",
        "EdgePan", "edge_margin_left", "edge_margin_left",
        40, 900, 20, "{:.0f}", [160, 300, 500, 700], 160.0,
    )
    add_control(
        "Vùng mép PHẢI (px)",
        "Số LỚN = Gần (rê nhẹ đã trượt) | Số NHỎ = Xa (ra sát mép)",
        "EdgePan", "edge_margin_right", "edge_margin_right",
        40, 900, 20, "{:.0f}", [160, 300, 500, 700], 160.0,
    )
    add_control(
        "Độ nhạy Pinch (Sensitivity)",
        "Mặc định 1.0",
        "Zoom", "zoom_sensitivity", "zoom_sensitivity",
        0.4, 2.5, 0.1, "{:.1f}", [0.8, 1.0, 1.5, 2.0], 1.0,
    )

    btn_row = tk.Frame(root)
    btn_row.pack(fill="x", padx=12, pady=8)

    def on_default():
        for fn, dv in controls:
            fn(dv)

    def on_close(_evt=None):
        try:
            cfg.set_value("UI", "sliders_geometry", root.geometry(), "sliders_geometry", root.geometry())
        except Exception:
            pass
        root.destroy()

    def on_return(evt):
        if evt.widget in entries:
            return
        on_close()

    root.bind("<Escape>", on_close)
    root.bind("<Return>", on_return)

    tk.Button(btn_row, text="Mặc định (Default)", command=on_default, width=18).pack(side="left")
    tk.Button(btn_row, text="Đóng (Enter/Esc)", command=on_close, bg="#0078D4", fg="white", width=16).pack(side="right")
    root.protocol("WM_DELETE_WINDOW", on_close)
    root.mainloop()


def _get_process_exe_info(pid: int):
    if not pid:
        return "", ""
    h_proc = kernel32.OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, False, pid)
    if not h_proc:
        return "", ""
    try:
        buf = ctypes.create_unicode_buffer(1024)
        sz = wintypes.DWORD(1024)
        if kernel32.QueryFullProcessImageNameW(h_proc, 0, buf, ctypes.byref(sz)):
            full_path = buf.value
            return os.path.basename(full_path).lower(), full_path
    finally:
        kernel32.CloseHandle(h_proc)
    return "", ""


def _get_window_title(hwnd) -> str:
    length = user32.GetWindowTextLengthW(hwnd)
    if length <= 0:
        return ""
    buf = ctypes.create_unicode_buffer(length + 1)
    user32.GetWindowTextW(hwnd, buf, length + 1)
    return buf.value.strip()


def query_open_apps():
    """Query currently open visible top-level app windows and group by exe name."""
    EnumWindowsProc = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
    apps = {}
    fg_hwnd = user32.GetForegroundWindow()
    own_pid = os.getpid()

    def enum_cb(hwnd, lparam):
        if not user32.IsWindowVisible(hwnd):
            return True
        ex_style = user32.GetWindowLongW(hwnd, GWL_EXSTYLE)
        if ex_style & WS_EX_TOOLWINDOW:
            return True
        title = _get_window_title(hwnd)
        if not title:
            return True
        # Skip cloaked UWP/virtual-desktop hidden windows
        cloaked = wintypes.DWORD(0)
        try:
            hr = dwmapi.DwmGetWindowAttribute(
                hwnd, DWMWA_CLOAKED, ctypes.byref(cloaked), ctypes.sizeof(cloaked)
            )
            if hr == 0 and cloaked.value != 0:
                return True
        except Exception:
            pass

        pid = wintypes.DWORD(0)
        user32.GetWindowThreadProcessId(hwnd, ctypes.byref(pid))
        if not pid.value:
            return True
        if pid.value == own_pid and title.startswith("SmoothZoom"):
            return True

        exe_name, full_path = _get_process_exe_info(pid.value)
        if not exe_name or exe_name in EXCLUDED_SYSTEM_EXES:
            return True

        entry = apps.get(exe_name)
        if entry is None:
            entry = {
                "exe": exe_name,
                "titles": [],
                "window_count": 0,
                "full_path": full_path,
                "is_foreground": False,
                "is_open": True,
            }
            apps[exe_name] = entry

        entry["window_count"] += 1
        if len(entry["titles"]) < 3 and title not in entry["titles"]:
            entry["titles"].append(title)
        if hwnd == fg_hwnd:
            entry["is_foreground"] = True
        if not entry["full_path"] and full_path:
            entry["full_path"] = full_path
        return True

    user32.EnumWindows(EnumWindowsProc(enum_cb), 0)
    return apps


def _get_window_at_point(x: int, y: int):
    pt = POINT(int(x), int(y))
    hwnd = user32.WindowFromPoint(pt)
    if not hwnd:
        return None, "", "", ""
    root_hwnd = user32.GetAncestor(hwnd, GA_ROOT) or hwnd
    title = _get_window_title(root_hwnd)
    pid = wintypes.DWORD(0)
    user32.GetWindowThreadProcessId(root_hwnd, ctypes.byref(pid))
    exe_name, full_path = _get_process_exe_info(pid.value) if pid.value else ("", "")
    return root_hwnd, exe_name, full_path, title


def open_app_selector(app_mgr: AppListManager):
    import tkinter as tk
    from tkinter import filedialog, ttk

    root = tk.Tk()
    root.title(f"SmoothZoom v{APP_VERSION} — Chọn App / Query cửa sổ đang mở")
    root.attributes("-topmost", True)
    root.resizable(True, True)
    _apply_magnifier_window_icon(root, True)

    try:
        dpi_scale = max(1.0, root.winfo_fpixels("1i") / 96.0)
    except Exception:
        dpi_scale = 1.0

    def sc(px: int) -> int:
        return max(1, int(round(px * dpi_scale)))

    # Set a DPI-scaled initial window size centered on screen without fixed child coordinates
    init_w = min(sc(640), max(sc(440), int(root.winfo_screenwidth() * 0.46)))
    init_h = min(sc(680), max(sc(480), int(root.winfo_screenheight() * 0.68)))
    root.minsize(sc(480), sc(420))
    pos_x = max(0, (root.winfo_screenwidth() - init_w) // 2)
    pos_y = max(0, (root.winfo_screenheight() - init_h) // 2)
    root.geometry(f"{init_w}x{init_h}+{pos_x}+{pos_y}")

    root.columnconfigure(0, weight=1)
    root.rowconfigure(3, weight=1)

    pad_x = sc(12)
    saved_apps = app_mgr.get_all()
    open_apps = query_open_apps()
    selected_set = set(saved_apps)
    manual_apps = set()

    def _apps_signature(apps_map):
        return frozenset(
            (exe, tuple(info["titles"]), info["window_count"])
            for exe, info in apps_map.items()
        )

    last_sig = {"val": _apps_signature(open_apps)}
    vars_map = {}
    visible_procs = []
    auto_refresh_job = {"id": None}
    pick_state = {
        "active": False,
        "mouse_hook": None,
        "kbd_hook": None,
        "mouse_cb": None,
        "kbd_cb": None,
        "poll_id": None,
        "result": None,  # ("pick", x, y) or ("cancel",)
    }
    selector_hwnd = {"val": user32.GetParent(root.winfo_id()) or root.winfo_id()}

    # --- Row 0: Header & Live Stats ---
    header = ttk.Frame(root, padding=(pad_x, sc(10), pad_x, sc(4)))
    header.grid(row=0, column=0, sticky="ew")
    header.columnconfigure(0, weight=1)

    ttk.Label(
        header,
        text="Tự động nhận diện cửa sổ đang mở & tick app bật Pinch 2 ngón (không cần Alt)",
        font=("Segoe UI", 10, "bold"),
        wraplength=max(sc(400), init_w - pad_x * 2),
    ).grid(row=0, column=0, sticky="w")

    stats_var = tk.StringVar(value="")
    ttk.Label(header, textvariable=stats_var, foreground="#555555", font=("Segoe UI", 9)).grid(
        row=1, column=0, sticky="w", pady=(sc(2), 0)
    )

    # --- Row 1: Search / Query Bar ---
    query_frame = ttk.Frame(root, padding=(pad_x, sc(4), pad_x, sc(4)))
    query_frame.grid(row=1, column=0, sticky="ew")
    query_frame.columnconfigure(1, weight=1)

    ttk.Label(query_frame, text="Query / Tìm:").grid(row=0, column=0, sticky="w", padx=(0, sc(6)))
    query_var = tk.StringVar(value="")
    query_entry = ttk.Entry(query_frame, textvariable=query_var)
    query_entry.grid(row=0, column=1, sticky="ew")

    def clear_query():
        query_var.set("")
        query_entry.focus_set()

    ttk.Button(query_frame, text="Xóa", command=clear_query).grid(row=0, column=2, padx=(sc(6), 0))

    # --- Row 2: Auto-Detect & Quick Actions Toolbar ---
    toolbar = ttk.Frame(root, padding=(pad_x, sc(4), pad_x, sc(6)))
    toolbar.grid(row=2, column=0, sticky="ew")

    only_open_var = tk.BooleanVar(value=False)

    capture_btn_var = tk.StringVar(value="Chấm chọn trên màn hình")

    # --- Row 3: Scrollable Responsive App List ---
    list_outer = ttk.Frame(root, padding=(pad_x, 0, pad_x, sc(4)))
    list_outer.grid(row=3, column=0, sticky="nsew")
    list_outer.columnconfigure(0, weight=1)
    list_outer.rowconfigure(0, weight=1)

    canvas = tk.Canvas(list_outer, highlightthickness=1, highlightbackground="#D0D0D0", background="#FFFFFF")
    scrollbar = ttk.Scrollbar(list_outer, orient="vertical", command=canvas.yview)
    scroll_frame = tk.Frame(canvas, background="#FFFFFF")

    canvas_win = canvas.create_window((0, 0), window=scroll_frame, anchor="nw")
    canvas.configure(yscrollcommand=scrollbar.set)
    canvas.grid(row=0, column=0, sticky="nsew")
    scrollbar.grid(row=0, column=1, sticky="ns")

    def _on_frame_configure(_evt=None):
        canvas.configure(scrollregion=canvas.bbox("all"))

    def _on_canvas_configure(evt):
        canvas.itemconfigure(canvas_win, width=evt.width)

    scroll_frame.bind("<Configure>", _on_frame_configure)
    canvas.bind("<Configure>", _on_canvas_configure)

    def _on_mousewheel(evt):
        try:
            if evt.delta:
                canvas.yview_scroll(int(-1 * (evt.delta / 120)), "units")
        except Exception:
            pass

    root.bind_all("<MouseWheel>", _on_mousewheel)

    # --- Row 4: Manual Add / Browse .exe ---
    add_frame = ttk.LabelFrame(root, text="Thêm thủ công (.exe chưa mở)", padding=(sc(8), sc(6)))
    add_frame.grid(row=4, column=0, sticky="ew", padx=pad_x, pady=(sc(4), sc(4)))
    add_frame.columnconfigure(0, weight=1)

    manual_var = tk.StringVar(value="")
    manual_entry = ttk.Entry(add_frame, textvariable=manual_var)
    manual_entry.grid(row=0, column=0, sticky="ew")

    # --- Row 5: Footer Buttons ---
    footer = ttk.Frame(root, padding=(pad_x, sc(6), pad_x, sc(10)))
    footer.grid(row=5, column=0, sticky="ew")
    footer.columnconfigure(0, weight=1)

    notice_var = tk.StringVar(value="")
    ttk.Label(footer, textvariable=notice_var, foreground="#0078D4", font=("Segoe UI", 9)).grid(
        row=0, column=0, sticky="w"
    )

    btn_box = ttk.Frame(footer)
    btn_box.grid(row=0, column=1, sticky="e")

    save_btn_var = tk.StringVar(value="")

    def _sync_stats():
        total_open = len(open_apps)
        total_ticked = len(selected_set)
        total_saved = len(saved_apps)
        stats_var.set(
            f"Đang mở: {total_open} app  |  Đang tick: {total_ticked}  |  Đã lưu trong apps.txt: {total_saved}  |  Đang hiển thị: {len(visible_procs)}"
        )
        save_btn_var.set(f"Lưu danh sách ({total_ticked})")

    def _on_toggle(proc: str):
        var = vars_map.get(proc)
        if var and var.get():
            selected_set.add(proc)
        else:
            selected_set.discard(proc)
        _sync_stats()

    def _candidate_entries():
        all_names = set(open_apps.keys()) | saved_apps | selected_set | manual_apps
        entries = []
        for name in all_names:
            info = open_apps.get(name)
            if info:
                entries.append(info)
            else:
                entries.append({
                    "exe": name,
                    "titles": [],
                    "window_count": 0,
                    "full_path": "",
                    "is_foreground": False,
                    "is_open": False,
                })
        # Sort: Open & foreground first, then Open apps, then Saved/Closed apps
        entries.sort(key=lambda e: (not e["is_open"], not e["is_foreground"], e["exe"]))
        return entries

    def render_list(*_args):
        for child in scroll_frame.winfo_children():
            child.destroy()

        q = query_var.get().strip().lower()
        only_open = only_open_var.get()
        entries = _candidate_entries()

        visible_procs.clear()
        vars_map.clear()
        shown_section_open = False
        shown_section_closed = False

        for entry in entries:
            proc = entry["exe"]
            is_open = entry["is_open"]
            titles = entry["titles"]
            if only_open and not is_open:
                continue
            if q:
                haystack = proc + " " + " ".join(titles).lower()
                if q not in haystack:
                    continue

            if is_open and not shown_section_open:
                shown_section_open = True
                tk.Label(
                    scroll_frame,
                    text="CỬA SỔ ĐANG MỞ",
                    font=("Segoe UI", 8, "bold"),
                    foreground="#107C10",
                    background="#F3F9F3",
                    anchor="w",
                    padx=sc(8),
                    pady=sc(3),
                ).pack(fill="x", pady=(sc(2), sc(2)))
            elif not is_open and not shown_section_closed:
                shown_section_closed = True
                tk.Label(
                    scroll_frame,
                    text="ĐÃ LƯU / HIỆN KHÔNG MỞ",
                    font=("Segoe UI", 8, "bold"),
                    foreground="#666666",
                    background="#F5F5F5",
                    anchor="w",
                    padx=sc(8),
                    pady=sc(3),
                ).pack(fill="x", pady=(sc(6), sc(2)))

            visible_procs.append(proc)
            var = tk.BooleanVar(value=(proc in selected_set))
            vars_map[proc] = var

            row_bg = "#FFFDF5" if entry["is_foreground"] else "#FFFFFF"
            hover_bg = "#EEF5FC"
            row = tk.Frame(scroll_frame, background=row_bg, padx=sc(6), pady=sc(4), cursor="hand2")
            row.pack(fill="x")
            row.columnconfigure(0, weight=1)

            badge = "● ĐANG MỞ" if is_open else "○ Đã đóng"
            if entry["is_foreground"]:
                badge += " • Đang focus"
            if entry["window_count"] > 1:
                badge += f" ({entry['window_count']} cửa sổ)"
            badge_color = "#107C10" if is_open else "#888888"

            top_line = tk.Frame(row, background=row_bg, cursor="hand2")
            top_line.grid(row=0, column=0, sticky="ew")
            top_line.columnconfigure(1, weight=1)

            cb = tk.Checkbutton(
                top_line,
                text=proc,
                variable=var,
                command=lambda p=proc: _on_toggle(p),
                anchor="w",
                background=row_bg,
                activebackground=hover_bg,
                cursor="hand2",
                font=("Segoe UI", 9, "bold" if is_open else "normal"),
            )
            cb.grid(row=0, column=0, sticky="w")

            badge_lbl = tk.Label(
                top_line,
                text=badge,
                foreground=badge_color,
                background=row_bg,
                font=("Segoe UI", 8),
                anchor="e",
                cursor="hand2",
            )
            badge_lbl.grid(row=0, column=1, sticky="e", padx=(sc(6), 0))

            row_widgets = [row, top_line, badge_lbl]
            if titles:
                preview = "  |  ".join(t if len(t) <= 65 else t[:62] + "..." for t in titles[:2])
                preview_lbl = tk.Label(
                    row,
                    text=preview,
                    foreground="#555555",
                    background=row_bg,
                    font=("Segoe UI", 8),
                    anchor="w",
                    justify="left",
                    cursor="hand2",
                )
                preview_lbl.grid(row=1, column=0, sticky="w", padx=(sc(24), 0))
                row_widgets.append(preview_lbl)

            def _make_row_toggle(p=proc, v=var):
                def _toggle(_evt=None):
                    v.set(not v.get())
                    _on_toggle(p)
                return _toggle

            def _set_bg(widgets, cb_w, bg):
                for w in widgets:
                    try:
                        w.configure(background=bg)
                    except Exception:
                        pass
                try:
                    cb_w.configure(background=bg)
                except Exception:
                    pass

            toggle_fn = _make_row_toggle()
            for w in row_widgets:
                w.bind("<Button-1>", toggle_fn)
                w.bind("<Enter>", lambda _e, ws=row_widgets, c=cb, h=hover_bg: _set_bg(ws, c, h))
                w.bind("<Leave>", lambda _e, ws=row_widgets, c=cb, b=row_bg: _set_bg(ws, c, b))
            cb.bind("<Enter>", lambda _e, ws=row_widgets, c=cb, h=hover_bg: _set_bg(ws, c, h))
            cb.bind("<Leave>", lambda _e, ws=row_widgets, c=cb, b=row_bg: _set_bg(ws, c, b))

            tk.Frame(scroll_frame, height=1, background="#EFEFEF").pack(fill="x")

        if not visible_procs:
            tk.Label(
                scroll_frame,
                text="Không tìm thấy app nào khớp với bộ lọc / query.",
                foreground="#777777",
                background="#FFFFFF",
                pady=sc(20),
            ).pack(fill="x")

        _sync_stats()

    def refresh_open_apps(silent: bool = False):
        nonlocal open_apps
        fresh = query_open_apps()
        sig = _apps_signature(fresh)
        if silent and sig == last_sig["val"]:
            return
        open_apps = fresh
        last_sig["val"] = sig
        try:
            y_pos = canvas.yview()[0]
        except Exception:
            y_pos = 0.0
        if not silent:
            notice_var.set(f"Đã quét lại: {len(open_apps)} app đang mở.")
        render_list()
        try:
            root.update_idletasks()
            canvas.yview_moveto(y_pos)
        except Exception:
            pass

    def _auto_refresh_tick():
        try:
            if not pick_state["active"]:
                refresh_open_apps(silent=True)
            auto_refresh_job["id"] = root.after(1200, _auto_refresh_tick)
        except Exception:
            auto_refresh_job["id"] = None

    def select_visible(state: bool):
        for p in visible_procs:
            if state:
                selected_set.add(p)
            else:
                selected_set.discard(p)
        render_list()

    def stop_pick_mode():
        if pick_state["poll_id"] is not None:
            try:
                root.after_cancel(pick_state["poll_id"])
            except Exception:
                pass
            pick_state["poll_id"] = None
        if pick_state["mouse_hook"]:
            try:
                user32.UnhookWindowsHookEx(pick_state["mouse_hook"])
            except Exception:
                pass
            pick_state["mouse_hook"] = None
        if pick_state["kbd_hook"]:
            try:
                user32.UnhookWindowsHookEx(pick_state["kbd_hook"])
            except Exception:
                pass
            pick_state["kbd_hook"] = None
        pick_state["active"] = False
        pick_state["mouse_cb"] = None
        pick_state["kbd_cb"] = None
        pick_state["result"] = None
        capture_btn_var.set("Chấm chọn trên màn hình")

    def start_capture():
        if pick_state["active"]:
            stop_pick_mode()
            notice_var.set("Đã hủy chế độ chấm chọn.")
            return

        pick_state["active"] = True
        pick_state["result"] = None
        capture_btn_var.set("Đang chấm... (Esc để hủy)")
        notice_var.set("Click trái vào BẤT KỲ cửa sổ app nào trên màn hình (Esc / chuột phải hủy)...")

        @HOOKPROC
        def pick_mouse_proc(n_code, wparam, lparam):
            if n_code >= 0 and pick_state["result"] is None:
                if wparam == WM_LBUTTONDOWN:
                    ms = ctypes.cast(lparam, ctypes.POINTER(MSLLHOOKSTRUCT)).contents
                    pick_state["result"] = ("pick", ms.pt.x, ms.pt.y)
                    return 1
                if wparam == WM_RBUTTONDOWN:
                    pick_state["result"] = ("cancel",)
                    return 1
            return user32.CallNextHookEx(None, n_code, wparam, lparam)

        @HOOKPROC
        def pick_kbd_proc(n_code, wparam, lparam):
            if n_code >= 0 and wparam in (WM_KEYDOWN, WM_SYSKEYDOWN) and pick_state["result"] is None:
                kb = ctypes.cast(lparam, ctypes.POINTER(KBDLLHOOKSTRUCT)).contents
                if kb.vkCode == VK_ESCAPE:
                    pick_state["result"] = ("cancel",)
                    return 1
            return user32.CallNextHookEx(None, n_code, wparam, lparam)

        pick_state["mouse_cb"] = pick_mouse_proc
        pick_state["kbd_cb"] = pick_kbd_proc
        pick_state["mouse_hook"] = user32.SetWindowsHookExW(WH_MOUSE_LL, pick_mouse_proc, None, 0)
        pick_state["kbd_hook"] = user32.SetWindowsHookExW(WH_KEYBOARD_LL, pick_kbd_proc, None, 0)

        if not pick_state["mouse_hook"]:
            stop_pick_mode()
            notice_var.set("Không cài được hook chấm chọn cửa sổ.")
            return

        def poll_pick():
            if not pick_state["active"]:
                return
            res = pick_state["result"]
            if res is not None:
                stop_pick_mode()
                try:
                    root.deiconify()
                    root.lift()
                    root.focus_force()
                except Exception:
                    pass
                if res[0] == "cancel":
                    notice_var.set("Đã hủy chế độ chấm chọn.")
                    return
                _, px, py = res
                hwnd_hit, exe_name, full_path, title = _get_window_at_point(px, py)
                if not hwnd_hit or hwnd_hit == selector_hwnd["val"]:
                    notice_var.set("Bạn vừa click vào chính hộp thoại SmoothZoom — hãy bấm chấm rồi click ra cửa sổ app khác.")
                    return
                if not exe_name:
                    notice_var.set("Không đọc được tên .exe của cửa sổ vừa click.")
                    return
                nonlocal open_apps
                open_apps = query_open_apps()
                if exe_name not in open_apps:
                    open_apps[exe_name] = {
                        "exe": exe_name,
                        "titles": [title] if title else [],
                        "window_count": 1,
                        "full_path": full_path,
                        "is_foreground": True,
                        "is_open": True,
                    }
                last_sig["val"] = _apps_signature(open_apps)
                selected_set.add(exe_name)
                query_var.set("")
                notice_var.set(f"Đã chấm chọn & tick: {exe_name}")
                render_list()
                return

            # Live hover preview (read-only)
            pt = POINT()
            if user32.GetCursorPos(ctypes.byref(pt)):
                hwnd_h, exe_h, _, title_h = _get_window_at_point(pt.x, pt.y)
                if hwnd_h and hwnd_h != selector_hwnd["val"] and exe_h:
                    short_t = title_h if len(title_h) <= 36 else title_h[:33] + "..."
                    notice_var.set(f"Đang trỏ: {exe_h} — {short_t} (Click để chọn)")

            pick_state["poll_id"] = root.after(35, poll_pick)

        pick_state["poll_id"] = root.after(35, poll_pick)

    def add_manual_exe(_evt=None):
        raw = manual_var.get().strip()
        if not raw:
            return
        name = os.path.basename(raw).lower()
        if not name.endswith(".exe"):
            name += ".exe"
        if len(name) <= 4:
            return
        manual_apps.add(name)
        selected_set.add(name)
        manual_var.set("")
        notice_var.set(f"Đã thêm & tick: {name}")
        render_list()

    def browse_exe():
        path = filedialog.askopenfilename(
            parent=root,
            title="Chọn file .exe của app",
            filetypes=[("Executable (*.exe)", "*.exe"), ("All files", "*.*")],
        )
        if not path:
            return
        name = os.path.basename(path).lower()
        manual_apps.add(name)
        selected_set.add(name)
        notice_var.set(f"Đã chọn & tick: {name}")
        render_list()

    # Bind toolbar widgets now that callbacks exist
    ttk.Button(toolbar, text="Quét lại cửa sổ", command=refresh_open_apps).pack(side="left", padx=(0, sc(4)))
    ttk.Button(toolbar, textvariable=capture_btn_var, command=start_capture).pack(side="left", padx=(0, sc(6)))
    ttk.Checkbutton(toolbar, text="Chỉ hiện đang mở", variable=only_open_var, command=render_list).pack(
        side="left", padx=(0, sc(6))
    )
    ttk.Button(toolbar, text="Chọn hết", command=lambda: select_visible(True)).pack(side="right", padx=(sc(4), 0))
    ttk.Button(toolbar, text="Bỏ chọn", command=lambda: select_visible(False)).pack(side="right")

    manual_entry.bind("<Return>", add_manual_exe)
    ttk.Button(add_frame, text="Thêm", command=add_manual_exe).grid(row=0, column=1, padx=(sc(6), 0))
    ttk.Button(add_frame, text="Chọn file .exe...", command=browse_exe).grid(row=0, column=2, padx=(sc(6), 0))

    def on_save():
        stop_pick_mode()
        if auto_refresh_job["id"] is not None:
            try:
                root.after_cancel(auto_refresh_job["id"])
            except Exception:
                pass
        app_mgr.save_all(selected_set)
        root.destroy()

    def on_cancel():
        stop_pick_mode()
        if auto_refresh_job["id"] is not None:
            try:
                root.after_cancel(auto_refresh_job["id"])
            except Exception:
                pass
        root.destroy()

    ttk.Button(btn_box, text="Hủy", command=on_cancel).pack(side="left", padx=(0, sc(6)))
    save_btn = tk.Button(
        btn_box,
        textvariable=save_btn_var,
        command=on_save,
        bg="#0078D4",
        fg="white",
        activebackground="#0066B8",
        activeforeground="white",
        relief="flat",
        padx=sc(12),
        pady=sc(4),
    )
    save_btn.pack(side="left")

    query_var.trace_add("write", render_list)
    root.protocol("WM_DELETE_WINDOW", on_cancel)

    render_list()
    auto_refresh_job["id"] = root.after(1200, _auto_refresh_tick)
    root.mainloop()


class TouchpadReader:
    def __init__(self, on_pinch, on_pinch_start, on_double_tap, on_two_finger, app_mgr: AppListManager, cfg: ConfigManager):
        self._on_pinch = on_pinch
        self._on_pinch_start = on_pinch_start
        self._on_double_tap = on_double_tap
        self._on_two_finger = on_two_finger
        self._app_mgr = app_mgr
        self._cfg = cfg
        self._devices = {}
        self._active_fingers = {}
        self._prev_dist = None
        self._start_dist = None
        self._start_pts = None
        self._two_finger_frames = 0
        self._engaged = False
        self._scroll_locked = False
        self.enabled = True

        # 1-finger double-tap detection
        self._tap_down_time = 0.0
        self._tap_down_pos = None
        self._tap_valid = False
        self._last_tap_up_time = 0.0

    def register(self, hwnd):
        rid = (RAWINPUTDEVICE * 1)()
        rid[0].usUsagePage = HID_USAGE_PAGE_DIGITIZER
        rid[0].usUsage = HID_USAGE_DIGITIZER_TOUCH_PAD
        rid[0].dwFlags = RIDEV_INPUTSINK
        rid[0].hwndTarget = hwnd
        return bool(user32.RegisterRawInputDevices(rid, 1, ctypes.sizeof(RAWINPUTDEVICE)))

    def process(self, lparam):
        h_raw_input = ctypes.c_void_p(lparam)
        size = wintypes.UINT(0)
        hdr_size = ctypes.sizeof(RAWINPUTHEADER)
        user32.GetRawInputData(h_raw_input, RID_INPUT, None, ctypes.byref(size), hdr_size)
        if size.value == 0:
            return

        buf = (ctypes.c_ubyte * size.value)()
        if user32.GetRawInputData(h_raw_input, RID_INPUT, buf, ctypes.byref(size), hdr_size) != size.value:
            return

        hdr = RAWINPUTHEADER.from_buffer(buf)
        if hdr.dwType != RIM_TYPEHID:
            return

        raw_hid = RAWHID.from_buffer(buf, hdr_size)
        if raw_hid.dwSizeHid == 0 or raw_hid.dwCount == 0:
            return

        h_dev = hdr.hDevice
        dev = self._devices.get(h_dev)
        if dev is None:
            dev = self._load_device(h_dev)
            if dev is None:
                return
            self._devices[h_dev] = dev

        data_offset = hdr_size + ctypes.sizeof(RAWHID)
        for i in range(raw_hid.dwCount):
            start = data_offset + i * raw_hid.dwSizeHid
            report = (ctypes.c_ubyte * raw_hid.dwSizeHid).from_buffer(buf, start)
            self._parse_report(dev, report, raw_hid.dwSizeHid)

    def _load_device(self, h_dev):
        size = wintypes.UINT(0)
        user32.GetRawInputDeviceInfoW(h_dev, RIDI_PREPARSEDDATA, None, ctypes.byref(size))
        if size.value == 0:
            return None

        preparsed = (ctypes.c_ubyte * size.value)()
        if user32.GetRawInputDeviceInfoW(h_dev, RIDI_PREPARSEDDATA, preparsed, ctypes.byref(size)) == 0xFFFFFFFF:
            return None

        caps = HIDP_CAPS()
        if hid.HidP_GetCaps(preparsed, ctypes.byref(caps)) != HIDP_STATUS_SUCCESS:
            return None

        val_len = wintypes.USHORT(caps.NumberInputValueCaps)
        val_caps = (HIDP_VALUE_CAPS * val_len.value)()
        if hid.HidP_GetValueCaps(HidP_Input, val_caps, ctypes.byref(val_len), preparsed) != HIDP_STATUS_SUCCESS:
            return None

        lcs = set()
        max_x = 1
        max_y = 1
        for i in range(val_len.value):
            vc = val_caps[i]
            if vc.UsagePage == HID_USAGE_PAGE_GENERIC and vc.LinkCollection > 0:
                if vc.UsageMin == HID_USAGE_GENERIC_X:
                    lcs.add(vc.LinkCollection)
                    if vc.LogicalMax > max_x:
                        max_x = vc.LogicalMax
                elif vc.UsageMin == HID_USAGE_GENERIC_Y:
                    lcs.add(vc.LinkCollection)
                    if vc.LogicalMax > max_y:
                        max_y = vc.LogicalMax

        if not lcs:
            return None

        print(f"Loaded Touchpad HID: lcs={sorted(lcs)}, max=({max_x},{max_y})")
        return {"preparsed": preparsed, "lcs": sorted(lcs), "max_x": max_x, "max_y": max_y}

    def _parse_report(self, dev, report, report_len):
        preparsed = dev["preparsed"]
        usages = (wintypes.USHORT * 8)()

        for lc in dev["lcs"]:
            u_count = wintypes.ULONG(8)
            status = hid.HidP_GetUsages(
                HidP_Input, HID_USAGE_PAGE_DIGITIZER, lc, usages, ctypes.byref(u_count), preparsed, report, report_len
            )
            tip = False
            if status == HIDP_STATUS_SUCCESS:
                for idx in range(u_count.value):
                    if usages[idx] == HID_USAGE_DIGITIZER_TIP_SWITCH:
                        tip = True
                        break

            cid = wintypes.ULONG(0)
            has_cid = (
                hid.HidP_GetUsageValue(HidP_Input, HID_USAGE_PAGE_DIGITIZER, lc, HID_USAGE_DIGITIZER_CONTACT_ID, ctypes.byref(cid), preparsed, report, report_len) == HIDP_STATUS_SUCCESS
            )
            finger_key = cid.value if has_cid else lc

            if not tip:
                self._active_fingers.pop(finger_key, None)
                continue

            rx = wintypes.ULONG(0)
            ry = wintypes.ULONG(0)
            if (
                hid.HidP_GetUsageValue(HidP_Input, HID_USAGE_PAGE_GENERIC, lc, HID_USAGE_GENERIC_X, ctypes.byref(rx), preparsed, report, report_len) == HIDP_STATUS_SUCCESS
                and hid.HidP_GetUsageValue(HidP_Input, HID_USAGE_PAGE_GENERIC, lc, HID_USAGE_GENERIC_Y, ctypes.byref(ry), preparsed, report, report_len) == HIDP_STATUS_SUCCESS
            ):
                self._active_fingers[finger_key] = (rx.value / dev["max_x"] * 1000.0, ry.value / dev["max_y"] * 1000.0)

        n_fingers = len(self._active_fingers)
        now = time.perf_counter()

        # 1-finger double-tap tracking
        if n_fingers == 1:
            pos = next(iter(self._active_fingers.values()))
            if self._tap_down_pos is None:
                self._tap_down_time = now
                self._tap_down_pos = pos
                self._tap_valid = True
            elif self._tap_valid:
                if math.hypot(pos[0] - self._tap_down_pos[0], pos[1] - self._tap_down_pos[1]) > self._cfg.get("double_tap_max_move"):
                    self._tap_valid = False
        elif n_fingers == 0 and self._tap_down_pos is not None:
            if self._tap_valid and (now - self._tap_down_time) < self._cfg.get("double_tap_max_duration"):
                if (now - self._last_tap_up_time) < self._cfg.get("double_tap_max_interval"):
                    self._last_tap_up_time = 0.0
                    self._on_double_tap()
                else:
                    self._last_tap_up_time = now
            self._tap_down_pos = None
            self._tap_valid = False
        elif n_fingers > 1:
            self._tap_down_pos = None
            self._tap_valid = False

        if not self.enabled:
            self._on_two_finger(False)
            return

        if n_fingers == 2:
            self._on_two_finger(True)
            pts = list(self._active_fingers.values())
            dx = pts[1][0] - pts[0][0]
            dy = pts[1][1] - pts[0][1]
            dist = math.hypot(dx, dy)
            if dist < self._cfg.get("min_finger_dist"):
                return

            if self._start_dist is None:
                self._start_dist = dist
                self._prev_dist = dist
                self._start_pts = (pts[0], pts[1])
                self._two_finger_frames = 1
                self._engaged = False
                self._scroll_locked = False
                return

            if self._scroll_locked:
                return

            self._two_finger_frames += 1

            if not self._engaged:
                if self._two_finger_frames < self._cfg.get("min_pinch_frames"):
                    return

                v0x = pts[0][0] - self._start_pts[0][0]
                v0y = pts[0][1] - self._start_pts[0][1]
                v1x = pts[1][0] - self._start_pts[1][0]
                v1y = pts[1][1] - self._start_pts[1][1]
                m0 = math.hypot(v0x, v0y)
                m1 = math.hypot(v1x, v1y)
                total_move = m0 + m1
                dist_delta = abs(dist - self._start_dist)

                # If fingers moved in the same direction, lock out zoom for this 2-finger touch
                if m0 > 4.0 and m1 > 4.0:
                    dot = (v0x * v1x + v0y * v1y) / (m0 * m1)
                    if dot > self._cfg.get("parallel_dot_max"):
                        self._scroll_locked = True
                        return

                is_allowed_target = (not is_cursor_on_taskbar()) and (
                    self._cfg.get("global_zoom_mode") or self._app_mgr.contains(get_foreground_process_name())
                )
                if (
                    dist_delta >= self._cfg.get("min_pinch_delta")
                    and dist_delta / self._start_dist >= self._cfg.get("pinch_engage_threshold")
                    and total_move > 0
                    and (dist_delta / total_move) >= self._cfg.get("min_pinch_purity")
                    and is_allowed_target
                ):
                    self._engaged = True
                    self._prev_dist = dist
                    self._on_pinch_start()
                return

            if self._prev_dist and self._prev_dist > 0:
                scale = dist / self._prev_dist
                if 0.7 < scale < 1.4 and abs(scale - 1.0) > 0.0003:
                    sens = self._cfg.get("zoom_sensitivity")
                    if sens != 1.0:
                        scale = scale ** sens
                    self._on_pinch(scale)
            self._prev_dist = dist
        else:
            self._on_two_finger(False)
            self._prev_dist = None
            self._start_dist = None
            self._start_pts = None
            self._two_finger_frames = 0
            self._engaged = False
            self._scroll_locked = False


class OneEuroFilter:
    def __init__(self):
        self._x_prev = None
        self._dx_prev = 0.0

    def reset(self):
        self._x_prev = None
        self._dx_prev = 0.0

    @staticmethod
    def _alpha(cutoff: float, dt: float) -> float:
        tau = 1.0 / (2.0 * math.pi * max(0.001, cutoff))
        return 1.0 / (1.0 + tau / max(0.0005, dt))

    def filter(self, x: float, dt: float, min_cutoff: float, beta: float) -> float:
        if self._x_prev is None:
            self._x_prev = x
            self._dx_prev = 0.0
            return x
        dx = (x - self._x_prev) / max(0.0005, dt)
        edx = self._dx_prev + self._alpha(1.0, dt) * (dx - self._dx_prev)
        self._dx_prev = edx
        cutoff = min_cutoff + beta * abs(edx)
        x_hat = self._x_prev + self._alpha(cutoff, dt) * (x - self._x_prev)
        self._x_prev = x_hat
        return x_hat


class ZoomEngine:
    def __init__(self, cfg: ConfigManager, app_mgr: AppListManager):
        self._cfg = cfg
        self._app_mgr = app_mgr
        self._lock = threading.Lock()
        self._target_zoom = 1.0
        self._current_zoom = 1.0
        self._smooth_cx = 0.0
        self._smooth_cy = 0.0
        self._view_x_off = 0.0
        self._view_y_off = 0.0
        self._anchor_world_x = 0.0
        self._anchor_world_y = 0.0
        self._anchor_pt_x = 0.0
        self._anchor_pt_y = 0.0
        self._last_ix = None
        self._last_iy = None
        self._pinch_active = False
        self._pan_locked = False
        self._has_cursor = False
        self._two_finger_until = 0.0
        self._zoom_out_freeze_until = 0.0
        self._is_transformed = False
        self._exclude_backend = TaskbarExcludeZoomBackend(owns_mag_init=False) if TaskbarExcludeZoomBackend is not None else None
        self._work_anchor = None
        self._running = True
        self._wake = threading.Event()
        self._ready = threading.Event()
        self._init_ok = False
        self._thread = threading.Thread(target=self._render_loop, daemon=True)
        self._thread.start()
        self._ready.wait(timeout=2.0)
        if not self._init_ok:
            raise RuntimeError("Failed to initialize Windows Magnification API")

    def get_zoom_percent(self) -> int:
        with self._lock:
            return int(round(self._current_zoom * 100.0))

    def is_zoomed(self) -> bool:
        snap = self._cfg.get("snap_off_threshold")
        with self._lock:
            return self._target_zoom > snap or self._current_zoom > snap

    def anchor_to_cursor(self):
        pt = POINT()
        user32.GetCursorPos(ctypes.byref(pt))
        ox, oy = 0, 0
        if self._exclude_backend is not None and self._cfg.get("exclude_taskbar_mode"):
            anchor = self._work_anchor if self._work_anchor is not None else (int(pt.x), int(pt.y))
            wl, wt, _wr, _wb = self._exclude_backend.get_work_area(anchor)
            ox, oy = wl, wt
        with self._lock:
            z = max(1.0, self._current_zoom)
            self._anchor_pt_x = float(pt.x - ox)
            self._anchor_pt_y = float(pt.y - oy)
            self._anchor_world_x = self._view_x_off + self._anchor_pt_x / z
            self._anchor_world_y = self._view_y_off + self._anchor_pt_y / z
            self._pinch_active = True
        self._wake.set()

    def set_two_finger_active(self, active: bool):
        now = time.perf_counter()
        with self._lock:
            if active:
                self._two_finger_until = now + 0.25

    def apply_scale(self, scale: float):
        min_z = self._cfg.get("min_zoom")
        max_z = self._cfg.get("max_zoom")
        snap = self._cfg.get("snap_off_threshold")
        now = time.perf_counter()
        with self._lock:
            next_zoom = self._target_zoom * scale
            if scale < 1.0:
                self._zoom_out_freeze_until = now + 0.20
                if next_zoom <= snap:
                    next_zoom = min_z
            self._target_zoom = max(min_z, min(max_z, next_zoom))
        self._wake.set()

    def toggle_pan_lock(self):
        snap = self._cfg.get("snap_off_threshold")
        with self._lock:
            if self._target_zoom > snap or self._current_zoom > snap:
                self._pan_locked = not self._pan_locked
        self._wake.set()

    def reset(self):
        min_z = self._cfg.get("min_zoom")
        with self._lock:
            self._target_zoom = min_z
            self._pan_locked = False
        self._wake.set()

    def _render_loop(self):
        self._init_ok = bool(mag.MagInitialize())
        self._ready.set()
        if not self._init_ok:
            return

        winmm.timeBeginPeriod(1)
        last_time = time.perf_counter()
        last_focus_check = 0.0
        pt = POINT()

        try:
            while self._running:
                now = time.perf_counter()
                dt = max(0.001, min(0.05, now - last_time))
                last_time = now

                exclude_active = self._exclude_backend is not None and self._exclude_backend.is_active
                any_transformed = self._is_transformed or exclude_active
                if any_transformed and (now - last_focus_check) > 0.15:
                    last_focus_check = now
                    if not self._cfg.get("global_zoom_mode") and self._cfg.get("reset_on_focus_lost"):
                        if not self._app_mgr.contains(get_foreground_process_name()):
                            with self._lock:
                                self._target_zoom = self._cfg.get("min_zoom")
                                self._pan_locked = False

                with self._lock:
                    target = self._target_zoom

                if target <= 1.002 and self._current_zoom <= 1.002:
                    if any_transformed:
                        self._current_zoom = 1.0
                        self._view_x_off = 0.0
                        self._view_y_off = 0.0
                        self._last_ix = None
                        self._last_iy = None
                        if self._is_transformed:
                            mag.MagSetFullscreenTransform(1.0, 0, 0)
                            self._is_transformed = False
                        if self._exclude_backend is not None and self._exclude_backend.is_active:
                            self._exclude_backend.reset()
                        self._work_anchor = None
                        self._has_cursor = False
                        with self._lock:
                            self._pan_locked = False
                            self._pinch_active = False
                    self._wake.wait(0.1)
                    self._wake.clear()
                    last_time = time.perf_counter()
                    continue

                zoom_alpha = 1.0 - math.exp(-self._cfg.get("zoom_smoothing") * dt)
                if abs(target - self._current_zoom) < 0.004:
                    self._current_zoom = target
                else:
                    self._current_zoom += (target - self._current_zoom) * zoom_alpha
                if self._current_zoom < 1.001 and target <= 1.001:
                    self._current_zoom = 1.0

                with self._lock:
                    pan_locked = self._pan_locked
                    two_finger = now < self._two_finger_until
                    zoom_out_frozen = now < self._zoom_out_freeze_until
                    pinch_anchored = self._pinch_active
                    ax_w = self._anchor_world_x
                    ay_w = self._anchor_world_y
                    ax_p = self._anchor_pt_x
                    ay_p = self._anchor_pt_y

                cursor_pan_on = self._cfg.get("cursor_pan_enabled")
                use_exclude_tb = (self._exclude_backend is not None) and bool(self._cfg.get("exclude_taskbar_mode"))
                is_selecting = bool(user32.GetAsyncKeyState(VK_LBUTTON) & 0x8000)

                user32.GetCursorPos(ctypes.byref(pt))
                if use_exclude_tb:
                    if self._work_anchor is None:
                        self._work_anchor = (int(pt.x), int(pt.y))
                    work_area = self._exclude_backend.get_work_area(self._work_anchor)
                    wl, wt, wr, wb = work_area
                    screen_w = max(1, wr - wl)
                    screen_h = max(1, wb - wt)
                    cur_x = float(pt.x - wl)
                    cur_y = float(pt.y - wt)
                else:
                    work_area = None
                    self._work_anchor = None
                    screen_w = user32.GetSystemMetrics(SM_CXSCREEN)
                    screen_h = user32.GetSystemMetrics(SM_CYSCREEN)
                    cur_x = float(pt.x)
                    cur_y = float(pt.y)

                max_x = max(0.0, screen_w - (screen_w / self._current_zoom))
                max_y = max(0.0, screen_h - (screen_h / self._current_zoom))

                if not self._has_cursor:
                    self._smooth_cx = cur_x
                    self._smooth_cy = cur_y
                    self._view_x_off = max(0.0, min(max_x, self._smooth_cx - (self._smooth_cx / self._current_zoom)))
                    self._view_y_off = max(0.0, min(max_y, self._smooth_cy - (self._smooth_cy / self._current_zoom)))
                    self._has_cursor = True
                elif two_finger and pinch_anchored:
                    self._view_x_off = max(0.0, min(max_x, ax_w - ax_p / self._current_zoom))
                    self._view_y_off = max(0.0, min(max_y, ay_w - ay_p / self._current_zoom))
                elif two_finger or is_selecting or zoom_out_frozen:
                    self._view_x_off = max(0.0, min(max_x, self._view_x_off))
                    self._view_y_off = max(0.0, min(max_y, self._view_y_off))
                elif cursor_pan_on and not pan_locked:
                    pan_alpha = (1.0 - math.exp(-self._cfg.get("pan_smoothing") * dt)) * self._cfg.get("pan_speed_scale")
                    self._smooth_cx += (cur_x - self._smooth_cx) * pan_alpha
                    self._smooth_cy += (cur_y - self._smooth_cy) * pan_alpha
                    self._view_x_off = max(0.0, min(max_x, self._smooth_cx - (self._smooth_cx / self._current_zoom)))
                    self._view_y_off = max(0.0, min(max_y, self._smooth_cy - (self._smooth_cy / self._current_zoom)))
                else:
                    # Static mode (default) or double-tap locked: zoom-compensated Edge Pan (X & Y independent).
                    m_left = self._cfg.get("edge_margin_left")
                    m_right = self._cfg.get("edge_margin_right")
                    m_tb = self._cfg.get("edge_margin_tb")
                    speed_x = BASE_EDGE_SPEED_PX * self._cfg.get("edge_pan_speed_x_scale")
                    speed_y = BASE_EDGE_SPEED_PX * self._cfg.get("edge_pan_speed_y_scale")
                    vx = 0.0
                    vy = 0.0
                    if speed_x > 0:
                        if m_left > 0 and cur_x < m_left:
                            eff_l = max(20.0, m_left - 35.0)
                            vx = -min(1.0, (m_left - cur_x) / eff_l) * speed_x
                        elif m_right > 0 and cur_x > screen_w - m_right:
                            eff_r = max(20.0, m_right - 35.0)
                            vx = min(1.0, (cur_x - (screen_w - m_right)) / eff_r) * speed_x
                    if speed_y > 0:
                        if m_tb > 0 and cur_y < m_tb:
                            eff_tb = max(20.0, m_tb - 25.0)
                            vy = -min(1.0, (m_tb - cur_y) / eff_tb) * speed_y
                        elif m_tb > 0 and cur_y > screen_h - m_tb:
                            eff_tb = max(20.0, m_tb - 25.0)
                            vy = min(1.0, (cur_y - (screen_h - m_tb)) / eff_tb) * speed_y

                    if vx != 0.0 or vy != 0.0:
                        with self._lock:
                            self._pinch_active = False
                        self._view_x_off = max(0.0, min(max_x, self._view_x_off + (vx / self._current_zoom) * dt))
                        self._view_y_off = max(0.0, min(max_y, self._view_y_off + (vy / self._current_zoom) * dt))
                        if self._current_zoom > 1.005:
                            denom = 1.0 - (1.0 / self._current_zoom)
                            self._smooth_cx = self._view_x_off / denom
                            self._smooth_cy = self._view_y_off / denom
                    elif pinch_anchored and abs(target - self._current_zoom) > 0.001:
                        self._view_x_off = max(0.0, min(max_x, ax_w - ax_p / self._current_zoom))
                        self._view_y_off = max(0.0, min(max_y, ay_w - ay_p / self._current_zoom))

                ix = int(round(max(0.0, min(max_x, self._view_x_off))))
                iy = int(round(max(0.0, min(max_y, self._view_y_off))))

                if use_exclude_tb:
                    if self._is_transformed:
                        mag.MagSetFullscreenTransform(1.0, 0, 0)
                        self._is_transformed = False
                    if not self._exclude_backend.apply(self._current_zoom, ix, iy, work_area=work_area):
                        self._exclude_backend.reset()
                        mag.MagSetFullscreenTransform(ctypes.c_float(self._current_zoom), ix, iy)
                        self._is_transformed = True
                else:
                    if self._exclude_backend is not None and self._exclude_backend.is_active:
                        self._exclude_backend.reset()
                    mag.MagSetFullscreenTransform(ctypes.c_float(self._current_zoom), ix, iy)
                    self._is_transformed = True
                if self._cfg.get("use_vsync"):
                    if dwmapi.DwmFlush() != 0:
                        time.sleep(1.0 / self._cfg.get("render_fps"))
                else:
                    time.sleep(1.0 / self._cfg.get("render_fps"))
        finally:
            if self._exclude_backend is not None:
                self._exclude_backend.dispose()
            if self._is_transformed:
                mag.MagSetFullscreenTransform(1.0, 0, 0)
            mag.MagUninitialize()
            winmm.timeEndPeriod(1)

    def stop(self):
        self._running = False
        self._wake.set()
        self._thread.join(timeout=0.5)


def _make_guid_bytes(guid_str: str):
    u = uuid.UUID(guid_str)
    return (ctypes.c_byte * 16).from_buffer_copy(u.bytes_le)


def main():
    engine_mode = "--engine" in sys.argv
    ipc_port = 0
    if "--ipc-port" in sys.argv:
        try:
            idx = sys.argv.index("--ipc-port")
            if idx + 1 < len(sys.argv):
                ipc_port = int(sys.argv[idx + 1])
        except Exception:
            ipc_port = 0

    parent_pid = 0
    if "--parent-pid" in sys.argv:
        try:
            idx = sys.argv.index("--parent-pid")
            if idx + 1 < len(sys.argv):
                parent_pid = int(sys.argv[idx + 1])
        except Exception:
            parent_pid = 0

    mutex_name = "SmoothZoom_Engine_Mutex" if engine_mode else "SmoothZoom_Standalone_Mutex"
    h_mutex = kernel32.CreateMutexW(None, False, mutex_name)
    if h_mutex and kernel32.GetLastError() == ERROR_ALREADY_EXISTS:
        if not engine_mode and os.path.exists(NATIVE_UI_EXE):
            try:
                subprocess.Popen([NATIVE_UI_EXE, "--show-ui"], creationflags=0x08000000)
            except Exception:
                pass
        return

    cfg = ConfigManager()
    app_mgr = AppListManager()
    engine = ZoomEngine(cfg, app_mgr)
    touchpad = TouchpadReader(engine.apply_scale, engine.anchor_to_cursor, engine.toggle_pan_lock, engine.set_two_finger_active, app_mgr, cfg)
    selector_proc = None
    sliders_open = False
    nid = NOTIFYICONDATAW()
    icon_on = create_magnifier_icon(True) if not engine_mode else None
    icon_off = create_magnifier_icon(False) if not engine_mode else None
    tray_added = False
    pending_ui_events = []
    pending_ui_lock = threading.Lock()
    hwnd_box = [None]
    wm_taskbar_created = user32.RegisterWindowMessageW("TaskbarCreated")
    ipc_server_sock = None
    ipc_running = True

    def push_ui_event(evt_name: str):
        with pending_ui_lock:
            if evt_name not in pending_ui_events:
                pending_ui_events.append(evt_name)

    def get_tray_tip():
        state = "BẬT" if touchpad.enabled else "TẮT"
        return f"SmoothZoom v{APP_VERSION} [{state}] (Nhấp đúp: Giao diện | Chuột phải: Bật/Tắt)"

    def ensure_tray_icon(hwnd, force_readd: bool = False) -> bool:
        nonlocal tray_added
        if engine_mode or not hwnd:
            return False
        nid.cbSize = ctypes.sizeof(NOTIFYICONDATAW)
        nid.hWnd = hwnd
        nid.uID = 1
        nid.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_GUID
        nid.uCallbackMessage = WM_TRAYICON
        nid.hIcon = (icon_on if touchpad.enabled else icon_off) or user32.LoadIconW(None, ctypes.cast(IDI_APPLICATION, wintypes.LPCWSTR))
        nid.szTip = get_tray_tip()
        nid.guidItem = _make_guid_bytes(SMOOTHZOOM_TRAY_GUID_STR)

        if force_readd and tray_added:
            shell32.Shell_NotifyIconW(NIM_DELETE, ctypes.byref(nid))
            tray_added = False

        if not tray_added:
            ok = bool(shell32.Shell_NotifyIconW(NIM_ADD, ctypes.byref(nid)))
            if not ok:
                # Some Explorer states return FALSE if a stale record exists; try NIM_MODIFY fallback
                ok = bool(shell32.Shell_NotifyIconW(NIM_MODIFY, ctypes.byref(nid)))
            tray_added = ok
            if not ok:
                user32.SetTimer(hwnd, ID_TIMER_TRAY_RETRY, 1500, None)
            else:
                user32.KillTimer(hwnd, ID_TIMER_TRAY_RETRY)
            return ok
        else:
            ok = bool(shell32.Shell_NotifyIconW(NIM_MODIFY, ctypes.byref(nid)))
            if not ok:
                tray_added = False
                ok = bool(shell32.Shell_NotifyIconW(NIM_ADD, ctypes.byref(nid)))
                tray_added = ok
                if not ok:
                    user32.SetTimer(hwnd, ID_TIMER_TRAY_RETRY, 1500, None)
            return ok

    def set_enabled(enabled: bool):
        touchpad.enabled = bool(enabled)
        if not touchpad.enabled:
            engine.reset()
        if not engine_mode and hwnd_box[0]:
            ensure_tray_icon(hwnd_box[0], force_readd=False)

    def toggle_enabled(hwnd):
        set_enabled(not touchpad.enabled)

    def open_native_ui_or_sliders(tab: str = "overview"):
        if os.path.exists(NATIVE_UI_EXE):
            try:
                args = [NATIVE_UI_EXE, "--show-ui"]
                if tab:
                    args.extend(["--tab", tab])
                subprocess.Popen(args, creationflags=0x08000000)
                return
            except Exception:
                pass
        open_sliders_async()

    def open_sliders_async():
        nonlocal sliders_open
        if sliders_open:
            return
        sliders_open = True
        def run_sliders():
            nonlocal sliders_open
            try:
                open_speed_sliders(cfg, engine)
            finally:
                sliders_open = False
        threading.Thread(target=run_sliders, daemon=True).start()

    def handle_ipc_command(req: dict) -> dict:
        cmd = str(req.get("cmd", "")).strip().lower()
        if cmd == "status":
            with pending_ui_lock:
                evts = list(pending_ui_events)
                pending_ui_events.clear()
            return {
                "ok": True,
                "version": APP_VERSION,
                "pid": os.getpid(),
                "enabled": bool(touchpad.enabled),
                "zoom_percent": int(engine.get_zoom_percent()),
                "is_zoomed": bool(engine.is_zoomed()),
                "foreground": get_foreground_process_name(),
                "global_zoom_mode": bool(cfg.get("global_zoom_mode")),
                "exclude_taskbar_mode": bool(cfg.get("exclude_taskbar_mode")),
                "straight_zoom_mode": bool(cfg.get("straight_zoom_mode")),
                "cursor_pan_enabled": bool(cfg.get("cursor_pan_enabled")),
                "pending_ui": evts,
            }
        elif cmd == "set_enabled":
            set_enabled(bool(req.get("value", True)))
            return {"ok": True, "enabled": bool(touchpad.enabled)}
        elif cmd == "toggle_enabled":
            set_enabled(not touchpad.enabled)
            return {"ok": True, "enabled": bool(touchpad.enabled)}
        elif cmd == "reset":
            engine.reset()
            return {"ok": True, "zoom_percent": int(engine.get_zoom_percent())}
        elif cmd == "reload":
            cfg.reload()
            app_mgr.reload()
            return {"ok": True}
        elif cmd == "exit":
            engine.reset()
            if hwnd_box[0]:
                user32.PostMessageW(hwnd_box[0], WM_DESTROY, 0, 0)
            return {"ok": True}
        return {"ok": False, "error": f"Unknown cmd: {cmd}"}

    def start_ipc_server():
        nonlocal ipc_server_sock
        if ipc_port <= 0 and not engine_mode:
            return
        try:
            srv = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
            srv.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
            srv.bind(("127.0.0.1", ipc_port))
            srv.listen(8)
            srv.settimeout(0.5)
            ipc_server_sock = srv
            actual_port = srv.getsockname()[1]
            print(f"IPC_PORT={actual_port}", flush=True)
        except Exception as e:
            print(f"IPC_ERROR={e}", flush=True)
            return

        def serve():
            while ipc_running:
                try:
                    conn, _ = srv.accept()
                except socket.timeout:
                    continue
                except OSError:
                    break
                try:
                    conn.settimeout(1.5)
                    buf = b""
                    while ipc_running:
                        chunk = conn.recv(4096)
                        if not chunk:
                            break
                        buf += chunk
                        while b"\n" in buf:
                            line, buf = buf.split(b"\n", 1)
                            line_str = line.decode("utf-8", errors="ignore").strip()
                            if not line_str:
                                continue
                            try:
                                req = json.loads(line_str)
                                resp = handle_ipc_command(req)
                            except Exception as ex:
                                resp = {"ok": False, "error": str(ex)}
                            conn.sendall((json.dumps(resp, ensure_ascii=False) + "\n").encode("utf-8"))
                except Exception:
                    pass
                finally:
                    try:
                        conn.close()
                    except Exception:
                        pass

        threading.Thread(target=serve, daemon=True).start()

    def watch_parent_pid():
        if not parent_pid:
            return
        SYNCHRONIZE = 0x00100000
        h_parent = kernel32.OpenProcess(SYNCHRONIZE, False, parent_pid)
        if not h_parent:
            return
        try:
            while ipc_running:
                res = kernel32.WaitForSingleObject(h_parent, 1000)
                if res == 0:  # WAIT_OBJECT_0 -> parent exited
                    engine.reset()
                    if hwnd_box[0]:
                        user32.PostMessageW(hwnd_box[0], WM_DESTROY, 0, 0)
                    break
        finally:
            kernel32.CloseHandle(h_parent)

    def show_tray_menu(hwnd):
        hmenu = user32.CreatePopupMenu()
        h_pan_menu = user32.CreatePopupMenu()
        h_edge_x_menu = user32.CreatePopupMenu()
        h_edge_y_menu = user32.CreatePopupMenu()

        cur_pan = cfg.get("pan_speed_scale")
        for idx, val in enumerate(PAN_SPEED_PRESETS):
            flags = MF_STRING | (MF_CHECKED if abs(cur_pan - val) < 0.02 else 0)
            label = f"{val:.1f}x" + (" (Mặc định)" if abs(val - 0.3) < 0.01 else "")
            user32.AppendMenuW(h_pan_menu, flags, ID_PAN_BASE + idx, label)

        cur_edge_x = cfg.get("edge_pan_speed_x_scale")
        for idx, val in enumerate(EDGE_SPEED_PRESETS):
            flags = MF_STRING | (MF_CHECKED if abs(cur_edge_x - val) < 0.03 else 0)
            label = f"{val:.1f}x" + (" (Mặc định)" if abs(val - 1.0) < 0.01 else "")
            user32.AppendMenuW(h_edge_x_menu, flags, ID_EDGE_X_BASE + idx, label)

        cur_edge_y = cfg.get("edge_pan_speed_y_scale")
        for idx, val in enumerate(EDGE_SPEED_PRESETS):
            flags = MF_STRING | (MF_CHECKED if abs(cur_edge_y - val) < 0.03 else 0)
            label = f"{val:.1f}x" + (" (Mặc định)" if abs(val - 0.8) < 0.01 else "")
            user32.AppendMenuW(h_edge_y_menu, flags, ID_EDGE_Y_BASE + idx, label)

        enabled_flags = MF_STRING | (MF_CHECKED if touchpad.enabled else 0)
        straight_flags = MF_STRING | (MF_CHECKED if cfg.get("straight_zoom_mode") else 0)
        global_flags = MF_STRING | (MF_CHECKED if cfg.get("global_zoom_mode") else 0)
        exclude_tb_flags = MF_STRING | (MF_CHECKED if cfg.get("exclude_taskbar_mode") else 0)
        cursor_pan_flags = MF_STRING | (MF_CHECKED if cfg.get("cursor_pan_enabled") else 0)
        focus_flags = MF_STRING | (MF_CHECKED if cfg.get("reset_on_focus_lost") else 0)
        esc_flags = MF_STRING | (MF_CHECKED if cfg.get("esc_to_reset") else 0)
        startup_flags = MF_STRING | (MF_CHECKED if is_startup_enabled() else 0)

        user32.AppendMenuW(hmenu, MF_STRING | MF_GRAYED, ID_MENU_ZOOM_STATUS, f"Mức Zoom hiện tại: {engine.get_zoom_percent()}%")
        user32.AppendMenuW(hmenu, MF_SEPARATOR, 0, None)
        user32.AppendMenuW(hmenu, enabled_flags, ID_MENU_TOGGLE_ENABLED, "Bật SmoothZoom (Click phải để bật/tắt)")
        user32.AppendMenuW(hmenu, straight_flags, ID_MENU_TOGGLE_STRAIGHT_MODE, "Chế độ Zoom Thẳng (Chống uốn/jitter)")
        user32.AppendMenuW(hmenu, global_flags, ID_MENU_GLOBAL_MODE, "Zoom toàn Windows & Desktop")
        user32.AppendMenuW(hmenu, exclude_tb_flags, ID_MENU_EXCLUDE_TASKBAR, "Zoom trong App (không tính Taskbar)")
        user32.AppendMenuW(hmenu, cursor_pan_flags, ID_MENU_TOGGLE_CURSOR_PAN, "Tự động rê theo chuột (Cursor Pan)")
        user32.AppendMenuW(hmenu, focus_flags, ID_MENU_TOGGLE_FOCUS_RESET, "Tự reset khi Alt+Tab")
        user32.AppendMenuW(hmenu, esc_flags, ID_MENU_TOGGLE_ESC_RESET, "Bấm Esc để Reset")
        user32.AppendMenuW(hmenu, startup_flags, ID_MENU_TOGGLE_STARTUP, "Khởi động cùng Windows (Admin)")
        user32.AppendMenuW(hmenu, MF_SEPARATOR, 0, None)
        user32.AppendMenuW(hmenu, MF_STRING, ID_MENU_SPEED_SLIDERS, "Điều chỉnh tốc độ & Mép (Ctrl+Alt+Z)...")
        user32.AppendMenuW(hmenu, MF_POPUP, h_pan_menu, f"Tốc độ rê chuột ({cur_pan:.2f}x)")
        user32.AppendMenuW(hmenu, MF_POPUP, h_edge_x_menu, f"Trượt mép NGANG ({cur_edge_x:.2f}x)")
        user32.AppendMenuW(hmenu, MF_POPUP, h_edge_y_menu, f"Trượt mép DỌC ({cur_edge_y:.2f}x)")
        user32.AppendMenuW(hmenu, MF_SEPARATOR, 0, None)
        user32.AppendMenuW(hmenu, MF_STRING, ID_MENU_SELECT_APP, "Chọn App / Query cửa sổ đang mở...")
        user32.AppendMenuW(hmenu, MF_STRING, ID_MENU_OPEN_APPS, "Mở apps.txt")
        user32.AppendMenuW(hmenu, MF_STRING, ID_MENU_OPEN_CONFIG, "Mở config.ini")
        user32.AppendMenuW(hmenu, MF_STRING, ID_MENU_RESET_ZOOM, "Reset Zoom (1.0x)")
        user32.AppendMenuW(hmenu, MF_SEPARATOR, 0, None)
        user32.AppendMenuW(hmenu, MF_STRING, ID_MENU_EXIT, "Thoát SmoothZoom")

        pt = POINT()
        user32.GetCursorPos(ctypes.byref(pt))

        # Attach to foreground thread so SetForegroundWindow succeeds even from global hotkey (Ctrl+Alt+M)
        fg = user32.GetForegroundWindow()
        fg_tid = user32.GetWindowThreadProcessId(fg, None) if fg else 0
        cur_tid = kernel32.GetCurrentThreadId()
        attached = bool(fg_tid and fg_tid != cur_tid and user32.AttachThreadInput(cur_tid, fg_tid, True))
        user32.SetForegroundWindow(hwnd)
        cmd = user32.TrackPopupMenu(hmenu, TPM_RETURNCMD | TPM_RIGHTBUTTON, pt.x, pt.y, 0, hwnd, None)
        user32.PostMessageW(hwnd, WM_NULL, 0, 0)
        if attached:
            user32.AttachThreadInput(cur_tid, fg_tid, False)

        user32.DestroyMenu(h_pan_menu)
        user32.DestroyMenu(h_edge_x_menu)
        user32.DestroyMenu(h_edge_y_menu)
        user32.DestroyMenu(hmenu)

        nonlocal selector_proc
        if cmd == ID_MENU_TOGGLE_ENABLED:
            toggle_enabled(hwnd)
        elif cmd == ID_MENU_TOGGLE_STRAIGHT_MODE:
            cfg.toggle_bool("Zoom", "straight_zoom_mode", "straight_zoom_mode")
        elif cmd == ID_MENU_SELECT_APP:
            if selector_proc is None or selector_proc.poll() is not None:
                selector_proc = subprocess.Popen(
                    [sys.executable, os.path.abspath(__file__), "--app-selector"],
                    creationflags=0x08000000,  # CREATE_NO_WINDOW
                )
        elif cmd == ID_MENU_SPEED_SLIDERS:
            open_sliders_async()
        elif cmd == ID_MENU_TOGGLE_STARTUP:
            set_startup_enabled(not is_startup_enabled())
        elif cmd == ID_MENU_GLOBAL_MODE:
            cfg.toggle_global_mode()
        elif cmd == ID_MENU_EXCLUDE_TASKBAR:
            cfg.toggle_bool("Zoom", "exclude_taskbar_mode", "exclude_taskbar_mode")
        elif cmd == ID_MENU_TOGGLE_CURSOR_PAN:
            cfg.toggle_bool("Zoom", "cursor_pan_enabled", "cursor_pan_enabled")
        elif cmd == ID_MENU_TOGGLE_FOCUS_RESET:
            cfg.toggle_bool("Zoom", "reset_on_focus_lost", "reset_on_focus_lost")
        elif cmd == ID_MENU_TOGGLE_ESC_RESET:
            cfg.toggle_bool("Hotkeys", "esc_to_reset", "esc_to_reset")
        elif ID_PAN_BASE <= cmd < ID_PAN_BASE + len(PAN_SPEED_PRESETS):
            val = PAN_SPEED_PRESETS[cmd - ID_PAN_BASE]
            cfg.set_value("Zoom", "pan_speed_scale", f"{val:.2f}", "pan_speed_scale", val)
        elif ID_EDGE_X_BASE <= cmd < ID_EDGE_X_BASE + len(EDGE_SPEED_PRESETS):
            val = EDGE_SPEED_PRESETS[cmd - ID_EDGE_X_BASE]
            cfg.set_value("EdgePan", "edge_pan_speed_x_scale", f"{val:.2f}", "edge_pan_speed_x_scale", val)
        elif ID_EDGE_Y_BASE <= cmd < ID_EDGE_Y_BASE + len(EDGE_SPEED_PRESETS):
            val = EDGE_SPEED_PRESETS[cmd - ID_EDGE_Y_BASE]
            cfg.set_value("EdgePan", "edge_pan_speed_y_scale", f"{val:.2f}", "edge_pan_speed_y_scale", val)
        elif cmd == ID_MENU_OPEN_APPS:
            os.startfile(APPS_FILE)
        elif cmd == ID_MENU_OPEN_CONFIG:
            os.startfile(CONFIG_FILE)
        elif cmd == ID_MENU_RESET_ZOOM:
            engine.reset()
        elif cmd == ID_MENU_EXIT:
            user32.PostMessageW(hwnd, WM_DESTROY, 0, 0)

    @WNDPROC
    def wnd_proc(hwnd, msg, wparam, lparam):
        if msg == WM_INPUT:
            touchpad.process(lparam)
            return 0
        if not engine_mode and wm_taskbar_created and msg == wm_taskbar_created:
            ensure_tray_icon(hwnd, force_readd=True)
            return 0
        if not engine_mode and msg == WM_DISPLAYCHANGE:
            ensure_tray_icon(hwnd, force_readd=False)
            return 0
        if not engine_mode and msg == WM_TIMER:
            if wparam == ID_TIMER_TRAY_RETRY or wparam == ID_TIMER_TRAY_WATCHDOG:
                ensure_tray_icon(hwnd, force_readd=False)
            return 0
        if not engine_mode and msg == WM_TRAYICON:
            evt = lparam & 0xFFFF
            if evt == WM_RBUTTONUP:
                toggle_enabled(hwnd)
            elif evt == WM_LBUTTONUP:
                show_tray_menu(hwnd)
            elif evt == WM_LBUTTONDBLCLK:
                open_native_ui_or_sliders("overview")
            return 0
        if msg == WM_OPEN_MENU:
            if engine_mode:
                push_ui_event("open_menu")
            else:
                show_tray_menu(hwnd)
            return 0
        if msg == WM_OPEN_SLIDERS:
            if engine_mode:
                push_ui_event("open_speed")
            else:
                open_native_ui_or_sliders("speed")
            return 0
        if msg == WM_DESTROY:
            user32.PostQuitMessage(0)
            return 0
        return user32.DefWindowProcW(hwnd, msg, wparam, lparam)

    @HOOKPROC
    def kbd_hook_proc(n_code, wparam, lparam):
        if n_code >= 0 and wparam in (WM_KEYDOWN, WM_SYSKEYDOWN):
            kb = ctypes.cast(lparam, ctypes.POINTER(KBDLLHOOKSTRUCT)).contents
            if kb.vkCode == VK_ESCAPE and cfg.get("esc_to_reset") and engine.is_zoomed():
                engine.reset()
                return 1
            if kb.vkCode == VK_0 and cfg.get("alt_zero_to_reset") and (user32.GetAsyncKeyState(VK_MENU) & 0x8000):
                engine.reset()
                return 1
            if (user32.GetAsyncKeyState(VK_CONTROL) & 0x8000) and (user32.GetAsyncKeyState(VK_MENU) & 0x8000):
                if kb.vkCode == VK_Z:
                    user32.PostMessageW(hwnd, WM_OPEN_SLIDERS, 0, 0)
                    return 1
                if kb.vkCode == VK_M:
                    user32.PostMessageW(hwnd, WM_OPEN_MENU, 0, 0)
                    return 1
        return user32.CallNextHookEx(None, n_code, wparam, lparam)

    h_inst = kernel32.GetModuleHandleW(None)
    wc = WNDCLASSW()
    wc.lpfnWndProc = wnd_proc
    wc.hInstance = h_inst
    wc.lpszClassName = "SmoothZoomTrayWindow"
    user32.RegisterClassW(ctypes.byref(wc))

    hwnd = user32.CreateWindowExW(0, wc.lpszClassName, "SmoothZoom", 0, 0, 0, 0, 0, None, None, h_inst, None)
    hwnd_box[0] = hwnd

    raw_reg = touchpad.register(hwnd)
    print(f"RawTouchpadReg={raw_reg}", flush=True)

    if not engine_mode:
        if wm_taskbar_created:
            user32.ChangeWindowMessageFilterEx(hwnd, wm_taskbar_created, MSGFLT_ALLOW, None)
        ok_tray = ensure_tray_icon(hwnd, force_readd=False)
        # Periodic watchdog keeps tray icon alive even after Explorer crashes/restarts/DPI changes
        user32.SetTimer(hwnd, ID_TIMER_TRAY_WATCHDOG, 3000, None)
        print(f"TrayAdded={ok_tray}, Foreground={get_foreground_process_name()}", flush=True)
    else:
        print(f"EngineMode=True, Foreground={get_foreground_process_name()}", flush=True)

    start_ipc_server()
    if parent_pid:
        threading.Thread(target=watch_parent_pid, daemon=True).start()

    kbd_hook = user32.SetWindowsHookExW(WH_KEYBOARD_LL, kbd_hook_proc, None, 0)
    print(f"KbdHook={bool(kbd_hook)}", flush=True)

    msg = wintypes.MSG()
    try:
        while user32.GetMessageW(ctypes.byref(msg), None, 0, 0) > 0:
            user32.TranslateMessage(ctypes.byref(msg))
            user32.DispatchMessageW(ctypes.byref(msg))
    finally:
        ipc_running = False
        if ipc_server_sock:
            try:
                ipc_server_sock.close()
            except Exception:
                pass
        if not engine_mode:
            user32.KillTimer(hwnd, ID_TIMER_TRAY_RETRY)
            user32.KillTimer(hwnd, ID_TIMER_TRAY_WATCHDOG)
            if tray_added:
                shell32.Shell_NotifyIconW(NIM_DELETE, ctypes.byref(nid))
            if icon_on:
                user32.DestroyIcon(icon_on)
            if icon_off:
                user32.DestroyIcon(icon_off)
        if kbd_hook:
            user32.UnhookWindowsHookEx(kbd_hook)
        if h_mutex:
            kernel32.CloseHandle(h_mutex)
        engine.stop()


if __name__ == "__main__":
    if "--app-selector" in sys.argv:
        open_app_selector(AppListManager())
    else:
        main()
