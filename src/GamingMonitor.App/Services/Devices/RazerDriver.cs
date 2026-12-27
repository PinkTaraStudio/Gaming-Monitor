using System.Runtime.InteropServices;
using HidSharp;
using Microsoft.Win32.SafeHandles;
using PinkTara.GamingMonitor.Models;

namespace PinkTara.GamingMonitor.Services.Devices;

/// <summary>
/// Batería de los ratones y teclados inalámbricos de Razer. Solo pregunta nivel y si está cargando.
/// Protocolo documentado por el proyecto libre OpenRazer.
/// </summary>
internal sealed class RazerDriver
{
    private const int Vendor = 0x1532, Size = 91;      // 1 byte de informe + 90 de mensaje
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(60), Asleep = TimeSpan.FromHours(2);
    private readonly Dictionary<int, (WirelessDeviceInfo Info, DateTime Seen)> _known = new();
    private DateTime _next;

    public IEnumerable<WirelessDeviceInfo> Poll()
    {
        var parts = DeviceList.Local.GetHidDevices(Vendor).ToList();
        var now = DateTime.UtcNow;
        if (now >= _next)
        {
            _next = now + Every;
            foreach (var group in parts.GroupBy(d => d.ProductID))
                if (Read(group.Key, group) is { } info) _known[group.Key] = (info, DateTime.UtcNow);
        }
        foreach (var pid in _known.Where(k => parts.All(p => p.ProductID != k.Key) || now - k.Value.Seen > Asleep).Select(k => k.Key).ToList()) _known.Remove(pid);
        return _known.Values.Select(v => v.Info).ToList();
    }

    private static WirelessDeviceInfo? Read(int pid, IEnumerable<HidDevice> parts)
    {
        foreach (var part in parts)
        {
            try
            {
                if (part.GetMaxFeatureReportLength() != Size) continue;
                using var handle = CreateFile(part.DevicePath, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);      // sin permiso de lectura: Windows no deja abrir un ratón de otra forma
                if (handle.IsInvalid) continue;
                foreach (byte id in new byte[] { 0x1F, 0x3F, 0xFF })
                {
                    if (Ask(handle, id, 0x80) is not { } level) continue;
                    if (level == 0) return null;       // está dormido
                    string name = SafeName(part) ?? $"Razer {pid:X4}";
                    return new WirelessDeviceInfo
                    {
                        DeviceKey = $"razer:{pid:X4}", HardwareId = $"1532:{pid:X4}", OriginalName = name, DisplayName = name, Category = Kind(name),
                        ConnectionType = "USB / Wireless", IsConnected = true, SupportsBattery = true,
                        BatteryPercent = (int)Math.Round(level * 100 / 255.0), IsCharging = Ask(handle, id, 0x84) == 1
                    };
                }
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or NotSupportedException or TimeoutException) { }
        }
        return null;
    }

    private static byte? Ask(SafeFileHandle handle, byte transaction, byte command)
    {
        var message = Build(transaction, command);
        if (!HidD_SetFeature(handle, message, Size)) return null;
        for (int i = 0; i < 4; i++)
        {
            Thread.Sleep(35);
            var answer = new byte[Size];
            if (!HidD_GetFeature(handle, answer, Size)) return null;
            if (answer[7] != 0x07 || answer[8] != command) continue;
            if (answer[1] == 2) return answer[10];
            if (answer[1] is 3 or 5) return null;      // no lo entiende: no tiene batería
        }
        return null;
    }

    internal static byte[] Build(byte transaction, byte command)
    {
        var m = new byte[Size];
        m[2] = transaction; m[6] = 2; m[7] = 0x07; m[8] = command;
        byte crc = 0; for (int i = 3; i < 89; i++) crc ^= m[i];
        m[89] = crc;
        return m;
    }

    private static DeviceCategory Kind(string name)
    {
        var n = name.ToLowerInvariant();
        if (n.Contains("blackwidow") || n.Contains("deathstalker") || n.Contains("huntsman") || n.Contains("keyboard")) return DeviceCategory.Keyboard;
        if (n.Contains("blackshark") || n.Contains("barracuda") || n.Contains("kraken") || n.Contains("nari")) return DeviceCategory.Headset;
        return DeviceCategory.Mouse;
    }

    private static string? SafeName(HidDevice d) { try { return d.GetProductName(); } catch { return null; } }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint mode, uint flags, IntPtr template);
    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] private static extern bool HidD_SetFeature(SafeFileHandle handle, byte[] report, int length);
    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] private static extern bool HidD_GetFeature(SafeFileHandle handle, byte[] report, int length);
}
