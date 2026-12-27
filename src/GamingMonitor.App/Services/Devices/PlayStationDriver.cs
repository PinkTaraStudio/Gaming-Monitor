using HidSharp;
using PinkTara.GamingMonitor.Models;

namespace PinkTara.GamingMonitor.Services.Devices;

/// <summary>
/// Batería de los mandos DualSense, DualSense Edge y DualShock 4, por cable o Bluetooth.
/// Por Bluetooth el mando solo cuenta su batería cuando un juego o Steam lo está usando en modo completo.
/// No se cambia ese modo desde aquí, porque algunos juegos dejarían de reconocer el mando.
/// </summary>
public sealed class PlayStationDriver
{
    private const int Sony = 0x054C;

    public IEnumerable<WirelessDeviceInfo> PollControllers()
    {
        var results = new List<WirelessDeviceInfo>();
        int count = 0;
        foreach (var device in DeviceList.Local.GetHidDevices(Sony))
        {
            string? name = device.ProductID switch { 0x0CE6 => "DualSense PS5", 0x0DF2 => "DualSense Edge", 0x05C4 or 0x09CC or 0x0BA0 => "DualShock 4", _ => null };
            if (name is null) continue;
            bool ds4 = name == "DualShock 4", bluetooth = device.DevicePath.Contains("{00001124", StringComparison.OrdinalIgnoreCase);
            int? percent = null; bool charging = false;
            try
            {
                int length = device.GetMaxInputReportLength();
                if (length < 60) continue;       // las otras piezas del mando (sonido, panel táctil)
                using var stream = device.Open();
                stream.ReadTimeout = 120;
                var report = new byte[Math.Max(64, length)];
                int read = stream.Read(report, 0, report.Length);
                (percent, charging) = Battery(report, read, ds4, bluetooth);
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or TimeoutException or NotSupportedException) { }

            results.Add(new WirelessDeviceInfo
            {
                DeviceKey = $"playstation:{device.ProductID:X4}:{count++}", HardwareId = $"{Sony:X4}:{device.ProductID:X4}", OriginalName = name, DisplayName = name,
                Category = DeviceCategory.DualSenseController, ConnectionType = bluetooth ? "Bluetooth" : "USB", IsConnected = true,
                SupportsBattery = percent.HasValue, BatteryPercent = percent, IsCharging = charging
            });
        }
        return results;
    }

    internal static (int? Percent, bool Charging) Battery(byte[] r, int read, bool ds4, bool bluetooth)
    {
        int at = ds4 ? bluetooth ? (r[0] == 0x11 ? 32 : -1) : (r[0] == 0x01 ? 30 : -1)
                     : bluetooth ? (r[0] == 0x31 ? 54 : -1) : (r[0] == 0x01 ? 53 : -1);
        if (at < 0 || read <= at) return (null, false);
        int level = r[at] & 0x0F, state = r[at] >> 4;
        if (ds4)
        {
            bool cable = (state & 1) != 0;
            return cable ? (level >= 10 ? 100 : level * 10 + 5, level < 11) : (level >= 10 ? 100 : level * 10 + 5, false);
        }
        return state switch { 0 => (Math.Min(100, level * 10 + 5), false), 1 => (Math.Min(100, level * 10 + 5), true), 2 => (100, true), _ => (null, false) };
    }
}
