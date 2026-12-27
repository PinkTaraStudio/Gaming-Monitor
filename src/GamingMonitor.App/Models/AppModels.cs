using PinkTara.GamingMonitor.Services;
using System;
using System.Collections.Generic;

namespace PinkTara.GamingMonitor.Models;

public enum IndicatorId
{
    CpuTemp,
    CpuUsage,
    GpuTemp,
    GpuUsage,
    RamUsage,
    VramUsage,
    HeadsetBattery,
    XboxBattery,
    DualSenseBattery,
    MouseBattery,
    OtherWirelessBattery,
    UsbConnections,
    DisplayConnections,
    BluetoothConnections,
    PowerTimer,
    GameMode
}

/// <summary>Automático mira si la barra está clara u oscura.</summary>
public enum BarInk { Auto, White, Black }
/// <summary>La tirita oscura detrás de los números de la barra: sola cuando hace falta, siempre o nunca.</summary>
public enum BarBack { Auto, Always, Never }

public enum PowerAction { Shutdown, Restart, Sleep, Hibernate }

/// <summary>Qué cerrar en Modo Juego: nombre del proceso → sí o no.</summary>
public sealed class GameModeSettings
{
    public Dictionary<string,bool> Close { get; set; } = new();
}

public sealed class PowerSettings
{
    public PowerAction Action { get; set; }
    public bool WeeklyEnabled { get; set; }
    public HashSet<DayOfWeek> Days { get; set; } = new();
    public int Hour { get; set; } = 2;
    public int Minute { get; set; }
    public bool FinishUpdates { get; set; }   // apagado de fábrica: solo si la persona lo marca
    public bool ShowSleep { get; set; }       // Suspender e Hibernar, escondidos para no pulsarlos sin querer
    public bool TellUpdates { get; set; } = true;
}

public enum VisualMode
{
    ObsidianDark,
    LiquidGlass,
    LightMinimal
}

public enum WidgetOrientation
{
    Horizontal,
    Vertical
}

public sealed class IndicatorConfig
{
    public IndicatorId Id { get; set; }
    public bool Enabled { get; set; } = true;
    public int Order { get; set; }
    public string AccentHex { get; set; } = "#EC4899";
    public bool ShowInTaskbar { get; set; } = true;
    public bool ShowInWidget { get; set; } = true;
}

public sealed class ThemeProfile
{
    public string Name { get; set; } = "PinkTara Obsidian";
    public VisualMode Mode { get; set; } = VisualMode.LiquidGlass;
    public string PrimaryAccentHex { get; set; } = "#EC4899";
    public bool Multicolor { get; set; }   // degradado de pasteles en vez de un solo color
    public string BackgroundHex { get; set; } = "#09090D";
    public string SurfaceHex { get; set; } = "#12131A";
    public double GlassOpacity { get; set; } = 0.82;
    public string FontFamily { get; set; } = "Plus Jakarta Sans";
    public string MonoFontFamily { get; set; } = "JetBrains Mono";
    public double FontSizePx { get; set; } = 13.0;
    public double IconSizePx { get; set; } = 16.0;
    public bool BorderlessWhiteIcons { get; set; } = true;
    public Dictionary<IndicatorId,string> IndicatorColors { get; set; } = new();
    public string HoverCardBackgroundHex { get; set; } = "#111114";
    public Dictionary<IndicatorId,string> HoverCardColors { get; set; } = new();
    public string HoverCardColor(IndicatorId id) =>
        HoverCardColors is not null && HoverCardColors.TryGetValue(id,out var hex) ? hex : HoverCardBackgroundHex;
    public bool HasIndicatorColor(IndicatorId id) => IndicatorColors?.ContainsKey(id)==true;
    public string IndicatorColor(IndicatorId id,string fallback) =>
        IndicatorColors is not null && IndicatorColors.TryGetValue(id,out var hex) ? hex : fallback;
    public ThemeProfile Copy(string? name=null)
    {
        var copy=(ThemeProfile)MemberwiseClone();
        copy.Name=name??Name;
        copy.IndicatorColors=IndicatorColors is null ? new() : new(IndicatorColors);
        copy.HoverCardColors=HoverCardColors is null ? new() : new(HoverCardColors); return copy;
    }
}

