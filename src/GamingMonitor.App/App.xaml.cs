using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using PinkTara.GamingMonitor.Models;
using PinkTara.GamingMonitor.Services;
using PinkTara.GamingMonitor.Services.Devices;
using PinkTara.GamingMonitor.Services.Hardware;
using PinkTara.GamingMonitor.Services.Taskbar;
using PinkTara.GamingMonitor.Views;
using Application = System.Windows.Application;

namespace PinkTara.GamingMonitor;

public partial class App : Application
{
    private SettingsService _settingsService = null!;
    private HardwareMonitorService _hardwareService = null!;
    private DeviceManagerService _deviceManager = null!;
    private NotificationService _notificationService = null!;
    private TrayIconManager _trayManager = null!;

    private MainWindow _mainWindow = null!;
    private TaskbarStripWindow _taskbarStrip = null!;
    private FloatingWidgetWindow _floatingWidget = null!;
    private SeparateWidgetHost? _separate;
    private AppSettings? _widgetsSettings;
    private Window? _trayHover;
    private DispatcherTimer? _trayHoverTimer;
    private IndicatorId? _trayHoverId;
    private System.Drawing.Point _trayHoverPoint;
    private DateTime _trayHoverSince;
    private TaskbarFlyoutWindow _details = null!;
    private HardwareSnapshot _flyoutHw = new();
    private IReadOnlyList<WirelessDeviceInfo> _flyoutDevices = Array.Empty<WirelessDeviceInfo>();
    private DispatcherTimer _pollTimer = null!;
    private bool _isPolling;
    private readonly ConnectionMonitor _connections=new();
    private Task<ConnectionSnapshot>? _pendingConnections;
    private ConnectionSnapshot _lastConnections=new();
    private DateTime _nextConnectionsUtc;
    private Task<IReadOnlyList<WirelessDeviceInfo>>? _pendingDevices;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _settingsService = new SettingsService();
        L.Use(_settingsService.Current.Language);
        Tint.Apply(_settingsService.Current.ActiveTheme);
        _hardwareService = new HardwareMonitorService();
        _deviceManager = new DeviceManagerService(_settingsService);
        _notificationService = new NotificationService();

        _trayManager = new TrayIconManager();
        _mainWindow = new MainWindow(_settingsService);
        _power=new PowerTimerService(()=>_settingsService.Current.Power,()=>_settingsService.Save());
        _power.Changed+=()=>{if(!_closing)RefreshVisualReadings();};
        _power.WarningNeeded+=()=>new PowerWarning(_power,Views.MainWindow.VisualFont(_settingsService.Current.ActiveTheme.FontFamily)).Show();
        _mainWindow.PowerRequested+=OpenPower;
        _game=new GameModeService(()=>_settingsService.Current.GameMode??=new(),()=>_settingsService.Save());
        _mainWindow.GameModeRequested+=OpenGameMode;
        _updates=new WindowsUpdateService();
        _updates.Changed+=()=>{if(!_closing)RefreshVisualReadings();};
        _updates.Ready+=()=>{if(_settingsService.Current.Power.TellUpdates)_notificationService.UpdateReady();};
        MakeStrip();
        _floatingWidget = new FloatingWidgetWindow();
        _floatingWidget.ConnectionHover=BuildHoverCard;
        _details=new TaskbarFlyoutWindow();
        _details.OpenFullWindowRequested+=id=>{if(id.HasValue)_mainWindow.NavigateToIndicator(id.Value);else{_mainWindow.Show();_mainWindow.Activate();}};
        _mainWindow.ArrangeWidgetsRequested+=rows=>_separate?.Arrange(rows);
        _mainWindow.WidgetPreviewDetailsRequested+=OpenWidgetDetail;

        _trayManager.OpenMainWindowRequested += () =>
        {
            _mainWindow.Show();
            _mainWindow.Activate();
        };
        _trayManager.IndicatorClicked += OpenWidgetDetail;
        _trayManager.IndicatorHovered += id => QueueTrayHover(id);
        _trayManager.ExitRequested += ShutdownApp;
        _trayManager.UpdateRequested += UpdateApp;
        _mainWindow.UpdateRequested += UpdateApp;

