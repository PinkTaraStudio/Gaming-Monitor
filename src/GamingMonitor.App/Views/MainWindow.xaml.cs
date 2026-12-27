using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Media;
using System.Windows.Shapes;
using PinkTara.GamingMonitor.Models;
using PinkTara.GamingMonitor.Services;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using ComboBox = System.Windows.Controls.ComboBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using TextBox = System.Windows.Controls.TextBox;

namespace PinkTara.GamingMonitor.Views;

public partial class MainWindow : Window
{
    private readonly SettingsService _settings;
    private string _activeTab = "Overview";
    private string? _selectedDeviceKey;
    private string _devicePage = L.T("Resumen");
    private HardwareSnapshot _latestHw = new();
    private IReadOnlyList<WirelessDeviceInfo> _latestDevices = Array.Empty<WirelessDeviceInfo>();

    private readonly Queue<double> _cpuTempHist = new();
    private readonly Queue<double> _gpuTempHist = new();

    public event Action? SettingsUpdated;
    public event Action<int>? ArrangeWidgetsRequested;
    public event Action<IndicatorId>? WidgetPreviewDetailsRequested;
    public event Action<string, string>? DeviceRenameRequested;
    public event Action<string>? DeviceResetRequested;
    public event Action? ToggleFloatingWidgetRequested;
    public event Action? UpdateRequested;
    private void UpdateBtn_Click(object sender, RoutedEventArgs e) => UpdateRequested?.Invoke();

