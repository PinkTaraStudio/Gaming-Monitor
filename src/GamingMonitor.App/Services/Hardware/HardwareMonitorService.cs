using PinkTara.GamingMonitor.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using LibreHardwareMonitor.Hardware;
using PinkTara.GamingMonitor.Models;

namespace PinkTara.GamingMonitor.Services.Hardware;

public sealed class HardwareMonitorService : IDisposable
{
    private readonly Computer _computer;
    private readonly object _lock = new();
    private readonly Dictionary<int, (TimeSpan CpuTime, DateTime SampledUtc)> _prevProcCpu = new();
    private bool _disposed;

    public HardwareMonitorService()
    {
        // Si una pieza no se deja leer (la placa base suele ser la delicada), se sigue sin ella en vez de no abrir.
        for (int without = 0; ; without++)
        {
            _computer = new Computer
            {
                IsCpuEnabled = without < 4,
                IsGpuEnabled = without < 3,
                IsMemoryEnabled = without < 5,
                IsStorageEnabled = without < 2,
                IsMotherboardEnabled = without < 1,
                IsControllerEnabled = without < 1
            };
            try { _computer.Open(); break; }
            catch when (without < 5) { try { _computer.Close(); } catch { } }
        }
    }

    /// <summary>¿Está instalado PawnIO, el controlador que lee el sensor de temperatura del procesador?</summary>
    public static bool HasPawnIo()
    {
        foreach(var view in new[]{Microsoft.Win32.RegistryView.Registry64,Microsoft.Win32.RegistryView.Registry32})
            try
            {
                using var root=Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine,view);
                using var a=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
                using var b=root.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO");
                if(a is not null || b is not null)return true;
            }
            catch{}
        return false;
    }
    public static bool IsAdmin()
    {
        using var me=System.Security.Principal.WindowsIdentity.GetCurrent();
        return new System.Security.Principal.WindowsPrincipal(me).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }
    public static string CpuTempHelp()=>!HasPawnIo()
        ?L.T("Falta PawnIO, el controlador gratuito que permite leer la temperatura del procesador.")
        :!IsAdmin()
        ?L.T("Para leer la temperatura del procesador, Windows pide abrir Gaming Monitor como administrador.")
        :L.T("PawnIO está instalado, pero el sensor no responde. Cierra y abre Gaming Monitor, o reinicia el PC.");

    public HardwareSnapshot ReadSnapshot()
    {
        lock (_lock)
        {
            var snapshot = new HardwareSnapshot { Timestamp = DateTime.UtcNow };
            var drives = new List<StorageDriveMetric>();
            var fans = new List<FanMetric>();

            foreach (var hardware in _computer.Hardware)
            {
                UpdateHardwareRecursive(hardware);

                switch (hardware.HardwareType)
                {
                    case HardwareType.Cpu:
                        snapshot.CpuName = hardware.Name;
                                                snapshot.CpuTempC = SelectCpuTemperature(hardware.Sensors
                            .Where(s => s.SensorType == SensorType.Temperature)
                            .Select(s => (s.Name, s.Value)));
                        snapshot.CpuUsagePercent = FindBestSensor(hardware, SensorType.Load, "CPU Total");
                        snapshot.CpuClockMhz = FindAverageSensor(hardware, SensorType.Clock, "CPU Core");
                        break;

                    case HardwareType.GpuNvidia:
                    case HardwareType.GpuAmd:
                    case HardwareType.GpuIntel:
                        snapshot.GpuName = hardware.Name;
                        snapshot.GpuTempC = FindBestSensor(hardware, SensorType.Temperature, "GPU Core", "GPU Hot Spot");
                        snapshot.GpuUsagePercent = FindBestSensor(hardware, SensorType.Load, "GPU Core", "D3D 3D");
                        snapshot.GpuClockMhz = FindBestSensor(hardware, SensorType.Clock, "GPU Core");
                        snapshot.VramUsedMb = FindBestSensor(hardware, SensorType.SmallData, "GPU Memory Used");
                        snapshot.VramTotalMb = FindBestSensor(hardware, SensorType.SmallData, "GPU Memory Total");
                        break;

                    case HardwareType.Memory:
                        // El dato de Windows: el sensor mezclaba la memoria de verdad con la virtual y marcaba la mitad.
                        var (totalGb, freeGb) = GameModeService.Memory();
                        if (totalGb > 0)
                        {
                            snapshot.RamTotalGb = Math.Round(totalGb, 1);
                            snapshot.RamAvailableGb = Math.Round(freeGb, 1);
                            snapshot.RamUsedGb = Math.Round(totalGb - freeGb, 1);
                        }
                        break;

                    case HardwareType.Storage:
                        var temp = FindBestSensor(hardware, SensorType.Temperature, "Temperature");
                        var activity = FindBestSensor(hardware, SensorType.Load, "Total Activity");
                        drives.Add(new StorageDriveMetric
                        {
                            Name = hardware.Name,
                            TemperatureC = temp,
                            ActivityPercent = activity
                        });
                        break;

                    case HardwareType.Motherboard:
                        CollectFansRecursive(hardware, fans);
                        break;
                }

                CollectFansRecursive(hardware, fans);
            }

            // Enrich drive free/total space from System.IO.DriveInfo
            var logicalDrives = DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed).ToList();
            for (int i = 0; i < logicalDrives.Count; i++)
            {
                var ld = logicalDrives[i];
                var freeGb = Math.Round(ld.AvailableFreeSpace / 1024d / 1024d / 1024d, 1);
                var totalGb = Math.Round(ld.TotalSize / 1024d / 1024d / 1024d, 1);
                if (i < drives.Count)
                {
                    drives[i].Name = $"{ld.Name.TrimEnd('\\')} · {drives[i].Name}";
                    drives[i].FreeGb = freeGb;
                    drives[i].TotalGb = totalGb;
                }
                else
                {
                    drives.Add(new StorageDriveMetric
                    {
                        Name = $"{ld.Name.TrimEnd('\\')} ({ld.VolumeLabel})",
                        FreeGb = freeGb,
                        TotalGb = totalGb
                    });
                }
            }

            snapshot.Drives = drives;
            snapshot.Fans = fans
                .GroupBy(f => f.Name)
                .Select(g => g.First())
                .ToList();
            snapshot.TopProcesses = ReadTopProcesses();

            return snapshot;
        }
    }

    private List<ProcessMetric> ReadTopProcesses()
    {
        var now = DateTime.UtcNow;
        var list = new List<ProcessMetric>();
        int cores = Math.Max(1, Environment.ProcessorCount);

        try
        {
            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    if (proc.Id == 0) continue;
                    var totalCpu = proc.TotalProcessorTime;
                    double cpuPct = 0;

                    if (_prevProcCpu.TryGetValue(proc.Id, out var prev))
                    {
                        double elapsedMs = (now - prev.SampledUtc).TotalMilliseconds;
                        if (elapsedMs > 100)
                        {
                            double cpuMs = (totalCpu - prev.CpuTime).TotalMilliseconds;
                            cpuPct = Math.Clamp((cpuMs / (elapsedMs * cores)) * 100.0, 0.0, 100.0);
                        }
                    }

                    _prevProcCpu[proc.Id] = (totalCpu, now);
                    list.Add(new ProcessMetric
                    {
                        Pid = proc.Id,
                        Name = proc.ProcessName,
                        CpuPercent = Math.Round(cpuPct, 1),
                        RamMb = Math.Round(proc.WorkingSet64 / 1024d / 1024d, 0)
                    });
                }
                catch
                {
                }
                finally
                {
                    proc.Dispose();
                }
            }
        }
        catch
        {
        }

        return list
            .OrderByDescending(p => p.CpuPercent)
            .ThenByDescending(p => p.RamMb)
            .Take(8)
            .ToList();
    }

    private static void UpdateHardwareRecursive(IHardware hardware)
    {
        hardware.Update();
        foreach (var sub in hardware.SubHardware)
        {
            UpdateHardwareRecursive(sub);
        }
    }

    private static void CollectFansRecursive(IHardware hardware, List<FanMetric> fans)
    {
        foreach (var sensor in hardware.Sensors.Where(s => s.SensorType == SensorType.Fan && s.Value.HasValue))
        {
            fans.Add(new FanMetric
            {
                Name = sensor.Name,
                Rpm = Math.Round(sensor.Value!.Value, 0)
            });
        }
        foreach (var sub in hardware.SubHardware)
        {
            CollectFansRecursive(sub, fans);
        }
    }

    internal static double? SelectCpuTemperature(IEnumerable<(string Name, float? Value)> readings)
    {
        static int Rank(string name)
        {
            if(name.Contains("distance",StringComparison.OrdinalIgnoreCase) ||
                name.Contains("delta",StringComparison.OrdinalIgnoreCase) ||
                name.Contains("TjMax",StringComparison.OrdinalIgnoreCase))return int.MaxValue;
            if(name.Equals("CPU Package",StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Package",StringComparison.OrdinalIgnoreCase))return 0;
            if(name.Contains("Tctl",StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Tdie",StringComparison.OrdinalIgnoreCase))return 1;
            if(name.Contains("Core Average",StringComparison.OrdinalIgnoreCase))return 2;
            if(name.Contains("Core Max",StringComparison.OrdinalIgnoreCase))return 3;
            if(name.StartsWith("CPU Core",StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Core #",StringComparison.OrdinalIgnoreCase) ||
                name.Equals("CPU",StringComparison.OrdinalIgnoreCase))return 4;
            return int.MaxValue;
        }
        var best=readings.Where(x=>x.Value is float v && float.IsFinite(v) && v>0 && v<=125)
            .Select(x=>(Rank:Rank(x.Name),Value:(double)x.Value!.Value))
            .Where(x=>x.Rank!=int.MaxValue)
            .OrderBy(x=>x.Rank).ThenByDescending(x=>x.Value)
            .FirstOrDefault();
        return best.Value>0?Math.Round(best.Value,1):null;
    }

    private static double? FindBestSensor(IHardware hardware, SensorType type, params string[] preferredNames)
    {
        foreach (var name in preferredNames)
        {
            var match = hardware.Sensors.FirstOrDefault(s =>
                s.SensorType == type &&
                s.Value.HasValue &&
                s.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
            if (match?.Value is float v) return Math.Round(v, 1);
        }

        var fallback = hardware.Sensors.FirstOrDefault(s => s.SensorType == type && s.Value.HasValue);
        return fallback?.Value is float fv ? Math.Round(fv, 1) : null;
    }

    private static double? FindAverageSensor(IHardware hardware, SensorType type, string namePrefix)
    {
        var values = hardware.Sensors
            .Where(s => s.SensorType == type && s.Value.HasValue && s.Name.Contains(namePrefix, StringComparison.OrdinalIgnoreCase))
            .Select(s => (double)s.Value!.Value)
            .ToList();
        return values.Count > 0 ? Math.Round(values.Average(), 0) : null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _computer.Close();
    }
}
