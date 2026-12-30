using System.Diagnostics;

namespace SmoothZoom;

internal sealed class ZoomEngine : IDisposable
{
    private const float MinZoom = 1.0f;
    private const float MaxZoom = 8.0f;

    private readonly object _lock = new();
    private float _targetZoom = 1.0f;
    private float _currentZoom = 1.0f;
    private double _smoothCursorX;
    private double _smoothCursorY;
    private bool _hasCursorInit;
    private bool _isTransformed;

    private readonly Thread _renderThread;
    private readonly AutoResetEvent _wakeEvent = new(false);
    private volatile bool _running = true;

    public float CurrentZoom => _currentZoom;
    public event Action<float>? ZoomChanged;

    public ZoomEngine()
    {
        if (!NativeMethods.MagInitialize())
        {
            throw new InvalidOperationException("Failed to initialize Windows Magnification API.");
        }

        _renderThread = new Thread(RenderLoop)
        {
            IsBackground = true,
            Priority = ThreadPriority.Highest,
            Name = "SmoothZoom-Render"
        };
        _renderThread.Start();
    }

    public void ApplyScale(double scaleFactor)
    {
        lock (_lock)
        {
            float next = _targetZoom * (float)scaleFactor;
            _targetZoom = Math.Clamp(next, MinZoom, MaxZoom);
        }
        _wakeEvent.Set();
    }

    public void ResetZoom()
    {
        lock (_lock)
        {
            _targetZoom = 1.0f;
        }
        _wakeEvent.Set();
    }

    private void RenderLoop()
    {
        var sw = Stopwatch.StartNew();
        double lastTime = sw.Elapsed.TotalSeconds;

        while (_running)
        {
            double now = sw.Elapsed.TotalSeconds;
            double dt = Math.Clamp(now - lastTime, 0.001, 0.05);
            lastTime = now;

            float target;
            lock (_lock)
            {
                target = _targetZoom;
            }

            if (target <= 1.002f && _currentZoom <= 1.002f)
            {
                if (_isTransformed)
                {
                    _currentZoom = 1.0f;
                    NativeMethods.MagSetFullscreenTransform(1.0f, 0, 0);
                    _isTransformed = false;
                    _hasCursorInit = false;
                    ZoomChanged?.Invoke(1.0f);
                }

                // Idle with 0% CPU until next zoom event
                _wakeEvent.WaitOne(100);
                lastTime = sw.Elapsed.TotalSeconds;
                continue;
            }

            // Exponential smoothing (~120Hz buttery response)
            float zoomAlpha = 1.0f - MathF.Exp(-22.0f * (float)dt);
            _currentZoom += (target - _currentZoom) * zoomAlpha;
            if (_currentZoom < 1.001f && target <= 1.001f)
            {
                _currentZoom = 1.0f;
            }

            NativeMethods.GetCursorPos(out var pt);
            if (!_hasCursorInit)
            {
                _smoothCursorX = pt.X;
                _smoothCursorY = pt.Y;
                _hasCursorInit = true;
            }
            else
            {
                double panAlpha = 1.0 - Math.Exp(-28.0 * dt);
                _smoothCursorX += (pt.X - _smoothCursorX) * panAlpha;
                _smoothCursorY += (pt.Y - _smoothCursorY) * panAlpha;
            }

            int screenW = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXSCREEN);
            int screenH = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYSCREEN);

            double xOff = _smoothCursorX - (_smoothCursorX / _currentZoom);
            double yOff = _smoothCursorY - (_smoothCursorY / _currentZoom);

            double maxOffX = screenW - (screenW / (double)_currentZoom);
            double maxOffY = screenH - (screenH / (double)_currentZoom);

            int ix = (int)Math.Round(Math.Clamp(xOff, 0, Math.Max(0, maxOffX)));
            int iy = (int)Math.Round(Math.Clamp(yOff, 0, Math.Max(0, maxOffY)));

            NativeMethods.MagSetFullscreenTransform(_currentZoom, ix, iy);
            _isTransformed = true;
            ZoomChanged?.Invoke(_currentZoom);

            Thread.Sleep(6); // ~140-160Hz cap
        }
    }

    public void Dispose()
    {
        _running = false;
        _wakeEvent.Set();
        _renderThread.Join(500);
        if (_isTransformed)
        {
            NativeMethods.MagSetFullscreenTransform(1.0f, 0, 0);
        }
        NativeMethods.MagUninitialize();
        _wakeEvent.Dispose();
    }
}