    public MainWindow(SettingsService settings)
    {
        _settings = settings;
        InitializeComponent();
        ApplyThemeVisuals();
        RenderActiveTab();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_settings.Current.KeepRunningOnClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    public event Action? PowerRequested;
    public event Action? GameModeRequested;
    public void NavigateToIndicator(IndicatorId id)
    {
        if(id==IndicatorId.PowerTimer){PowerRequested?.Invoke();return;}
        if(id==IndicatorId.GameMode){GameModeRequested?.Invoke();return;}
        _activeTab = id switch
        {
            IndicatorId.HeadsetBattery or IndicatorId.XboxBattery or IndicatorId.DualSenseBattery or IndicatorId.MouseBattery or IndicatorId.OtherWirelessBattery => "Devices",
            _ => "Hardware"
        };
        Show();
        Activate();
        RenderActiveTab();
    }

    public void UpdateTelemetry(HardwareSnapshot hw, IReadOnlyList<WirelessDeviceInfo> devices)
    {
        _latestHw = hw;
        _latestDevices = devices;

        if (hw.CpuTempC.HasValue) PushHist(_cpuTempHist, hw.CpuTempC.Value);
        if (hw.GpuTempC.HasValue) PushHist(_gpuTempHist, hw.GpuTempC.Value);

        if (IsVisible && !System.Windows.Input.Keyboard.IsKeyDown(System.Windows.Input.Key.Tab) &&
            System.Windows.Input.Keyboard.FocusedElement is not TextBox &&
            _activeTab is ("Overview" or "Devices" or "Hardware"))
        {
            RenderActiveTab();
        }
    }

    private static void PushHist(Queue<double> q, double val)
    {
        q.Enqueue(val);
        while (q.Count > 36) q.Dequeue();
    }

    private void ApplyThemeVisuals()
    {
        var t = _settings.Current.ActiveTheme;
        Tint.Apply(t);
        try
        {
            var bg = (Color)ColorConverter.ConvertFromString(t.BackgroundHex);

            var accent = (Color)ColorConverter.ConvertFromString(t.PrimaryAccentHex);

            Background = new SolidColorBrush(bg);
            SidebarBorder.Background = new SolidColorBrush(PanelColor(t)); TopBand.Background = new SolidColorBrush(PanelColor(t));
            StudioBrandText.Foreground = t.Multicolor ? Tint.Rainbow : new SolidColorBrush(accent);
            Foreground = t.Mode == VisualMode.LightMinimal ? Brushes.Black : Brushes.White;
            AppBrandText.Foreground = t.Mode == VisualMode.LightMinimal ? Brushes.Black : Brushes.White;
            FontFamily = VisualFont(t.FontFamily);
        }
        catch
        {
            // Keep default obsidian palette if hex parsing fails
        }
    }

    private void NavBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tab)
        {
            _activeTab = tab;
            TopBreadcrumb.Text = $"PinkTara Studio / {btn.Content}";
            RenderActiveTab();
        }
    }

    private void ToggleWidgetBtn_Click(object sender, RoutedEventArgs e)
    {
        ToggleFloatingWidgetRequested?.Invoke();
        if(_activeTab=="Taskbar")RenderActiveTab();
    }

    private void RenderActiveTab()
    {
        PaintNav();
        ContentHost.Children.Clear();
        switch (_activeTab)
        {
            case "Overview": DesignOverview(); break;
            case "Devices": BuildDevicesSection(); break;
            case "Hardware": DesignHardware(); break;
            case "Taskbar": BuildTaskbarAndWidgetSection(); break;
            case "Appearance": BuildAppearanceSection(); break;
            case "Alerts": BuildAlertsSection(); BuildSettingsSection(); break;

            case "Settings": BuildSettingsSection(); break;
        }
    }

    private Brush AccentBrush()
    {
        if (_settings.Current.ActiveTheme.Multicolor) return Tint.Rainbow;
        try
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(_settings.Current.ActiveTheme.PrimaryAccentHex));
        }
        catch
        {
            return new SolidColorBrush(Color.FromRgb(236, 72, 153));
        }
    }

    private Brush PrimaryTextBrush() =>
        _settings.Current.ActiveTheme.Mode == VisualMode.LightMinimal
            ? new SolidColorBrush(Color.FromRgb(15, 23, 42))
            : Brushes.White;

    private Brush MutedTextBrush() => new SolidColorBrush(Color.FromRgb(156, 163, 175));

    private Border CreateCard(double bottomMargin = 12)
    {
        bool isLight = _settings.Current.ActiveTheme.Mode == VisualMode.LightMinimal;
        return new Border
        {
            Background = new SolidColorBrush(PanelColor(_settings.Current.ActiveTheme)),
            BorderBrush = new SolidColorBrush(isLight ? Color.FromArgb(30, 15, 23, 42) : Color.FromArgb(28, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(19, 17, 19, 17),
            Margin = new Thickness(0, 0, 0, bottomMargin)
        };
    }

    private void AddKpiCard(Grid grid, int col, string title, string bigValue, string subtitle)
    {
        var card = CreateCard(0);
        card.Margin = new Thickness(col == 0 ? 0 : 6, 0, col == 3 ? 0 : 6, 0);
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = title, FontSize = 12, Foreground = MutedTextBrush() });
        sp.Children.Add(new TextBlock { Text = bigValue, FontSize = bigValue.Length>=13 ? 15 : 23, FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas"), TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.Bold, Foreground = title.Contains("FPS") ? Ink("#00CD9A") : title.Contains("RAM") ? Ink("#BC79FF") : title==L.T("Gráfica") ? Ink("#FF5B7A") : AccentBrush(), Margin = new Thickness(0, 4, 0, 4) });
        sp.Children.Add(new TextBlock { Text = subtitle, FontSize = 11.5, Foreground = MutedTextBrush(), TextTrimming = TextTrimming.CharacterEllipsis });
        card.Child = sp;
        Grid.SetColumn(card, col);
        grid.Children.Add(card);
    }

    private void BuildDevicesSection()
    {
        

        if (_latestDevices.Count == 0)
        {
            AddMetricRow(L.T("Sin dispositivos"), L.T("No disponible — Conecta un mando, un ratón, un teclado o unos cascos inalámbricos."));
            return;
        }

        // Selector strip
        var selectorBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
        var selected = _latestDevices.FirstOrDefault(d => d.DeviceKey == _selectedDeviceKey) ?? _latestDevices[0];
        _selectedDeviceKey = selected.DeviceKey;

        foreach (var d in _latestDevices)
        {
            string pctText = d.BatteryLabel();
            var btn = new Button
            {
                Content = $"{d.DisplayName} · {pctText}",
                Margin = new Thickness(0, 0, 8, 8),
                Style = (Style)System.Windows.Application.Current.FindResource(d.DeviceKey == selected.DeviceKey ? "PinkActionButtonStyle" : "GlassSecondaryButtonStyle")
            };
            var capKey = d.DeviceKey;
            btn.Click += (_, _) => { _selectedDeviceKey = capKey; RenderActiveTab(); };
            selectorBar.Children.Add(btn);
        }
        ContentHost.Children.Add(selectorBar);

        // Selected Device Detail Card
        var card = CreateCard();
        var root = new StackPanel();
        string pctLabel = selected.BatteryLabel(L.T("No disponible"));
        string statusLabel = selected.SupportsBattery ? (selected.IsCharging ? L.T("Cargando") : L.T("Con batería")) : L.T("No disponible");

        var topGrid = new Grid();
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftInfo = new StackPanel();
        leftInfo.Children.Add(new TextBlock { Text = selected.DisplayName, FontSize = 22, FontWeight = FontWeights.Bold, Foreground = PrimaryTextBrush() });
        leftInfo.Children.Add(new TextBlock { Text = $"{selected.ConnectionType} · {selected.OriginalName}", FontSize = 12.5, Foreground = MutedTextBrush(), Margin = new Thickness(0, 2, 0, 10) });

        var renameRow = new StackPanel { Orientation = Orientation.Horizontal };
        var renameBox = new TextBox { Width = 220, Text = selected.DisplayName, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 8, 0), Background = new SolidColorBrush(Color.FromRgb(20, 22, 32)), Foreground = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)) };
        var saveBtn = new Button { Content = L.T("Cambiar nombre"), Style = (Style)System.Windows.Application.Current.FindResource("PinkActionButtonStyle"), Margin = new Thickness(0, 0, 8, 0) };
        saveBtn.Click += (_, _) => DeviceRenameRequested?.Invoke(selected.DeviceKey, renameBox.Text);
        var resetBtn = new Button { Content = L.T("Restablecer mediciones"), Style = (Style)System.Windows.Application.Current.FindResource("GlassSecondaryButtonStyle") };
        resetBtn.Click += (_, _) => DeviceResetRequested?.Invoke(selected.DeviceKey);
        renameRow.Children.Add(renameBox);
        renameRow.Children.Add(saveBtn);
        renameRow.Children.Add(resetBtn);
        leftInfo.Children.Add(renameRow);

        var rightPct = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
        rightPct.Children.Add(new TextBlock { Text = pctLabel, FontSize = 34, FontWeight = FontWeights.Bold, Foreground = PrimaryTextBrush(), HorizontalAlignment = HorizontalAlignment.Right });
        rightPct.Children.Add(new TextBlock { Text = selected.BatteryFromGHub ? statusLabel + " · G HUB" : selected.BatteryIsEstimate ? statusLabel + L.T(" · estimado") : statusLabel, FontSize = 12, Foreground = MutedTextBrush(), HorizontalAlignment = HorizontalAlignment.Right });
        if(selected.BatteryPercent is int level)
            rightPct.Children.Add(new System.Windows.Controls.ProgressBar { Width=125, Height=6, Maximum=100, Value=level, Margin=new Thickness(0,7,0,0), Foreground=Ink("#21C56A"), Background=Ink("#25262D"), BorderThickness=new Thickness(0) });
        Grid.SetColumn(rightPct, 1);

        topGrid.Children.Add(leftInfo);
        topGrid.Children.Add(rightPct);
        root.Children.Add(topGrid);
        var tabs=new StackPanel{Orientation=Orientation.Horizontal, Margin=new Thickness(0,14,0,9)};
        foreach(var label in new[]{L.T("Resumen"),L.T("Historial"),L.T("Estadísticas")})
        {
            var border=new Border{BorderBrush=label==_devicePage?AccentBrush():Brushes.Transparent,BorderThickness=new Thickness(0,0,0,2),Margin=new Thickness(0,0,12,0)};
            var tab=new Button{Content=Words(label,13,label==_devicePage?PrimaryTextBrush():MutedTextBrush()),Padding=new Thickness(3,5,3,7),Background=Brushes.Transparent,BorderThickness=new Thickness(0)};
            tab.Click+=(_,_)=>{_devicePage=label;RenderActiveTab();};
            border.Child=tab;tabs.Children.Add(border);
        }
        root.Children.Add(tabs);

        // 4 Summary Metrics
        var metrics = new Grid { Margin = new Thickness(0, 18, 0, 16) };
        for (int i = 0; i < 4; i++) metrics.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        AddKpiCard(metrics, 0, L.T("Tiempo restante"), selected.EstimatedRemaining.HasValue ? $"{selected.EstimatedRemaining.Value:hh\\:mm}" : L.T("No disponible"), L.T("Estimado al ritmo actual"));
        AddKpiCard(metrics, 1, L.T("Duración batería"), selected.EstimatedFullDuration.HasValue ? $"{selected.EstimatedFullDuration.Value:hh\\:mm}" : L.T("No disponible"), L.T("De 100 % a 0 %"));
        AddKpiCard(metrics, 2, L.T("Velocidad descarga"), selected.DischargeRatePercentPerHour.HasValue ? $"{selected.DischargeRatePercentPerHour.Value:0.0} %/h" : L.T("No disponible"), L.T("Descenso medio"));
        AddKpiCard(metrics, 3, L.T("Última carga"), selected.LastChargedUtc?.ToLocalTime().ToString("dd/MM HH:mm") ?? "—", L.T("Registro local"));
        if(_devicePage!=L.T("Historial"))root.Children.Add(metrics);

        // 24h Battery History Canvas

        var history=CreateCard(8);
        var chart=PanelFor(history,L.T("Últimas 24 horas"), L.T("Batería · medida en este PC"));
        var day=DateTime.UtcNow.AddDays(-1);
        chart.Children.Add(Graph(selected.History.Where(h=>h.Timestamp>=day && h.BatteryPercent.HasValue).Select(h=>(double)h.BatteryPercent!.Value),0,100,AccentBrush(),195));
        if(_devicePage!=L.T("Estadísticas"))root.Children.Add(history);
        var detail=CreateCard(0);
        var facts=PanelFor(detail,L.T("Información del dispositivo"));
        facts.Children.Add(Words($"{selected.Category}   ·   {selected.ConnectionType}   ·   {selected.HardwareId}   ·   {(selected.VoltageMv is int mv ? mv + " mV" : L.T("Voltaje no disponible"))}",12,MutedTextBrush()));
        if(_devicePage!=L.T("Historial"))root.Children.Add(detail);

        card.Child = root;
        ContentHost.Children.Add(card);
    }

    private void BuildTaskbarAndWidgetSection() => BuildReferenceWidgetSettings();

    private void MoveIndicator(IndicatorConfig target, int delta)
    {
        var ordered = _settings.Current.Indicators.OrderBy(i => i.Order).ToList();
        int idx = ordered.IndexOf(target);
        int newIdx = Math.Clamp(idx + delta, 0, ordered.Count - 1);
        if (idx == newIdx) return;
        ordered.RemoveAt(idx);
        ordered.Insert(newIdx, target);
        for (int i = 0; i < ordered.Count; i++) ordered[i].Order = i;
        _settings.Save();
        SettingsUpdated?.Invoke();
        RenderActiveTab();
    }

    private void BuildAlertsSection()
    {
        AddHeader(L.T("Notificaciones inteligentes"), L.T("Avisos nativos de Windows 10/11 para batería, temperaturas y RAM"));
        var card = CreateCard();
        var stack = new StackPanel();
        var a = _settings.Current.Alerts;

        AddCheck(stack, L.T("Batería inferior al 20 %"), a.NotifyBattery20, v => a.NotifyBattery20 = v);
        AddCheck(stack, L.T("Batería inferior al 10 %"), a.NotifyBattery10, v => a.NotifyBattery10 = v);
        AddCheck(stack, L.T("Batería crítica inferior al 5 %"), a.NotifyBattery5, v => a.NotifyBattery5 = v);
        AddCheck(stack, L.T("Dispositivo completamente cargado (100 %)"), a.NotifyBatteryFull, v => a.NotifyBatteryFull = v);
        AddCheck(stack, L.F($"Temperatura CPU >= {a.HighCpuTempThresholdC:0} °C"), a.NotifyHighCpuTemp, v => a.NotifyHighCpuTemp = v);
        AddCheck(stack, L.F($"Temperatura GPU >= {a.HighGpuTempThresholdC:0} °C"), a.NotifyHighGpuTemp, v => a.NotifyHighGpuTemp = v);
        AddCheck(stack, L.F($"Uso de RAM >= {a.HighRamUsageThresholdPercent:0} %"), a.NotifyHighRamUsage, v => a.NotifyHighRamUsage = v);

        card.Child = stack;
        ContentHost.Children.Add(card);
    }

    private void BuildSettingsSection()
    {
        AddHeader(L.T("Configuración general"), L.T("Inicio con Windows, idioma, intervalo de actualización y respaldo JSON"));
        var card = CreateCard();
        var stack = new StackPanel();

        AddCheck(stack, L.T("Iniciar automáticamente con Windows"), _settings.Current.StartWithWindows, v => _settings.Current.StartWithWindows = v);
        AddCheck(stack, L.T("Iniciar minimizado en la bandeja del sistema"), _settings.Current.StartMinimizedToTray, v => _settings.Current.StartMinimizedToTray = v);
        AddCheck(stack, L.T("Mantener funcionando al cerrar la ventana"), _settings.Current.KeepRunningOnClose, v => _settings.Current.KeepRunningOnClose = v);

        stack.Children.Add(new TextBlock { Text = L.T("Idioma"), FontSize = 12, Foreground = MutedTextBrush(), Margin = new Thickness(0, 10, 0, 4) });
        var langCombo = new ComboBox { Style = (Style)System.Windows.Application.Current.FindResource("WidgetModeCombo"), Height = 32, Width = 220, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 14) };
        foreach (var (code, label) in new[] { ("en", "English"), ("es", "Español") })
        {
            var ci = new ComboBoxItem { Content = label, Tag = code };
            langCombo.Items.Add(ci);
            if (code == _settings.Current.Language) langCombo.SelectedItem = ci;
        }
        langCombo.SelectionChanged += (_, _) =>
        {
            if (langCombo.SelectedItem is ComboBoxItem ci && ci.Tag is string code)
            {
                _settings.Current.Language = code;
                _settings.Save();
                UpdateRequested?.Invoke();   // se abre otra vez, ya en el idioma nuevo
            }
        };
        stack.Children.Add(langCombo);

        var ioRow = new StackPanel { Orientation = Orientation.Horizontal };
        var exportBtn = new Button { Content = L.T("Exportar configuración JSON"), Style = (Style)System.Windows.Application.Current.FindResource("PinkActionButtonStyle"), Margin = new Thickness(0, 0, 10, 0) };
        exportBtn.Click += (_, _) =>
        {
            var dlg = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = "pinktara-gaming-monitor.json" };
            if (dlg.ShowDialog() == true) _settings.ExportToFile(dlg.FileName);
        };
        var importBtn = new Button { Content = L.T("Importar configuración JSON"), Style = (Style)System.Windows.Application.Current.FindResource("GlassSecondaryButtonStyle") };
        importBtn.Click += (_, _) =>
        {
            var dlg = new OpenFileDialog { Filter = "JSON (*.json)|*.json" };
            if (dlg.ShowDialog() == true)
            {
                _settings.ImportFromFile(dlg.FileName);
                ApplyThemeVisuals();
                SettingsUpdated?.Invoke();
                RenderActiveTab();
            }
        };
        ioRow.Children.Add(exportBtn);
        ioRow.Children.Add(importBtn);
        stack.Children.Add(ioRow);

        card.Child = stack;
        ContentHost.Children.Add(card);
    }

    private void AddCheck(StackPanel parent, string label, bool initial, Action<bool> setter)
    {
        var cb = new CheckBox { Content = label, IsChecked = initial, Foreground = PrimaryTextBrush(), Margin = new Thickness(0, 0, 0, 9) };
        cb.Click += (_, _) =>
        {
            setter(cb.IsChecked == true);
            _settings.Save();
            SettingsUpdated?.Invoke();
        };
        parent.Children.Add(cb);
    }

    private void AddHeader(string title, string subtitle)
    {
        ContentHost.Children.Add(new TextBlock { Text = title, FontSize = 24, FontWeight = FontWeights.Bold, Foreground = PrimaryTextBrush() });
        ContentHost.Children.Add(new TextBlock { Text = subtitle, FontSize = 13, Foreground = MutedTextBrush(), Margin = new Thickness(0, 4, 0, 18) });
    }

    private void AddSubHeader(string title)
    {
        ContentHost.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = PrimaryTextBrush(), Margin = new Thickness(0, 14, 0, 10) });
    }

    private void AddMetricRow(string label, string value)
    {
        var card = CreateCard(8);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var lbl = new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush() };
        var val = new TextBlock { Text = value, Foreground = PrimaryTextBrush(), TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(val, 1);
        grid.Children.Add(lbl);
        grid.Children.Add(val);
        card.Child = grid;
        ContentHost.Children.Add(card);
    }

    private static string FormatNum(double? val, string suffix) =>
        val.HasValue ? $"{val.Value:0.#}{suffix}" : L.T("No disponible");
}
