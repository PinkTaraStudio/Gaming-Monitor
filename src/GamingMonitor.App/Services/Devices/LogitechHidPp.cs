using System.Diagnostics;
using System.Text;
using HidSharp;
using PinkTara.GamingMonitor.Models;

namespace PinkTara.GamingMonitor.Services.Devices;

/// <summary>
/// Batería de ratones, teclados y cascos Logitech por HID++ 2.0, con cable o a través de su receptor USB.
/// Solo hace preguntas (batería, nombre y tipo); nunca cambia nada del dispositivo.
/// </summary>
internal sealed class LogitechHidPp
{
    private const byte Client = 0x0D;      // distingue nuestras respuestas de las de otros programas
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(60), Asleep = TimeSpan.FromHours(2);
    private static readonly HashSet<int> Receivers = new() { 0xC52B, 0xC531, 0xC532, 0xC534, 0xC537, 0xC539, 0xC53A, 0xC53D, 0xC53F, 0xC541, 0xC542, 0xC545, 0xC547, 0xC548, 0xC54D };
    private readonly Dictionary<string, (WirelessDeviceInfo Info, DateTime Seen)> _known = new();
    private DateTime _next;

    public static bool IsReceiver(int pid) => Receivers.Contains(pid);

    public IEnumerable<WirelessDeviceInfo> Poll(IReadOnlyList<HidDevice> all)
    {
        var now = DateTime.UtcNow;
        // Se pregunta una vez por minuto: preguntar más no deja dormir al ratón y le gasta la batería.
        if (now >= _next)
        {
            _next = now + Every;
            foreach (var group in all.GroupBy(d => d.ProductID))
                foreach (var info in Read(group.Key, group)) _known[info.DeviceKey] = (info, DateTime.UtcNow);
        }
        var plugged = all.Select(d => d.ProductID).ToHashSet();
        foreach (var key in _known.Where(k => !plugged.Contains(k.Value.Info.ProductId()) || now - k.Value.Seen > Asleep).Select(k => k.Key).ToList()) _known.Remove(key);
        return _known.Values.Select(v => v.Info).ToList();
    }

    private static IEnumerable<WirelessDeviceInfo> Read(int pid, IEnumerable<HidDevice> parts)
    {
        var found = new List<WirelessDeviceInfo>();
        foreach (var part in parts)
        {
            try
            {
                // Los mensajes largos (20 bytes) van por su propio canal. Lo que va por Bluetooth ya lo lee Windows.
                if (part.DevicePath.Contains("{00001812", StringComparison.OrdinalIgnoreCase)) continue;
                if (part.GetMaxOutputReportLength() != 20 || part.GetMaxInputReportLength() != 20) continue;
                using var stream = part.Open();
                stream.WriteTimeout = 150;
                var line = new Line(stream);
                foreach (var index in IsReceiver(pid) ? new byte[] { 1, 2, 3, 4, 5, 6 } : new byte[] { 0xFF })
                    if (ReadOne(line, pid, index, part) is { } info) found.Add(info);
                if (found.Count > 0) break;
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or TimeoutException or NotSupportedException) { }
        }
        return found;
    }

    private static WirelessDeviceInfo? ReadOne(Line line, int pid, byte index, HidDevice part)
    {
        int? percent = null, mv = null; bool charging = false;
        if (line.Feature(index, 0x1004) is byte unified && line.Ask(index, unified, 1) is { } u)
        {
            // Algunos dan el tanto por ciento y otros solo el nivel (lleno, bien, bajo, crítico).
            percent = u[4] is > 0 and <= 100 ? u[4] : (u[5] & 8) != 0 ? 90 : (u[5] & 4) != 0 ? 50 : (u[5] & 2) != 0 ? 20 : (u[5] & 1) != 0 ? 5 : null;
            charging = u[6] is 1 or 2 or 3;
        }
        else if (line.Feature(index, 0x1000) is byte status && line.Ask(index, status, 0) is { } s)
        {
            if (s[4] is > 0 and <= 100) percent = s[4];
            charging = s[6] is >= 1 and <= 4;
        }
        else if (line.Feature(index, 0x1001) is byte voltage && line.Ask(index, voltage, 0) is { } v)
        {
            int read = (v[4] << 8) | v[5];
            if (read is > 3000 and < 4500) { mv = read; percent = FromVoltage(read); charging = (v[6] & 0x80) != 0; }
        }
        if (percent is null) return null;

        var (name, kind) = Describe(line, index);
        name ??= SafeName(part) ?? $"Logitech {pid:X4}";
        return new WirelessDeviceInfo
        {
            DeviceKey = $"logi:{pid:X4}:{index:X2}", HardwareId = $"046D:{pid:X4}", OriginalName = name, DisplayName = name, Category = kind,
            ConnectionType = IsReceiver(pid) ? "Logitech USB receiver" : "USB / Wireless", IsConnected = true, SupportsBattery = true,
            BatteryPercent = percent, VoltageMv = mv, IsCharging = charging
        };
    }

