using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

namespace SmoothZoom
{
    public class ThemePalette
    {
        public bool IsDark;
        public SolidColorBrush WindowBg;
        public SolidColorBrush SidebarBg;
        public SolidColorBrush CardBg;
        public SolidColorBrush CardAltBg;
        public SolidColorBrush InputBg;
        public SolidColorBrush HoverBg;
        public SolidColorBrush PressedBg;
        public SolidColorBrush Border;
        public SolidColorBrush BorderStrong;
        public SolidColorBrush TextPrimary;
        public SolidColorBrush TextSecondary;
        public SolidColorBrush TextMuted;
        public SolidColorBrush Accent;
        public SolidColorBrush AccentHover;
        public SolidColorBrush AccentPressed;
        public SolidColorBrush AccentSoft;
        public SolidColorBrush AccentText;
        public SolidColorBrush Success;
        public SolidColorBrush SuccessSoft;
        public SolidColorBrush Warning;
        public SolidColorBrush WarningSoft;
        public SolidColorBrush Danger;
        public SolidColorBrush DangerSoft;
        public SolidColorBrush ToggleOffTrack;
        public SolidColorBrush ToggleOffThumb;
        public SolidColorBrush ScrollThumb;
    }

    public static class ModernTheme
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS pMarInset);

        [StructLayout(LayoutKind.Sequential)]
        private struct MARGINS
        {
            public int cxLeftWidth;
            public int cxRightWidth;
            public int cyTopHeight;
            public int cyBottomHeight;
        }

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
        private const int DWMWCP_ROUND = 2;
        private const int DWMSBT_MAINWINDOW = 2; // Mica

        public static bool SystemPrefersDark()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val != null)
                        {
                            return Convert.ToInt32(val) == 0;
                        }
                    }
                }
            }
            catch { }
            return true;
        }

        public static bool SystemTransparencyEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("EnableTransparency");
                        if (val != null)
                        {
                            return Convert.ToInt32(val) != 0;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        public static bool ApplyDwmBackdrop(Window window, bool isDark, bool allowMica)
        {
            bool micaApplied = false;
            try
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return false;

                int dark = isDark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

                int corner = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

                if (allowMica && Environment.OSVersion.Version.Build >= 22621 && SystemTransparencyEnabled())
                {
                    var margins = new MARGINS { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 };
                    DwmExtendFrameIntoClientArea(hwnd, ref margins);

                    int backdrop = DWMSBT_MAINWINDOW;
                    int hr = DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
                    if (hr == 0)
                    {
                        var source = HwndSource.FromHwnd(hwnd);
                        if (source != null && source.CompositionTarget != null)
                        {
                            source.CompositionTarget.BackgroundColor = Colors.Transparent;
                        }
                        micaApplied = true;
                    }
                }
            }
            catch { }
            return micaApplied;
        }

        private static SolidColorBrush B(byte a, byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        private static SolidColorBrush B(byte r, byte g, byte b)
        {
            return B(255, r, g, b);
        }

        public static ThemePalette CreatePalette(bool isDark, bool withMica)
        {
            if (isDark)
            {
                return new ThemePalette
                {
                    IsDark = true,
                    WindowBg = withMica ? B(210, 26, 28, 34) : B(30, 32, 38),
                    SidebarBg = withMica ? B(145, 22, 24, 30) : B(24, 26, 32),
                    CardBg = withMica ? B(210, 40, 43, 52) : B(39, 42, 50),
                    CardAltBg = withMica ? B(175, 48, 52, 62) : B(46, 50, 60),
                    InputBg = B(24, 26, 32),
                    HoverBg = B(54, 58, 70),
                    PressedBg = B(64, 70, 84),
                    Border = B(58, 62, 74),
                    BorderStrong = B(78, 84, 98),
                    TextPrimary = B(245, 247, 250),
                    TextSecondary = B(188, 194, 206),
                    TextMuted = B(138, 145, 160),
                    Accent = B(56, 189, 248),      // sky-400
                    AccentHover = B(14, 165, 233), // sky-500
                    AccentPressed = B(2, 132, 199),
                    AccentSoft = B(46, 56, 189, 248),
                    AccentText = B(12, 18, 28),
                    Success = B(52, 211, 153),
                    SuccessSoft = B(42, 52, 211, 153),
                    Warning = B(251, 191, 36),
                    WarningSoft = B(42, 251, 191, 36),
                    Danger = B(248, 113, 113),
                    DangerSoft = B(42, 248, 113, 113),
                    ToggleOffTrack = B(78, 84, 98),
                    ToggleOffThumb = B(226, 232, 240),
                    ScrollThumb = B(96, 102, 118)
                };
            }
            return new ThemePalette
            {
                IsDark = false,
                WindowBg = withMica ? B(215, 244, 246, 250) : B(243, 246, 251),
                SidebarBg = withMica ? B(160, 236, 240, 247) : B(235, 239, 246),
                CardBg = withMica ? B(225, 255, 255, 255) : B(255, 255, 255),
                CardAltBg = withMica ? B(195, 246, 248, 252) : B(246, 248, 252),
                InputBg = B(255, 255, 255),
                HoverBg = B(228, 235, 246),
                PressedBg = B(214, 224, 240),
                Border = B(220, 226, 236),
                BorderStrong = B(194, 203, 218),
                TextPrimary = B(15, 23, 42),
                TextSecondary = B(71, 85, 105),
                TextMuted = B(116, 128, 148),
                Accent = B(2, 132, 199),      // sky-600
                AccentHover = B(3, 105, 161), // sky-700
                AccentPressed = B(7, 89, 133),
                AccentSoft = B(32, 2, 132, 199),
                AccentText = B(255, 255, 255),
                Success = B(5, 150, 105),
                SuccessSoft = B(30, 5, 150, 105),
                Warning = B(217, 119, 6),
                WarningSoft = B(32, 217, 119, 6),
                Danger = B(220, 38, 38),
                DangerSoft = B(28, 220, 38, 38),
                ToggleOffTrack = B(180, 190, 206),
                ToggleOffThumb = B(255, 255, 255),
                ScrollThumb = B(182, 190, 204)
            };
        }

        public static void ApplyResources(ResourceDictionary res, ThemePalette p)
        {
            res["BgWindow"] = p.WindowBg;
            res["BgSidebar"] = p.SidebarBg;
            res["BgCard"] = p.CardBg;
            res["BgCardAlt"] = p.CardAltBg;
            res["BgInput"] = p.InputBg;
            res["BgHover"] = p.HoverBg;
            res["BgPressed"] = p.PressedBg;
            res["BrBorder"] = p.Border;
            res["BrBorderStrong"] = p.BorderStrong;
            res["FgPrimary"] = p.TextPrimary;
            res["FgSecondary"] = p.TextSecondary;
            res["FgMuted"] = p.TextMuted;
            res["BgAccent"] = p.Accent;
            res["BgAccentHover"] = p.AccentHover;
            res["BgAccentPressed"] = p.AccentPressed;
            res["BgAccentSoft"] = p.AccentSoft;
            res["FgAccentText"] = p.AccentText;
            res["FgSuccess"] = p.Success;
            res["BgSuccessSoft"] = p.SuccessSoft;
            res["FgWarning"] = p.Warning;
            res["BgWarningSoft"] = p.WarningSoft;
            res["FgDanger"] = p.Danger;
            res["BgDangerSoft"] = p.DangerSoft;
            res["BgToggleOff"] = p.ToggleOffTrack;
            res["BgToggleOffThumb"] = p.ToggleOffThumb;
            res["BgScrollThumb"] = p.ScrollThumb;

            EnsureStyles(res);
        }

        private static void EnsureStyles(ResourceDictionary res)
        {
            if (res.Contains("ModernStylesLoaded")) return;
            res["ModernStylesLoaded"] = true;

            const string xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>

    <Style x:Key='FluentToggle' TargetType='CheckBox'>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='VerticalAlignment' Value='Center'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='CheckBox'>
                    <Grid Background='Transparent'>
                        <Border x:Name='Track' Width='42' Height='22' CornerRadius='11'
                                Background='{DynamicResource BgToggleOff}'
                                BorderBrush='{DynamicResource BrBorderStrong}' BorderThickness='1'
                                SnapsToDevicePixels='True'>
                            <Ellipse x:Name='Thumb' Width='14' Height='14'
                                     Fill='{DynamicResource BgToggleOffThumb}'
                                     HorizontalAlignment='Left' VerticalAlignment='Center'
                                     Margin='3,0,0,0'/>
                        </Border>
                    </Grid>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsChecked' Value='True'>
                            <Setter TargetName='Track' Property='Background' Value='{DynamicResource BgAccent}'/>
                            <Setter TargetName='Track' Property='BorderBrush' Value='{DynamicResource BgAccent}'/>
                            <Setter TargetName='Thumb' Property='Fill' Value='{DynamicResource FgAccentText}'/>
                            <Setter TargetName='Thumb' Property='HorizontalAlignment' Value='Right'/>
                            <Setter TargetName='Thumb' Property='Margin' Value='0,0,3,0'/>
                        </Trigger>
                        <Trigger Property='IsEnabled' Value='False'>
                            <Setter Property='Opacity' Value='0.45'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key='FluentButton' TargetType='Button'>
        <Setter Property='Background' Value='{DynamicResource BgCardAlt}'/>
        <Setter Property='Foreground' Value='{DynamicResource FgPrimary}'/>
        <Setter Property='BorderBrush' Value='{DynamicResource BrBorderStrong}'/>
        <Setter Property='BorderThickness' Value='1'/>
        <Setter Property='Padding' Value='14,7'/>
        <Setter Property='FontSize' Value='12.5'/>
        <Setter Property='FontWeight' Value='Medium'/>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='Button'>
                    <Border x:Name='Bd' CornerRadius='7'
                            Background='{TemplateBinding Background}'
                            BorderBrush='{TemplateBinding BorderBrush}'
                            BorderThickness='{TemplateBinding BorderThickness}'
                            Padding='{TemplateBinding Padding}'>
                        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='Bd' Property='Background' Value='{DynamicResource BgHover}'/>
                        </Trigger>
                        <Trigger Property='IsPressed' Value='True'>
                            <Setter TargetName='Bd' Property='Background' Value='{DynamicResource BgPressed}'/>
                        </Trigger>
                        <Trigger Property='IsEnabled' Value='False'>
                            <Setter Property='Opacity' Value='0.45'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key='FluentPrimaryButton' TargetType='Button' BasedOn='{StaticResource FluentButton}'>
        <Setter Property='Background' Value='{DynamicResource BgAccent}'/>
        <Setter Property='Foreground' Value='{DynamicResource FgAccentText}'/>
        <Setter Property='BorderBrush' Value='{DynamicResource BgAccent}'/>
        <Setter Property='FontWeight' Value='SemiBold'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='Button'>
                    <Border x:Name='Bd' CornerRadius='7'
                            Background='{TemplateBinding Background}'
                            BorderBrush='{TemplateBinding BorderBrush}'
                            BorderThickness='{TemplateBinding BorderThickness}'
                            Padding='{TemplateBinding Padding}'>
                        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='Bd' Property='Background' Value='{DynamicResource BgAccentHover}'/>
                            <Setter TargetName='Bd' Property='BorderBrush' Value='{DynamicResource BgAccentHover}'/>
                        </Trigger>
                        <Trigger Property='IsPressed' Value='True'>
                            <Setter TargetName='Bd' Property='Background' Value='{DynamicResource BgAccentPressed}'/>
                        </Trigger>
                        <Trigger Property='IsEnabled' Value='False'>
                            <Setter Property='Opacity' Value='0.45'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key='FluentChipButton' TargetType='Button' BasedOn='{StaticResource FluentButton}'>
        <Setter Property='Padding' Value='10,4'/>
        <Setter Property='FontSize' Value='12'/>
    </Style>

    <Style x:Key='FluentTextBox' TargetType='TextBox'>
        <Setter Property='Background' Value='{DynamicResource BgInput}'/>
        <Setter Property='Foreground' Value='{DynamicResource FgPrimary}'/>
        <Setter Property='CaretBrush' Value='{DynamicResource FgPrimary}'/>
        <Setter Property='BorderBrush' Value='{DynamicResource BrBorderStrong}'/>
        <Setter Property='BorderThickness' Value='1'/>
        <Setter Property='Padding' Value='9,6'/>
        <Setter Property='FontSize' Value='12.5'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='TextBox'>
                    <Border x:Name='Bd' CornerRadius='7'
                            Background='{TemplateBinding Background}'
                            BorderBrush='{TemplateBinding BorderBrush}'
                            BorderThickness='{TemplateBinding BorderThickness}'>
                        <ScrollViewer x:Name='PART_ContentHost' Margin='0' VerticalAlignment='Center'/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsKeyboardFocused' Value='True'>
                            <Setter TargetName='Bd' Property='BorderBrush' Value='{DynamicResource BgAccent}'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key='FluentSlider' TargetType='Slider'>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='VerticalAlignment' Value='Center'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='Slider'>
                    <Grid Height='24' Background='Transparent'>
                        <Border Height='4' CornerRadius='2' VerticalAlignment='Center'
                                Background='{DynamicResource BgToggleOff}'/>
                        <Track x:Name='PART_Track'>
                            <Track.DecreaseRepeatButton>
                                <RepeatButton Command='Slider.DecreaseLarge' Focusable='False'>
                                    <RepeatButton.Template>
                                        <ControlTemplate TargetType='RepeatButton'>
                                            <Border Height='4' CornerRadius='2' VerticalAlignment='Center'
                                                    Background='{DynamicResource BgAccent}'/>
                                        </ControlTemplate>
                                    </RepeatButton.Template>
                                </RepeatButton>
                            </Track.DecreaseRepeatButton>
                            <Track.IncreaseRepeatButton>
                                <RepeatButton Command='Slider.IncreaseLarge' Focusable='False'>
                                    <RepeatButton.Template>
                                        <ControlTemplate TargetType='RepeatButton'>
                                            <Border Height='4' Background='Transparent'/>
                                        </ControlTemplate>
                                    </RepeatButton.Template>
                                </RepeatButton>
                            </Track.IncreaseRepeatButton>
                            <Track.Thumb>
                                <Thumb>
                                    <Thumb.Template>
                                        <ControlTemplate TargetType='Thumb'>
                                            <Grid Width='18' Height='18'>
                                                <Ellipse Fill='{DynamicResource BgCard}'
                                                         Stroke='{DynamicResource BrBorderStrong}' StrokeThickness='1'/>
                                                <Ellipse x:Name='Dot' Width='10' Height='10'
                                                         Fill='{DynamicResource BgAccent}'/>
                                            </Grid>
                                            <ControlTemplate.Triggers>
                                                <Trigger Property='IsMouseOver' Value='True'>
                                                    <Setter TargetName='Dot' Property='Width' Value='12'/>
                                                    <Setter TargetName='Dot' Property='Height' Value='12'/>
                                                </Trigger>
                                            </ControlTemplate.Triggers>
                                        </ControlTemplate>
                                    </Thumb.Template>
                                </Thumb>
                            </Track.Thumb>
                        </Track>
                    </Grid>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType='ScrollBar'>
        <Setter Property='Width' Value='8'/>
        <Setter Property='Background' Value='Transparent'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='ScrollBar'>
                    <Grid Background='Transparent' Width='8'>
                        <Track x:Name='PART_Track' IsDirectionReversed='True'>
                            <Track.Thumb>
                                <Thumb>
                                    <Thumb.Template>
                                        <ControlTemplate TargetType='Thumb'>
                                            <Border CornerRadius='4' Margin='1,2'
                                                    Background='{DynamicResource BgScrollThumb}' Opacity='0.55'/>
                                        </ControlTemplate>
                                    </Thumb.Template>
                                </Thumb>
                            </Track.Thumb>
                        </Track>
                    </Grid>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

</ResourceDictionary>";

            var dict = (ResourceDictionary)XamlReader.Parse(xaml);
            res.MergedDictionaries.Add(dict);
        }
    }
}