public sealed class AlertSettings
{
    public bool NotifyBattery20 { get; set; } = true;
    public bool NotifyBattery10 { get; set; } = true;
    public bool NotifyBattery5 { get; set; } = true;
    public bool NotifyBatteryFull { get; set; } = true;
    public bool NotifyHighCpuTemp { get; set; } = true;
    public double HighCpuTempThresholdC { get; set; } = 85.0;
    public bool NotifyHighGpuTemp { get; set; } = true;
    public double HighGpuTempThresholdC { get; set; } = 83.0;
    public bool NotifyHighRamUsage { get; set; } = true;
    public double HighRamUsageThresholdPercent { get; set; } = 90.0;
}

public sealed class FloatingWidgetSettings
{
    public bool Enabled { get; set; } = false;
    public WidgetOrientation Orientation { get; set; } = WidgetOrientation.Horizontal;
    public double Left { get; set; } = 48;
    public double Top { get; set; } = 48;
    public double Width { get; set; } = 520;
    public double Height { get; set; } = 56;
    public double Opacity { get; set; } = 0.92;
    public bool AlwaysOnTop { get; set; } = true;
    public bool LockPosition { get; set; } = false;
    public bool ClickThrough { get; set; } = false;
    public bool IconOnly { get; set; }
    public bool BorderlessTransparent { get; set; } = true;
    public string TargetMonitorDeviceName { get; set; } = "PRIMARY";
}

public sealed class WidgetPosition
{
    public double Left {get;set;}
    public double Top {get;set;}
}

public sealed class AppSettings
{
    public string Language { get; set; } = L.Default;
    public bool StartWithWindows { get; set; } = false;
    public bool StartMinimizedToTray { get; set; } = false;
    public bool KeepRunningOnClose { get; set; } = true;
    public int PollingIntervalMs { get; set; } = 1500;
    public bool SeparateWidgetsEnabled {get;set;} = true;
    public HashSet<IndicatorId> SeparateWidgetIds {get;set;} = new(){ IndicatorId.CpuUsage, IndicatorId.HeadsetBattery, IndicatorId.XboxBattery, IndicatorId.DualSenseBattery, IndicatorId.MouseBattery };
    public Dictionary<IndicatorId,WidgetPosition> SeparatePlacements {get;set;} = new();
    public bool UseTaskbarStrip { get; set; } = true;
    public BarBack BarBack { get; set; }            // tirita oscura detrás de los números
    public BarInk BarInk { get; set; }              // color de los números en la barra
    public bool UseDynamicTrayIcons { get; set; } = false;
    public ThemeProfile ActiveTheme { get; set; } = new();
    public bool MulticolorShown { get; set; }   // ya se ha estrenado; después manda lo que elijas
    public List<ThemeProfile> SavedProfiles { get; set; } = new();
    public List<IndicatorConfig> Indicators { get; set; } = new();
    public PowerSettings Power { get; set; } = new();
    public GameModeSettings GameMode { get; set; } = new();
    public AlertSettings Alerts { get; set; } = new();
    public FloatingWidgetSettings FloatingWidget { get; set; } = new();
    public Dictionary<string, string> CustomDeviceNames { get; set; } = new();
}

public sealed class StorageDriveMetric
{
    public string Name { get; set; } = string.Empty;
    public double? TemperatureC { get; set; }
    public double? ActivityPercent { get; set; }
    public double FreeGb { get; set; }
    public double TotalGb { get; set; }
}

public sealed class FanMetric
{
    public string Name { get; set; } = string.Empty;
    public double? Rpm { get; set; }
}

public sealed class ProcessMetric
{
    public int Pid { get; set; }
    public string Name { get; set; } = string.Empty;
    public double CpuPercent { get; set; }
    public double RamMb { get; set; }
}

