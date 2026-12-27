using PinkTara.GamingMonitor.Services;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using PinkTara.GamingMonitor.Models;

namespace PinkTara.GamingMonitor.Services.Devices;

/// <summary>
/// Reads real Xbox Wireless Controller battery telemetry using Windows XInput1_4.dll.
/// </summary>
public sealed class XboxControllerDriver
{
    private const byte BatteryDevTypeGamepad = 0x00;
    private const byte BatteryTypeWired = 0x01;
    private const byte BatteryTypeAlkaline = 0x02;
    private const byte BatteryTypeNimh = 0x03;
    private const byte BatteryTypeUnknown = 0xFF;

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputBatteryInformation
    {
        public byte BatteryType;
        public byte BatteryLevel;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputCapabilities
    {
        public byte Type;
        public byte SubType;
        public ushort Flags;
        public long GamepadDummy1;
        public long GamepadDummy2;
        public uint Vibration;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetBatteryInformation")]
    private static extern uint XInputGetBatteryInformation(uint dwUserIndex, byte devType, out XInputBatteryInformation pBatteryInformation);

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetCapabilities")]
    private static extern uint XInputGetCapabilities(uint dwUserIndex, uint dwFlags, out XInputCapabilities pCapabilities);

    public IEnumerable<WirelessDeviceInfo> PollControllers()
    {
        var results = new List<WirelessDeviceInfo>();

        for (uint index = 0; index < 4; index++)
        {
            uint capResult = XInputGetCapabilities(index, 0, out _);
            if (capResult != 0) continue; // ERROR_SUCCESS == 0

            uint batResult = XInputGetBatteryInformation(index, BatteryDevTypeGamepad, out var info);
            bool hasBattery = batResult == 0 && info.BatteryType != BatteryTypeUnknown;
            bool isWired = info.BatteryType == BatteryTypeWired;

            int? pct = null;
            if (hasBattery && !isWired)
            {
                // XInput exposes 4 discrete levels: EMPTY=0, LOW=1, MEDIUM=2, FULL=3
                pct = info.BatteryLevel switch
                {
                    0 => 10,
                    1 => 30,
                    2 => 65,
                    3 => 100,
                    _ => null
                };
            }

            results.Add(new WirelessDeviceInfo
            {
                DeviceKey = $"xbox:slot:{index}",
                HardwareId = $"XINPUT:PAD{index}",
                OriginalName = $"Xbox Wireless Controller #{index + 1}",
                DisplayName = L.F($"Mando Xbox #{index + 1}"),
                Category = DeviceCategory.XboxController,
                ConnectionType = isWired ? "USB" : "Xbox Wireless / Bluetooth",
                IsConnected = true,
                SupportsBattery = pct.HasValue,
                BatteryPercent = pct,
                IsCharging = isWired
            });
        }

        return results;
    }
}