        _mainWindow.SettingsUpdated += ApplyVisualSettings;
        _mainWindow.DeviceRenameRequested += (key, name) => _deviceManager.RenameDevice(key, name);
        _mainWindow.DeviceResetRequested += key => _deviceManager.ResetDeviceHistory(key);
        _mainWindow.ToggleFloatingWidgetRequested += () =>
        {
            if(_settingsService.Current.SeparateWidgetsEnabled)
                _settingsService.Current.SeparateWidgetsEnabled=false;
            else _settingsService.Current.SeparateWidgetsEnabled=true;
            _settingsService.Save();
            ApplyVisualSettings();
        };
        _floatingWidget.GeometryChanged += (l, t, w, h) =>
        {
            _settingsService.Current.FloatingWidget.Left = l;
            _settingsService.Current.FloatingWidget.Top = t;
            _settingsService.Current.FloatingWidget.Width = w;
            _settingsService.Current.FloatingWidget.Height = h;
            _settingsService.Save();
        };

        ApplyVisualSettings();
        ResumeAfterUpdate(e.Args);

        bool startMin = _settingsService.Current.StartMinimizedToTray || e.Args.Contains("--minimized");
        if (!startMin)
        {
            _mainWindow.Show();
        }

        _pollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(Math.Clamp(_settingsService.Current.PollingIntervalMs, 500, 10000))
        };
        _pollTimer.Tick += async (_, _) => await PollTickAsync();
        _pollTimer.Start();
        _ = PollTickAsync();
    }

    private PowerTimerService _power=null!;
    private WindowsUpdateService _updates=null!;
    private bool _closing;
    private PowerWindow? _powerWindow;
    private DateTime _powerClosed;

    /// <summary>La tira de la barra. Si el Explorador se reinicia, Windows se la lleva con la barra y aquí se hace otra.</summary>
    private void MakeStrip()
    {
        var strip=_taskbarStrip=new TaskbarStripWindow();
        strip.HoverCard=id=>(id==IndicatorId.PowerTimer&&_powerWindow is not null)||(id==IndicatorId.GameMode&&_gameWindow is not null)?throw new InvalidOperationException():BuildHoverCard(id);   // con el panel abierto, la tarjeta estorba
        strip.IndicatorClicked+=id=>
        {
            if(id==IndicatorId.PowerTimer)OpenPower();
            else if(id==IndicatorId.GameMode)OpenGameMode();
            else if(id==IndicatorId.CpuTemp && _flyoutHw.CpuTempC is null)ExplainCpu();
            else if(ConnectionSnapshot.IsConnection(id))OpenWidgetDetail(id);
            else _mainWindow.NavigateToIndicator(id);
        };
        strip.Closed+=(_,_)=>
        {
            if(_closing || !ReferenceEquals(strip,_taskbarStrip))return;
            var again=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
            again.Tick+=(_,_)=>{if(_closing){again.Stop();return;}if(!TaskbarBandService.HasTaskbar())return;again.Stop();MakeStrip();if(_settingsService.Current.UseTaskbarStrip)_taskbarStrip.Show();RefreshVisualReadings();};
            again.Start();
        };
    }

    private void OpenPower()
    {
        if(_powerWindow is not null){_powerWindow.Close();return;}
        if((DateTime.UtcNow-_powerClosed).TotalMilliseconds<250)return;     // el mismo clic que lo acaba de cerrar
        _powerWindow=new PowerWindow(_power,Views.MainWindow.VisualFont(_settingsService.Current.ActiveTheme.FontFamily));
        _powerWindow.Closed+=(_,_)=>{_powerWindow=null;_powerClosed=DateTime.UtcNow;};
        _powerWindow.Show();
    }

    private GameModeService _game=null!;
    private GameModeWindow? _gameWindow;
    private DateTime _gameClosed;
    private void OpenGameMode()
    {
        if(_gameWindow is not null){if(!_game.Busy)_gameWindow.Close();return;}
        if(_game.Busy||(DateTime.UtcNow-_gameClosed).TotalMilliseconds<250)return;
        _gameWindow=new GameModeWindow(_game,Views.MainWindow.VisualFont(_settingsService.Current.ActiveTheme.FontFamily));
        _gameWindow.Closed+=(_,_)=>{_gameWindow=null;_gameClosed=DateTime.UtcNow;};
        _gameWindow.Show();
    }

    private void ExplainCpu()
    {
        bool has=HardwareMonitorService.HasPawnIo(),admin=HardwareMonitorService.IsAdmin();
        string text=HardwareMonitorService.CpuTempHelp();
        if(has&&admin){System.Windows.MessageBox.Show(text,L.T("Temperatura del procesador"),MessageBoxButton.OK,MessageBoxImage.Information);return;}
        text+=has?L.T("\n\nTodo lo demás funciona sin eso.\n\n¿Abrirlo ahora como administrador?"):L.T("\n\nEs un controlador de Windows aparte, así que lo instalas tú si quieres. Después cierra y abre Gaming Monitor.\n\n¿Abrir su página oficial de descargas?");
        if(System.Windows.MessageBox.Show(text,L.T("Temperatura del procesador"),MessageBoxButton.YesNo,MessageBoxImage.Information)!=MessageBoxResult.Yes)return;
        if(has){UpdateApp(true);return;}
        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/namazso/PawnIO.Setup/releases"){UseShellExecute=true})?.Dispose();}catch(System.ComponentModel.Win32Exception){}
    }

    private void ApplyVisualSettings()
    {
        var cfg = _settingsService.Current;
        if (_pollTimer is not null)
        {
            _pollTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(cfg.PollingIntervalMs, 500, 10000));
        }

        if(!ReferenceEquals(cfg,_widgetsSettings))
        {
            _separate?.Dispose();
            _widgetsSettings=cfg;
            _separate=new SeparateWidgetHost(cfg,()=>_settingsService.Save());
            _separate.DetailsRequested=OpenWidgetDetail;
            _separate.HoverCard=BuildHoverCard;
        }

        _taskbarStrip.IconOnly=cfg.FloatingWidget.IconOnly;
        if(_taskbarStrip.Usable){if (cfg.UseTaskbarStrip) _taskbarStrip.Show(); else _taskbarStrip.Hide();}

        _floatingWidget.ApplySettings(cfg.FloatingWidget, cfg.ActiveTheme);
        RefreshVisualReadings();
    }

    private void RefreshVisualReadings()
    {
        var cfg=_settingsService.Current;
        var all=BuildIndicators(_flyoutHw,_flyoutDevices);
        // Una batería solo ocupa sitio si ese aparato está conectado.
        all.RemoveAll(i=>Wireless.IsBattery(i.Id)&&Wireless.Best(_flyoutDevices,i.Id) is null);
        var barIds=cfg.Indicators.Where(i=>i.Enabled&&i.ShowInTaskbar).Select(i=>i.Id).ToHashSet();
        var widgetIds=cfg.Indicators.Where(i=>i.Enabled&&i.ShowInWidget).Select(i=>i.Id).ToHashSet();
        var bar=all.Where(i=>barIds.Contains(i.Id)).ToList();
        _separate?.Sync(all);
        _taskbarStrip.IconOnly=cfg.FloatingWidget.IconOnly;
        _taskbarStrip.Ink=cfg.BarInk;_taskbarStrip.Back=cfg.BarBack;
        if(cfg.UseTaskbarStrip && _taskbarStrip.Usable) _taskbarStrip.RenderIndicators(cfg.ActiveTheme,bar);
        _trayManager.UpdateDynamicTrayIcons(cfg.UseDynamicTrayIcons,cfg.ActiveTheme.BorderlessWhiteIcons,cfg.FloatingWidget.IconOnly,
            bar.Select(i=>(i.Id,i.Tooltip,i.ValueText,i.AccentHex)).ToList());
        if(!cfg.FloatingWidget.Enabled || cfg.SeparateWidgetsEnabled)
        {_floatingWidget.Hide();return;}
        _floatingWidget.UpdateMetrics(cfg.ActiveTheme,all.Where(i=>widgetIds.Contains(i.Id))
            .Select(i=>(i.Id,i.Tooltip,i.ValueText,i.AccentHex)).ToList());
        if(!_floatingWidget.IsVisible)_floatingWidget.Show();
    }
    private async Task PollTickAsync()
    {
        if (_isPolling) return;
        _isPolling = true;
        try
        {
            var hw = await Task.Run(() => _hardwareService.ReadSnapshot());
            if(_pendingConnections is {IsCompleted:true} results)
            {
                _pendingConnections=null;
                try{_lastConnections=await results;}catch{_lastConnections=new();}
            }
            if(_pendingConnections is null && DateTime.UtcNow>=_nextConnectionsUtc)
            {
                _nextConnectionsUtc=DateTime.UtcNow.AddSeconds(5);
                _pendingConnections=Task.Run(_connections.ReadAsync);
            }
            hw.Connections=_lastConnections;
            // Publish fresh hardware values even if a Bluetooth device is slow.
            var devices = _flyoutDevices;
            if(_pendingDevices is { IsCompleted:true } completed)
            {
                _pendingDevices=null;
                try { devices=await completed; }
                catch(Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
            }

            _flyoutHw=hw;_flyoutDevices=devices;
            if(_details.IsVisible)_details.UpdateTelemetry(hw,devices,_settingsService.Current.ActiveTheme);
            _mainWindow.UpdateTelemetry(hw,devices);
            _notificationService.Evaluate(_settingsService.Current, hw,devices);

            _updates.Poll();
            RefreshVisualReadings();
            _pendingDevices ??= _deviceManager.PollAllAsync();
        }
        finally
        {
            _isPolling = false;
        }
    }

    private List<(IndicatorId Id, string IconGlyph, string ValueText, string Tooltip, string AccentHex)> BuildIndicators(
        HardwareSnapshot hw,
        IReadOnlyList<WirelessDeviceInfo> devices)
    {
        var list = new List<(IndicatorId, string, string, string, string)>();
        var headset = Wireless.Best(devices, IndicatorId.HeadsetBattery);
        var xbox = Wireless.Best(devices, IndicatorId.XboxBattery);
        var dualsense = Wireless.Best(devices, IndicatorId.DualSenseBattery);
        var mouse = Wireless.Best(devices, IndicatorId.MouseBattery);
        var other = Wireless.Best(devices, IndicatorId.OtherWirelessBattery);

        foreach (var cfg in _settingsService.Current.Indicators.OrderBy(i => i.Order))
        {
            var color = _settingsService.Current.ActiveTheme.IndicatorColor(cfg.Id,cfg.AccentHex); switch (cfg.Id)
            {
                case IndicatorId.UsbConnections:
                case IndicatorId.DisplayConnections:
                case IndicatorId.BluetoothConnections:
                    list.Add((cfg.Id,"",hw.Connections.For(cfg.Id)?.Count.ToString()??L.T("N/D"),ConnectionSnapshot.Title(cfg.Id),color));
                    break;
                case IndicatorId.PowerTimer:
                    list.Add((cfg.Id,"⏻",_power.Due is null&&_updates.State==UpdateState.RestartPending?L.T("Actualizar"):_power.Label(),L.T("Apagado del PC"),color));
                    break;
                case IndicatorId.GameMode:
                    list.Add((cfg.Id,"",L.T("Juego"),L.T("Modo Juego"),color));
                    break;
                case IndicatorId.CpuTemp:
                    list.Add((cfg.Id, "🌡", hw.CpuTempC.HasValue ? $"{hw.CpuTempC:0.#}°C" : L.T("N/D"), "CPU Temp", color));
                    break;
                case IndicatorId.CpuUsage:
                    list.Add((cfg.Id, "⚙", hw.CpuUsagePercent.HasValue ? $"{hw.CpuUsagePercent:0}%" : L.T("N/D"), L.T("CPU Uso"), color));
                    break;
                case IndicatorId.GpuTemp:
                    list.Add((cfg.Id, "🔥", hw.GpuTempC.HasValue ? $"{hw.GpuTempC:0}°C" : L.T("N/D"), "GPU Temp", color));
                    break;
                case IndicatorId.GpuUsage:
                    list.Add((cfg.Id, "▦", hw.GpuUsagePercent.HasValue ? $"{hw.GpuUsagePercent:0}%" : L.T("N/D"), L.T("GPU Uso"), color));
                    break;
                case IndicatorId.RamUsage:
                    list.Add((cfg.Id, "▤", hw.RamUsedGb.HasValue && hw.RamTotalGb > 0 ? $"{(hw.RamUsedGb.Value / hw.RamTotalGb.Value * 100):0}%" : L.T("N/D"), "RAM", color));
                    break;
                case IndicatorId.VramUsage:
                    list.Add((cfg.Id, "▥", hw.VramUsedMb.HasValue ? $"{(hw.VramUsedMb.Value / 1024.0):0.0}G" : L.T("N/D"), "VRAM", color));
                    break;
                case IndicatorId.HeadsetBattery:
                    list.Add((cfg.Id, "🎧", (headset?.BatteryLabel() ?? L.T("N/D")), headset?.DisplayName ?? L.T("Auriculares"), color));
                    break;
                case IndicatorId.XboxBattery:
                    list.Add((cfg.Id, "🎮", (xbox?.BatteryLabel() ?? L.T("N/D")), xbox?.DisplayName ?? L.T("Mando Xbox"), color));
                    break;
                case IndicatorId.DualSenseBattery:
                    list.Add((cfg.Id, "🕹", (dualsense?.BatteryLabel() ?? L.T("N/D")), dualsense?.DisplayName ?? L.T("Mando PlayStation"), color));
                    break;
                case IndicatorId.MouseBattery:
                    list.Add((cfg.Id, "", (mouse?.BatteryLabel() ?? L.T("N/D")), mouse?.DisplayName ?? L.T("Ratón"), color));
                    break;
                case IndicatorId.OtherWirelessBattery:
                    list.Add((cfg.Id, "🔋", (other?.BatteryLabel() ?? L.T("N/D")), other?.DisplayName ?? L.T("Inalámbrico"), color));
                    break;
            }
        }

        return list;
    }

    private FrameworkElement BuildHoverCard(IndicatorId id)=>HoverPreview.Build(id,_flyoutHw,_flyoutDevices,_settingsService.Current.ActiveTheme);

    private void QueueTrayHover(IndicatorId id)
    {
        if(!_settingsService.Current.UseDynamicTrayIcons || _details.IsVisible) return;
        var pt=System.Windows.Forms.Cursor.Position;
        if(_trayHoverId==id && Math.Abs(pt.X-_trayHoverPoint.X)<=12 && Math.Abs(pt.Y-_trayHoverPoint.Y)<=12)return;
        HideTrayHover();
        _trayHoverId=id;_trayHoverPoint=pt;_trayHoverSince=DateTime.UtcNow;
        if(_trayHoverTimer==null)
        {
            _trayHoverTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
            _trayHoverTimer.Tick+=(_,_)=>CheckTrayHover();
        }
        _trayHoverTimer.Start();
    }
    private void CheckTrayHover()
    {
        if(_trayHoverId is not IndicatorId id){HideTrayHover();return;}
        var pt=System.Windows.Forms.Cursor.Position;
        var elapsed=(DateTime.UtcNow-_trayHoverSince).TotalMilliseconds;
        if(!_settingsService.Current.UseDynamicTrayIcons || _details.IsVisible || Math.Abs(pt.X-_trayHoverPoint.X)>24 ||
           Math.Abs(pt.Y-_trayHoverPoint.Y)>24 || elapsed>6500){HideTrayHover();return;}
        if(elapsed<350 || _trayHover?.IsVisible==true)return;
        var screen=System.Windows.Forms.Screen.FromPoint(pt);
        var scale=TaskbarBandService.ScaleForScreen(screen);
        var area=screen.WorkingArea;
        double l=area.Left/scale,t=area.Top/scale,r=area.Right/scale,b=area.Bottom/scale;
        double x=pt.X/scale,y=pt.Y/scale;
        if(_trayHover==null){
            _trayHover=new Window{WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=System.Windows.Media.Brushes.Transparent,
                ShowInTaskbar=false,ShowActivated=false,Topmost=true,ResizeMode=ResizeMode.NoResize,SizeToContent=SizeToContent.WidthAndHeight,
                IsHitTestVisible=false,WindowStartupLocation=WindowStartupLocation.Manual};
            _trayHover.SourceInitialized+=(_,_)=>TaskbarBandService.ApplyToolWindowStyle(_trayHover,true);
        }
        var card=BuildHoverCard(id);
        card.Measure(new System.Windows.Size(double.PositiveInfinity,double.PositiveInfinity));
        _trayHover.Content=card;
        _trayHover.Left=Math.Clamp(x-card.DesiredSize.Width/2,l,Math.Max(l,r-card.DesiredSize.Width));
        _trayHover.Top=Math.Clamp(y-card.DesiredSize.Height-24,t,Math.Max(t,b-card.DesiredSize.Height));
        _trayHover.Show();
    }
    private void HideTrayHover()
    {
        _trayHoverTimer?.Stop();
        _trayHoverId=null;
        if(_trayHover?.IsVisible==true)_trayHover.Hide();
    }
    private void OpenWidgetDetail(IndicatorId id)
    {
        HideTrayHover();
        if(id==IndicatorId.PowerTimer){OpenPower();return;}
        if(id==IndicatorId.GameMode){OpenGameMode();return;}
        if(id==IndicatorId.CpuTemp && _flyoutHw.CpuTempC is null){ExplainCpu();return;}
        if(ConnectionSnapshot.IsConnection(id))
        {
            var dialog=new Window {Title=ConnectionSnapshot.Title(id),Width=390,SizeToContent=System.Windows.SizeToContent.Height,
                MaxHeight=560,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=System.Windows.Media.Brushes.Black,
                Content=new System.Windows.Controls.ScrollViewer {VerticalScrollBarVisibility=System.Windows.Controls.ScrollBarVisibility.Auto,
                    Content=HoverPreview.BuildConnectionDetails(id,_flyoutHw.Connections)}};
            dialog.Show();dialog.Activate();
            return;
        }
        _details.FocusIndicator(id);
        _details.UpdateTelemetry(_flyoutHw,_flyoutDevices,_settingsService.Current.ActiveTheme);
        if(!_details.IsVisible)_details.Show();
        var cursor=System.Windows.Forms.Cursor.Position;
        var area=System.Windows.Forms.Screen.FromPoint(cursor).WorkingArea;
        var transform=PresentationSource.FromVisual(_details)?.CompositionTarget?.TransformFromDevice ?? System.Windows.Media.Matrix.Identity;
        var a=transform.Transform(new System.Windows.Point(area.Left,area.Top));
        var b=transform.Transform(new System.Windows.Point(area.Right,area.Bottom));
        var c=transform.Transform(new System.Windows.Point(cursor.X,cursor.Y));
        _details.Left=Math.Clamp(c.X-_details.Width/2,a.X,Math.Max(a.X,b.X-_details.Width));
        _details.Top=Math.Clamp(c.Y-_details.Height-14,a.Y,Math.Max(a.Y,b.Y-_details.Height));
        _details.Activate();
    }

    /// <summary>Se cierra y se vuelve a abrir solo, para coger la versión nueva. Hereda el permiso, así que Windows no vuelve a preguntar.</summary>
    private void UpdateApp()=>UpdateApp(false);
    private void UpdateApp(bool admin)
    {
        var exe=Environment.ProcessPath;
        if(exe is null||!System.IO.File.Exists(exe)||!System.IO.File.Exists(System.IO.Path.ChangeExtension(exe,".dll"))){System.Windows.MessageBox.Show(L.T("No encuentro el programa para abrirlo otra vez. No se ha cerrado nada."),"Gaming Monitor");return;}
        var start=new System.Diagnostics.ProcessStartInfo(exe){UseShellExecute=admin,WorkingDirectory=System.IO.Path.GetDirectoryName(exe)};
        if(admin)start.Verb="runas";
        start.ArgumentList.Add(_mainWindow.IsVisible?"--ventana":"--minimized");
        if(_power.Manual&&_power.Due is DateTime due)start.ArgumentList.Add("--apagar="+due.Ticks);     // la cuenta atrás del apagado sigue igual
        // Si se dice que no al permiso, se queda abierto como estaba.
        if(admin){try{System.Diagnostics.Process.Start(start)?.Dispose();}catch(System.ComponentModel.Win32Exception){return;}ShutdownApp();return;}
        ShutdownApp();
        System.Diagnostics.Process.Start(start)?.Dispose();
    }
    private void ResumeAfterUpdate(string[] args)
    {
        foreach(var a in args)
        {
            if(a=="--ventana"){_mainWindow.Show();_mainWindow.Activate();}
            else if(a.StartsWith("--apagar=")&&long.TryParse(a[9..],out var ticks)&&ticks>0&&ticks<=DateTime.MaxValue.Ticks)
            {
                var left=new DateTime(ticks)-DateTime.Now;
                if(left>TimeSpan.FromSeconds(5)&&left<TimeSpan.FromDays(2))_power.Start(left);
            }
        }
    }

    private void ShutdownApp()
    {
        _closing=true;
        _pollTimer.Stop();
        _power.Dispose();
        HideTrayHover();
        _trayHover?.Close();
        _separate?.Dispose();
        _details.Close();
        _taskbarStrip.Close();
        _floatingWidget.Close();
        _trayManager.Dispose();
        _hardwareService.Dispose();
        Shutdown();
    }
}
