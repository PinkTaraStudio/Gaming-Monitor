using PinkTara.GamingMonitor.Models;

namespace PinkTara.GamingMonitor.Services.Devices;

/// <summary>Qué dispositivos enseña cada indicador de batería.</summary>
internal static class Wireless
{
    public static bool IsBattery(IndicatorId id) => id is IndicatorId.HeadsetBattery or IndicatorId.XboxBattery or IndicatorId.DualSenseBattery or IndicatorId.MouseBattery or IndicatorId.OtherWirelessBattery;
    public static bool Fits(IndicatorId id, DeviceCategory kind) => id switch
    {
        IndicatorId.HeadsetBattery => kind == DeviceCategory.Headset,
        IndicatorId.XboxBattery => kind == DeviceCategory.XboxController,
        IndicatorId.DualSenseBattery => kind == DeviceCategory.DualSenseController,
        IndicatorId.MouseBattery => kind == DeviceCategory.Mouse,
        IndicatorId.OtherWirelessBattery => kind is DeviceCategory.Keyboard or DeviceCategory.OtherWireless,
        _ => false
    };
    /// <summary>El conectado; si hay varios, primero el que tiene lectura y, de esos, el que menos batería tiene.</summary>
    public static WirelessDeviceInfo? Best(IEnumerable<WirelessDeviceInfo> devices, IndicatorId id) =>
        devices.Where(d => d.IsConnected && Fits(id, d.Category)).OrderByDescending(d => d.BatteryPercent.HasValue).ThenBy(d => d.BatteryPercent).FirstOrDefault();
}
