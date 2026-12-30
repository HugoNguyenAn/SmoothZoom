using System.Runtime.InteropServices;

namespace SmoothZoom;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();

        using var mutex = new Mutex(true, "SmoothZoom_SingleInstance_Mutex", out bool createdNew);
        if (!createdNew)
        {
            return;
        }

        using var app = new SmoothZoomApp();
        Application.Run();
    }
}

internal sealed class SmoothZoomApp : NativeWindow, IDisposable
{
    private readonly ZoomEngine _zoomEngine;
    private readonly TouchpadReader _touchpad;
    private readonly NotifyIcon _trayIcon;
    private IntPtr _mouseHook = IntPtr.Zero;
    private NativeMethods.LowLevelMouseProc? _mouseProc;
    private bool _altScrollEnabled = true;

    public SmoothZoomApp()
    {
        CreateHandle(new CreateParams());

        _zoomEngine = new ZoomEngine();
        _touchpad = new TouchpadReader();
        _touchpad.OnPinchScale += scale => _zoomEngine.ApplyScale(scale);
        _touchpad.Register(Handle);

        _mouseProc = MouseHookCallback;
        _mouseHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, _mouseProc, IntPtr.Zero, 0);

        var menu = new ContextMenuStrip();
        var resetItem = new ToolStripMenuItem("Reset Zoom (1.0x)", null, (_, _) => _zoomEngine.ResetZoom());
        var pinchItem = new ToolStripMenuItem("Touchpad Pinch-to-Zoom") { Checked = true, CheckOnClick = true };
        pinchItem.CheckedChanged += (_, _) => _touchpad.Enabled = pinchItem.Checked;

        var altScrollItem = new ToolStripMenuItem("Alt + Scroll Zoom") { Checked = true, CheckOnClick = true };
        altScrollItem.CheckedChanged += (_, _) => _altScrollEnabled = altScrollItem.Checked;

        var exitItem = new ToolStripMenuItem("Exit", null, (_, _) =>
        {
            Dispose();
            Application.Exit();
        });

        menu.Items.Add(resetItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(pinchItem);
        menu.Items.Add(altScrollItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        _trayIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "SmoothZoom - Pinch anywhere to zoom",
            ContextMenuStrip = menu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => _zoomEngine.ResetZoom();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_INPUT)
        {
            _touchpad.ProcessRawInput(m.LParam);
        }
        base.WndProc(ref m);
    }

    private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && _altScrollEnabled && wParam == (IntPtr)NativeMethods.WM_MOUSEWHEEL)
        {
            bool altDown = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_MENU) & 0x8000) != 0;
            if (altDown)
            {
                var hookStruct = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
                short delta = (short)((hookStruct.mouseData >> 16) & 0xFFFF);
                double steps = delta / 120.0;
                double scale = Math.Pow(1.15, steps);
                _zoomEngine.ApplyScale(scale);
                return (IntPtr)1; // Swallow Alt+Scroll so it doesn't scroll the underlying window
            }
        }
        return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_mouseHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_mouseHook);
            _mouseHook = IntPtr.Zero;
        }
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _touchpad.Dispose();
        _zoomEngine.Dispose();
        DestroyHandle();
    }
}
