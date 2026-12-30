using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SmoothZoom
{
    public class OpenAppInfo
    {
        public string Exe { get; set; }
        public string FullPath { get; set; }
        public List<string> Titles { get; set; }
        public int WindowCount { get; set; }
        public bool IsForeground { get; set; }
        public bool IsOpen { get; set; }
        public IntPtr SampleHwnd { get; set; }
        public ImageSource Icon { get; set; }
        public bool IsSelected { get; set; }

        public OpenAppInfo()
        {
            Titles = new List<string>();
        }
    }

    public class SmoothZoomConfig
    {
        public const string StartupTaskName = "SmoothZoom_AdminStartup";
        public string BaseDir { get; private set; }
        public string ConfigPath { get; private set; }
        public string AppsPath { get; private set; }
        public string EngineScriptPath { get; private set; }

        private readonly Dictionary<string, Dictionary<string, string>> _sections =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        public SmoothZoomConfig(string baseDir)
        {
            BaseDir = baseDir;
            ConfigPath = Path.Combine(baseDir, "config.ini");
            AppsPath = Path.Combine(baseDir, "apps.txt");
            EngineScriptPath = Path.Combine(baseDir, "smooth_zoom.py");
            Load();
        }

        public void Load()
        {
            _sections.Clear();
            if (!File.Exists(ConfigPath)) return;
            string current = "";
            foreach (string rawLine in File.ReadAllLines(ConfigPath, Encoding.UTF8))
            {
                string line = rawLine.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("#") || line.StartsWith(";"))
                    continue;
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    current = line.Substring(1, line.Length - 2).Trim();
                    if (!_sections.ContainsKey(current))
                        _sections[current] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    continue;
                }
                int eq = line.IndexOf('=');
                if (eq > 0 && !string.IsNullOrEmpty(current))
                {
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    _sections[current][k] = v;
                }
            }
        }

        public string GetRaw(string section, string key, string fallback)
        {
            Dictionary<string, string> sec;
            if (_sections.TryGetValue(section, out sec))
            {
                string val;
                if (sec.TryGetValue(key, out val)) return val;
            }
            return fallback;
        }

        public double GetDouble(string section, string key, double fallback)
        {
            string raw = GetRaw(section, key, null);
            double v;
            if (!string.IsNullOrEmpty(raw) && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                return v;
            return fallback;
        }

        public int GetInt(string section, string key, int fallback)
        {
            string raw = GetRaw(section, key, null);
            int v;
            if (!string.IsNullOrEmpty(raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                return v;
            return fallback;
        }

        public bool GetBool(string section, string key, bool fallback)
        {
            return GetInt(section, key, fallback ? 1 : 0) != 0;
        }

        public void SetValue(string section, string key, string value)
        {
            Dictionary<string, string> sec;
            if (!_sections.TryGetValue(section, out sec))
            {
                sec = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                _sections[section] = sec;
            }
            sec[key] = value;
            Save();
        }

        public void SetDouble(string section, string key, double value, string format)
        {
            SetValue(section, key, value.ToString(format, CultureInfo.InvariantCulture));
        }

        public void SetBool(string section, string key, bool value)
        {
            SetValue(section, key, value ? "1" : "0");
        }

        public void Save()
        {
            var sb = new StringBuilder();
            string[] preferredOrder = new[] { "Zoom", "Touchpad", "EdgePan", "Hotkeys", "UI" };
            var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string secName in preferredOrder)
            {
                Dictionary<string, string> sec;
                if (_sections.TryGetValue(secName, out sec))
                {
                    WriteSection(sb, secName, sec);
                    written.Add(secName);
                }
            }
            foreach (var kv in _sections)
            {
                if (!written.Contains(kv.Key))
                {
                    WriteSection(sb, kv.Key, kv.Value);
                }
            }
            File.WriteAllText(ConfigPath, sb.ToString(), new UTF8Encoding(false));
        }

        private static void WriteSection(StringBuilder sb, string name, Dictionary<string, string> sec)
        {
            sb.Append("[").Append(name).AppendLine("]");
            foreach (var kv in sec)
            {
                sb.Append(kv.Key).Append(" = ").AppendLine(kv.Value);
            }
            sb.AppendLine();
        }

        public HashSet<string> LoadApps()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(AppsPath)) return set;
            foreach (string raw in File.ReadAllLines(AppsPath, Encoding.UTF8))
            {
                string s = raw.Trim();
                if (!string.IsNullOrEmpty(s) && !s.StartsWith("#"))
                    set.Add(s.ToLowerInvariant());
            }
            return set;
        }

        public void SaveApps(IEnumerable<string> apps)
        {
            var sorted = apps
                .Where(a => !string.IsNullOrWhiteSpace(a))
                .Select(a => a.Trim().ToLowerInvariant())
                .Distinct()
                .OrderBy(a => a)
                .ToList();
            var sb = new StringBuilder();
            sb.AppendLine("# Danh sach app bat pinch 2 ngon khong can Alt");
            foreach (string a in sorted) sb.AppendLine(a);
            File.WriteAllText(AppsPath, sb.ToString(), new UTF8Encoding(false));
        }

        public static bool IsStartupEnabled()
        {
            try
            {
                var psi = new ProcessStartInfo("schtasks", "/Query /TN \"" + StartupTaskName + "\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var p = Process.Start(psi))
                {
                    p.WaitForExit(3000);
                    return p.ExitCode == 0;
                }
            }
            catch { return false; }
        }

        public static bool SetStartupEnabled(bool enable, string exePath)
        {
            try
            {
                if (!enable)
                {
                    var psi = new ProcessStartInfo("schtasks", "/Delete /TN \"" + StartupTaskName + "\" /F")
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false
                    };
                    using (var p = Process.Start(psi))
                    {
                        p.WaitForExit(4000);
                        return p.ExitCode == 0;
                    }
                }

                string escapedExe = System.Security.SecurityElement.Escape(exePath);
                string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                    "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                    "  <Principals>\r\n" +
                    "    <Principal id=\"Author\">\r\n" +
                    "      <LogonType>InteractiveToken</LogonType>\r\n" +
                    "      <RunLevel>HighestAvailable</RunLevel>\r\n" +
                    "    </Principal>\r\n" +
                    "  </Principals>\r\n" +
                    "  <Settings>\r\n" +
                    "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
                    "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
                    "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
                    "    <AllowHardTerminate>true</AllowHardTerminate>\r\n" +
                    "    <StartWhenAvailable>false</StartWhenAvailable>\r\n" +
                    "    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n" +
                    "    <Enabled>true</Enabled>\r\n" +
                    "    <Hidden>false</Hidden>\r\n" +
                    "    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n" +
                    "    <Priority>7</Priority>\r\n" +
                    "  </Settings>\r\n" +
                    "  <Triggers>\r\n" +
                    "    <LogonTrigger>\r\n" +
                    "      <Enabled>true</Enabled>\r\n" +
                    "    </LogonTrigger>\r\n" +
                    "  </Triggers>\r\n" +
                    "  <Actions Context=\"Author\">\r\n" +
                    "    <Exec>\r\n" +
                    "      <Command>" + escapedExe + "</Command>\r\n" +
                    "    </Exec>\r\n" +
                    "  </Actions>\r\n" +
                    "</Task>";

                string tmpXml = Path.Combine(Path.GetTempPath(), "smoothzoom_startup_task.xml");
                File.WriteAllText(tmpXml, xml, Encoding.Unicode);
                try
                {
                    var psi = new ProcessStartInfo("schtasks", "/Create /TN \"" + StartupTaskName + "\" /XML \"" + tmpXml + "\" /F")
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        RedirectStandardError = true,
                        RedirectStandardOutput = true
                    };
                    using (var p = Process.Start(psi))
                    {
                        p.WaitForExit(5000);
                        return p.ExitCode == 0;
                    }
                }
                finally
                {
                    try { File.Delete(tmpXml); } catch { }
                }
            }
            catch { return false; }
        }
    }

    public static class WindowInspector
    {
        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
        public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hwnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextW(IntPtr hwnd, StringBuilder text, int maxCount);

        [DllImport("user32.dll")]
        private static extern int GetWindowTextLengthW(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern int GetWindowLongW(IntPtr hwnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(POINT pt);

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessageTimeoutW(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")]
        private static extern IntPtr GetClassLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("kernel32.dll")]
        private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageNameW(IntPtr hProc, uint flags, StringBuilder exeName, ref int size);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("user32.dll")]
        public static extern IntPtr SetWindowsHookExW(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll")]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int DWMWA_CLOAKED = 14;
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        private const uint GA_ROOT = 2;
        private const uint WM_GETICON = 0x007F;
        private const int GCLP_HICONSM = -34;
        private const int GCLP_HICON = -14;

        private static readonly HashSet<string> ExcludedExes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "applicationframehost.exe",
            "textinputhost.exe",
            "shellexperiencehost.exe",
            "startmenuexperiencehost.exe",
            "searchhost.exe",
            "lockapp.exe"
        };

        private static readonly Dictionary<string, ImageSource> IconCache =
            new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        public static string GetWindowTitle(IntPtr hwnd)
        {
            int len = GetWindowTextLengthW(hwnd);
            if (len <= 0) return "";
            var sb = new StringBuilder(len + 1);
            GetWindowTextW(hwnd, sb, sb.Capacity);
            return sb.ToString().Trim();
        }

        public static bool GetProcessExeInfo(uint pid, out string exeName, out string fullPath)
        {
            exeName = "";
            fullPath = "";
            if (pid == 0) return false;
            IntPtr hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (hProc == IntPtr.Zero) return false;
            try
            {
                var sb = new StringBuilder(1024);
                int sz = sb.Capacity;
                if (QueryFullProcessImageNameW(hProc, 0, sb, ref sz))
                {
                    fullPath = sb.ToString();
                    exeName = Path.GetFileName(fullPath).ToLowerInvariant();
                    return !string.IsNullOrEmpty(exeName);
                }
            }
            catch { }
            finally { CloseHandle(hProc); }
            return false;
        }

        public static bool GetWindowAtPoint(int x, int y, out IntPtr rootHwnd, out string exeName, out string fullPath, out string title)
        {
            rootHwnd = IntPtr.Zero;
            exeName = "";
            fullPath = "";
            title = "";
            IntPtr hwnd = WindowFromPoint(new POINT { X = x, Y = y });
            if (hwnd == IntPtr.Zero) return false;
            rootHwnd = GetAncestor(hwnd, GA_ROOT);
            if (rootHwnd == IntPtr.Zero) rootHwnd = hwnd;
            title = GetWindowTitle(rootHwnd);
            uint pid;
            GetWindowThreadProcessId(rootHwnd, out pid);
            GetProcessExeInfo(pid, out exeName, out fullPath);
            return !string.IsNullOrEmpty(exeName);
        }

        public static Dictionary<string, OpenAppInfo> QueryOpenApps(uint skipOwnPid)
        {
            var map = new Dictionary<string, OpenAppInfo>(StringComparer.OrdinalIgnoreCase);
            IntPtr fg = GetForegroundWindow();

            EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
            {
                if (!IsWindowVisible(hwnd)) return true;
                int exStyle = GetWindowLongW(hwnd, GWL_EXSTYLE);
                if ((exStyle & WS_EX_TOOLWINDOW) != 0) return true;
                string title = GetWindowTitle(hwnd);
                if (string.IsNullOrEmpty(title)) return true;

                int cloaked = 0;
                try
                {
                    if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0)
                        return true;
                }
                catch { }

                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0 || pid == skipOwnPid) return true;

                string exeName, fullPath;
                if (!GetProcessExeInfo(pid, out exeName, out fullPath)) return true;
                if (ExcludedExes.Contains(exeName)) return true;

                OpenAppInfo info;
                if (!map.TryGetValue(exeName, out info))
                {
                    info = new OpenAppInfo
                    {
                        Exe = exeName,
                        FullPath = fullPath,
                        IsOpen = true,
                        SampleHwnd = hwnd
                    };
                    map[exeName] = info;
                }
                info.WindowCount++;
                if (info.Titles.Count < 3 && !info.Titles.Contains(title))
                    info.Titles.Add(title);
                if (hwnd == fg) info.IsForeground = true;
                if (string.IsNullOrEmpty(info.FullPath) && !string.IsNullOrEmpty(fullPath))
                    info.FullPath = fullPath;
                return true;
            }, IntPtr.Zero);

            return map;
        }

        public static ImageSource GetAppIcon(string exeKey, string fullPath, IntPtr hwnd)
        {
            string cacheKey = !string.IsNullOrEmpty(fullPath) ? fullPath : exeKey;
            ImageSource cached;
            if (IconCache.TryGetValue(cacheKey, out cached)) return cached;

            ImageSource img = null;
            try
            {
                if (hwnd != IntPtr.Zero)
                {
                    IntPtr hIcon;
                    IntPtr r;
                    SendMessageTimeoutW(hwnd, WM_GETICON, new IntPtr(2), IntPtr.Zero, 2, 40, out r);
                    hIcon = r;
                    if (hIcon == IntPtr.Zero)
                    {
                        SendMessageTimeoutW(hwnd, WM_GETICON, new IntPtr(0), IntPtr.Zero, 2, 40, out r);
                        hIcon = r;
                    }
                    if (hIcon == IntPtr.Zero)
                    {
                        hIcon = GetClassLongPtr64(hwnd, GCLP_HICONSM);
                        if (hIcon == IntPtr.Zero) hIcon = GetClassLongPtr64(hwnd, GCLP_HICON);
                    }
                    if (hIcon != IntPtr.Zero)
                    {
                        img = Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(24, 24));
                        if (img.CanFreeze) img.Freeze();
                    }
                }
            }
            catch { }

            if (img == null && !string.IsNullOrEmpty(fullPath) && File.Exists(fullPath))
            {
                try
                {
                    using (Icon ico = Icon.ExtractAssociatedIcon(fullPath))
                    {
                        if (ico != null)
                        {
                            img = Imaging.CreateBitmapSourceFromHIcon(ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(24, 24));
                            if (img.CanFreeze) img.Freeze();
                        }
                    }
                }
                catch { }
            }

            if (img != null) IconCache[cacheKey] = img;
            return img;
        }
    }
}
