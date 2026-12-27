using PinkTara.GamingMonitor.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;
using PinkTara.GamingMonitor.Models;

namespace PinkTara.GamingMonitor.Services.Devices;

/// <summary>
/// Queries Windows Bluetooth LE GATT Battery Service (UUID 0x180F, Characteristic 0x2A19)
/// for other compatible wireless headsets, mice, keyboards, and peripherals.
/// </summary>
public sealed class BluetoothGattBatteryDriver
{
    public async Task<IReadOnlyList<WirelessDeviceInfo>> PollBluetoothDevicesAsync()
    {
        var results = new List<WirelessDeviceInfo>();

        try
        {
            string selector = BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected);
            var devices = await DeviceInformation.FindAllAsync(selector);

            foreach (var devInfo in devices)
            {
                using var bleDevice = await BluetoothLEDevice.FromIdAsync(devInfo.Id);
                if (bleDevice is null) continue;

                int? batteryPct = null;
                bool supportsBattery = false;

                var gattResult = await bleDevice.GetGattServicesForUuidAsync(GattServiceUuids.Battery, BluetoothCacheMode.Uncached);
                if (gattResult.Status == GattCommunicationStatus.Success && gattResult.Services.Count > 0)
                {
                    var service = gattResult.Services.First();
                    var charResult = await service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel, BluetoothCacheMode.Uncached);
                    if (charResult.Status == GattCommunicationStatus.Success && charResult.Characteristics.Count > 0)
                    {
                        var readResult = await charResult.Characteristics[0].ReadValueAsync(BluetoothCacheMode.Uncached);
                        if (readResult.Status == GattCommunicationStatus.Success)
                        {
                            using var reader = DataReader.FromBuffer(readResult.Value);
                            byte level = reader.ReadByte();
                            if (level <= 100)
                            {
                                batteryPct = level;
                                supportsBattery = true;
                            }
                        }
                    }
                }

                results.Add(new WirelessDeviceInfo
                {
                    DeviceKey = $"ble:{bleDevice.BluetoothAddress:X12}",
                    HardwareId = $"BLE:{bleDevice.BluetoothAddress:X12}",
                    OriginalName = bleDevice.Name,
                    DisplayName = string.IsNullOrWhiteSpace(bleDevice.Name) ? L.T("Dispositivo Bluetooth LE") : bleDevice.Name,
                    Category = GuessCategory(bleDevice.Name, bleDevice.Appearance?.RawValue ?? 0),
                    ConnectionType = "Bluetooth LE",
                    IsConnected = true,
                    SupportsBattery = supportsBattery,
                    BatteryPercent = batteryPct,
                    IsCharging = false
                });
            }
        }
        catch
        {
            // Bluetooth stack unavailable or disabled
        }

        return results;
    }

    internal static DeviceCategory GuessCategory(string? name, int looks)
    {
        if (name?.Contains("xbox", StringComparison.OrdinalIgnoreCase) == true) return DeviceCategory.XboxController;
        // El propio dispositivo dice qué es.
        if (looks == 0x03C2) return DeviceCategory.Mouse;
        if (looks == 0x03C1) return DeviceCategory.Keyboard;
        if (string.IsNullOrWhiteSpace(name)) return DeviceCategory.OtherWireless;
        var lower = name.ToLowerInvariant();
        if (lower.Contains("headset") || lower.Contains("audio") || lower.Contains("pods") || lower.Contains("arctis"))
            return DeviceCategory.Headset;
        if (lower.Contains("mouse") || lower.Contains("superlight") || lower.Contains("viper") || lower.Contains("mx master") || lower.Contains("mx anywhere") || lower.Contains("basilisk") || lower.Contains("deathadder"))
            return DeviceCategory.Mouse;
        if (lower.Contains("keyboard") || lower.Contains("keychron"))
            return DeviceCategory.Keyboard;
        return DeviceCategory.OtherWireless;
    }
}
