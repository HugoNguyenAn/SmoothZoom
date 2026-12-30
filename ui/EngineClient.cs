using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace SmoothZoom
{
    public class EngineStatus
    {
        public bool Connected;
        public int Pid;
        public string Version = "";
        public bool Enabled = true;
        public int ZoomPercent = 100;
        public bool IsZoomed;
        public string Foreground = "";
        public bool GlobalZoomMode;
        public bool ExcludeTaskbarMode;
        public bool StraightZoomMode = true;
        public bool CursorPanEnabled;
        public List<string> PendingUi = new List<string>();
    }

    public class EngineClient : IDisposable
    {
        private readonly string _baseDir;
        private readonly string _scriptPath;
        private readonly string _pythonwPath;
        private readonly object _lock = new object();
        private Process _proc;
        private int _port;
        private bool _disposed;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();

        public int Port { get { return _port; } }
        public int EnginePid { get { try { return _proc != null && !_proc.HasExited ? _proc.Id : 0; } catch { return 0; } } }

        public EngineClient(string baseDir)
        {
            _baseDir = baseDir;
            _scriptPath = Path.Combine(baseDir, "smooth_zoom.py");
            _pythonwPath = FindPythonw();
            _port = FindFreePort();
        }

        private static string FindPythonw()
        {
            string local = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Programs\Python\Python312\pythonw.exe");
            if (File.Exists(local)) return local;

            try
            {
                var psi = new ProcessStartInfo("where.exe", "pythonw.exe")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true
                };
                using (var p = Process.Start(psi))
                {
                    string outStr = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(2000);
                    foreach (string line in outStr.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (File.Exists(line.Trim())) return line.Trim();
                    }
                }
            }
            catch { }
            return "pythonw.exe";
        }

        private static int FindFreePort()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return port;
        }

        public bool EnsureRunning()
        {
            lock (_lock)
            {
                if (_disposed) return false;
                try
                {
                    if (_proc != null && !_proc.HasExited) return true;
                }
                catch { }

                try
                {
                    _port = FindFreePort();
                    int myPid = Process.GetCurrentProcess().Id;
                    string args = "\"" + _scriptPath + "\" --engine --ipc-port " + _port + " --parent-pid " + myPid;
                    var psi = new ProcessStartInfo(_pythonwPath, args)
                    {
                        WorkingDirectory = _baseDir,
                        CreateNoWindow = true,
                        UseShellExecute = false
                    };
                    _proc = Process.Start(psi);
                    return _proc != null;
                }
                catch (Exception ex)
                {
                    Program.Log("EngineClient.EnsureRunning failed: " + ex.Message);
                    return false;
                }
            }
        }

        public void RestartEngine()
        {
            StopEngine(true);
            Thread.Sleep(250);
            EnsureRunning();
        }

        private Dictionary<string, object> SendCommand(object payload, int timeoutMs)
        {
            int port;
            lock (_lock) { port = _port; }
            if (port <= 0) return null;

            try
            {
                using (var client = new TcpClient())
                {
                    var ar = client.BeginConnect(IPAddress.Loopback, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) return null;
                    client.EndConnect(ar);
                    client.ReceiveTimeout = timeoutMs;
                    client.SendTimeout = timeoutMs;

                    using (var stream = client.GetStream())
                    {
                        string req = _json.Serialize(payload) + "\n";
                        byte[] bytes = Encoding.UTF8.GetBytes(req);
                        stream.Write(bytes, 0, bytes.Length);
                        stream.Flush();

                        using (var sr = new StreamReader(stream, Encoding.UTF8, false, 1024, true))
                        {
                            string line = sr.ReadLine();
                            if (string.IsNullOrEmpty(line)) return null;
                            return _json.Deserialize<Dictionary<string, object>>(line);
                        }
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        public EngineStatus GetStatus()
        {
            var st = new EngineStatus();
            var resp = SendCommand(new Dictionary<string, object> { { "cmd", "status" } }, 350);
            if (resp == null) return st;

            st.Connected = true;
            st.Pid = ToInt(resp, "pid", EnginePid);
            st.Version = ToStr(resp, "version", "");
            st.Enabled = ToBool(resp, "enabled", true);
            st.ZoomPercent = ToInt(resp, "zoom_percent", 100);
            st.IsZoomed = ToBool(resp, "is_zoomed", false);
            st.Foreground = ToStr(resp, "foreground", "");
            st.GlobalZoomMode = ToBool(resp, "global_zoom_mode", false);
            st.ExcludeTaskbarMode = ToBool(resp, "exclude_taskbar_mode", false);
            st.StraightZoomMode = ToBool(resp, "straight_zoom_mode", true);
            st.CursorPanEnabled = ToBool(resp, "cursor_pan_enabled", false);

            object pending;
            if (resp.TryGetValue("pending_ui", out pending) && pending != null)
            {
                var arr = pending as System.Collections.IEnumerable;
                if (arr != null)
                {
                    foreach (object item in arr)
                    {
                        if (item != null) st.PendingUi.Add(item.ToString());
                    }
                }
            }
            return st;
        }

        public bool SetEnabled(bool enabled)
        {
            var r = SendCommand(new Dictionary<string, object> { { "cmd", "set_enabled" }, { "value", enabled } }, 500);
            return r != null && ToBool(r, "ok", false);
        }

        public bool ToggleEnabled()
        {
            var r = SendCommand(new Dictionary<string, object> { { "cmd", "toggle_enabled" } }, 500);
            return r != null && ToBool(r, "ok", false);
        }

        public bool ResetZoom()
        {
            var r = SendCommand(new Dictionary<string, object> { { "cmd", "reset" } }, 500);
            return r != null && ToBool(r, "ok", false);
        }

        public bool Reload()
        {
            var r = SendCommand(new Dictionary<string, object> { { "cmd", "reload" } }, 500);
            return r != null && ToBool(r, "ok", false);
        }

        public void StopEngine(bool waitForExit)
        {
            Process proc;
            lock (_lock) { proc = _proc; _proc = null; }
            if (proc == null) return;

            try
            {
                if (!proc.HasExited)
                {
                    SendCommand(new Dictionary<string, object> { { "cmd", "exit" } }, 400);
                    if (waitForExit && !proc.WaitForExit(1800))
                    {
                        try { proc.Kill(); } catch { }
                    }
                }
            }
            catch { }
            finally
            {
                try { proc.Dispose(); } catch { }
            }
        }

        public void Dispose()
        {
            lock (_lock) { _disposed = true; }
            StopEngine(true);
        }

        private static bool ToBool(Dictionary<string, object> d, string k, bool fb)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null)
            {
                try { return Convert.ToBoolean(v); } catch { }
            }
            return fb;
        }

        private static int ToInt(Dictionary<string, object> d, string k, int fb)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null)
            {
                try { return Convert.ToInt32(v); } catch { }
            }
            return fb;
        }

        private static string ToStr(Dictionary<string, object> d, string k, string fb)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null) return v.ToString();
            return fb;
        }
    }
}
