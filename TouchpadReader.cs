using System.Runtime.InteropServices;

namespace SmoothZoom;

internal sealed class TouchpadReader : IDisposable
{
    private const ushort HID_USAGE_PAGE_GENERIC = 0x01;
    private const ushort HID_USAGE_GENERIC_X = 0x30;
    private const ushort HID_USAGE_GENERIC_Y = 0x31;

    private const ushort HID_USAGE_PAGE_DIGITIZER = 0x0D;
    private const ushort HID_USAGE_DIGITIZER_TOUCH_PAD = 0x05;
    private const ushort HID_USAGE_DIGITIZER_TIP_SWITCH = 0x42;
    private const ushort HID_USAGE_DIGITIZER_CONTACT_ID = 0x51;
    private const ushort HID_USAGE_DIGITIZER_CONTACT_COUNT = 0x54;

    private readonly Dictionary<IntPtr, DeviceInfo> _devices = new();
    private double? _prevDistance;
    private double? _gestureStartDistance;
    private bool _pinchEngaged;

    public bool Enabled { get; set; } = true;
    public event Action<double>? OnPinchScale;

    private sealed class DeviceInfo
    {
        public IntPtr PreparsedData;
        public ushort[] ContactLinkCollections = Array.Empty<ushort>();
        public int MaxX = 1;
        public int MaxY = 1;
    }

    public bool Register(IntPtr hwnd)
    {
        var rid = new NativeMethods.RAWINPUTDEVICE[]
        {
            new()
            {
                usUsagePage = HID_USAGE_PAGE_DIGITIZER,
                usUsage = HID_USAGE_DIGITIZER_TOUCH_PAD,
                dwFlags = NativeMethods.RIDEV_INPUTSINK,
                hwndTarget = hwnd
            }
        };

        return NativeMethods.RegisterRawInputDevices(rid, (uint)rid.Length, (uint)Marshal.SizeOf<NativeMethods.RAWINPUTDEVICE>());
    }

