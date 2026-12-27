using PinkTara.GamingMonitor.Services;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PinkTara.GamingMonitor.Models;
using Color=System.Windows.Media.Color;
using ColorConverter=System.Windows.Media.ColorConverter;
using Brushes=System.Windows.Media.Brushes;
using HorizontalAlignment=System.Windows.HorizontalAlignment;

namespace PinkTara.GamingMonitor.Views;

public partial class TaskbarFlyoutWindow : Window
{
    private IndicatorId? _focusedIndicator;
    private string _tab="todo";
    private IReadOnlyList<WirelessDeviceInfo> _lastDevices=Array.Empty<WirelessDeviceInfo>();
    private string? _processKey;
    private string? _deviceKey;
    private string? _backgroundKey;

    public event Action<IndicatorId?>? OpenFullWindowRequested;

    public TaskbarFlyoutWindow()
    {
        InitializeComponent();
        Deactivated += (_, _) =>
        {
            if (IsVisible) Hide();
        };
    }

    public void FocusIndicator(IndicatorId? id)
    {
        _focusedIndicator = id;
        TitleText.Text=id switch{
            IndicatorId.CpuTemp or IndicatorId.CpuUsage=>L.T("Procesador"),
            IndicatorId.GpuTemp or IndicatorId.GpuUsage or IndicatorId.VramUsage=>L.T("Tarjeta gráfica"),
            IndicatorId.RamUsage=>L.T("Memoria RAM"),
            IndicatorId.HeadsetBattery=>L.T("Batería de auriculares"),
            IndicatorId.XboxBattery=>L.T("Batería de Xbox"),
            IndicatorId.DualSenseBattery=>L.T("Batería mando PlayStation"),
            IndicatorId.MouseBattery=>L.T("Batería ratón"),
            IndicatorId.OtherWirelessBattery=>L.T("Otros dispositivos"),
            _=>L.T("Resumen rápido del sistema")
        };
        SelectTab(id is IndicatorId.HeadsetBattery or IndicatorId.XboxBattery or IndicatorId.DualSenseBattery or IndicatorId.MouseBattery or IndicatorId.OtherWirelessBattery ? "bateria" : id is IndicatorId.CpuUsage or IndicatorId.CpuTemp ? "cpu" : "todo");
        var defaultBorder = new SolidColorBrush(Color.FromArgb(31, 255, 255, 255));
        var accentBorder = new SolidColorBrush(Tint.Accent);

        CpuCard.BorderBrush = id is IndicatorId.CpuTemp or IndicatorId.CpuUsage ? accentBorder : defaultBorder;
        GpuCard.BorderBrush = id is IndicatorId.GpuTemp or IndicatorId.GpuUsage or IndicatorId.VramUsage ? accentBorder : defaultBorder;
        RamCard.BorderBrush = id is IndicatorId.RamUsage ? accentBorder : defaultBorder;
    }

