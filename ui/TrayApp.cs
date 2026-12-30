using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

namespace SmoothZoom
{
    internal class ModernMenuColorTable : ProfessionalColorTable
    {
        private readonly bool _dark;
        public ModernMenuColorTable(bool dark) { _dark = dark; }

        public override Color MenuBorder { get { return _dark ? Color.FromArgb(62, 66, 78) : Color.FromArgb(215, 220, 228); } }
        public override Color ToolStripDropDownBackground { get { return _dark ? Color.FromArgb(36, 39, 48) : Color.FromArgb(250, 251, 253); } }
        public override Color ImageMarginGradientBegin { get { return ToolStripDropDownBackground; } }
        public override Color ImageMarginGradientMiddle { get { return ToolStripDropDownBackground; } }
        public override Color ImageMarginGradientEnd { get { return ToolStripDropDownBackground; } }
        public override Color MenuItemSelected { get { return _dark ? Color.FromArgb(48, 86, 128) : Color.FromArgb(220, 236, 255); } }
        public override Color MenuItemBorder { get { return Color.Transparent; } }
        public override Color SeparatorDark { get { return _dark ? Color.FromArgb(58, 62, 74) : Color.FromArgb(224, 228, 234); } }
        public override Color SeparatorLight { get { return Color.Transparent; } }
        public override Color CheckBackground { get { return _dark ? Color.FromArgb(38, 100, 168) : Color.FromArgb(210, 230, 255); } }
        public override Color CheckSelectedBackground { get { return CheckBackground; } }
        public override Color CheckPressedBackground { get { return CheckBackground; } }
    }

