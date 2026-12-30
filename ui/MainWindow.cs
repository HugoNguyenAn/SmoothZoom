using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SmoothZoom
{
    public class MainWindow : Window
    {
        public const string AppVersion = "2.1.0";

        private readonly SmoothZoomConfig _cfg;
        private readonly EngineClient _engine;
        private readonly Action _onStateChanged;
        private readonly string _exePath;

        private bool _isDark;
        private bool _micaApplied;
        private ThemePalette _palette;

        private Border _rootBorder;
        private readonly List<Button> _navButtons = new List<Button>();
        private readonly List<FrameworkElement> _pages = new List<FrameworkElement>();
        private int _activeTab;

        private TextBlock _pageTitleText;
        private TextBlock _pageSubtitleText;
        private Button _btnTheme;
        private TextBlock _liveZoomBadge;
        private Border _liveZoomPill;
        private TextBlock _statusDotText;
        private Ellipse _statusDot;

        // Overview controls
        private CheckBox _chkEnabled;
        private TextBlock _heroStateTitle;
        private TextBlock _heroStateSub;
        private TextBlock _heroZoomText;
        private CheckBox _chkStraight;
        private CheckBox _chkGlobal;
        private CheckBox _chkExcludeTaskbar;
        private CheckBox _chkCursorPan;
        private CheckBox _chkResetFocus;
        private CheckBox _chkEscReset;
        private CheckBox _chkAltZeroReset;
        private CheckBox _chkStartup;

        // Speed & Edge controls
        private readonly List<Action> _speedReloaders = new List<Action>();
        private readonly List<Action> _speedResets = new List<Action>();
        private readonly List<Action> _advReloaders = new List<Action>();

        // Apps tab controls
        private TextBox _txtSearch;
        private CheckBox _chkOnlyOpen;
        private TextBox _txtManualExe;
        private StackPanel _appsListPanel;
        private ScrollViewer _appsScroll;
        private TextBlock _appsSummaryText;
        private TextBlock _appsSavedHint;
        private HashSet<string> _selectedApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> _manualApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, OpenAppInfo> _openApps = new Dictionary<string, OpenAppInfo>(StringComparer.OrdinalIgnoreCase);
        private string _lastAppsSignature = "";
        private DispatcherTimer _appsRefreshTimer;
        private bool _suppressChecks;

        // Screen picker state
        private bool _pickerActive;
        private IntPtr _mouseHook;
        private WindowInspector.LowLevelMouseProc _mouseHookProc;
        private Window _pickerBanner;
        private TextBlock _pickerBannerText;
        private DispatcherTimer _pickerHoverTimer;
        private Button _btnPicker;

        private bool _allowRealClose;

        private static readonly string[] PageTitles = new[]
        {
            "Tổng quan",
            "Tốc độ & Vùng mép",
            "Danh sách App",
            "Nâng cao & Hệ thống"
        };

        private static readonly string[] PageSubtitles = new[]
        {
            "Trạng thái phóng to, chế độ hoạt động và phím tắt nhanh",
            "Tinh chỉnh tốc độ rê chuột, vùng trượt mép và độ nhạy Pinch",
            "Tự động phát hiện cửa sổ đang mở — bấm vào dòng hoặc chấm trực tiếp trên màn hình",
            "Ngưỡng nhận diện touchpad, bộ lọc One-Euro và quản lý tiến trình Engine"
        };

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out WindowInspector.POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        private const int WH_MOUSE_LL = 14;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_RBUTTONDOWN = 0x0204;
        private const int VK_ESCAPE = 0x1B;

        public MainWindow(SmoothZoomConfig cfg, EngineClient engine, string exePath, Action onStateChanged)
        {
            _cfg = cfg;
            _engine = engine;
            _exePath = exePath;
            _onStateChanged = onStateChanged;

            _isDark = ModernTheme.SystemPrefersDark();
            Title = "SmoothZoom v" + AppVersion + " — Control Center";
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            FontSize = 13;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

            try
            {
                using (var s = typeof(MainWindow).Assembly.GetManifestResourceStream("SmoothZoom.ico"))
                {
                    if (s != null) Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                }
            }
            catch { }

            // Responsive initial sizing from Monitor WorkArea (zero hardcoded screen-breaking pixels)
            Rect wa = SystemParameters.WorkArea;
            Width = Math.Max(Math.Min(wa.Width * 0.72, 980), Math.Min(wa.Width * 0.92, 740));
            Height = Math.Max(Math.Min(wa.Height * 0.78, 700), Math.Min(wa.Height * 0.90, 520));
            MinWidth = Math.Min(wa.Width * 0.88, 680);
            MinHeight = Math.Min(wa.Height * 0.82, 460);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            _palette = ModernTheme.CreatePalette(_isDark, false);
            ModernTheme.ApplyResources(Resources, _palette);
            SetResourceReference(BackgroundProperty, "BgWindow");

            BuildUi();
            ReloadAllFromDisk();
            RefreshAppsList(true);
            SwitchTab(0);

            _appsRefreshTimer = new DispatcherTimer();
            _appsRefreshTimer.Interval = TimeSpan.FromMilliseconds(1200);
            _appsRefreshTimer.Tick += delegate
            {
                if (IsVisible && _activeTab == 2 && !_pickerActive)
                {
                    RefreshAppsList(false);
                }
            };
            _appsRefreshTimer.Start();

            SourceInitialized += delegate
            {
                _micaApplied = ModernTheme.ApplyDwmBackdrop(this, _isDark, true);
                ApplyThemePalette();
            };

            Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                StopScreenPicker();
                if (!_allowRealClose)
                {
                    e.Cancel = true;
                    Hide();
                }
            };

            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    if (_pickerActive)
                    {
                        StopScreenPicker();
                        e.Handled = true;
                    }
                    else
                    {
                        Hide();
                        e.Handled = true;
                    }
                }
                else if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control && _activeTab == 2)
                {
                    if (_txtSearch != null)
                    {
                        _txtSearch.Focus();
                        _txtSearch.SelectAll();
                        e.Handled = true;
                    }
                }
            };
        }

        public void AllowClose()
        {
            _allowRealClose = true;
            StopScreenPicker();
            if (_appsRefreshTimer != null) _appsRefreshTimer.Stop();
        }

        public void ShowAndFocus(int tabIndex)
        {
            if (tabIndex >= 0 && tabIndex < _pages.Count) SwitchTab(tabIndex);
            ReloadAllFromDisk();
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
        }

        public void UpdateLiveStatus(EngineStatus st)
        {
            if (_heroZoomText == null) return;
            string zText = st.ZoomPercent + "%";
            _heroZoomText.Text = zText;
            _liveZoomBadge.Text = "Zoom " + zText;

            if (st.IsZoomed)
            {
                _liveZoomPill.SetResourceReference(Border.BackgroundProperty, "BgAccentSoft");
                _liveZoomBadge.SetResourceReference(TextBlock.ForegroundProperty, "BgAccent");
            }
            else
            {
                _liveZoomPill.SetResourceReference(Border.BackgroundProperty, "BgCardAlt");
                _liveZoomBadge.SetResourceReference(TextBlock.ForegroundProperty, "FgSecondary");
            }

            if (!st.Connected)
            {
                _statusDot.SetResourceReference(Shape.FillProperty, "FgWarning");
                _statusDotText.Text = "Đang kết nối Engine...";
            }
            else
            {
                _statusDot.SetResourceReference(Shape.FillProperty, st.Enabled ? "FgSuccess" : "FgMuted");
                _statusDotText.Text = st.Enabled
                    ? "Engine PID " + st.Pid + " • Đang hoạt động"
                    : "Engine PID " + st.Pid + " • Đang tạm tắt";
            }

            _suppressChecks = true;
            try
            {
                if (_chkEnabled != null) _chkEnabled.IsChecked = st.Enabled;
            }
            finally { _suppressChecks = false; }

            if (_heroStateTitle != null)
            {
                _heroStateTitle.Text = st.Enabled ? "SmoothZoom đang BẬT" : "SmoothZoom đang TẠM TẮT";
                _heroStateSub.Text = st.Enabled
                    ? "Chụm 2 ngón tay trên Touchpad để phóng to siêu mượt"
                    : "Bật lại công tắc hoặc nhấp đơn icon khay để tiếp tục dùng";
            }
        }

        private void ApplyThemePalette()
        {
            _palette = ModernTheme.CreatePalette(_isDark, _micaApplied);
            ModernTheme.ApplyResources(Resources, _palette);
            if (_micaApplied)
            {
                Background = Brushes.Transparent;
                if (_rootBorder != null) _rootBorder.SetResourceReference(Border.BackgroundProperty, "BgWindow");
            }
            else
            {
                SetResourceReference(BackgroundProperty, "BgWindow");
                if (_rootBorder != null) _rootBorder.Background = Brushes.Transparent;
            }
            ModernTheme.ApplyDwmBackdrop(this, _isDark, _micaApplied);
            if (_btnTheme != null) _btnTheme.Content = _isDark ? "☀  Sáng" : "🌙  Tối";
            UpdateNavStyles();
        }

        private void BuildUi()
        {
            _rootBorder = new Border { Background = Brushes.Transparent };
            var mainGrid = new Grid();
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(225) });
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // --- Left Sidebar ---
            var sidebar = new Border { BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(16, 18, 16, 16) };
            sidebar.SetResourceReference(Border.BackgroundProperty, "BgSidebar");
            sidebar.SetResourceReference(Border.BorderBrushProperty, "BrBorder");

            var sideDock = new DockPanel();

            // Brand header
            var brandRow = new DockPanel { Margin = new Thickness(2, 0, 2, 18) };
            var brandIcon = new Image { Width = 34, Height = 34, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            try
            {
                using (var s = typeof(MainWindow).Assembly.GetManifestResourceStream("SmoothZoom.ico"))
                {
                    if (s != null) brandIcon.Source = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                }
            }
            catch { }
            DockPanel.SetDock(brandIcon, Dock.Left);
            brandRow.Children.Add(brandIcon);

            var brandTexts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var brandTitle = new TextBlock { Text = "SmoothZoom", FontSize = 16, FontWeight = FontWeights.Bold };
            brandTitle.SetResourceReference(TextBlock.ForegroundProperty, "FgPrimary");
            var brandVer = new TextBlock { Text = "Windows 11 • v" + AppVersion, FontSize = 11.5 };
            brandVer.SetResourceReference(TextBlock.ForegroundProperty, "FgMuted");
            brandTexts.Children.Add(brandTitle);
            brandTexts.Children.Add(brandVer);
            brandRow.Children.Add(brandTexts);
            DockPanel.SetDock(brandRow, Dock.Top);
            sideDock.Children.Add(brandRow);

            // Footer status
            var footer = new StackPanel { Margin = new Thickness(2, 12, 2, 0) };
            _liveZoomPill = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 8) };
            _liveZoomPill.SetResourceReference(Border.BackgroundProperty, "BgCardAlt");
            _liveZoomBadge = new TextBlock { Text = "Zoom 100%", FontSize = 12.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
            _liveZoomBadge.SetResourceReference(TextBlock.ForegroundProperty, "FgSecondary");
            _liveZoomPill.Child = _liveZoomBadge;
            footer.Children.Add(_liveZoomPill);

            var btnQuickReset = MakeButton("↺  Reset Zoom (1.0x)", "FluentButton");
            btnQuickReset.Click += delegate { _engine.ResetZoom(); };
            footer.Children.Add(btnQuickReset);
            DockPanel.SetDock(footer, Dock.Bottom);
            sideDock.Children.Add(footer);

            // Nav items
            var navPanel = new StackPanel();
            string[] navLabels = new[]
            {
                "⚡   Tổng quan",
                "🎚   Tốc độ & Mép",
                "⊞   Danh sách App",
                "⚙   Nâng cao"
            };
            for (int i = 0; i < navLabels.Length; i++)
            {
                int idx = i;
                var b = new Button
                {
                    Content = navLabels[i],
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(12, 10, 12, 10),
                    Margin = new Thickness(0, 0, 0, 4),
                    FontSize = 13,
                    Cursor = Cursors.Hand,
                    BorderThickness = new Thickness(0)
                };
                b.Template = BuildNavButtonTemplate();
                b.Click += delegate { SwitchTab(idx); };
                _navButtons.Add(b);
                navPanel.Children.Add(b);
            }
            sideDock.Children.Add(navPanel);
            sidebar.Child = sideDock;
            Grid.SetColumn(sidebar, 0);
            mainGrid.Children.Add(sidebar);

            // --- Right Content Area ---
            var rightDock = new DockPanel { Margin = new Thickness(24, 18, 24, 16) };

            // Header bar
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
            var headerRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _btnTheme = MakeButton(_isDark ? "☀  Sáng" : "🌙  Tối", "FluentChipButton");
            _btnTheme.Margin = new Thickness(0, 0, 8, 0);
            _btnTheme.Click += delegate
            {
                _isDark = !_isDark;
                ApplyThemePalette();
            };
            headerRight.Children.Add(_btnTheme);

            var statusPill = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 5, 10, 5), BorderThickness = new Thickness(1) };
            statusPill.SetResourceReference(Border.BackgroundProperty, "BgCard");
            statusPill.SetResourceReference(Border.BorderBrushProperty, "BrBorder");
            var spRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _statusDot = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 7, 0) };
            _statusDot.SetResourceReference(Shape.FillProperty, "FgSuccess");
            _statusDotText = new TextBlock { Text = "Đang khởi động...", FontSize = 11.5 };
            _statusDotText.SetResourceReference(TextBlock.ForegroundProperty, "FgSecondary");
            spRow.Children.Add(_statusDot);
            spRow.Children.Add(_statusDotText);
            statusPill.Child = spRow;
            headerRight.Children.Add(statusPill);
            DockPanel.SetDock(headerRight, Dock.Right);
            header.Children.Add(headerRight);

            var titleStack = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            _pageTitleText = new TextBlock { FontSize = 22, FontWeight = FontWeights.Bold };
            _pageTitleText.SetResourceReference(TextBlock.ForegroundProperty, "FgPrimary");
            _pageSubtitleText = new TextBlock { FontSize = 12.5, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
            _pageSubtitleText.SetResourceReference(TextBlock.ForegroundProperty, "FgMuted");
            titleStack.Children.Add(_pageTitleText);
            titleStack.Children.Add(_pageSubtitleText);
            header.Children.Add(titleStack);
            DockPanel.SetDock(header, Dock.Top);
            rightDock.Children.Add(header);

            // Pages container
            var pagesHost = new Grid();
            _pages.Add(BuildOverviewPage());
            _pages.Add(BuildSpeedPage());
            _pages.Add(BuildAppsPage());
            _pages.Add(BuildAdvancedPage());
            foreach (var pg in _pages) pagesHost.Children.Add(pg);
            rightDock.Children.Add(pagesHost);

            Grid.SetColumn(rightDock, 1);
            mainGrid.Children.Add(rightDock);
            _rootBorder.Child = mainGrid;
            Content = _rootBorder;
        }

        private ControlTemplate BuildNavButtonTemplate()
        {
            const string xaml = @"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                 TargetType='Button'>
    <Border x:Name='Bd' CornerRadius='8' Background='{TemplateBinding Background}'
            Padding='{TemplateBinding Padding}'>
        <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'
                          VerticalAlignment='Center'/>
    </Border>
    <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'>
            <Setter TargetName='Bd' Property='Background' Value='{DynamicResource BgHover}'/>
        </Trigger>
    </ControlTemplate.Triggers>
</ControlTemplate>";
            return (ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
        }

        private void SwitchTab(int idx)
        {
            _activeTab = idx;
            for (int i = 0; i < _pages.Count; i++)
            {
                _pages[i].Visibility = i == idx ? Visibility.Visible : Visibility.Collapsed;
            }
            _pageTitleText.Text = PageTitles[idx];
            _pageSubtitleText.Text = PageSubtitles[idx];
            UpdateNavStyles();
            if (idx == 2) RefreshAppsList(true);
        }

        private void UpdateNavStyles()
        {
            for (int i = 0; i < _navButtons.Count; i++)
            {
                var b = _navButtons[i];
                if (i == _activeTab)
                {
                    b.SetResourceReference(Button.BackgroundProperty, "BgAccentSoft");
                    b.SetResourceReference(Button.ForegroundProperty, "BgAccent");
                    b.FontWeight = FontWeights.SemiBold;
                }
                else
                {
                    b.Background = Brushes.Transparent;
                    b.SetResourceReference(Button.ForegroundProperty, "FgSecondary");
                    b.FontWeight = FontWeights.Normal;
                }
            }
        }

        // --- TAB 0: OVERVIEW ---
        private FrameworkElement BuildOverviewPage()
        {
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 6, 0) };
            var stack = new StackPanel();

            // Hero Card
            var hero = MakeCard(new Thickness(20, 18, 20, 18));
            var heroDock = new DockPanel();

            var heroRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _heroZoomText = new TextBlock { Text = "100%", FontSize = 26, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center };
            _heroZoomText.SetResourceReference(TextBlock.ForegroundProperty, "BgAccent");
            _chkEnabled = MakeToggle(delegate
            {
                if (_suppressChecks) return;
                bool val = _chkEnabled.IsChecked == true;
                _engine.SetEnabled(val);
                if (_onStateChanged != null) _onStateChanged();
            });
            heroRight.Children.Add(_heroZoomText);
            heroRight.Children.Add(_chkEnabled);
            DockPanel.SetDock(heroRight, Dock.Right);
            heroDock.Children.Add(heroRight);

            var heroLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _heroStateTitle = new TextBlock { Text = "SmoothZoom đang BẬT", FontSize = 16.5, FontWeight = FontWeights.Bold };
            _heroStateTitle.SetResourceReference(TextBlock.ForegroundProperty, "FgPrimary");
            _heroStateSub = new TextBlock { Text = "Chụm 2 ngón tay trên Touchpad để phóng to siêu mượt", FontSize = 12.5, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap };
            _heroStateSub.SetResourceReference(TextBlock.ForegroundProperty, "FgSecondary");
            heroLeft.Children.Add(_heroStateTitle);
            heroLeft.Children.Add(_heroStateSub);
            heroDock.Children.Add(heroLeft);
            hero.Child = heroDock;
            stack.Children.Add(hero);

            // Modes Card
            stack.Children.Add(MakeSectionHeader("CHẾ ĐỘ HOẠT ĐỘNG"));
            var modesCard = MakeCard(new Thickness(18, 6, 18, 6));
            var modesList = new StackPanel();
            _chkStraight = AddToggleRow(modesList, "Chế độ Zoom Thẳng (Chống uốn / jitter)", "Giữ đường phóng to thẳng tuyệt đối từ tâm ngón tay", "Zoom", "straight_zoom_mode", true, true);
            _chkGlobal = AddToggleRow(modesList, "Zoom toàn Windows & Desktop", "Cho phép pinch zoom trên mọi cửa sổ, bỏ qua bộ lọc apps.txt", "Zoom", "global_zoom_mode", false, true);
            _chkExcludeTaskbar = AddToggleRow(modesList, "Zoom trong App — Không tính Taskbar", "Module độc lập: giữ Taskbar luôn 100% gốc, không phóng to và không bị che", "Zoom", "exclude_taskbar_mode", false, true);
            _chkCursorPan = AddToggleRow(modesList, "Tự động rê theo chuột (Cursor Pan)", "Khi tắt (mặc định), dùng trượt mép mượt hơn khi đang zoom", "Zoom", "cursor_pan_enabled", false, true);
            _chkResetFocus = AddToggleRow(modesList, "Tự Reset khi chuyển cửa sổ (Alt+Tab)", "Tự đưa về 1.0x khi chuyển sang app không có trong danh sách", "Zoom", "reset_on_focus_lost", true, false);
            modesCard.Child = modesList;
            stack.Children.Add(modesCard);

            // Hotkeys & Startup Card
            stack.Children.Add(MakeSectionHeader("PHÍM TẮT & KHỞI ĐỘNG"));
            var hkCard = MakeCard(new Thickness(18, 6, 18, 6));
            var hkList = new StackPanel();
            _chkEscReset = AddToggleRow(hkList, "Bấm phím Esc để Reset Zoom", "Đưa màn hình về 1.0x ngay lập tức khi đang phóng to", "Hotkeys", "esc_to_reset", true, true);
            _chkAltZeroReset = AddToggleRow(hkList, "Bấm Alt + 0 để Reset Zoom", "Tổ hợp dự phòng khi Esc đang dùng trong app khác", "Hotkeys", "alt_zero_to_reset", true, true);

            // Startup row (Task Scheduler XML with battery-safe flags)
            var stRow = new DockPanel { Margin = new Thickness(0, 10, 0, 10) };
            _chkStartup = MakeToggle(delegate
            {
                if (_suppressChecks) return;
                bool want = _chkStartup.IsChecked == true;
                SmoothZoomConfig.SetStartupEnabled(want, _exePath);
            });
            DockPanel.SetDock(_chkStartup, Dock.Right);
            stRow.Children.Add(_chkStartup);
            var stTxt = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            var stTitle = new TextBlock { Text = "Khởi động cùng Windows (Admin, không tắt khi rút sạc)", FontSize = 13, FontWeight = FontWeights.Medium };
            stTitle.SetResourceReference(TextBlock.ForegroundProperty, "FgPrimary");
            var stSub = new TextBlock { Text = "Tự chạy ngầm với icon khay chống mất khi Explorer restart", FontSize = 11.5, Margin = new Thickness(0, 2, 0, 0) };
            stSub.SetResourceReference(TextBlock.ForegroundProperty, "FgMuted");
            stTxt.Children.Add(stTitle);
            stTxt.Children.Add(stSub);
            stRow.Children.Add(stTxt);
            hkList.Children.Add(stRow);
            hkCard.Child = hkList;
            stack.Children.Add(hkCard);

            // Shortcuts cheat sheet
            var scCard = MakeCard(new Thickness(18, 12, 18, 12));
            var scGrid = new Grid();
            scGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            scGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            AddShortcutChip(scGrid, 0, "Ctrl + Alt + Z", "Mở nhanh Tốc độ & Vùng mép");
            AddShortcutChip(scGrid, 1, "Ctrl + Alt + M", "Mở menu khay tại con trỏ chuột");
            scCard.Child = scGrid;
            stack.Children.Add(scCard);

            sv.Content = stack;
            return sv;
        }

        private void AddShortcutChip(Grid grid, int col, string keys, string desc)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var kbd = new Border { CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 10, 0) };
            kbd.SetResourceReference(Border.BackgroundProperty, "BgCardAlt");
            kbd.SetResourceReference(Border.BorderBrushProperty, "BrBorderStrong");
            var kTxt = new TextBlock { Text = keys, FontSize = 11.5, FontWeight = FontWeights.SemiBold };
            kTxt.SetResourceReference(TextBlock.ForegroundProperty, "FgPrimary");
            kbd.Child = kTxt;
            var dTxt = new TextBlock { Text = desc, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            dTxt.SetResourceReference(TextBlock.ForegroundProperty, "FgSecondary");
            sp.Children.Add(kbd);
            sp.Children.Add(dTxt);
            Grid.SetColumn(sp, col);
            grid.Children.Add(sp);
        }

        // --- TAB 1: SPEED & EDGE ---
        private FrameworkElement BuildSpeedPage()
        {
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 6, 0) };
            var stack = new StackPanel();

            AddSliderCard(stack, "Tốc độ rê chuột (Pan Speed)", "Áp dụng khi bật Cursor Pan (mặc định 0.30x)",
                "Zoom", "pan_speed_scale", 0.05, 1.00, 0.05, "0.00", new[] { 0.20, 0.30, 0.50, 0.80 }, 0.30, _speedReloaders, _speedResets);
            AddSliderCard(stack, "Tốc độ trượt mép NGANG (Edge X)", "Tự bù tỉ lệ đều ở mọi mức zoom (1.00x = 1400 px/s)",
                "EdgePan", "edge_pan_speed_x_scale", 0.20, 3.00, 0.05, "0.00", new[] { 0.50, 1.00, 1.50, 2.00 }, 1.00, _speedReloaders, _speedResets);
            AddSliderCard(stack, "Tốc độ trượt mép DỌC (Edge Y)", "Mặc định 0.80x",
                "EdgePan", "edge_pan_speed_y_scale", 0.20, 3.00, 0.05, "0.00", new[] { 0.50, 0.80, 1.20, 1.80 }, 0.80, _speedReloaders, _speedResets);
            AddSliderCard(stack, "Vùng mép TRÁI (px)", "Số LỚN = nhạy sớm hơn | Số NHỎ = sát mép mới trượt",
                "EdgePan", "edge_margin_left", 40, 900, 20, "0", new[] { 160.0, 300.0, 500.0, 700.0 }, 160.0, _speedReloaders, _speedResets);
            AddSliderCard(stack, "Vùng mép PHẢI (px)", "Số LỚN = nhạy sớm hơn | Số NHỎ = sát mép mới trượt",
                "EdgePan", "edge_margin_right", 40, 900, 20, "0", new[] { 160.0, 300.0, 500.0, 700.0 }, 160.0, _speedReloaders, _speedResets);
            AddSliderCard(stack, "Vùng mép TRÊN / DƯỚI (px)", "Mặc định 120 px",
                "EdgePan", "edge_margin_tb", 40, 500, 10, "0", new[] { 80.0, 120.0, 200.0, 300.0 }, 120.0, _speedReloaders, _speedResets);
            AddSliderCard(stack, "Độ nhạy Pinch (Sensitivity)", "Mặc định 1.0",
                "Zoom", "zoom_sensitivity", 0.4, 2.5, 0.1, "0.0", new[] { 0.8, 1.0, 1.5, 2.0 }, 1.0, _speedReloaders, _speedResets);
            AddSliderCard(stack, "Mức Zoom tối đa (Max Zoom)", "Mặc định 8.0x",
                "Zoom", "max_zoom", 2.0, 16.0, 0.5, "0.0", new[] { 4.0, 6.0, 8.0, 12.0 }, 8.0, _speedReloaders, _speedResets);

            var bottomRow = new DockPanel { Margin = new Thickness(0, 6, 0, 8) };
            var btnResetAll = MakeButton("Khôi phục mặc định (Tốc độ & Mép)", "FluentButton");
            btnResetAll.Click += delegate
            {
                foreach (var act in _speedResets) act();
            };
            DockPanel.SetDock(btnResetAll, Dock.Left);
            bottomRow.Children.Add(btnResetAll);
            var hint = new TextBlock { Text = "Mọi thay đổi được lưu & áp dụng tức thì", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "FgMuted");
            bottomRow.Children.Add(hint);
            stack.Children.Add(bottomRow);

            sv.Content = stack;
            return sv;
        }

        private void AddSliderCard(
            StackPanel parent, string title, string note,
            string section, string key, double min, double max, double step, string fmt,
            double[] presets, double defaultVal,
            List<Action> reloaders, List<Action> resetters)
        {
            var card = MakeCard(new Thickness(16, 12, 16, 12));
            var sp = new StackPanel();

            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var rightBox = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var valBox = new TextBox { Width = 68, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            valBox.Style = (Style)Resources["FluentTextBox"];
            rightBox.Children.Add(valBox);

            var slider = new Slider
            {
                Minimum = min,
                Maximum = max,
                SmallChange = step,
                LargeChange = step * 2,
                TickFrequency = step,
                IsSnapToTickEnabled = true,
                Style = (Style)Resources["FluentSlider"]
            };

            bool updating = false;
            Action<double, bool> applyVal = delegate(double raw, bool save)
            {
                if (updating) return;
                updating = true;
                try
                {
                    double v = Math.Max(min, Math.Min(max, raw));
                    slider.Value = v;
                    valBox.Text = v.ToString(fmt, CultureInfo.InvariantCulture);
                    if (save)
                    {
                        _cfg.SetDouble(section, key, v, fmt);
                        _engine.Reload();
                    }
                }
                finally { updating = false; }
            };

            foreach (double p in presets)
            {
                double pv = p;
                var chip = MakeButton(pv.ToString(fmt, CultureInfo.InvariantCulture), "FluentChipButton");
                chip.Margin = new Thickness(3, 0, 0, 0);
                chip.Click += delegate { applyVal(pv, true); };
                rightBox.Children.Add(chip);
            }
            DockPanel.SetDock(rightBox, Dock.Right);
            top.Children.Add(rightBox);

            var leftInfo = new StackPanel { Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            var tLbl = new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold };
            tLbl.SetResourceReference(TextBlock.ForegroundProperty, "FgPrimary");
            var nLbl = new TextBlock { Text = note, FontSize = 11.5, Margin = new Thickness(0, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            nLbl.SetResourceReference(TextBlock.ForegroundProperty, "FgMuted");
            leftInfo.Children.Add(tLbl);
            leftInfo.Children.Add(nLbl);
            top.Children.Add(leftInfo);

            sp.Children.Add(top);
            sp.Children.Add(slider);
            card.Child = sp;
            parent.Children.Add(card);

            slider.ValueChanged += delegate { applyVal(slider.Value, true); };
            valBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter)
                {
                    double parsed;
                    if (double.TryParse(valBox.Text.Trim().Replace("x", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                        applyVal(parsed, true);
                    else
                        applyVal(_cfg.GetDouble(section, key, defaultVal), false);
                }
            };
            valBox.LostFocus += delegate
            {
                double parsed;
                if (double.TryParse(valBox.Text.Trim().Replace("x", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                    applyVal(parsed, true);
                else
                    applyVal(_cfg.GetDouble(section, key, defaultVal), false);
            };

            reloaders.Add(delegate { applyVal(_cfg.GetDouble(section, key, defaultVal), false); });
            if (resetters != null) resetters.Add(delegate { applyVal(defaultVal, true); });
        }

        // --- TAB 2: APPS ---
        private FrameworkElement BuildAppsPage()
        {
            var dock = new DockPanel();

            // Toolbar row
            var topCard = MakeCard(new Thickness(14, 10, 14, 10));
            var bar = new DockPanel();

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0) };
            _btnPicker = MakeButton("🎯  Chấm chọn trên màn hình", "FluentPrimaryButton");
            _btnPicker.Margin = new Thickness(0, 0, 6, 0);
            _btnPicker.Click += delegate { StartScreenPicker(); };
            rightBtns.Children.Add(_btnPicker);

            var btnRefresh = MakeButton("↻  Quét lại", "FluentButton");
            btnRefresh.Click += delegate { RefreshAppsList(true); };
            rightBtns.Children.Add(btnRefresh);
            DockPanel.SetDock(rightBtns, Dock.Right);
            bar.Children.Add(rightBtns);

            _txtSearch = new TextBox { Style = (Style)Resources["FluentTextBox"] };
            _txtSearch.TextChanged += delegate { RenderAppRows(); };
            bar.Children.Add(WrapWithPlaceholder(_txtSearch, "Tìm theo tên .exe hoặc tiêu đề cửa sổ... (Ctrl+F)"));

            topCard.Child = bar;
            DockPanel.SetDock(topCard, Dock.Top);
            dock.Children.Add(topCard);

            // Filter & status bar
            var filterRow = new DockPanel { Margin = new Thickness(2, 0, 2, 8) };
            var leftFilters = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _chkOnlyOpen = new CheckBox
            {
                Content = "Chỉ hiện cửa sổ đang mở",
                Margin = new Thickness(0, 0, 14, 0),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            _chkOnlyOpen.SetResourceReference(CheckBox.ForegroundProperty, "FgSecondary");
            _chkOnlyOpen.Checked += delegate { RenderAppRows(); };
            _chkOnlyOpen.Unchecked += delegate { RenderAppRows(); };
            leftFilters.Children.Add(_chkOnlyOpen);

            _appsSummaryText = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            _appsSummaryText.SetResourceReference(TextBlock.ForegroundProperty, "FgMuted");
            leftFilters.Children.Add(_appsSummaryText);
            filterRow.Children.Add(leftFilters);

            _appsSavedHint = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            _appsSavedHint.SetResourceReference(TextBlock.ForegroundProperty, "FgSuccess");
            filterRow.Children.Add(_appsSavedHint);
            DockPanel.SetDock(filterRow, Dock.Top);
            dock.Children.Add(filterRow);

            // Manual add footer
            var addCard = MakeCard(new Thickness(14, 10, 14, 10));
            addCard.Margin = new Thickness(0, 8, 0, 0);
            var addDock = new DockPanel();
            var addBtns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0) };
            var btnAddExe = MakeButton("+ Thêm .exe", "FluentButton");
            btnAddExe.Margin = new Thickness(0, 0, 6, 0);
            btnAddExe.Click += delegate { AddManualExeFromText(); };
            var btnBrowse = MakeButton("Chọn file...", "FluentButton");
            btnBrowse.Click += delegate { BrowseExeFile(); };
            addBtns.Children.Add(btnAddExe);
            addBtns.Children.Add(btnBrowse);
            DockPanel.SetDock(addBtns, Dock.Right);
            addDock.Children.Add(addBtns);

            _txtManualExe = new TextBox { Style = (Style)Resources["FluentTextBox"] };
            _txtManualExe.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) AddManualExeFromText();
            };
            addDock.Children.Add(WrapWithPlaceholder(_txtManualExe, "Nhập tên tiến trình thủ công (vd: chrome.exe, notion.exe)..."));
            addCard.Child = addDock;
            DockPanel.SetDock(addCard, Dock.Bottom);
            dock.Children.Add(addCard);

            // Scrollable app rows container
            var listCard = MakeCard(new Thickness(6));
            listCard.Margin = new Thickness(0);
            _appsScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _appsListPanel = new StackPanel();
            _appsScroll.Content = _appsListPanel;
            listCard.Child = _appsScroll;
            dock.Children.Add(listCard);

            return dock;
        }

        private void AddManualExeFromText()
        {
            string raw = (_txtManualExe.Text ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(raw)) return;
            if (!raw.EndsWith(".exe")) raw += ".exe";
            _manualApps.Add(raw);
            _selectedApps.Add(raw);
            _txtManualExe.Text = "";
            SaveAppsNow();
            RenderAppRows();
        }

        private void BrowseExeFile()
        {
            var dlg = new OpenFileDialog
            {
                Filter = "Ứng dụng (*.exe)|*.exe|Tất cả (*.*)|*.*",
                Title = "Chọn file .exe muốn bật SmoothZoom"
            };
            if (dlg.ShowDialog(this) == true)
            {
                string exe = System.IO.Path.GetFileName(dlg.FileName).ToLowerInvariant();
                if (!string.IsNullOrEmpty(exe))
                {
                    _manualApps.Add(exe);
                    _selectedApps.Add(exe);
                    SaveAppsNow();
                    RenderAppRows();
                }
            }
        }

        private void RefreshAppsList(bool force)
        {
            if (force)
            {
                _selectedApps = _cfg.LoadApps();
            }
            uint ownPid = (uint)Process.GetCurrentProcess().Id;
            var latestOpen = WindowInspector.QueryOpenApps(ownPid);

            string sig = string.Join("|", latestOpen.Values
                .OrderBy(a => a.Exe)
                .Select(a => a.Exe + ":" + a.WindowCount + ":" + (a.IsForeground ? "1" : "0") + ":" + string.Join(",", a.Titles)));

            if (!force && sig == _lastAppsSignature) return;
            _lastAppsSignature = sig;
            _openApps = latestOpen;
            RenderAppRows();
        }

        private void RenderAppRows()
        {
            if (_appsListPanel == null) return;
            double oldOffset = _appsScroll != null ? _appsScroll.VerticalOffset : 0;

            string q = (_txtSearch != null ? _txtSearch.Text : "").Trim().ToLowerInvariant();
            bool onlyOpen = _chkOnlyOpen != null && _chkOnlyOpen.IsChecked == true;

            var allKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var k in _openApps.Keys) allKeys.Add(k);
            if (!onlyOpen)
            {
                foreach (var k in _selectedApps) allKeys.Add(k);
                foreach (var k in _manualApps) allKeys.Add(k);
            }

            var items = new List<OpenAppInfo>();
            foreach (string exe in allKeys)
            {
                OpenAppInfo info;
                if (_openApps.TryGetValue(exe, out info))
                {
                    info.IsSelected = _selectedApps.Contains(exe);
                }
                else
                {
                    info = new OpenAppInfo
                    {
                        Exe = exe,
                        IsOpen = false,
                        IsSelected = _selectedApps.Contains(exe)
                    };
                }

                if (!string.IsNullOrEmpty(q))
                {
                    bool match = info.Exe.ToLowerInvariant().Contains(q) ||
                                 info.Titles.Any(t => t.ToLowerInvariant().Contains(q));
                    if (!match) continue;
                }
                items.Add(info);
            }

            items = items
                .OrderByDescending(i => i.IsForeground)
                .ThenByDescending(i => i.IsOpen)
                .ThenByDescending(i => i.IsSelected)
                .ThenBy(i => i.Exe)
                .ToList();

            _appsListPanel.Children.Clear();
            foreach (var item in items)
            {
                _appsListPanel.Children.Add(BuildAppRow(item));
            }

            if (_appsSummaryText != null)
            {
                _appsSummaryText.Text = "Đang mở: " + _openApps.Count + "  •  Đã chọn: " + _selectedApps.Count + " app";
            }

            if (_appsScroll != null && oldOffset > 0)
            {
                _appsScroll.ScrollToVerticalOffset(oldOffset);
            }
        }

        private UIElement BuildAppRow(OpenAppInfo info)
        {
            var row = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 8, 12, 8),
                Margin = new Thickness(2, 1, 2, 1),
                Cursor = Cursors.Hand,
                Background = info.IsSelected ? (Brush)FindResource("BgAccentSoft") : Brushes.Transparent
            };

            var dock = new DockPanel();

            var chk = new CheckBox
            {
                IsChecked = info.IsSelected,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 10, 0),
                IsHitTestVisible = false
            };
            DockPanel.SetDock(chk, Dock.Left);
            dock.Children.Add(chk);

            var iconImg = new Image { Width = 22, Height = 22, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            if (info.Icon == null && info.IsOpen)
                info.Icon = WindowInspector.GetAppIcon(info.Exe, info.FullPath, info.SampleHwnd);
            if (info.Icon != null) iconImg.Source = info.Icon;
            DockPanel.SetDock(iconImg, Dock.Left);
            dock.Children.Add(iconImg);

            var badges = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            if (info.IsForeground) badges.Children.Add(MakePill("FOCUS", "BgAccentSoft", "BgAccent"));
            if (info.IsOpen) badges.Children.Add(MakePill(info.WindowCount + " cửa sổ", "BgSuccessSoft", "FgSuccess"));
            else badges.Children.Add(MakePill("Chưa mở", "BgCardAlt", "FgMuted"));
            DockPanel.SetDock(badges, Dock.Right);
            dock.Children.Add(badges);

            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var nameTxt = new TextBlock { Text = info.Exe, FontSize = 13, FontWeight = info.IsSelected ? FontWeights.SemiBold : FontWeights.Normal };
            nameTxt.SetResourceReference(TextBlock.ForegroundProperty, "FgPrimary");
            texts.Children.Add(nameTxt);
            if (info.Titles.Count > 0)
            {
                var subTxt = new TextBlock { Text = string.Join("  •  ", info.Titles), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis };
                subTxt.SetResourceReference(TextBlock.ForegroundProperty, "FgMuted");
                texts.Children.Add(subTxt);
            }
            dock.Children.Add(texts);

            row.Child = dock;

            row.MouseEnter += delegate
            {
                if (!info.IsSelected) row.SetResourceReference(Border.BackgroundProperty, "BgHover");
            };
            row.MouseLeave += delegate
            {
                if (info.IsSelected) row.SetResourceReference(Border.BackgroundProperty, "BgAccentSoft");
                else row.Background = Brushes.Transparent;
            };
            row.MouseLeftButtonUp += delegate
            {
                info.IsSelected = !info.IsSelected;
                if (info.IsSelected) _selectedApps.Add(info.Exe);
                else _selectedApps.Remove(info.Exe);
                chk.IsChecked = info.IsSelected;
                if (info.IsSelected) row.SetResourceReference(Border.BackgroundProperty, "BgAccentSoft");
                else row.SetResourceReference(Border.BackgroundProperty, "BgHover");
                nameTxt.FontWeight = info.IsSelected ? FontWeights.SemiBold : FontWeights.Normal;
                SaveAppsNow();
                if (_appsSummaryText != null)
                    _appsSummaryText.Text = "Đang mở: " + _openApps.Count + "  •  Đã chọn: " + _selectedApps.Count + " app";
            };

            return row;
        }

        private void SaveAppsNow()
        {
            _cfg.SaveApps(_selectedApps);
            _engine.Reload();
            if (_appsSavedHint != null)
            {
                _appsSavedHint.Text = "✓ Đã lưu apps.txt (" + DateTime.Now.ToString("HH:mm:ss") + ")";
            }
        }

        // --- Click-anywhere Screen Picker (WH_MOUSE_LL) ---
        private void StartScreenPicker()
        {
            if (_pickerActive) return;
            _pickerActive = true;
            if (_btnPicker != null) _btnPicker.IsEnabled = false;

            _pickerBanner = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                Topmost = true,
                ShowInTaskbar = false,
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStartupLocation = WindowStartupLocation.Manual
            };
            var pill = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(18, 10, 18, 10),
                BorderThickness = new Thickness(1.5)
            };
            pill.SetResourceReference(Border.BackgroundProperty, "BgCard");
            pill.SetResourceReference(Border.BorderBrushProperty, "BgAccent");
            _pickerBannerText = new TextBlock
            {
                Text = "🎯  Bấm chuột trái vào bất kỳ cửa sổ nào để thêm  (Esc / Chuột phải: Hủy)",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold
            };
            _pickerBannerText.SetResourceReference(TextBlock.ForegroundProperty, "FgPrimary");
            pill.Child = _pickerBannerText;
            _pickerBanner.Content = pill;
            _pickerBanner.Left = Math.Max(20, (SystemParameters.PrimaryScreenWidth - 520) / 2);
            _pickerBanner.Top = 26;
            _pickerBanner.Show();

            Hide();

            _mouseHookProc = delegate(int nCode, IntPtr wParam, IntPtr lParam)
            {
                if (nCode >= 0)
                {
                    int msg = wParam.ToInt32();
                    if (msg == WM_LBUTTONDOWN)
                    {
                        var info = (WindowInspector.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(WindowInspector.MSLLHOOKSTRUCT));
                        IntPtr hwnd; string exe; string path; string title;
                        WindowInspector.GetWindowAtPoint(info.pt.X, info.pt.Y, out hwnd, out exe, out path, out title);
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            StopScreenPicker();
                            ShowAndFocus(2);
                            if (!string.IsNullOrEmpty(exe))
                            {
                                _selectedApps.Add(exe);
                                SaveAppsNow();
                                RefreshAppsList(true);
                                if (_appsSavedHint != null) _appsSavedHint.Text = "✓ Đã chấm chọn & thêm " + exe;
                            }
                        }));
                        return new IntPtr(1); // Swallow click
                    }
                    if (msg == WM_RBUTTONDOWN)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            StopScreenPicker();
                            ShowAndFocus(2);
                        }));
                        return new IntPtr(1);
                    }
                }
                return WindowInspector.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
            };
            _mouseHook = WindowInspector.SetWindowsHookExW(WH_MOUSE_LL, _mouseHookProc, IntPtr.Zero, 0);

            _pickerHoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
            _pickerHoverTimer.Tick += delegate
            {
                if ((GetAsyncKeyState(VK_ESCAPE) & 0x8000) != 0)
                {
                    StopScreenPicker();
                    ShowAndFocus(2);
                    return;
                }
                WindowInspector.POINT pt;
                if (GetCursorPos(out pt))
                {
                    IntPtr h; string exe; string p; string title;
                    if (WindowInspector.GetWindowAtPoint(pt.X, pt.Y, out h, out exe, out p, out title))
                    {
                        string shortTitle = title.Length > 45 ? title.Substring(0, 45) + "…" : title;
                        _pickerBannerText.Text = "🎯  " + exe + (string.IsNullOrEmpty(shortTitle) ? "" : " — " + shortTitle) + "   (Esc / Chuột phải: Hủy)";
                    }
                }
            };
            _pickerHoverTimer.Start();
        }

        private void StopScreenPicker()
        {
            if (!_pickerActive) return;
            _pickerActive = false;
            if (_pickerHoverTimer != null) { _pickerHoverTimer.Stop(); _pickerHoverTimer = null; }
            if (_mouseHook != IntPtr.Zero) { WindowInspector.UnhookWindowsHookEx(_mouseHook); _mouseHook = IntPtr.Zero; }
            if (_pickerBanner != null) { try { _pickerBanner.Close(); } catch { } _pickerBanner = null; }
            if (_btnPicker != null) _btnPicker.IsEnabled = true;
        }

        // --- TAB 3: ADVANCED ---
        private FrameworkElement BuildAdvancedPage()
        {
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 6, 0) };
            var stack = new StackPanel();

            stack.Children.Add(MakeSectionHeader("HÀNH ĐỘNG NHANH & TỆP CẤU HÌNH"));
            var actCard = MakeCard(new Thickness(16, 14, 16, 14));
            var wrap = new WrapPanel();
            var b1 = MakeButton("Mở config.ini", "FluentButton");
            b1.Margin = new Thickness(0, 0, 8, 6);
            b1.Click += delegate { TryShellOpen(_cfg.ConfigPath); };
            var b2 = MakeButton("Mở apps.txt", "FluentButton");
            b2.Margin = new Thickness(0, 0, 8, 6);
            b2.Click += delegate { TryShellOpen(_cfg.AppsPath); };
            var b3 = MakeButton("Mở thư mục dự án", "FluentButton");
            b3.Margin = new Thickness(0, 0, 8, 6);
            b3.Click += delegate { TryShellOpen(_cfg.BaseDir); };
            var b4 = MakeButton("↻  Khởi động lại Engine", "FluentButton");
            b4.Margin = new Thickness(0, 0, 8, 6);
            b4.Click += delegate { _engine.RestartEngine(); };
            wrap.Children.Add(b1); wrap.Children.Add(b2); wrap.Children.Add(b3); wrap.Children.Add(b4);
            actCard.Child = wrap;
            stack.Children.Add(actCard);

            stack.Children.Add(MakeSectionHeader("CHẤT LƯỢNG RENDER & TOUCHPAD"));
            AddSliderCard(stack, "Zoom Smoothing", "Tốc độ hội tụ phóng to (mặc định 22)",
                "Zoom", "zoom_smoothing", 6, 45, 1, "0", new[] { 14.0, 22.0, 30.0, 40.0 }, 22.0, _advReloaders, null);
            AddSliderCard(stack, "Pan Smoothing", "Tốc độ hội tụ rê chuột (mặc định 28)",
                "Zoom", "pan_smoothing", 8, 50, 1, "0", new[] { 16.0, 28.0, 38.0 }, 28.0, _advReloaders, null);
            AddSliderCard(stack, "Render FPS (khi tắt VSync)", "Mặc định 120 Hz",
                "Zoom", "render_fps", 30, 240, 15, "0", new[] { 60.0, 120.0, 165.0 }, 120.0, _advReloaders, null);
            AddSliderCard(stack, "Pinch Engage Threshold", "Độ nhạy bắt đầu nhận chụm 2 ngón (mặc định 0.12)",
                "Touchpad", "pinch_engage_threshold", 0.04, 0.40, 0.02, "0.00", new[] { 0.08, 0.12, 0.18, 0.24 }, 0.12, _advReloaders, null);
            AddSliderCard(stack, "Min Pinch Delta", "Khoảng cách dịch chuyển tối thiểu để kích hoạt zoom (mặc định 55)",
                "Touchpad", "min_pinch_delta", 20, 150, 5, "0", new[] { 35.0, 55.0, 80.0, 110.0 }, 55.0, _advReloaders, null);
            AddSliderCard(stack, "One-Euro Min Cutoff", "Lọc rung khi zoom chậm (mặc định 1.2)",
                "Zoom", "one_euro_min_cutoff", 0.4, 3.0, 0.1, "0.0", new[] { 0.8, 1.2, 1.8 }, 1.2, _advReloaders, null);

            sv.Content = stack;
            return sv;
        }

        private void ReloadAllFromDisk()
        {
            _cfg.Load();
            _suppressChecks = true;
            try
            {
                if (_chkStraight != null) _chkStraight.IsChecked = _cfg.GetBool("Zoom", "straight_zoom_mode", true);
                if (_chkGlobal != null) _chkGlobal.IsChecked = _cfg.GetBool("Zoom", "global_zoom_mode", false);
                if (_chkExcludeTaskbar != null) _chkExcludeTaskbar.IsChecked = _cfg.GetBool("Zoom", "exclude_taskbar_mode", false);
                if (_chkCursorPan != null) _chkCursorPan.IsChecked = _cfg.GetBool("Zoom", "cursor_pan_enabled", false);
                if (_chkResetFocus != null) _chkResetFocus.IsChecked = _cfg.GetBool("Zoom", "reset_on_focus_lost", true);
                if (_chkEscReset != null) _chkEscReset.IsChecked = _cfg.GetBool("Hotkeys", "esc_to_reset", true);
                if (_chkAltZeroReset != null) _chkAltZeroReset.IsChecked = _cfg.GetBool("Hotkeys", "alt_zero_to_reset", true);
                if (_chkStartup != null) _chkStartup.IsChecked = SmoothZoomConfig.IsStartupEnabled();
            }
            finally { _suppressChecks = false; }

            foreach (var r in _speedReloaders) r();
            foreach (var r in _advReloaders) r();
        }

        private CheckBox AddToggleRow(StackPanel parent, string title, string sub, string section, string key, bool fallback, bool addDivider)
        {
            var dock = new DockPanel { Margin = new Thickness(0, 10, 0, 10) };
            CheckBox chk = null;
            chk = MakeToggle(delegate
            {
                if (_suppressChecks) return;
                _cfg.SetBool(section, key, chk.IsChecked == true);
                _engine.Reload();
                if (_onStateChanged != null) _onStateChanged();
            });
            DockPanel.SetDock(chk, Dock.Right);
            dock.Children.Add(chk);

            var texts = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            var t = new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.Medium };
            t.SetResourceReference(TextBlock.ForegroundProperty, "FgPrimary");
            var s = new TextBlock { Text = sub, FontSize = 11.5, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
            s.SetResourceReference(TextBlock.ForegroundProperty, "FgMuted");
            texts.Children.Add(t);
            texts.Children.Add(s);
            dock.Children.Add(texts);
            parent.Children.Add(dock);

            if (addDivider)
            {
                var sep = new Border { Height = 1, SnapsToDevicePixels = true };
                sep.SetResourceReference(Border.BackgroundProperty, "BrBorder");
                parent.Children.Add(sep);
            }
            return chk;
        }

        private Border MakeCard(Thickness pad)
        {
            var b = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = pad,
                Margin = new Thickness(0, 0, 0, 10)
            };
            b.SetResourceReference(Border.BackgroundProperty, "BgCard");
            b.SetResourceReference(Border.BorderBrushProperty, "BrBorder");
            return b;
        }

        private TextBlock MakeSectionHeader(string text)
        {
            var t = new TextBlock
            {
                Text = text,
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(2, 8, 2, 6)
            };
            t.SetResourceReference(TextBlock.ForegroundProperty, "FgMuted");
            return t;
        }

        private CheckBox MakeToggle(RoutedEventHandler onChanged)
        {
            var cb = new CheckBox { Style = (Style)Resources["FluentToggle"] };
            cb.Checked += onChanged;
            cb.Unchecked += onChanged;
            return cb;
        }

        private Button MakeButton(string text, string styleKey)
        {
            return new Button
            {
                Content = text,
                Style = (Style)Resources[styleKey]
            };
        }

        private Grid WrapWithPlaceholder(TextBox tb, string hint)
        {
            var g = new Grid();
            g.Children.Add(tb);
            var lbl = new TextBlock
            {
                Text = hint,
                FontSize = 12,
                Margin = new Thickness(11, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            lbl.SetResourceReference(TextBlock.ForegroundProperty, "FgMuted");
            lbl.Visibility = string.IsNullOrEmpty(tb.Text) ? Visibility.Visible : Visibility.Collapsed;
            tb.TextChanged += delegate
            {
                lbl.Visibility = string.IsNullOrEmpty(tb.Text) ? Visibility.Visible : Visibility.Collapsed;
            };
            g.Children.Add(lbl);
            return g;
        }

        private Border MakePill(string text, string bgKey, string fgKey)
        {
            var b = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(4, 0, 0, 0) };
            b.SetResourceReference(Border.BackgroundProperty, bgKey);
            var t = new TextBlock { Text = text, FontSize = 10.5, FontWeight = FontWeights.SemiBold };
            t.SetResourceReference(TextBlock.ForegroundProperty, fgKey);
            b.Child = t;
            return b;
        }

        private static void TryShellOpen(string target)
        {
            try
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
            catch { }
        }
    }
}
