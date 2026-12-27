using System;
using System.Collections.Generic;
using Microsoft.Toolkit.Uwp.Notifications;
using PinkTara.GamingMonitor.Models;

namespace PinkTara.GamingMonitor.Services;

public sealed class NotificationService
{
    private readonly Dictionary<string, DateTime> _cooldowns = new();
    private static readonly TimeSpan AlertCooldown = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan RamCalm = TimeSpan.FromMinutes(10);
    private bool _ramWarned;
    private DateTime? _ramCalmSince;

    public void Evaluate(
        AppSettings settings,
        HardwareSnapshot hw,
        IReadOnlyList<WirelessDeviceInfo> devices)
    {
        var alerts = settings.Alerts;

        foreach (var dev in devices)
        {
            if (!dev.IsConnected || !dev.SupportsBattery || !dev.BatteryPercent.HasValue)
                continue;

            int pct = dev.BatteryPercent.Value;

            if (alerts.NotifyBatteryFull && dev.IsCharging && pct >= 100)
            {
                SendToast($"full:{dev.DeviceKey}", L.T("Batería completa"), L.F($"{dev.DisplayName} ha alcanzado el 100 % de carga."));
            }
            else if (!dev.IsCharging)
            {
                if (alerts.NotifyBattery5 && pct <= 5)
                    SendToast($"b5:{dev.DeviceKey}", L.T("Batería crítica (≤ 5 %)"), L.F($"{dev.DisplayName} está al {pct} %. Conecta el cargador."));
                else if (alerts.NotifyBattery10 && pct <= 10)
                    SendToast($"b10:{dev.DeviceKey}", L.T("Batería muy baja (≤ 10 %)"), L.F($"{dev.DisplayName} está al {pct} %."));
                else if (alerts.NotifyBattery20 && pct <= 20)
                    SendToast($"b20:{dev.DeviceKey}", L.T("Batería baja (≤ 20 %)"), L.F($"{dev.DisplayName} está al {pct} %."));
            }
        }

        if (alerts.NotifyHighCpuTemp && hw.CpuTempC.HasValue && hw.CpuTempC.Value >= alerts.HighCpuTempThresholdC)
        {
            SendToast("hw:cpu_temp", L.T("Temperatura CPU elevada"), L.F($"La CPU ha alcanzado {hw.CpuTempC.Value:0.0} °C."));
        }

        if (alerts.NotifyHighGpuTemp && hw.GpuTempC.HasValue && hw.GpuTempC.Value >= alerts.HighGpuTempThresholdC)
        {
            SendToast("hw:gpu_temp", L.T("Temperatura GPU elevada"), L.F($"La GPU ha alcanzado {hw.GpuTempC.Value:0.0} °C."));
        }

        if (alerts.NotifyHighRamUsage && hw.RamUsedGb.HasValue && hw.RamTotalGb is > 0)
        {
            double pct = (hw.RamUsedGb.Value / hw.RamTotalGb.Value) * 100.0;
            // Un solo aviso por partida: no se repite hasta que la memoria lleve un buen rato tranquila.
            if (pct >= alerts.HighRamUsageThresholdPercent - 15) _ramCalmSince = null;
            else if (_ramCalmSince is null) _ramCalmSince = DateTime.UtcNow;
            else if (DateTime.UtcNow - _ramCalmSince.Value > RamCalm) _ramWarned = false;

            if (pct >= alerts.HighRamUsageThresholdPercent && !_ramWarned)
            {
                _ramWarned = true;
                SendToast("hw:ram", L.T("Uso excesivo de RAM"), L.F($"Memoria RAM al {pct:0}% ({hw.RamUsedGb.Value:0.0} / {hw.RamTotalGb.Value:0.0} GB)."));
            }
        }

    }

    public void UpdateReady()=>SendToast("windows:update",L.T("Actualización de Windows lista"),L.T("Solo falta reiniciar. Puedes programarla en APAGAR, en la barra."));

    private void SendToast(string key, string title, string message)
    {
        var now = DateTime.UtcNow;
        if (_cooldowns.TryGetValue(key, out var lastSent) && (now - lastSent) < AlertCooldown)
            return;

        _cooldowns[key] = now;
        try
        {
            new ToastContentBuilder()
                .AddText($"PinkTara Gaming Monitor · {title}")
                .AddText(message)
                .Show();
        }
        catch
        {
            // Toast notifications unavailable in non-interactive session
        }
    }
}