    internal class ModernMenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly bool _dark;
        public ModernMenuRenderer(bool dark) : base(new ModernMenuColorTable(dark))
        {
            _dark = dark;
            RoundedEdges = true;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (!e.Item.Enabled)
                e.TextColor = _dark ? Color.FromArgb(128, 134, 146) : Color.FromArgb(148, 154, 166);
            else
                e.TextColor = _dark ? Color.FromArgb(242, 245, 249) : Color.FromArgb(20, 26, 36);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            var rect = new Rectangle(4, 2, e.Item.Width - 8, e.Item.Height - 4);
            using (var brush = new SolidBrush(ColorTable.MenuItemSelected))
            using (var path = CreateRoundedRect(rect, 5))
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.FillPath(brush, path);
            }
        }

        private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal class TrayWatchWindow : NativeWindow
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessageW(string lpString);

        [DllImport("user32.dll")]
        private static extern bool ChangeWindowMessageFilterEx(IntPtr hwnd, uint message, uint action, IntPtr changeFilter);

        private const uint MSGFLT_ALLOW = 1;
        private const int WM_DISPLAYCHANGE = 0x007E;
        private readonly uint _wmTaskbarCreated;
        private readonly Action _onShellChanged;

        public TrayWatchWindow(Action onShellChanged)
        {
            _onShellChanged = onShellChanged;
            _wmTaskbarCreated = RegisterWindowMessageW("TaskbarCreated");

            var cp = new CreateParams
            {
                Caption = "SmoothZoomTrayWatch",
                X = 0, Y = 0, Width = 0, Height = 0
            };
            CreateHandle(cp);

            if (_wmTaskbarCreated != 0)
            {
                try { ChangeWindowMessageFilterEx(Handle, _wmTaskbarCreated, MSGFLT_ALLOW, IntPtr.Zero); } catch { }
            }
        }

        protected override void WndProc(ref Message m)
        {
            if ((_wmTaskbarCreated != 0 && m.Msg == (int)_wmTaskbarCreated) || m.Msg == WM_DISPLAYCHANGE)
            {
                if (_onShellChanged != null) _onShellChanged();
            }
            base.WndProc(ref m);
        }
    }

    public class TrayApp : ApplicationContext
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowW(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hwnd);

        private readonly string _baseDir;
        private readonly string _exePath;
        private readonly SmoothZoomConfig _cfg;
        private readonly EngineClient _engine;
        private readonly NotifyIcon _notifyIcon;
        private readonly TrayWatchWindow _watchWindow;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _zoomInfoItem;
        private readonly ToolStripMenuItem _toggleItem;
        private readonly ToolStripMenuItem _straightItem;
        private readonly ToolStripMenuItem _globalItem;
        private readonly ToolStripMenuItem _excludeTaskbarItem;
        private readonly ToolStripMenuItem _cursorPanItem;
        private readonly ToolStripMenuItem _startupItem;

        private readonly Icon _iconOn;
        private readonly Icon _iconOff;
        private readonly Timer _singleClickTimer;
        private readonly Timer _statusTimer;
        private readonly Timer _trayWatchdog;
        private readonly Timer _ipcTimer;
        private readonly EventWaitHandle _showUiEvent;

        private MainWindow _mainWindow;
        private EngineStatus _lastStatus = new EngineStatus();
        private readonly SynchronizationContext _uiSync;
        private int _pollBusy;
        private bool _isExiting;
        private bool _lastTrayTaskbarOk = true;
        private int _pendingTab;
        private int _lastDoubleClickTick = int.MinValue;

        public TrayApp(bool openUiOnStart, int initialTab)
        {
            _uiSync = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            _baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            _exePath = Process.GetCurrentProcess().MainModule.FileName;
            _pendingTab = initialTab;

            _cfg = new SmoothZoomConfig(_baseDir);
            _engine = new EngineClient(_baseDir);
            _engine.EnsureRunning();

            _iconOn = LoadEmbeddedIcon("SmoothZoom.ico") ?? SystemIcons.Application;
            _iconOff = LoadEmbeddedIcon("SmoothZoomOff.ico") ?? SystemIcons.Application;

            _menu = new ContextMenuStrip { ShowImageMargin = true, Padding = new Padding(4) };
            ApplyMenuTheme();

            var openUiItem = new ToolStripMenuItem("Mở SmoothZoom (Control Center)...");
            openUiItem.Font = new Font(_menu.Font, System.Drawing.FontStyle.Bold);
            openUiItem.Click += delegate { OpenMainWindow(0); };
            _menu.Items.Add(openUiItem);

            _zoomInfoItem = new ToolStripMenuItem("Mức Zoom hiện tại: 100%") { Enabled = false };
            _menu.Items.Add(_zoomInfoItem);

            _menu.Items.Add(new ToolStripSeparator());

            _toggleItem = new ToolStripMenuItem("Bật SmoothZoom");
            _toggleItem.Click += delegate { _engine.ToggleEnabled(); PollEngineNow(); };
            _menu.Items.Add(_toggleItem);

            _straightItem = new ToolStripMenuItem("Chế độ Zoom Thẳng");
            _straightItem.Click += delegate { ToggleCfg("Zoom", "straight_zoom_mode", true); };
            _menu.Items.Add(_straightItem);

            _globalItem = new ToolStripMenuItem("Zoom toàn Windows & Desktop");
            _globalItem.Click += delegate { ToggleCfg("Zoom", "global_zoom_mode", false); };
            _menu.Items.Add(_globalItem);

            _excludeTaskbarItem = new ToolStripMenuItem("Zoom trong App (không tính Taskbar)");
            _excludeTaskbarItem.Click += delegate { ToggleCfg("Zoom", "exclude_taskbar_mode", false); };
            _menu.Items.Add(_excludeTaskbarItem);

            _cursorPanItem = new ToolStripMenuItem("Tự động rê theo chuột (Cursor Pan)");
            _cursorPanItem.Click += delegate { ToggleCfg("Zoom", "cursor_pan_enabled", false); };
            _menu.Items.Add(_cursorPanItem);

            _startupItem = new ToolStripMenuItem("Khởi động cùng Windows (Admin)");
            _startupItem.Click += delegate
            {
                bool cur = SmoothZoomConfig.IsStartupEnabled();
                SmoothZoomConfig.SetStartupEnabled(!cur, _exePath);
            };
            _menu.Items.Add(_startupItem);

            _menu.Items.Add(new ToolStripSeparator());

            var speedItem = new ToolStripMenuItem("Tốc độ & Vùng mép (Ctrl+Alt+Z)...");
            speedItem.Click += delegate { OpenMainWindow(1); };
            _menu.Items.Add(speedItem);

            var appsItem = new ToolStripMenuItem("Chọn App / Cửa sổ đang mở...");
            appsItem.Click += delegate { OpenMainWindow(2); };
            _menu.Items.Add(appsItem);

            var resetItem = new ToolStripMenuItem("Reset Zoom (1.0x)");
            resetItem.Click += delegate { _engine.ResetZoom(); };
            _menu.Items.Add(resetItem);

            _menu.Items.Add(new ToolStripSeparator());

            var restartItem = new ToolStripMenuItem("Khởi động lại Engine");
            restartItem.Click += delegate { _engine.RestartEngine(); };
            _menu.Items.Add(restartItem);

            var exitItem = new ToolStripMenuItem("Thoát SmoothZoom");
            exitItem.Click += delegate { ExitApp(); };
            _menu.Items.Add(exitItem);

            _menu.Opening += delegate
            {
                ApplyMenuTheme();
                RefreshMenuChecks();
            };

            _notifyIcon = new NotifyIcon
            {
                Icon = _iconOn,
                Text = "SmoothZoom v" + MainWindow.AppVersion + " [BẬT] (Nhấp đúp: UI)",
                ContextMenuStrip = _menu,
                Visible = true
            };

            // Distinguish single left-click (toggle ON/OFF) from double-click (open modern Windows 11 UI)
            // Use full DoubleClickTime + buffer and guard against trailing MouseClick after MouseDoubleClick
            // so double-clicking to open the UI never accidentally toggles SmoothZoom off.
            int doubleClickGuardMs = Math.Max(SystemInformation.DoubleClickTime, 500);
            _singleClickTimer = new Timer();
            _singleClickTimer.Interval = Math.Max(300, Math.Min(doubleClickGuardMs + 50, 600));
            _singleClickTimer.Tick += delegate
            {
                _singleClickTimer.Stop();
                if (unchecked(Environment.TickCount - _lastDoubleClickTick) < doubleClickGuardMs)
                    return;
                _engine.ToggleEnabled();
                PollEngineNow();
            };

            _notifyIcon.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (unchecked(Environment.TickCount - _lastDoubleClickTick) < doubleClickGuardMs)
                        return;
                    _singleClickTimer.Stop();
                    _singleClickTimer.Start();
                }
            };
            _notifyIcon.MouseDoubleClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    _singleClickTimer.Stop();
                    _lastDoubleClickTick = Environment.TickCount;
                    OpenMainWindow(0);
                }
            };

            // Explicit TaskbarCreated + WM_DISPLAYCHANGE listener with UIPI allow-list
            _watchWindow = new TrayWatchWindow(delegate { RecreateTrayIcon("TaskbarCreated/DisplayChange"); });

            // Re-ensure tray icon on session unlock or resume from sleep
            SystemEvents.SessionSwitch += delegate(object s, SessionSwitchEventArgs e)
            {
                if (e.Reason == SessionSwitchReason.SessionUnlock || e.Reason == SessionSwitchReason.SessionLogon)
                    RecreateTrayIcon("SessionSwitch");
            };
            SystemEvents.PowerModeChanged += delegate(object s, PowerModeChangedEventArgs e)
            {
                if (e.Mode == PowerModes.Resume)
                    RecreateTrayIcon("PowerResume");
            };

            // Periodic tray health watchdog (handles logon race where Explorer wasn't ready yet)
            _trayWatchdog = new Timer { Interval = 3000 };
            _trayWatchdog.Tick += delegate
            {
                if (_isExiting) return;
                bool taskbarUp = FindWindowW("Shell_TrayWnd", null) != IntPtr.Zero;
                if (taskbarUp && !_lastTrayTaskbarOk)
                {
                    RecreateTrayIcon("Shell_TrayWnd appeared");
                }
                else if (taskbarUp && !_notifyIcon.Visible)
                {
                    _notifyIcon.Visible = true;
                }
                _lastTrayTaskbarOk = taskbarUp;
            };
            _trayWatchdog.Start();
            _lastTrayTaskbarOk = FindWindowW("Shell_TrayWnd", null) != IntPtr.Zero;

            // Cross-instance EventWaitHandle so running SmoothZoom.exe again opens the UI
            bool evtCreated;
            _showUiEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowUiEventName, out evtCreated);
            _ipcTimer = new Timer { Interval = 200 };
            _ipcTimer.Tick += delegate
            {
                if (_showUiEvent != null && _showUiEvent.WaitOne(0))
                {
                    OpenMainWindow(_pendingTab);
                    _pendingTab = 0;
                }
            };
            _ipcTimer.Start();

            // Live engine status polling (150ms for crisp Zoom% readout + hotkey events)
            _statusTimer = new Timer { Interval = 200 };
            _statusTimer.Tick += delegate { PollEngineNow(); };
            _statusTimer.Start();

            if (openUiOnStart)
            {
                var openOnce = new Timer { Interval = 180 };
                openOnce.Tick += delegate
                {
                    openOnce.Stop();
                    openOnce.Dispose();
                    OpenMainWindow(initialTab);
                };
                openOnce.Start();
            }

            Program.Log("TrayApp started v" + MainWindow.AppVersion + ", EnginePort=" + _engine.Port + ", TaskbarUp=" + _lastTrayTaskbarOk);
        }

        private void RecreateTrayIcon(string reason)
        {
            if (_isExiting) return;
            try
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Icon = _lastStatus.Enabled ? _iconOn : _iconOff;
                _notifyIcon.Visible = true;
                Program.Log("TrayIcon recreated: " + reason);
            }
            catch (Exception ex)
            {
                Program.Log("RecreateTrayIcon error: " + ex.Message);
            }
        }

        private void PollEngineNow()
        {
            if (_isExiting) return;
            if (Interlocked.CompareExchange(ref _pollBusy, 1, 0) != 0) return;

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (_isExiting) return;
                    _engine.EnsureRunning();
                    EngineStatus st = _engine.GetStatus();
                    _uiSync.Post(delegate { ApplyEngineStatus(st); }, null);
                }
                catch { }
                finally
                {
                    Interlocked.Exchange(ref _pollBusy, 0);
                }
            });
        }

        private void ApplyEngineStatus(EngineStatus st)
        {
            if (_isExiting) return;
            _lastStatus = st;

            if (st.Connected)
            {
                Icon targetIcon = st.Enabled ? _iconOn : _iconOff;
                if (_notifyIcon.Icon != targetIcon) _notifyIcon.Icon = targetIcon;

                string tip = "SmoothZoom v" + MainWindow.AppVersion + (st.Enabled ? " [BẬT]" : " [TẮT]") +
                             " • " + st.ZoomPercent + "% (Nhấp đúp: UI)";
                if (tip.Length > 63) tip = tip.Substring(0, 63);
                if (_notifyIcon.Text != tip) _notifyIcon.Text = tip;

                foreach (string evt in st.PendingUi)
                {
                    if (evt == "open_speed") OpenMainWindow(1);
                    else if (evt == "open_menu") ShowContextMenuAtCursor();
                    else if (evt == "open_ui") OpenMainWindow(0);
                }
            }

            if (_mainWindow != null && _mainWindow.IsVisible)
            {
                _mainWindow.UpdateLiveStatus(st);
            }
        }

        private void ShowContextMenuAtCursor()
        {
            ApplyMenuTheme();
            RefreshMenuChecks();
            if (_watchWindow != null && _watchWindow.Handle != IntPtr.Zero)
                SetForegroundWindow(_watchWindow.Handle);
            _menu.Show(Cursor.Position);
        }

        private void ToggleCfg(string section, string key, bool fallback)
        {
            _cfg.Load();
            bool nv = !_cfg.GetBool(section, key, fallback);
            _cfg.SetBool(section, key, nv);
            _engine.Reload();
        }

        private void RefreshMenuChecks()
        {
            _cfg.Load();
            _zoomInfoItem.Text = "Mức Zoom hiện tại: " + _lastStatus.ZoomPercent + "%" + (_lastStatus.Connected ? "" : " (đang kết nối...)");
            _toggleItem.Checked = _lastStatus.Enabled;
            _straightItem.Checked = _cfg.GetBool("Zoom", "straight_zoom_mode", true);
            _globalItem.Checked = _cfg.GetBool("Zoom", "global_zoom_mode", false);
            _excludeTaskbarItem.Checked = _cfg.GetBool("Zoom", "exclude_taskbar_mode", false);
            _cursorPanItem.Checked = _cfg.GetBool("Zoom", "cursor_pan_enabled", false);
            _startupItem.Checked = SmoothZoomConfig.IsStartupEnabled();
        }

        private void ApplyMenuTheme()
        {
            bool dark = ModernTheme.SystemPrefersDark();
            _menu.Renderer = new ModernMenuRenderer(dark);
            _menu.BackColor = dark ? Color.FromArgb(36, 39, 48) : Color.FromArgb(250, 251, 253);
            _menu.ForeColor = dark ? Color.FromArgb(242, 245, 249) : Color.FromArgb(20, 26, 36);
        }

        private void OpenMainWindow(int tab)
        {
            try
            {
                if (_mainWindow == null)
                {
                    _mainWindow = new MainWindow(_cfg, _engine, _exePath, delegate { PollEngineNow(); });
                    System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(_mainWindow);
                }
                _mainWindow.ShowAndFocus(tab);
                _mainWindow.UpdateLiveStatus(_lastStatus);
            }
            catch (Exception ex)
            {
                Program.Log("OpenMainWindow error: " + ex);
            }
        }

        private static Icon LoadEmbeddedIcon(string resourceName)
        {
            try
            {
                using (Stream s = typeof(TrayApp).Assembly.GetManifestResourceStream(resourceName))
                {
                    if (s != null)
                    {
                        var sz = SystemInformation.SmallIconSize;
                        using (var baseIcon = new Icon(s, sz))
                        {
                            return (Icon)baseIcon.Clone();
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private void ExitApp()
        {
            if (_isExiting) return;
            _isExiting = true;
            _singleClickTimer.Stop();
            _statusTimer.Stop();
            _trayWatchdog.Stop();
            _ipcTimer.Stop();

            if (_mainWindow != null)
            {
                _mainWindow.AllowClose();
                try { _mainWindow.Close(); } catch { }
            }
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            if (_watchWindow != null) _watchWindow.DestroyHandle();
            _engine.Dispose();
            ExitThread();
        }
    }
}
