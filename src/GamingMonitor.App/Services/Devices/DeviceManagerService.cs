using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using PinkTara.GamingMonitor.Models;

namespace PinkTara.GamingMonitor.Services.Devices;

public sealed class DeviceManagerService
{
    private readonly SettingsService _settings;
    private readonly LogitechHidDriver _logitechDriver = new();
    private readonly XboxControllerDriver _xboxDriver = new();
    private readonly PlayStationDriver _playStationDriver = new();
    private readonly RazerDriver _razerDriver = new();
    private readonly BluetoothGattBatteryDriver _bleDriver = new();

    private readonly ConcurrentDictionary<string, WirelessDeviceInfo> _devices = new();
    private readonly string _historyPath;

    public DeviceManagerService(SettingsService settings)
    {
        _settings = settings;
        _historyPath = Path.Combine(settings.AppDataFolder, "device_history.json");
        LoadHistory();
    }

    public async Task<IReadOnlyList<WirelessDeviceInfo>> PollAllAsync()
    {
        var discovered = new List<WirelessDeviceInfo>();
        // Fuera de la ventana: un ratón dormido tarda en contestar y no debe congelar nada.
        var usb = await Task.Run(() =>
        {
            var list = new List<WirelessDeviceInfo>();
            foreach (var read in new Func<IEnumerable<WirelessDeviceInfo>>[] { _logitechDriver.PollDevices, _razerDriver.Poll, _playStationDriver.PollControllers, _xboxDriver.PollControllers })
                try { list.AddRange(read()); } catch (Exception e) { System.Diagnostics.Debug.WriteLine(e.Message); }
            return list;
        });
        var bluetooth = await _bleDriver.PollBluetoothDevicesAsync();
        // Un mando Xbox por Bluetooth sale dos veces; por Bluetooth da el número exacto, así que se queda ese.
        int exact = bluetooth.Count(d => d.Category == DeviceCategory.XboxController && d.BatteryPercent.HasValue);
        discovered.AddRange(usb.Where(d => d.Category != DeviceCategory.XboxController || d.IsCharging || exact-- <= 0));
        discovered.AddRange(bluetooth);

        var now = DateTime.UtcNow;
        var seenKeys = new HashSet<string>();

        foreach (var item in discovered)
        {
            seenKeys.Add(item.DeviceKey);
            var existing = _devices.GetOrAdd(item.DeviceKey, _ => new WirelessDeviceInfo
            {
                DeviceKey = item.DeviceKey,
                HardwareId = item.HardwareId,
                OriginalName = item.OriginalName,
                DisplayName = item.DisplayName,
                Category = item.Category,
                ConnectionType = item.ConnectionType,
                HistorySinceUtc = now
            });

            existing.IsConnected = true;
            existing.ConnectionType = item.ConnectionType;
            existing.SupportsBattery = item.SupportsBattery;
            if(existing.BatteryFromGHub!=item.BatteryFromGHub)
            {
                existing.DischargeRatePercentPerHour=null;
                existing.EstimatedRemaining=null;
                existing.EstimatedFullDuration=null;
            }
            existing.BatteryPercent = item.BatteryPercent;
            existing.BatteryFromGHub = item.BatteryFromGHub;
            existing.IsCharging = item.IsCharging;
            existing.VoltageMv = item.VoltageMv;

            if (_settings.Current.CustomDeviceNames.TryGetValue(item.DeviceKey, out var customName) &&
                !string.IsNullOrWhiteSpace(customName))
            {
                existing.DisplayName = customName;
            }
            else
            {
                existing.DisplayName = item.DisplayName;
            }

            if (item.IsCharging && item.BatteryPercent >= 99)
            {
                existing.LastChargedUtc = now;
            }

            if (item.SupportsBattery && item.BatteryPercent.HasValue)
            {
                var lastPoint = existing.History.LastOrDefault();
                if (lastPoint is null || (now - lastPoint.Timestamp).TotalSeconds >= 60 || lastPoint.BatteryPercent != item.BatteryPercent || lastPoint.BatteryFromGHub != item.BatteryFromGHub)
                {
                    existing.History.Add(new BatteryHistoryPoint
                    {
                        Timestamp = now,
                        BatteryPercent = item.BatteryPercent,
                        BatteryFromGHub = item.BatteryFromGHub,
                        IsCharging = item.IsCharging,
                        VoltageMv = item.VoltageMv
                    });

                    // Retain 7 days of measurements
                    var cutoff = now.AddDays(-7);
                    existing.History.RemoveAll(p => p.Timestamp < cutoff);
                    UpdateBatteryEstimates(existing);
                }
            }
        }

        foreach (var kv in _devices)
        {
            if (!seenKeys.Contains(kv.Key))
            {
                kv.Value.IsConnected = false;
            }
        }

        SaveHistory();
        return _devices.Values
            .OrderByDescending(d => d.IsConnected)
            .ThenBy(d => d.Category)
            .ThenBy(d => d.DisplayName)
            .ToList();
    }

    public void RenameDevice(string deviceKey, string newName)
    {
        if (string.IsNullOrWhiteSpace(newName)) return;
        _settings.Current.CustomDeviceNames[deviceKey] = newName.Trim();
        _settings.Save();
        if (_devices.TryGetValue(deviceKey, out var dev))
        {
            dev.DisplayName = newName.Trim();
        }
    }

    public void ResetDeviceHistory(string deviceKey)
    {
        if (_devices.TryGetValue(deviceKey, out var dev))
        {
            dev.History.Clear();
            dev.DischargeRatePercentPerHour = null;
            dev.EstimatedRemaining = null;
            dev.EstimatedFullDuration = null;
            dev.HistorySinceUtc = DateTime.UtcNow;
            SaveHistory();
        }
    }

    private static void UpdateBatteryEstimates(WirelessDeviceInfo device)
    {
        var dischargingPoints = device.History
            .Where(h => !h.IsCharging && h.BatteryPercent.HasValue && h.BatteryFromGHub==device.BatteryFromGHub)
            .ToList();

        if (dischargingPoints.Count < 2 || !device.BatteryPercent.HasValue)
            return;

        var first = dischargingPoints.First();
        var last = dischargingPoints.Last();
        var hours = (last.Timestamp - first.Timestamp).TotalHours;
        var drop = (first.BatteryPercent!.Value - last.BatteryPercent!.Value);

        if (hours >= 0.15 && drop >= 1)
        {
            double ratePerHour = drop / hours;
            device.DischargeRatePercentPerHour = Math.Round(ratePerHour, 2);
            device.EstimatedFullDuration = TimeSpan.FromHours(100.0 / ratePerHour);
            if (!device.IsCharging)
            {
                device.EstimatedRemaining = TimeSpan.FromHours(device.BatteryPercent.Value / ratePerHour);
            }
        }
    }

    private void LoadHistory()
    {
        try
        {
            if (!File.Exists(_historyPath)) return;
            var json = File.ReadAllText(_historyPath);
            var list = JsonSerializer.Deserialize<List<WirelessDeviceInfo>>(json);
            if (list is null) return;
            foreach (var d in list)
            {
                d.IsConnected = false;
                _devices[d.DeviceKey] = d;
            }
        }
        catch
        {
            // Ignore malformed history cache
        }
    }

    private void SaveHistory()
    {
        try
        {
            var json = JsonSerializer.Serialize(_devices.Values.ToList());
            File.WriteAllText(_historyPath, json);
        }
        catch
        {
            // Non-fatal persistence error
        }
    }
}
