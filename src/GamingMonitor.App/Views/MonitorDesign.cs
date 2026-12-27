using PinkTara.GamingMonitor.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using PinkTara.GamingMonitor.Models;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace PinkTara.GamingMonitor.Views;
public partial class MainWindow
{
    private static Brush Ink(string hex) => (Brush)new System.Windows.Media.BrushConverter().ConvertFromString(hex)!;
    private static Grid Columns(params double[] sizes)
    {
        var grid = new Grid();
        foreach(var n in sizes) grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(n,GridUnitType.Star)});
        return grid;
    }
    private static void Put(Grid g, UIElement e, int col) { Grid.SetColumn(e,col); g.Children.Add(e); }
    private TextBlock Words(string? text, double size=13, Brush? ink=null, bool bold=false, bool digits=false)
    {
        var t=new TextBlock{Text=text??"—",FontSize=size,Foreground=ink??PrimaryTextBrush(),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis};
        if(digits)t.FontFamily=new FontFamily("Cascadia Mono, Consolas");
        return t;
    }
    private StackPanel PanelFor(Border card, string title, string? hint=null)
    {
        var stack=new StackPanel();
        stack.Children.Add(Words(title,16,bold:true));
        if(hint!=null){var t=Words(hint,12,MutedTextBrush());t.Margin=new Thickness(0,4,0,9);t.TextWrapping=TextWrapping.Wrap;stack.Children.Add(t);}
        card.Child=stack;
        return stack;
    }
    private TextBlock Link(string text, string tab)
    {
        var el=Words(text,12,AccentBrush(),true);
        el.Cursor=System.Windows.Input.Cursors.Hand;
        el.MouseLeftButtonUp+=(_,_)=>{_activeTab=tab;RenderActiveTab();};
        return el;
    }
    private void PaintNav()
    {
        var icons=new[]{"\uE80F","\uE7F6","\uE950","\uE7F4","\uE790","\uE713","\uE8B7"};
        for(int i=0;i<NavStack.Children.Count;i++)
        {
            if(NavStack.Children[i] is not Button button)continue;
            button.ToolTip=icons[i%icons.Length];
            bool active=(string)button.Tag==_activeTab;
            button.Background=active?AccentBrush():Brushes.Transparent;
            button.Foreground=active?(Tint.Multi?Ink("#111111"):Brushes.White):MutedTextBrush();
            button.BorderBrush=Tint.Multi&&!active?Ink(Tint.Pastel[i%Tint.Pastel.Length]):button.Foreground;
            if(active)TopBreadcrumb.Text=$"PinkTara Studio / {button.Content}";
        }
    }
    private static string IndicatorName(IndicatorId id)=>ConnectionSnapshot.IsConnection(id)?ConnectionSnapshot.Title(id):id switch
    {
        IndicatorId.CpuTemp=>L.T("Temperatura CPU"), IndicatorId.CpuUsage=>L.T("Uso CPU"),
        IndicatorId.GpuTemp=>L.T("Temperatura GPU"), IndicatorId.GpuUsage=>L.T("Uso GPU"),
        IndicatorId.RamUsage=>L.T("Uso RAM"), IndicatorId.VramUsage=>L.T("Uso VRAM"),
        IndicatorId.HeadsetBattery=>L.T("Batería auriculares"),
        IndicatorId.XboxBattery=>L.T("Batería mando Xbox"), IndicatorId.DualSenseBattery=>L.T("Batería mando PlayStation"), IndicatorId.MouseBattery=>L.T("Batería ratón"),
        IndicatorId.PowerTimer=>L.T("Apagado del PC"), IndicatorId.GameMode=>L.T("Modo Juego"), _=>L.T("Teclado y otros")
    };
    private WirelessDeviceInfo? DeviceFor(IndicatorId id)=>Services.Devices.Wireless.Best(_latestDevices,id);
    private string TinyValue(IndicatorId id)
    {
        if(ConnectionSnapshot.IsConnection(id))return _latestHw.Connections.For(id)?.Count.ToString()??L.T("N/D");
        if(id==IndicatorId.PowerTimer)return Services.PowerTimerService.Current?.Label()??Services.PowerTimerService.Idle;
        if(id==IndicatorId.GameMode)return L.T("Juego");
        double? pct(double? u,double? t)=>t is >0 && u.HasValue ? u/t*100:null;
        return id switch {
         IndicatorId.CpuTemp => FormatNum(_latestHw.CpuTempC," °C"), IndicatorId.CpuUsage => FormatNum(_latestHw.CpuUsagePercent,"%"),
         IndicatorId.GpuTemp => FormatNum(_latestHw.GpuTempC," °C"), IndicatorId.GpuUsage => FormatNum(_latestHw.GpuUsagePercent,"%"),
         IndicatorId.RamUsage => FormatNum(pct(_latestHw.RamUsedGb,_latestHw.RamTotalGb),"%"), IndicatorId.VramUsage => FormatNum(pct(_latestHw.VramUsedMb,_latestHw.VramTotalMb),"%"),
         _ => (DeviceFor(id)?.BatteryLabel("-") ?? "-")};
    }
    private Border PreviewStrip(bool realValues)
    {
        var outer=new Border{Background=Ink(Tint.Multi?"#1C1C1C":"#302228"),CornerRadius=new CornerRadius(10),Padding=new Thickness(12,5,12,5),Margin=new Thickness(0,8,0,0)};
        var bar=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        foreach(var x in _settings.Current.Indicators.Where(x=>x.Enabled&&x.ShowInTaskbar).OrderBy(x=>x.Order))
        {
            var group=new StackPanel{Orientation=Orientation.Horizontal};
            var icon=TaskbarStripWindow.BuildMinimalVectorIcon(x.Id,13,Ink(_settings.Current.ActiveTheme.IndicatorColor(x.Id,x.AccentHex)));
            icon.Margin=new Thickness(0,0,6,0);group.Children.Add(icon);
            var v=realValues?TinyValue(x.Id):"—";
            group.Children.Add(Words(v==L.T("No disponible")?"—":v,12,Brushes.White,true,true));
            var btn=new Button{Content=group,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(5,2,6,2),ToolTip=IndicatorName(x.Id)};
            var id=x.Id;btn.Click+=(_,_)=>NavigateToIndicator(id);bar.Children.Add(btn);
        }
        if(bar.Children.Count==0)bar.Children.Add(Words(L.T("Sin indicadores activos"),12,Brushes.White));
        outer.Child=bar;return outer;
    }
    private void DesignOverview()
    {
        var card=CreateCard(20);
        var p=PanelFor(card,L.T("Indicadores activos en barra de tareas"),L.T("Lecturas locales de Windows · pulsa un indicador para abrir su panel."));
        var titleLink=Link(L.T("Configurar orden y widget"),"Taskbar");titleLink.VerticalAlignment=VerticalAlignment.Center;
        var banner=new DockPanel();DockPanel.SetDock(titleLink,Dock.Right);banner.Children.Add(titleLink);
        var heading=(UIElement)p.Children[0];p.Children.RemoveAt(0);banner.Children.Add(heading);p.Children.Insert(0,banner);
        p.Children.Add(PreviewStrip(true));ContentHost.Children.Add(card);
        var grid=Columns(1,1,1);grid.Margin=new Thickness(0,0,0,20);
        var hw=_latestHw;
        AddKpiCard(grid,0,L.T("Procesador"),FormatNum(hw.CpuTempC," °C"),hw.CpuName+" · "+FormatNum(hw.CpuUsagePercent," %"));
        AddKpiCard(grid,1,L.T("Gráfica"),FormatNum(hw.GpuTempC," °C"),hw.GpuName);
        AddKpiCard(grid,2,L.T("Memoria RAM"),hw.RamUsedGb.HasValue&&hw.RamTotalGb.HasValue?$"{hw.RamUsedGb:0.#} / {hw.RamTotalGb:0.#} GB":"—",L.T("Disponible: ")+FormatNum(hw.RamAvailableGb," GB"));
        ContentHost.Children.Add(grid);
        var device=CreateCard();var summary=PanelFor(device,L.T("Dispositivos inalámbricos"));
        var link=Link(L.T("Ver historial y gráficas"),"Devices");link.VerticalAlignment=VerticalAlignment.Center;
        var title=new DockPanel{Margin=new Thickness(0,0,0,10)};DockPanel.SetDock(link,Dock.Right);title.Children.Add(link);
        var t=(UIElement)summary.Children[0];summary.Children.RemoveAt(0);title.Children.Add(t);summary.Children.Add(title);
        foreach(var d in _latestDevices.Where(x=>x.IsConnected))
        {
            var line=Columns(4,1);line.Margin=new Thickness(5,10,5,8);
            var info=new StackPanel();info.Children.Add(Words(d.DisplayName,bold:true));
            info.Children.Add(Words($"{d.ConnectionType} · {d.HardwareId}"+(d.VoltageMv is int m?$" · {m} mV":""),11.5,MutedTextBrush()));
            var val=new StackPanel{HorizontalAlignment=HorizontalAlignment.Right};
            val.Children.Add(Words(d.BatteryLabel(L.T("No disponible")),13,bold:true,digits:true));
            val.Children.Add(Words(d.BatteryFromGHub?"G HUB":d.BatteryIsEstimate?L.T("Estimado por voltaje"):d.BatteryPercent.HasValue?(d.IsCharging?L.T("Cargando"):L.T("Con batería")):L.T("Sin lectura"),11,MutedTextBrush()));
            Put(line,info,0);Put(line,val,1);summary.Children.Add(line);
            summary.Children.Add(new Border{Height=1,Background=Ink("#25262D"),Opacity=.65});
        }
        if(!_latestDevices.Any(x=>x.IsConnected))summary.Children.Add(Words(L.T("No se detectan dispositivos compatibles"),12,MutedTextBrush()));
        ContentHost.Children.Add(device);
    }
    private FrameworkElement Graph(IEnumerable<double> points,double lo,double hi,Brush stroke,double height=124)
    {
        var data=points.ToArray();
        if(data.Length<2)return new Border{Height=height,Child=new TextBlock{Text=L.T("Aún no hay suficientes lecturas"),Foreground=MutedTextBrush(),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
        var vb=new Viewbox{Height=height,Stretch=Stretch.Fill};
        var c=new Canvas{Width=640,Height=130};
        for(int i=0;i<5;i++){double y=8+28*i;c.Children.Add(new Line{X1=5,Y1=y,X2=635,Y2=y,Stroke=Ink("#272832"),StrokeThickness=.6,StrokeDashArray=new DoubleCollection{4,5}});}
        var line=new Polyline{Stroke=stroke,StrokeThickness=2};
        for(int i=0;i<data.Length;i++)line.Points.Add(new System.Windows.Point(5+i*630.0/(data.Length-1),120-112*Math.Clamp((data[i]-lo)/Math.Max(1,hi-lo),0,1)));
        Color col=stroke is SolidColorBrush solid?solid.Color:Tint.Accent;
        var fill=new Polygon{Fill=new LinearGradientBrush(Color.FromArgb(92,col.R,col.G,col.B),Color.FromArgb(5,col.R,col.G,col.B),90),Points=new PointCollection(line.Points)};
        fill.Points.Add(new System.Windows.Point(635,120));fill.Points.Add(new System.Windows.Point(5,120));
        c.Children.Add(fill);c.Children.Add(line);vb.Child=c;return vb;
    }
    private void DesignHardware()
    {
        var h=_latestHw;
        var heads=Columns(1,1);
        for(int i=0;i<2;i++)
        {
            bool cpu=i==0; var tint=Ink(Tint.Multi?(cpu?"#F9A8D4":"#93C5FD"):cpu?"#EC4899":"#FF5B7A");
            var card=CreateCard(19);card.Margin=new Thickness(cpu?0:8,0,cpu?8:0,19);
            var p=PanelFor(card,cpu?L.T("Procesador (CPU)"):L.T("Tarjeta gráfica (GPU)"),cpu?h.CpuName:h.GpuName);
            var row=Columns(1,1,1);
            AddKpiCard(row,0,L.T("Temperatura"),FormatNum(cpu?h.CpuTempC:h.GpuTempC," °C"),"");
            AddKpiCard(row,1,L.T("Uso"),FormatNum(cpu?h.CpuUsagePercent:h.GpuUsagePercent," %"),"");
            AddKpiCard(row,2,L.T("Frecuencia"),FormatNum(cpu?h.CpuClockMhz:h.GpuClockMhz," MHz"),"");
            p.Children.Add(row);var t=Words(L.T("Temperatura · mediciones recientes"),11,MutedTextBrush());t.Margin=new Thickness(0,14,0,3);p.Children.Add(t);
            p.Children.Add(Graph(cpu?_cpuTempHist:_gpuTempHist,25,100,tint));Put(heads,card,i);
        }
        ContentHost.Children.Add(heads);
        var bottom=Columns(1,1,1);
        for(int i=0;i<3;i++)
        {
            var c=CreateCard();c.Margin=new Thickness(i==0?0:7,0,i==2?0:7,0);
            var p=PanelFor(c,new[]{L.T("Memoria RAM y VRAM"),L.T("Unidades de almacenamiento"),L.T("Ventiladores del sistema")}[i]);
            if(i==0)
            {
                AddUsage(p,L.T("RAM utilizada"),h.RamUsedGb,h.RamTotalGb,Ink(Tint.Multi?"#C4B5FD":"#B56AFF")," GB");
                AddUsage(p,L.T("VRAM dedicada"),h.VramUsedMb/1024,h.VramTotalMb/1024,AccentBrush()," GB");
            }
            else if(i==1)
            {
                foreach(var d in h.Drives){p.Children.Add(Words(d.Name,bold:true));p.Children.Add(Words(FormatNum(d.TemperatureC," °C")+L.T(" · Libre: ")+FormatNum(d.FreeGb," GB"),11,MutedTextBrush(),digits:true));}
                if(h.Drives.Count==0)p.Children.Add(Words(L.T("Sin lecturas"),12,MutedTextBrush()));
            } else
            {
                foreach(var f in h.Fans)p.Children.Add(Words(f.Name+" · "+FormatNum(f.Rpm," RPM"),12,MutedTextBrush()));
                if(h.Fans.Count==0)p.Children.Add(Words(L.T("Sin lecturas"),12,MutedTextBrush()));
            }
            Put(bottom,c,i);
        }
        ContentHost.Children.Add(bottom);
    }
    private void AddUsage(StackPanel p,string name,double? used,double? total,Brush tint,string unit)
    {
        var t=Words(name+" · "+FormatNum(used,unit)+" / "+FormatNum(total,unit),12);t.Margin=new Thickness(0,10,0,5);p.Children.Add(t);
        p.Children.Add(new System.Windows.Controls.ProgressBar{Height=7,Minimum=0,Maximum=100,Value=total is >0&&used.HasValue?Math.Clamp(used.Value/total.Value*100,0,100):0,Foreground=tint,Background=Ink("#25262D"),BorderThickness=new Thickness(0)});
    }
    private Button TinyAction(string label, bool active, Action run)
    {
        var b=new Button{Content=label,Style=(Style)System.Windows.Application.Current.FindResource(active?"PinkActionButtonStyle":"GlassSecondaryButtonStyle"),
           FontSize=11,Padding=new Thickness(9,5,9,5),Margin=new Thickness(0,0,6,6),FocusVisualStyle=null};
        b.Click+=(_,_)=>run();
        return b;
    }
    private void RedrawWidgetSettings()
    {
        _settings.Save();
        SettingsUpdated?.Invoke();
        RenderActiveTab();
    }
    private Border DesignTaskbarMock()
    {
        var cfg=_settings.Current;
        var glass=new Border{Margin=new Thickness(0,11,0,0),Height=290,CornerRadius=new CornerRadius(13),
          BorderBrush=Ink("#2D2933"),BorderThickness=new Thickness(1),ClipToBounds=true,Background=new LinearGradientBrush(Color.FromRgb(17,15,24),Color.FromRgb(22,16,24),28)};
        var layout=new DockPanel();
        var primary=System.Windows.Forms.Screen.PrimaryScreen;
        var sz=primary?.Bounds;
        var heading=Words(sz is System.Drawing.Rectangle monitor?L.F($"▱   {monitor.Width} × {monitor.Height} · Vista previa"): L.T("▱   Vista previa del escritorio"),11.5,MutedTextBrush(),digits:true);
        heading.Margin=new Thickness(16,12,16,0);DockPanel.SetDock(heading,Dock.Top);layout.Children.Add(heading);
        var bottom=new Border{Height=46,Background=Ink(Tint.Multi?"#1C1C1C":"#302228"),BorderThickness=new Thickness(0,1,0,0),BorderBrush=Ink("#40333B"),Padding=new Thickness(14,3,14,3)};
        var bar=new DockPanel(){VerticalAlignment=VerticalAlignment.Center};
        var clock=Words(DateTime.Now.ToString("HH:mm")+"\n"+DateTime.Now.ToString("dd/MM/yyyy"),10,MutedTextBrush(),digits:true);
        clock.TextAlignment=TextAlignment.Right;clock.Margin=new Thickness(9,0,0,0);DockPanel.SetDock(clock,Dock.Right);bar.Children.Add(clock);
        var badges=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        foreach(var x in cfg.Indicators.Where(x=>x.Enabled&&x.ShowInTaskbar).OrderBy(x=>x.Order))
        {
            string v=TinyValue(x.Id);if(v==L.T("No disponible"))v="—";
            var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};

            {
                var sym=TaskbarStripWindow.BuildMinimalVectorIcon(x.Id,13,cfg.ActiveTheme.BorderlessWhiteIcons&&!cfg.ActiveTheme.HasIndicatorColor(x.Id)?Brushes.White:Ink(cfg.ActiveTheme.IndicatorColor(x.Id,x.AccentHex)));
                                var tagged=TaskbarStripWindow.BuildLabeledGlyph(x.Id,sym,cfg.ActiveTheme.BorderlessWhiteIcons&&!cfg.ActiveTheme.HasIndicatorColor(x.Id)?Brushes.White:Ink(cfg.ActiveTheme.IndicatorColor(x.Id,x.AccentHex)),!cfg.FloatingWidget.IconOnly);
                tagged.Margin=new Thickness(0,0,cfg.FloatingWidget.IconOnly?0:4,0);row.Children.Add(tagged);
            }
            if(!cfg.FloatingWidget.IconOnly)
            {

                row.Children.Add(Words(v,11,Brushes.White,true,true));
            }
            var interior=new Border{Child=row,Background=cfg.UseDynamicTrayIcons&&!cfg.ActiveTheme.BorderlessWhiteIcons?Ink("#101016"):Brushes.Transparent,
                BorderBrush=Ink(_settings.Current.ActiveTheme.IndicatorColor(x.Id,x.AccentHex)),BorderThickness=cfg.UseDynamicTrayIcons&&!cfg.ActiveTheme.BorderlessWhiteIcons?new Thickness(1):new Thickness(0),
                CornerRadius=new CornerRadius(6),Padding=new Thickness(6,4,6,4)};
            var btn=new Button{Content=interior,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(1),Margin=new Thickness(2,0,0,0)};
            var id=x.Id;
            HoverPreview.Attach(btn,()=>HoverPreview.Build(id,_latestHw,_latestDevices));
            btn.Click+=(_,_)=>WidgetPreviewDetailsRequested?.Invoke(id);
            badges.Children.Add(btn);
        }
        if(!cfg.UseTaskbarStrip&&!cfg.UseDynamicTrayIcons)badges.Visibility=Visibility.Collapsed;
        DockPanel.SetDock(badges,Dock.Right);bar.Children.Add(badges);
        var label=Words(L.T("W11   Barra de tareas de Windows"),12,MutedTextBrush());label.VerticalAlignment=VerticalAlignment.Center;bar.Children.Add(label);
        bottom.Child=bar;DockPanel.SetDock(bottom,Dock.Bottom);layout.Children.Add(bottom);
        var floating=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Opacity=.95,Margin=new Thickness(12,6,140,21)};
        var floatingItems=cfg.Indicators.Where(x=>cfg.SeparateWidgetsEnabled?x.Enabled&&cfg.SeparateWidgetIds.Contains(x.Id):cfg.FloatingWidget.Enabled&&x.Enabled&&x.ShowInWidget).OrderBy(x=>x.Order);
        foreach(var x in floatingItems) {
                        Brush ink=cfg.FloatingWidget.BorderlessTransparent?Brushes.White:Ink(_settings.Current.ActiveTheme.IndicatorColor(x.Id,x.AccentHex));
            var glyph=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(8,3,3,3)};
            var tag=TaskbarStripWindow.BuildLabeledGlyph(x.Id,TaskbarStripWindow.BuildMinimalVectorIcon(x.Id,13,ink),ink,!cfg.FloatingWidget.IconOnly);
            glyph.Children.Add(tag);
            if(!cfg.FloatingWidget.IconOnly){var value=Words(TinyValue(x.Id),11,LightInk(),true,true);value.Margin=new Thickness(4,0,0,0);value.VerticalAlignment=VerticalAlignment.Center;glyph.Children.Add(value);}
            HoverPreview.Attach(glyph,()=>HoverPreview.Build(x.Id,_latestHw,_latestDevices));floating.Children.Add(glyph);
        }
        layout.Children.Add(floating);glass.Child=layout;return glass;
    }
    private static Brush LightInk()=>Ink("#EAE6EF");
    private void BuildReferenceWidgetSettings()
    {
        var cfg=_settings.Current;var fw=cfg.FloatingWidget;
        var outer=CreateCard(24);var top=new StackPanel();outer.Child=top;
        var head=new DockPanel {LastChildFill=true};
        var modes=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        var borderless=cfg.ActiveTheme.BorderlessWhiteIcons&&fw.BorderlessTransparent;
        modes.Children.Add(TinyAction(borderless?L.T("Sin bordes: Sí"):L.T("Sin bordes: No"),borderless,()=>{cfg.ActiveTheme.BorderlessWhiteIcons=!borderless;fw.BorderlessTransparent=!borderless;RedrawWidgetSettings();}));
        modes.Children.Add(TinyAction(cfg.BarInk switch{BarInk.White=>L.T("Números: blancos"),BarInk.Black=>L.T("Números: negros"),_=>L.T("Números: automático")},cfg.BarInk!=BarInk.Auto,()=>{cfg.BarInk=(BarInk)(((int)cfg.BarInk+1)%3);RedrawWidgetSettings();}));
        modes.Children.Add(TinyAction(cfg.BarBack switch{BarBack.Always=>L.T("Tirita oscura: siempre"),BarBack.Never=>L.T("Tirita oscura: nunca"),_=>L.T("Tirita oscura: automática")},cfg.BarBack!=BarBack.Auto,()=>{cfg.BarBack=(BarBack)(((int)cfg.BarBack+1)%3);RedrawWidgetSettings();}));
        modes.Children.Add(TinyAction(L.T("Solo icono"),fw.IconOnly,()=>{fw.IconOnly=!fw.IconOnly;RedrawWidgetSettings();}));
        modes.Children.Add(TinyAction(L.T("Tira compacta en barra"),cfg.UseTaskbarStrip,()=>{cfg.UseTaskbarStrip=!cfg.UseTaskbarStrip;cfg.UseDynamicTrayIcons=false;RedrawWidgetSettings();}));
        modes.Children.Add(TinyAction(L.T("Iconos dinámicos en bandeja"),cfg.UseDynamicTrayIcons,()=>{cfg.UseDynamicTrayIcons=!cfg.UseDynamicTrayIcons;cfg.UseTaskbarStrip=false;RedrawWidgetSettings();}));
        DockPanel.SetDock(modes,Dock.Right);head.Children.Add(modes);
        var banner=new StackPanel();
        var heading=Words(L.T("Widgets independientes y barra de tareas (Windows 11 / 10)"),15,bold:true);heading.TextWrapping=TextWrapping.Wrap;banner.Children.Add(heading);
        var subtitle=Words(L.T("Pasa el cursor para ver su tarjeta o pulsa para abrir los detalles."),12,MutedTextBrush());subtitle.TextWrapping=TextWrapping.Wrap;banner.Children.Add(subtitle);
        head.Children.Add(banner);top.Children.Add(head);top.Children.Add(DesignTaskbarMock());ContentHost.Children.Add(outer);
        var cols=Columns(1.43,1);
        var left=CreateCard(8);left.Margin=new Thickness(0,0,9,0);
        var list=PanelFor(left,L.T("Añadir, ocultar y mover por fila"),L.T("Usa la barra original, widgets independientes o ambos."));
        var quick=new WrapPanel();
        quick.Children.Add(TinyAction(L.T("1 fila"),false,()=>ArrangeWidgetsRequested?.Invoke(1)));
        quick.Children.Add(TinyAction(L.T("2 filas"),false,()=>ArrangeWidgetsRequested?.Invoke(2)));
        quick.Children.Add(TinyAction(L.T("Todos en barra"),false,()=>{foreach(var i in cfg.Indicators){i.Enabled=true;i.ShowInTaskbar=true;}cfg.UseTaskbarStrip=true;cfg.UseDynamicTrayIcons=false;RedrawWidgetSettings();}));
                quick.Children.Add(TinyAction(L.T("Todos separados"),false,()=>{
            cfg.SeparateWidgetsEnabled=true;
            foreach(var i in cfg.Indicators)i.Enabled=true;
            cfg.SeparateWidgetIds=cfg.Indicators.Select(i=>i.Id).ToHashSet();
            RedrawWidgetSettings();
            ArrangeWidgetsRequested?.Invoke(1);
        }));
        quick.Children.Add(TinyAction(L.T("Ocultar widgets"),false,()=>{cfg.SeparateWidgetsEnabled=false;fw.Enabled=false;RedrawWidgetSettings();}));
        list.Children.Add(quick);
        foreach(var entry in cfg.Indicators.OrderBy(x=>x.Order)){
            var row=new DockPanel{Margin=new Thickness(0,4,0,1),MinHeight=36};
            var cmds=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
            bool wOn=cfg.SeparateWidgetsEnabled?cfg.SeparateWidgetIds.Contains(entry.Id):entry.ShowInWidget;
            cmds.Children.Add(TinyAction(L.T("Barra"),entry.ShowInTaskbar,()=>{entry.ShowInTaskbar=!entry.ShowInTaskbar;if(entry.ShowInTaskbar)entry.Enabled=true;RedrawWidgetSettings();}));
            cmds.Children.Add(TinyAction("Widget",wOn,()=>{if(cfg.SeparateWidgetsEnabled){if(wOn)cfg.SeparateWidgetIds.Remove(entry.Id);else{entry.Enabled=true;cfg.SeparateWidgetIds.Add(entry.Id);}}else{entry.ShowInWidget=!wOn;if(entry.ShowInWidget)entry.Enabled=true;}RedrawWidgetSettings();}));
            cmds.Children.Add(TinyAction("↑",false,()=>MoveIndicator(entry,-1)));
            cmds.Children.Add(TinyAction("↓",false,()=>MoveIndicator(entry,1)));
            DockPanel.SetDock(cmds,Dock.Right);row.Children.Add(cmds);
            var contents=new StackPanel{Orientation=Orientation.Horizontal};
            var icon=TaskbarStripWindow.BuildMinimalVectorIcon(entry.Id,14,Ink(_settings.Current.ActiveTheme.IndicatorColor(entry.Id,entry.AccentHex)));icon.Margin=new Thickness(0,0,8,0);contents.Children.Add(icon);
            contents.Children.Add(Words(IndicatorName(entry.Id),12));
            var enabled=new System.Windows.Controls.CheckBox{Content=contents,IsChecked=entry.Enabled,VerticalAlignment=VerticalAlignment.Center,ToolTip=L.T("Activar indicador")};
            enabled.Click+=(_,_)=>{entry.Enabled=enabled.IsChecked==true;if(!entry.Enabled)cfg.SeparateWidgetIds.Remove(entry.Id);RedrawWidgetSettings();};
            row.Children.Add(enabled);list.Children.Add(row);
            list.Children.Add(new Border{Height=1,Background=Ink("#23242B"),Opacity=.75});
        }
        Put(cols,left,0);
        var right=CreateCard(8);right.Margin=new Thickness(9,0,0,0);
        var opts=PanelFor(right,L.T("Widgets flotantes opcionales"),L.T("Compatible con 21:9, 32:9 y varios monitores."));
        var selects=Columns(1,1);
        var orientation=new StackPanel{Margin=new Thickness(0,4,6,7)};orientation.Children.Add(Words(L.T("Orientación (unido)"),11,MutedTextBrush()));
        var orient=new System.Windows.Controls.ComboBox{ItemsSource=new[]{"Horizontal","Vertical"},SelectedIndex=fw.Orientation==WidgetOrientation.Vertical?1:0,Height=30};
        orient.Style=(Style)System.Windows.Application.Current.FindResource("WidgetModeCombo");
        orient.SelectionChanged+=(_,_)=>{fw.Orientation=orient.SelectedIndex==1?WidgetOrientation.Vertical:WidgetOrientation.Horizontal;_settings.Save();SettingsUpdated?.Invoke();};
        orientation.Children.Add(orient);Put(selects,orientation,0);
        var mon=new StackPanel{Margin=new Thickness(6,4,0,7)};mon.Children.Add(Words(L.T("Monitor objetivo"),11,MutedTextBrush()));
        var screens=System.Windows.Forms.Screen.AllScreens;
        var cmb=new System.Windows.Controls.ComboBox{Height=30,Style=(Style)System.Windows.Application.Current.FindResource("WidgetModeCombo")};
        foreach(var screen in screens){var opt=new System.Windows.Controls.ComboBoxItem{Tag=screen.DeviceName,Content=$"{screen.Bounds.Width} × {screen.Bounds.Height}"+(screen.Primary?L.T(" · Principal"):"")};cmb.Items.Add(opt);if(screen.DeviceName==fw.TargetMonitorDeviceName)cmb.SelectedItem=opt;}
        if(cmb.SelectedIndex<0&&cmb.Items.Count>0)cmb.SelectedIndex=0;
        cmb.SelectionChanged+=(_,_)=>{if(cmb.SelectedItem is System.Windows.Controls.ComboBoxItem opt&&opt.Tag is string id){fw.TargetMonitorDeviceName=id;_settings.Save();SettingsUpdated?.Invoke();}};
        mon.Children.Add(cmb);Put(selects,mon,1);opts.Children.Add(selects);
        var opacity=Words(L.F($"Transparencia   {(1-fw.Opacity)*100:0} %"),12,MutedTextBrush());
        opts.Children.Add(opacity);
        var slider=new System.Windows.Controls.Slider{Minimum=0,Maximum=.75,Value=1-Math.Clamp(fw.Opacity,.25,1),Margin=new Thickness(0,3,0,13)};
        slider.ValueChanged+=(_,e)=>{fw.Opacity=1-e.NewValue;opacity.Text=L.F($"Transparencia   {e.NewValue*100:0} %");_settings.Save();SettingsUpdated?.Invoke();};
        opts.Children.Add(slider);
        AddCheck(opts,L.T("Widget unido activo"),fw.Enabled,v=>{fw.Enabled=v;if(v)cfg.SeparateWidgetsEnabled=false;});
        AddCheck(opts,L.T("Widgets separados independientes"),cfg.SeparateWidgetsEnabled,v=>cfg.SeparateWidgetsEnabled=v);
        AddCheck(opts,L.T("Sin borde ni fondo"),fw.BorderlessTransparent,v=>fw.BorderlessTransparent=v);
        AddCheck(opts,L.T("Mantener siempre visible"),fw.AlwaysOnTop,v=>fw.AlwaysOnTop=v);
        AddCheck(opts,L.T("Bloquear posición"),fw.LockPosition,v=>fw.LockPosition=v);
        AddCheck(opts,L.T("Permitir clics a través del widget"),fw.ClickThrough,v=>fw.ClickThrough=v);
        Put(cols,right,1);ContentHost.Children.Add(cols);
    }

}