public sealed record ConnectionEntry(string Name,string Kind);
public sealed record ConnectionSnapshot(IReadOnlyList<ConnectionEntry>? Usb=null,
    IReadOnlyList<ConnectionEntry>? Displays=null,IReadOnlyList<ConnectionEntry>? Bluetooth=null)
{
    public static bool IsConnection(IndicatorId id)=>id is IndicatorId.UsbConnections
        or IndicatorId.DisplayConnections or IndicatorId.BluetoothConnections;
    public static string Title(IndicatorId id)=>id switch
    {
        IndicatorId.UsbConnections=>L.T("Dispositivos USB"),
        IndicatorId.DisplayConnections=>L.T("Pantallas activas"),
        IndicatorId.BluetoothConnections=>L.T("Bluetooth conectado"),
        _=>L.T("Conexiones")
    };
    public IReadOnlyList<ConnectionEntry>? For(IndicatorId id)=>id switch
    {
        IndicatorId.UsbConnections=>Usb,IndicatorId.DisplayConnections=>Displays,
        IndicatorId.BluetoothConnections=>Bluetooth,_=>null
    };
}
public sealed class HardwareSnapshot
{
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public ConnectionSnapshot Connections { get; set; } = new(); 
    public string CpuName { get; set; } = L.T("No disponible");
    public double? CpuTempC { get; set; }
    public double? CpuUsagePercent { get; set; }
    public double? CpuClockMhz { get; set; }

    public string GpuName { get; set; } = L.T("No disponible");
    public double? GpuTempC { get; set; }
    public double? GpuUsagePercent { get; set; }
    public double? GpuClockMhz { get; set; }
    public double? VramUsedMb { get; set; }
    public double? VramTotalMb { get; set; }

    public double? RamUsedGb { get; set; }
    public double? RamAvailableGb { get; set; }
    public double? RamTotalGb { get; set; }

    public List<StorageDriveMetric> Drives { get; set; } = new();
    public List<FanMetric> Fans { get; set; } = new();
    public List<ProcessMetric> TopProcesses { get; set; } = new();
}

public enum DeviceCategory
{
    Headset,
    XboxController,
    DualSenseController,
    Mouse,
    Keyboard,
    OtherWireless
}

public sealed class BatteryHistoryPoint
{
    public DateTime Timestamp { get; set; }
    public int? BatteryPercent { get; set; }
    public bool BatteryFromGHub { get; set; }
    public bool IsCharging { get; set; }
    public int? VoltageMv { get; set; }
}

public sealed class WirelessDeviceInfo
{
    public string DeviceKey { get; set; } = string.Empty;
    public string HardwareId { get; set; } = string.Empty;
    public string OriginalName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public DeviceCategory Category { get; set; }
    public string ConnectionType { get; set; } = "USB / Bluetooth";
    public bool IsConnected { get; set; }
    public bool SupportsBattery { get; set; }
    public int? BatteryPercent { get; set; }
    public bool BatteryFromGHub { get; set; }
    public bool IsCharging { get; set; }
    public int? VoltageMv { get; set; }
    public double? DischargeRatePercentPerHour { get; set; }
    public TimeSpan? EstimatedRemaining { get; set; }
    public TimeSpan? EstimatedFullDuration { get; set; }
    public DateTime? LastChargedUtc { get; set; }
    public DateTime HistorySinceUtc { get; set; } = DateTime.UtcNow;
    public List<BatteryHistoryPoint> History { get; set; } = new();

    [System.Text.Json.Serialization.JsonIgnore]
    public bool BatteryIsEstimate => VoltageMv.HasValue && !BatteryFromGHub;

    public string BatteryLabel(string? unavailable=null) =>
        SupportsBattery && BatteryPercent is int percent ? $"{(BatteryIsEstimate ? "\u2248" : "")}{percent}%" : unavailable??L.T("N/D");
}
