using System;
using System.Collections.Generic;
using System.Linq;
using HidSharp;
using PinkTara.GamingMonitor.Models;

namespace PinkTara.GamingMonitor.Services.Devices;

/// <summary>
/// Logitech HID++ 2.0 wireless battery & voltage driver.
/// Prioritizes Logitech G733 Gaming Headset (VID 0x046D, PID 0x0AFE / 0x0AB5)
/// and compatible Lightspeed wireless peripherals without fabricating values.
/// Reference architecture inspired by BatteryHub (GPL-3.0).
/// </summary>
public sealed class LogitechHidDriver
{
    public const int LogitechVendorId = 0x046D;
    private GHubG733Battery.Sample? _lastGHubSample;
    private DateTimeOffset _nextGHubRead;
    private readonly LogitechHidPp _hidPp = new();

    private static readonly Dictionary<int, (string Name, DeviceCategory Category)> KnownProducts = new()
    {
        [0x0B1F] = ("Logitech G733 Gaming Headset", DeviceCategory.Headset),
        [0x0AFE] = ("Logitech G733 Gaming Headset", DeviceCategory.Headset),
        [0x0AB5] = ("Logitech G733 Gaming Headset", DeviceCategory.Headset),
        [0x0A87] = ("Logitech G935 Wireless Headset", DeviceCategory.Headset),
        [0x0ABA] = ("Logitech G435 Wireless Headset", DeviceCategory.Headset),
        [0x0ADA] = ("Logitech G PRO X 2 LIGHTSPEED", DeviceCategory.Headset)
    };

    public IEnumerable<WirelessDeviceInfo> PollDevices()
    {
        var list = new List<WirelessDeviceInfo>();
        var hidDevices = DeviceList.Local.GetHidDevices(LogitechVendorId).ToList();
        var modern = _hidPp.Poll(hidDevices.Where(d => !IsG733(d.ProductID)).ToList()).ToList();
        list.AddRange(modern);

        // Group by ProductId + interface path root to avoid duplicate HID collections
        var grouped = hidDevices
            .Where(d => KnownProducts.ContainsKey(d.ProductID) && modern.All(m => m.ProductId() != d.ProductID))
            .GroupBy(d => d.ProductID)
            .ToList();

        foreach (var group in grouped)
        {
            int pid = group.Key;
            var first = group.First();
            string productName = KnownProducts.TryGetValue(pid, out var known)
                ? known.Name
                : SafeGetProductName(first) ?? $"Logitech HID ({pid:X4})";
            DeviceCategory category = KnownProducts.TryGetValue(pid, out known)
                ? known.Category
                : DeviceCategory.OtherWireless;

            int? batteryPercent = null;
            int? voltageMv = null;
            bool isCharging = false;
            bool supportsBattery = false;

            // Attempt HID++ short/long feature query on vendor-defined usage page (0xFF00 / 0xFF43)
            foreach (var candidate in group)
            {
                int? pct = null, mv = null; bool charging = false;
                if (IsG733(pid) && TryReadG733(candidate, out pct, out mv, out charging))
                {
                    batteryPercent = pct;
                    voltageMv = mv;
                    isCharging = charging;
                    supportsBattery = pct.HasValue;
                    break;
                }
            }

            bool batteryFromGHub=false;
            if(IsG733(pid) && voltageMv is int liveMv)
            {
                var now=DateTimeOffset.UtcNow;
                if(now>=_nextGHubRead)
                {
                    _nextGHubRead=now.AddSeconds(5);
                    _lastGHubSample=GHubG733Battery.Read(System.IO.Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LGHUB","settings.db"));
                }
                if(_lastGHubSample is { } sample && sample.IsUsable(now,liveMv))
                {
                    batteryPercent=sample.Percent;
                    batteryFromGHub=true;
                }
            }

            list.Add(new WirelessDeviceInfo
            {
                DeviceKey = $"logi:{LogitechVendorId:X4}:{pid:X4}",
                HardwareId = $"{LogitechVendorId:X4}:{pid:X4}",
                OriginalName = productName,
                DisplayName = productName,
                Category = category,
                ConnectionType = "USB Lightspeed / Wireless",
                IsConnected = true,
                SupportsBattery = supportsBattery,
                BatteryPercent = batteryPercent,
                BatteryFromGHub = batteryFromGHub,
                VoltageMv = voltageMv,
                IsCharging = isCharging
            });
        }

        return list;
    }

    private static bool IsG733(int pid) => pid is 0x0AFE or 0x0AB5 or 0x0B1F;

    // Model-specific ADC battery feature (0x1F20). Read-only HID++ requests.
    private static bool TryReadG733(HidDevice device, out int? percent, out int? mv, out bool charging)
    {
        percent = null; mv = null; charging = false;
        try
        {
            if (!device.DevicePath.Contains("&mi_03", StringComparison.OrdinalIgnoreCase)) return false;
            int outputLen = device.GetMaxOutputReportLength(), inputLen = device.GetMaxInputReportLength();
            if (inputLen < 20 || outputLen < 20 || inputLen > 512 || outputLen > 512) return false;
            using var stream = device.Open();
            stream.WriteTimeout = 150;
            stream.ReadTimeout = 100;
            var input = new byte[inputLen];
            bool Exchange(byte feature, byte functionClient, byte parameter1, byte parameter2)
            {
                var report = new byte[outputLen];
                report[0]=0x11; report[1]=0xFF; report[2]=feature; report[3]=functionClient;
                report[4]=parameter1; report[5]=parameter2;
                stream.Write(report);
                for (int i=0; i<5; i++)
                {
                    int n=stream.Read(input, 0, input.Length);
                    if (n>=7 && input[0]==0x11 && input[1]==0xFF &&
                        input[2]==feature && input[3]==functionClient) return true;
                }
                return false;
            }
            if (!Exchange(0, 0x0D, 0x1F, 0x20) || input[4]==0) return false;
            var batteryFeature = input[4];
            if (!Exchange(batteryFeature, 0x0D, 0, 0)) return false;
            int voltage = (input[4]<<8) | input[5];
            int state = input[6];
            if (state is not (1 or 3 or 7) || voltage is < 3000 or > 4500) return false;
            mv = voltage;
            charging = state is 3 or 7;
            // Approximation from headset voltage, not a percent sent by the receiver.
            int[] deciles = { 3399, 3575, 3649, 3700, 3728, 3757, 3790, 3841, 3891, 3956, 4030 };
            percent = state==7 ? 100 : InterpolateBattery(voltage, deciles);
            return true;
        }
        catch (System.IO.IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (TimeoutException) { return false; }
    }

    private static int InterpolateBattery(int value, int[] deciles)
    {
        if (value<=deciles[0]) return 0;
        for (int i=1; i<deciles.Length; i++)
            if (value<=deciles[i])
                return (int)Math.Round((i-1)*10 + 10.0*(value-deciles[i-1])/(deciles[i]-deciles[i-1]));
        return 100;
    }


    private static string? SafeGetProductName(HidDevice d)
    {
        try { return d.GetProductName(); }
        catch { return null; }
    }
}
