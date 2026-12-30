using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SmoothZoom
{
    static class Program
    {
        public const string ShowUiEventName = "SmoothZoom_ShowUI_Event";
        private static readonly string LogPath = Path.Combine(Path.GetTempPath(), "SmoothZoom.log");

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

        public static void Log(string msg)
        {
            try
            {
                File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + msg + Environment.NewLine);
            }
            catch { }
        }

        [STAThread]
        static void Main(string[] args)
        {
            try { SetCurrentProcessExplicitAppUserModelID("SmoothZoom.App"); } catch { }

            bool restarting = false;
            bool showUi = false;
            int tab = 0;

            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i];
                    if (string.Equals(a, "--restarting", StringComparison.OrdinalIgnoreCase))
                        restarting = true;
                    else if (string.Equals(a, "--show-ui", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(a, "--settings", StringComparison.OrdinalIgnoreCase))
                        showUi = true;
                    else if (string.Equals(a, "--tab", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        string t = args[++i].ToLowerInvariant();
                        if (t == "speed" || t == "1") tab = 1;
                        else if (t == "apps" || t == "2") tab = 2;
                        else if (t == "advanced" || t == "3") tab = 3;
                        else tab = 0;
                    }
                }
            }

            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
            {
                Log("UI ThreadException: " + e.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                Log("UnhandledException: " + e.ExceptionObject);
            };

            bool createdNew;
            using (var mutex = new Mutex(true, "SmoothZoom_SingleInstance_Mutex", out createdNew))
            {
                if (!createdNew)
                {
                    if (!restarting)
                    {
                        try
                        {
                            using (var evt = EventWaitHandle.OpenExisting(ShowUiEventName))
                            {
                                evt.Set();
                            }
                        }
                        catch { }
                        return;
                    }
                    try
                    {
                        if (!mutex.WaitOne(5000, false)) return;
                    }
                    catch (AbandonedMutexException) { }
                }

                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.Run(new TrayApp(showUi, tab));
                }
                catch (Exception ex)
                {
                    Log("Fatal Main exception: " + ex);
                    MessageBox.Show("SmoothZoom lỗi khởi động:\n" + ex.Message + "\n\nLog: " + LogPath, "SmoothZoom", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally
                {
                    try { mutex.ReleaseMutex(); } catch { }
                }
            }
        }
    }
}
