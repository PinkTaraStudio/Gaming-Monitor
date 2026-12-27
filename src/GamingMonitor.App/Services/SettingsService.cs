using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Win32;
using PinkTara.GamingMonitor.Models;

namespace PinkTara.GamingMonitor.Services;

public sealed class SettingsService
{
    private const string RunRegistryPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRegistryValue = "PinkTaraGamingMonitorPublic";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public string AppDataFolder { get; }
    public string SettingsFilePath { get; }
    public AppSettings Current { get; private set; }

    private readonly bool _manageStartup; private readonly Action<string>? _saveForTest;
    public SettingsService() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PinkTaraStudio", "GamingMonitorPublic"),true) { }

    internal SettingsService(string appDataFolder,bool manageStartup,Action<string>? saveForTest=null)
    {
        _manageStartup=manageStartup; _saveForTest=saveForTest;
        AppDataFolder=appDataFolder;
        if(saveForTest is null) Directory.CreateDirectory(AppDataFolder);
        SettingsFilePath = Path.Combine(AppDataFolder, "settings.json");
        Current = saveForTest is null ? LoadOrCreateDefault() : CreateDefaults();
    }

    private AppSettings LoadOrCreateDefault()
    {
        if (File.Exists(SettingsFilePath))
        {
            try
            {
                var json = File.ReadAllText(SettingsFilePath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    if (!loaded.Indicators.Any(i => i.Id == IndicatorId.GameMode))
                        try { File.Copy(SettingsFilePath, Path.Combine(AppDataFolder, "settings-antes-de-modo-juego.json"), true); } catch { }
                    EnsureDefaultIndicators(loaded);
                    if (!loaded.MulticolorShown) { UseMulticolor(loaded); try { Save(loaded); } catch { } }
                    return loaded;
                }
            }
            catch
            {
                // Fall back to safe defaults if config is corrupted
            }
        }

        var defaults = CreateDefaults();
        UseMulticolor(defaults);
        defaults.SavedProfiles.RemoveAt(1);     // «los de antes» no significa nada en un programa recién instalado
        Save(defaults);
        return defaults;
    }

    public static AppSettings CreateDefaults()
    {
        var settings = new AppSettings();
        EnsureDefaultIndicators(settings);
        settings.SavedProfiles.Add(new ThemeProfile
        {
            Name = "PinkTara Liquid Glass",
            Mode = VisualMode.LiquidGlass,
            PrimaryAccentHex = "#EC4899",
            BackgroundHex = "#07070A",
            SurfaceHex = "#12131A",
            GlassOpacity = 0.82
        });
        settings.SavedProfiles.Add(new ThemeProfile
        {
            Name = "Obsidian Stealth",
            Mode = VisualMode.ObsidianDark,
            PrimaryAccentHex = "#F43F5E",
            BackgroundHex = "#050507",
            SurfaceHex = "#0D0E12",
            GlassOpacity = 0.94
        });
        settings.SavedProfiles.Add(new ThemeProfile
        {
            Name = "Frost Light",
            Mode = VisualMode.LightMinimal,
            PrimaryAccentHex = "#DB2777",
            BackgroundHex = "#F8FAFC",
            SurfaceHex = "#FFFFFF",
            GlassOpacity = 0.90
        });
        return settings;
    }

    /// <summary>Estrena una sola vez el multicolor sobre negro puro. Los colores de antes quedan guardados como perfil.</summary>
    internal static void UseMulticolor(AppSettings settings)
    {
        if (settings.MulticolorShown) return;
        settings.MulticolorShown = true;
        var old = settings.ActiveTheme;
        settings.SavedProfiles.Insert(0, old.Copy(L.T("Mis colores de antes")));
        var multi = old.Copy(L.T("Multicolor pastel"));   // se respetan letra, tamaños y bordes
        multi.Mode = VisualMode.ObsidianDark;
        multi.Multicolor = true;
        multi.PrimaryAccentHex = "#C4B5FD";
        multi.BackgroundHex = "#000000";
        multi.SurfaceHex = "#141414";
        multi.HoverCardBackgroundHex = "#111111";
        multi.HoverCardColors.Clear();
        multi.IndicatorColors.Clear();
        int n = 0;
        foreach (var i in settings.Indicators.OrderBy(i => i.Order)) multi.IndicatorColors[i.Id] = Views.Tint.Pastel[n++ % Views.Tint.Pastel.Length];
        settings.SavedProfiles.Insert(0, multi);
        settings.ActiveTheme = multi.Copy();
    }

    private static void EnsureDefaultIndicators(AppSettings settings)
    {
        var order = settings.Indicators.Select(i=>i.Order).DefaultIfEmpty(-1).Max()+1;
        var defaults = new[]
        {
            (IndicatorId.CpuTemp, true, "#EC4899"),
            (IndicatorId.CpuUsage, true, "#F472B6"),
            (IndicatorId.GpuTemp, true, "#EC4899"),
            (IndicatorId.GpuUsage, true, "#FB7185"),
            (IndicatorId.RamUsage, true, "#A855F7"),
            (IndicatorId.VramUsage, false, "#C084FC"),
            (IndicatorId.HeadsetBattery, true, "#38BDF8"),
            (IndicatorId.XboxBattery, true, "#22C55E"),
            (IndicatorId.DualSenseBattery, true, "#60A5FA"),
            (IndicatorId.MouseBattery, true, "#FDBA74"),
            (IndicatorId.OtherWirelessBattery, true, "#94A3B8"),
            (IndicatorId.UsbConnections, true, "#F973B6"),
            (IndicatorId.DisplayConnections, true, "#A78BFA"),
            (IndicatorId.BluetoothConnections, true, "#60A5FA"),
            (IndicatorId.PowerTimer, true, "#F9A8D4"),
            (IndicatorId.GameMode, true, "#86EFAC")
        };

        foreach (var (id, enabled, color) in defaults)
        {
            if(settings.Indicators.Any(i=>i.Id==id))continue;
            if(settings.ActiveTheme.IndicatorColors is {Count:>0} colors)colors.TryAdd(id,color);
            settings.Indicators.Add(new IndicatorConfig
            {
                Id = id,
                Enabled = enabled,
                Order = order++,
                AccentHex = color,
                ShowInTaskbar = enabled,
                ShowInWidget = enabled && !ConnectionSnapshot.IsConnection(id)
            });
        }
    }

    public void Save(AppSettings? updated = null)
    {
        if (updated is not null)
        {
            Current = updated;
        }

        var json = JsonSerializer.Serialize(Current, JsonOptions);
        if(_saveForTest is not null) _saveForTest(json); else File.WriteAllText(SettingsFilePath, json);
        if(_manageStartup) ApplyAutoStartRegistry(Current.StartWithWindows);
    }

    public void ExportToFile(string destinationPath)
    {
        var json = JsonSerializer.Serialize(Current, JsonOptions);
        File.WriteAllText(destinationPath, json);
    }

    public AppSettings ImportFromFile(string sourcePath)
    {
        var json = File.ReadAllText(sourcePath);
        var imported = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions)
            ?? throw new InvalidDataException("Invalid configuration file.");
        EnsureDefaultIndicators(imported);
        Save(imported);
        return imported;
    }

    private static void ApplyAutoStartRegistry(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true);
            if (key is null) return;

            if (enable)
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    key.SetValue(AppRegistryValue, $"\"{exePath}\" --minimized");
                }
            }
            else
            {
                key.DeleteValue(AppRegistryValue, throwOnMissingValue: false);
            }
        }
        catch
        {
            // Ignore registry permission issues in restricted environments
        }
    }
}