    public void UpdateTelemetry(
        HardwareSnapshot hw,
        IReadOnlyList<WirelessDeviceInfo> devices,
        ThemeProfile theme)
    {
        if(_backgroundKey!=theme.BackgroundHex+theme.Mode){
        _backgroundKey=theme.BackgroundHex+theme.Mode;
        var bg = (Color)ColorConverter.ConvertFromString(theme.BackgroundHex);
        FlyoutRoot.Background = theme.Mode == VisualMode.LightMinimal
            ? new SolidColorBrush(Color.FromArgb(242, 248, 250, 252))
            : new SolidColorBrush(Color.FromArgb(240, bg.R, bg.G, bg.B));
        }

        CpuMetricText.Text = hw.CpuTempC.HasValue
            ? $"{hw.CpuTempC:0} °C · {hw.CpuUsagePercent?.ToString("0") ?? "--"}%"
            : (hw.CpuUsagePercent.HasValue ? $"{hw.CpuUsagePercent:0}%" : L.T("N/D"));
        CpuSubText.Text = hw.CpuClockMhz.HasValue ? $"{hw.CpuName} ({hw.CpuClockMhz:0} MHz)" : hw.CpuName;

        GpuMetricText.Text = hw.GpuTempC.HasValue
            ? $"{hw.GpuTempC:0} °C · {hw.GpuUsagePercent?.ToString("0") ?? "--"}%"
            : L.T("N/D");
        GpuSubText.Text = hw.VramUsedMb.HasValue && hw.VramTotalMb.HasValue
            ? $"VRAM {hw.VramUsedMb / 1024.0:0.0} / {hw.VramTotalMb / 1024.0:0.0} GB"
            : hw.GpuName;

        RamMetricText.Text = hw.RamUsedGb.HasValue && hw.RamTotalGb.HasValue
            ? $"{hw.RamUsedGb:0.0} / {hw.RamTotalGb:0.0} GB"
            : L.T("N/D");
        RamSubText.Text = hw.RamAvailableGb.HasValue
            ? L.F($"Disponible: {hw.RamAvailableGb:0.0} GB")
            : L.T("No disponible");


        string pk=string.Join("|",System.Linq.Enumerable.Select(hw.TopProcesses,x=>$"{x.Name}:{x.CpuPercent:0.0}:{x.RamMb:0}"));
        if(_processKey!=pk){
        _processKey=pk;
        ProcessesPanel.Children.Clear();
        if (hw.TopProcesses.Count == 0)
        {
            ProcessesPanel.Children.Add(new TextBlock
            {
                Text = L.T("Esperando lectura de procesos..."),
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                Margin = new Thickness(4)
            });
        }
        else
        {
            foreach (var proc in hw.TopProcesses)
            {
                var row = new Grid { Margin = new Thickness(2, 3, 2, 3) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });

                var nameBlock = new TextBlock
                {
                    Text = proc.Name,
                    FontSize = 12,
                    Foreground = Brushes.White,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                };
                var cpuBlock = new TextBlock
                {
                    Text = $"{proc.CpuPercent:0.0}%",
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Tint.Multi?Tint.Accent:Color.FromRgb(244, 114, 182)),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };
                var ramBlock = new TextBlock
                {
                    Text = $"{proc.RamMb:0} MB",
                    FontSize = 11,
                    Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };

                Grid.SetColumn(nameBlock, 0);
                Grid.SetColumn(cpuBlock, 1);
                Grid.SetColumn(ramBlock, 2);
                row.Children.Add(nameBlock);
                row.Children.Add(cpuBlock);
                row.Children.Add(ramBlock);
                ProcessesPanel.Children.Add(row);
            }
        }

        }
        _lastDevices=devices;
        UpdateDeviceCards();
    }

    private void UpdateDeviceCards()
    {
        IndicatorId? wanted=_tab=="bateria"&&_focusedIndicator is IndicatorId f&&Services.Devices.Wireless.IsBattery(f)?f:null;
        IReadOnlyList<WirelessDeviceInfo> devices=System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(_lastDevices,x=>x.IsConnected&&(!wanted.HasValue||Services.Devices.Wireless.Fits(wanted.Value,x.Category))));
        string dk=string.Join("|",System.Linq.Enumerable.Select(devices,x=>$"{x.DeviceKey}:{x.DisplayName}:{x.IsConnected}:{x.BatteryPercent}:{x.IsCharging}:{x.VoltageMv}:{x.BatteryFromGHub}"));
        if(_deviceKey==dk)return;
        _deviceKey=dk;
        DevicesPanel.Children.Clear();
        if (devices.Count == 0)
        {
            DevicesPanel.Children.Add(new TextBlock
            {
                Text = L.T("No hay dispositivos inalámbricos conectados"),
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                Margin = new Thickness(4)
            });
        }
        else
        {
            foreach (var dev in devices)
            {
                var row = new Grid { Margin = new Thickness(2, 4, 2, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var left = new StackPanel();
                left.Children.Add(new TextBlock
                {
                    Text = dev.DisplayName,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.White,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                string meta = dev.SupportsBattery
                    ? (dev.IsCharging ? L.T("Cargando") : L.T("Con batería")) + (dev.VoltageMv.HasValue ? $" · {dev.VoltageMv} mV" : "")
                    : L.T("No disponible");
                left.Children.Add(new TextBlock
                {
                    Text = $"{dev.ConnectionType} · {meta}",
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });

                var pctBlock = new TextBlock
                {
                    Text = dev.BatteryLabel(),
                    FontSize = 13,
                    FontWeight = FontWeights.Bold,
                    Foreground = dev.SupportsBattery && dev.BatteryPercent is <= 20
                        ? new SolidColorBrush(Color.FromRgb(251, 113, 133))
                        : new SolidColorBrush(Color.FromRgb(56, 189, 248)),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 0)
                };

                Grid.SetColumn(left, 0);
                Grid.SetColumn(pctBlock, 1);
                row.Children.Add(left);
                row.Children.Add(pctBlock);
                DevicesPanel.Children.Add(row);
            }
        }
    }

    private void OnTab(object sender,RoutedEventArgs e)
    {
        if(sender is System.Windows.Controls.Button btn && btn.Tag is string id)SelectTab(id);
    }
    private void SelectTab(string id)
    {
        _tab=id;
        UpdateDeviceCards();
        ProcessSection.Visibility=ProcessHeading.Visibility=id=="bateria"?Visibility.Collapsed:Visibility.Visible;
        DeviceSection.Visibility=DeviceHeading.Visibility=id=="cpu"?Visibility.Collapsed:Visibility.Visible;
        foreach(var b in new[]{AllTab,ProcessTab,DeviceTab})
            b.Background=Equals(b.Tag,id)?new SolidColorBrush(Color.FromArgb(110,Tint.Accent.R,Tint.Accent.G,Tint.Accent.B)):new SolidColorBrush(Color.FromArgb(22,255,255,255));
    }

    private void OnOpenFullClick(object sender, RoutedEventArgs e)
    {
        Hide();
        OpenFullWindowRequested?.Invoke(_focusedIndicator);
    }
}