    private static (string? Name, DeviceCategory Kind) Describe(Line line, byte index)
    {
        if (line.Feature(index, 0x0005) is not byte f) return (null, DeviceCategory.OtherWireless);
        var text = new StringBuilder();
        if (line.Ask(index, f, 0) is { } count)
            for (int at = 0; at < Math.Min((int)count[4], 64);)
            {
                if (line.Ask(index, f, 1, (byte)at) is not { } chunk) break;
                for (int i = 4; i < 20 && at < count[4]; i++, at++) if (chunk[i] is >= 32 and < 127) text.Append((char)chunk[i]);
            }
        var kind = line.Ask(index, f, 2) is { } type ? type[4] switch { 0 or 2 => DeviceCategory.Keyboard, 3 or 4 or 5 => DeviceCategory.Mouse, 8 => DeviceCategory.Headset, _ => DeviceCategory.OtherWireless } : DeviceCategory.OtherWireless;
        return (text.Length > 0 ? text.ToString().Trim() : null, kind);
    }

    internal static int FromVoltage(int mv)
    {
        (int Mv, int Pct)[] curve = { (3500, 0), (3600, 5), (3680, 10), (3740, 20), (3770, 30), (3790, 40), (3820, 50), (3870, 60), (3920, 70), (3980, 80), (4060, 90), (4180, 100) };
        if (mv <= curve[0].Mv) return 0;
        for (int i = 1; i < curve.Length; i++)
            if (mv <= curve[i].Mv) return curve[i - 1].Pct + (curve[i].Pct - curve[i - 1].Pct) * (mv - curve[i - 1].Mv) / (curve[i].Mv - curve[i - 1].Mv);
        return 100;
    }

    private static string? SafeName(HidDevice d) { try { return d.GetProductName(); } catch { return null; } }

    private sealed class Line(HidStream stream)
    {
        public byte? Feature(byte index, int id) => Ask(index, 0, 0, (byte)(id >> 8), (byte)id) is { } r && r[4] != 0 ? r[4] : null;

        /// <summary>Hace una pregunta y espera su respuesta un momento. Sin respuesta (dormido o no está), null.</summary>
        public byte[]? Ask(byte index, byte feature, int function, byte p0 = 0, byte p1 = 0)
        {
            var message = new byte[20];
            message[0] = 0x11; message[1] = index; message[2] = feature; message[3] = (byte)((function << 4) | Client); message[4] = p0; message[5] = p1;
            var clock = Stopwatch.StartNew();
            try
            {
                stream.Write(message);
                while (clock.ElapsedMilliseconds < 220)
                {
                    stream.ReadTimeout = (int)Math.Max(10, 220 - clock.ElapsedMilliseconds);
                    var answer = new byte[20];
                    if (stream.Read(answer, 0, 20) < 7 || answer[0] != 0x11 || answer[1] != index) continue;
                    if (answer[2] == feature && answer[3] == message[3]) return answer;
                    if (answer[2] == 0xFF && answer[3] == feature && answer[4] == message[3]) return null;     // «no lo tengo»
                }
            }
            catch (TimeoutException) { }
            return null;
        }
    }
}

internal static class HardwareIds
{
    public static int ProductId(this WirelessDeviceInfo d) => int.Parse(d.HardwareId.AsSpan(d.HardwareId.IndexOf(':') + 1), System.Globalization.NumberStyles.HexNumber);
}
