import ctypes
import ctypes.wintypes as wintypes
import os
import threading
import time

try:
    ctypes.windll.user32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))
except Exception:
    pass

user32 = ctypes.windll.user32
kernel32 = ctypes.windll.kernel32

WH_MOUSE_LL = 14
WH_KEYBOARD_LL = 13
WM_MOUSEWHEEL = 0x020A
WM_KEYDOWN = 0x0100
WM_SYSKEYDOWN = 0x0104

VK_CONTROL = 0x11
VK_MENU = 0x12
VK_A = 0x41

INPUT_KEYBOARD = 1
KEYEVENTF_KEYUP = 0x0002
PROCESS_QUERY_LIMITED_INFORMATION = 0x1000

BASE_DIR = os.path.dirname(os.path.abspath(__file__))
APPS_FILE = os.path.join(BASE_DIR, "apps.txt")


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


class KEYBDINPUT(ctypes.Structure):
    _fields_ = [
        ("wVk", wintypes.WORD),
        ("wScan", wintypes.WORD),
        ("dwFlags", wintypes.DWORD),
        ("time", wintypes.DWORD),
        ("dwExtraInfo", ctypes.POINTER(ctypes.c_ulong)),
    ]


class _INPUT_UNION(ctypes.Union):
    _fields_ = [("ki", KEYBDINPUT), ("padding", ctypes.c_ubyte * 24)]


class INPUT(ctypes.Structure):
    _fields_ = [("type", wintypes.DWORD), ("u", _INPUT_UNION)]


user32.CallNextHookEx.argtypes = [wintypes.HHOOK, ctypes.c_int, wintypes.WPARAM, wintypes.LPARAM]
user32.CallNextHookEx.restype = ctypes.c_longlong
user32.SendInput.argtypes = [wintypes.UINT, ctypes.POINTER(INPUT), ctypes.c_int]
user32.SendInput.restype = wintypes.UINT


def send_alt(down: bool):
    inp = INPUT()
    inp.type = INPUT_KEYBOARD
    inp.u.ki.wVk = VK_MENU
    inp.u.ki.wScan = 0x38
    inp.u.ki.dwFlags = 0 if down else KEYEVENTF_KEYUP
    user32.SendInput(1, ctypes.byref(inp), ctypes.sizeof(INPUT))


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

    def contains(self, proc_name: str) -> bool:
        self.reload()
        with self._lock:
            return proc_name in self._apps

    def toggle_app(self, proc_name: str) -> bool:
        if not proc_name:
            return False
        self.reload()
        with self._lock:
            if proc_name in self._apps:
                self._apps.remove(proc_name)
                added = False
            else:
                self._apps.add(proc_name)
                added = True
            lines = ["# Danh sach app bat pinch 2 ngon khong can Alt\n"]
            for a in sorted(self._apps):
                lines.append(f"{a}\n")
            with open(APPS_FILE, "w", encoding="utf-8") as f:
                f.writelines(lines)
            self._mtime = os.path.getmtime(APPS_FILE)
        return added


def main():
    app_mgr = AppListManager()
    alt_held = False
    last_pinch_time = 0.0
    state_lock = threading.Lock()

    def release_watcher():
        nonlocal alt_held
        while True:
            time.sleep(0.05)
            with state_lock:
                if alt_held and (time.perf_counter() - last_pinch_time > 0.30):
                    send_alt(False)
                    alt_held = False

    threading.Thread(target=release_watcher, daemon=True).start()

    @ctypes.WINFUNCTYPE(ctypes.c_longlong, ctypes.c_int, wintypes.WPARAM, wintypes.LPARAM)
    def mouse_hook_proc(n_code, wparam, lparam):
        nonlocal alt_held, last_pinch_time
        if n_code >= 0 and wparam == WM_MOUSEWHEEL:
            ctrl_down = bool(user32.GetAsyncKeyState(VK_CONTROL) & 0x8000)
            if ctrl_down:
                proc = get_foreground_process_name()
                if app_mgr.contains(proc):
                    with state_lock:
                        last_pinch_time = time.perf_counter()
                        if not alt_held:
                            send_alt(True)
                            alt_held = True
        return user32.CallNextHookEx(None, n_code, wparam, lparam)

    @ctypes.WINFUNCTYPE(ctypes.c_longlong, ctypes.c_int, wintypes.WPARAM, wintypes.LPARAM)
    def kbd_hook_proc(n_code, wparam, lparam):
        if n_code >= 0 and wparam in (WM_KEYDOWN, WM_SYSKEYDOWN):
            kb = ctypes.cast(lparam, ctypes.POINTER(KBDLLHOOKSTRUCT)).contents
            if kb.vkCode == VK_A:
                ctrl = bool(user32.GetAsyncKeyState(VK_CONTROL) & 0x8000)
                alt = bool(user32.GetAsyncKeyState(VK_MENU) & 0x8000)
                if ctrl and alt:
                    proc = get_foreground_process_name()
                    if proc:
                        added = app_mgr.toggle_app(proc)
                        msg = f"Đã {'THÊM' if added else 'XÓA'} '{proc}' vào danh sách Pinch không cần Alt."
                        threading.Thread(
                            target=lambda: user32.MessageBoxW(None, msg, "FluidZoom Per-App", 0x40 | 0x40000),
                            daemon=True,
                        ).start()
                        return 1
        return user32.CallNextHookEx(None, n_code, wparam, lparam)

    m_hook = user32.SetWindowsHookExW(WH_MOUSE_LL, mouse_hook_proc, None, 0)
    k_hook = user32.SetWindowsHookExW(WH_KEYBOARD_LL, kbd_hook_proc, None, 0)

    print("FluidZoom Per-App Bridge running!")
    msg = wintypes.MSG()
    try:
        while user32.GetMessageW(ctypes.byref(msg), None, 0, 0) > 0:
            user32.TranslateMessage(ctypes.byref(msg))
            user32.DispatchMessageW(ctypes.byref(msg))
    finally:
        if alt_held:
            send_alt(False)
        if m_hook:
            user32.UnhookWindowsHookEx(m_hook)
        if k_hook:
            user32.UnhookWindowsHookEx(k_hook)


if __name__ == "__main__":
    main()