    public void ProcessRawInput(IntPtr hRawInput)
    {
        if (!Enabled) return;

        uint dwSize = 0;
        NativeMethods.GetRawInputData(hRawInput, NativeMethods.RID_INPUT, IntPtr.Zero, ref dwSize, (uint)Marshal.SizeOf<NativeMethods.RAWINPUTHEADER>());
        if (dwSize == 0) return;

        IntPtr buffer = Marshal.AllocHGlobal((int)dwSize);
        try
        {
            if (NativeMethods.GetRawInputData(hRawInput, NativeMethods.RID_INPUT, buffer, ref dwSize, (uint)Marshal.SizeOf<NativeMethods.RAWINPUTHEADER>()) != dwSize)
                return;

            var header = Marshal.PtrToStructure<NativeMethods.RAWINPUTHEADER>(buffer);
            if (header.dwType != NativeMethods.RIM_TYPEHID)
                return;

            int headerSize = Marshal.SizeOf<NativeMethods.RAWINPUTHEADER>();
            var rawHid = Marshal.PtrToStructure<NativeMethods.RAWHID>(buffer + headerSize);
            if (rawHid.dwSizeHid == 0 || rawHid.dwCount == 0)
                return;

            if (!_devices.TryGetValue(header.hDevice, out var devInfo))
            {
                devInfo = LoadDeviceInfo(header.hDevice);
                if (devInfo == null) return;
                _devices[header.hDevice] = devInfo;
            }

            int dataOffset = headerSize + Marshal.SizeOf<NativeMethods.RAWHID>();
            byte[] report = new byte[rawHid.dwSizeHid];

            for (int i = 0; i < rawHid.dwCount; i++)
            {
                Marshal.Copy(buffer + dataOffset + i * (int)rawHid.dwSizeHid, report, 0, (int)rawHid.dwSizeHid);
                ParseReport(devInfo, report);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private void ParseReport(DeviceInfo dev, byte[] report)
    {
        var activeContacts = new List<(double x, double y)>(4);

        foreach (ushort lc in dev.ContactLinkCollections)
        {
            // Check Tip Switch (button)
            uint usageCount = 8;
            ushort[] usages = new ushort[8];
            int status = NativeMethods.HidP_GetUsages(
                NativeMethods.HidP_Input,
                HID_USAGE_PAGE_DIGITIZER,
                lc,
                usages,
                ref usageCount,
                dev.PreparsedData,
                report,
                (uint)report.Length);

            bool tipDown = false;
            if (status == NativeMethods.HIDP_STATUS_SUCCESS)
            {
                for (int u = 0; u < usageCount; u++)
                {
                    if (usages[u] == HID_USAGE_DIGITIZER_TIP_SWITCH)
                    {
                        tipDown = true;
                        break;
                    }
                }
            }

            if (!tipDown) continue;

            if (NativeMethods.HidP_GetUsageValue(NativeMethods.HidP_Input, HID_USAGE_PAGE_GENERIC, lc, HID_USAGE_GENERIC_X, out uint rawX, dev.PreparsedData, report, (uint)report.Length) == NativeMethods.HIDP_STATUS_SUCCESS &&
                NativeMethods.HidP_GetUsageValue(NativeMethods.HidP_Input, HID_USAGE_PAGE_GENERIC, lc, HID_USAGE_GENERIC_Y, out uint rawY, dev.PreparsedData, report, (uint)report.Length) == NativeMethods.HIDP_STATUS_SUCCESS)
            {
                // Normalize to 0..1000 preserving aspect ratio approximately
                double nx = (double)rawX / dev.MaxX * 1000.0;
                double ny = (double)rawY / dev.MaxY * 1000.0;
                activeContacts.Add((nx, ny));
            }
        }

        if (activeContacts.Count == 2)
        {
            double dx = activeContacts[1].x - activeContacts[0].x;
            double dy = activeContacts[1].y - activeContacts[0].y;
            double dist = Math.Sqrt(dx * dx + dy * dy);

            if (dist < 10.0) return; // Too close to measure reliably

            if (_gestureStartDistance == null)
            {
                _gestureStartDistance = dist;
                _prevDistance = dist;
                _pinchEngaged = false;
                return;
            }

            if (!_pinchEngaged)
            {
                double totalChange = Math.Abs(dist - _gestureStartDistance.Value) / _gestureStartDistance.Value;
                if (totalChange > 0.035) // 3.5% threshold prevents accidental zoom during 2-finger scroll
                {
                    _pinchEngaged = true;
                    _prevDistance = dist;
                }
                return;
            }

            if (_prevDistance.HasValue && _prevDistance.Value > 0)
            {
                double scale = dist / _prevDistance.Value;
                // Clamp extreme single-frame spikes
                if (scale > 0.7 && scale < 1.4 && Math.Abs(scale - 1.0) > 0.0005)
                {
                    OnPinchScale?.Invoke(scale);
                }
            }
            _prevDistance = dist;
        }
        else
        {
            _prevDistance = null;
            _gestureStartDistance = null;
            _pinchEngaged = false;
        }
    }

    private static DeviceInfo? LoadDeviceInfo(IntPtr hDevice)
    {
        uint size = 0;
        NativeMethods.GetRawInputDeviceInfo(hDevice, NativeMethods.RIDI_PREPARSEDDATA, IntPtr.Zero, ref size);
        if (size == 0) return null;

        IntPtr preparsed = Marshal.AllocHGlobal((int)size);
        if (NativeMethods.GetRawInputDeviceInfo(hDevice, NativeMethods.RIDI_PREPARSEDDATA, preparsed, ref size) == uint.MaxValue)
        {
            Marshal.FreeHGlobal(preparsed);
            return null;
        }

        if (NativeMethods.HidP_GetCaps(preparsed, out var caps) != NativeMethods.HIDP_STATUS_SUCCESS)
        {
            Marshal.FreeHGlobal(preparsed);
            return null;
        }

        ushort valCapsLen = caps.NumberInputValueCaps;
        var valCaps = new NativeMethods.HIDP_VALUE_CAPS[valCapsLen];
        if (NativeMethods.HidP_GetValueCaps(NativeMethods.HidP_Input, valCaps, ref valCapsLen, preparsed) != NativeMethods.HIDP_STATUS_SUCCESS)
        {
            Marshal.FreeHGlobal(preparsed);
            return null;
        }

        var linkCollections = new HashSet<ushort>();
        int maxX = 1, maxY = 1;

        for (int i = 0; i < valCapsLen; i++)
        {
            var vc = valCaps[i];
            if (vc.UsagePage == HID_USAGE_PAGE_GENERIC && vc.LinkCollection > 0)
            {
                ushort usage = vc.IsRange ? vc.UsageMin : vc.UsageMin;
                if (usage == HID_USAGE_GENERIC_X)
                {
                    linkCollections.Add(vc.LinkCollection);
                    if (vc.LogicalMax > maxX) maxX = vc.LogicalMax;
                }
                else if (usage == HID_USAGE_GENERIC_Y)
                {
                    linkCollections.Add(vc.LinkCollection);
                    if (vc.LogicalMax > maxY) maxY = vc.LogicalMax;
                }
            }
        }

        if (linkCollections.Count == 0)
        {
            Marshal.FreeHGlobal(preparsed);
            return null;
        }

        return new DeviceInfo
        {
            PreparsedData = preparsed,
            ContactLinkCollections = linkCollections.OrderBy(x => x).ToArray(),
            MaxX = maxX,
            MaxY = maxY
        };
    }

    public void Dispose()
    {
        foreach (var dev in _devices.Values)
        {
            if (dev.PreparsedData != IntPtr.Zero)
                Marshal.FreeHGlobal(dev.PreparsedData);
        }
        _devices.Clear();
    }
}
