using PinkTara.GamingMonitor.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using PinkTara.GamingMonitor.Models;
using Brushes=System.Windows.Media.Brushes;
using Color=System.Windows.Media.Color; using ColorConverter=System.Windows.Media.ColorConverter;
using Brush=System.Windows.Media.Brush;
using FontFamily=System.Windows.Media.FontFamily;
using Orientation=System.Windows.Controls.Orientation;
using HorizontalAlignment=System.Windows.HorizontalAlignment;

namespace PinkTara.GamingMonitor.Views;
internal static class HoverPreview
{
    internal static void Attach(FrameworkElement target,Func<FrameworkElement> build)
    {
        var tip=new System.Windows.Controls.ToolTip {
          Placement=PlacementMode.Top, VerticalOffset=-9, Padding=new Thickness(0),
          BorderThickness=new Thickness(0), Background=Brushes.Transparent,
          HasDropShadow=false, IsHitTestVisible=false,
          Template=BorderlessTemplate()
        };
        target.ToolTip=tip;
        ToolTipService.SetInitialShowDelay(target,350);
        ToolTipService.SetBetweenShowDelay(target,120);
        ToolTipService.SetShowDuration(target,15000);
        target.ToolTipOpening+=(_,e)=>{try{tip.Content=build();}catch{ e.Handled=true; }};
    }
    private static ControlTemplate BorderlessTemplate()
    {
        var f=new FrameworkElementFactory(typeof(ContentPresenter));
        f.SetValue(ContentPresenter.ContentSourceProperty,"Content");
        return new ControlTemplate(typeof(System.Windows.Controls.ToolTip)){VisualTree=f};
    }
    private static Brush B(byte r,byte g,byte b)=>new SolidColorBrush(Color.FromRgb(r,g,b));
    private static TextBlock T(string s,double size,Brush ink,bool bold=false,bool mono=false) {
       var t=new TextBlock{Text=s,Foreground=ink,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
          TextTrimming=TextTrimming.CharacterEllipsis};
       if(mono)t.FontFamily=new FontFamily("Cascadia Mono, Consolas");return t;
    }
    private sealed record CardPalette(Brush Background,Brush Edge,Brush Light,Brush Muted,Brush Green,Brush Accent,Brush Track);
    private static CardPalette Palette(string? hex)
    {
        var bg=Color.FromRgb(17,17,20);
        if(hex is {Length:7} && hex[0]=='#')
            try{bg=(Color)ColorConverter.ConvertFromString(hex);}catch(FormatException){}
        static double Lin(byte v){double s=v/255.0;return s<=.04045?s/12.92:Math.Pow((s+.055)/1.055,2.4);}
        var white=.2126*Lin(bg.R)+.7152*Lin(bg.G)+.0722*Lin(bg.B)<.179;
        var ink=white?Colors.White:Colors.Black;
        byte Mix(byte a,byte b,double x)=>(byte)Math.Round(a+(b-a)*x);
        Brush Blend(double x)=>B(Mix(bg.R,ink.R,x),Mix(bg.G,ink.G,x),Mix(bg.B,ink.B,x));
        return new(new SolidColorBrush(bg),Blend(.22),new SolidColorBrush(ink),Blend(.90),white?B(139,255,190):B(0,65,41),Blend(.97),Blend(.22));
    }
    internal static FrameworkElement Build(IndicatorId id,HardwareSnapshot hw,IReadOnlyList<WirelessDeviceInfo> devices,ThemeProfile? theme=null)
    {
        var panel=new StackPanel();
        var pal=Palette(theme?.HoverCardColor(id)); var box=new Border{Child=panel,Width=335,Padding=new Thickness(16),CornerRadius=new CornerRadius(14),
            BorderBrush=pal.Edge,BorderThickness=new Thickness(1),Background=pal.Background};
        if(ConnectionSnapshot.IsConnection(id))
        {
            FillConnections(panel,id,hw.Connections,12,pal);
            return box;
        }
        if(id==IndicatorId.PowerTimer)
        {
            var power=Services.PowerTimerService.Current;
            Header(panel,id,L.T("Apagado del PC"),pal);
            Hero(panel,power?.Due is DateTime d0?Services.PowerTimerService.Short(d0-DateTime.Now):Services.PowerTimerService.Idle,"",pal);
            var text=T(power?.Detail()??"",12,pal.Light,true);text.TextWrapping=TextWrapping.Wrap;panel.Children.Add(text);
            if(Services.WindowsUpdateService.Current?.Text() is {Length:>0} up){var u=T(up,11.5,pal.Muted);u.TextWrapping=TextWrapping.Wrap;u.Margin=new Thickness(0,8,0,0);panel.Children.Add(u);}
            return box;
        }
        if(id==IndicatorId.GameMode)
        {
            Header(panel,id,L.T("Modo Juego"),pal);
            Hero(panel,$"{Services.GameModeService.FreeGb():0.0} GB",L.T("memoria libre"),pal);
            var text=T(L.T("Haz clic para cerrar los programas que no usas al jugar."),12,pal.Light,true);text.TextWrapping=TextWrapping.Wrap;panel.Children.Add(text);
            return box;
        }
        if(Services.Devices.Wireless.IsBattery(id))
        {
            var d=Services.Devices.Wireless.Best(devices,id);
            string title=d?.DisplayName??(id switch{IndicatorId.HeadsetBattery=>L.T("Auriculares"),IndicatorId.XboxBattery=>L.T("Mando Xbox"),IndicatorId.DualSenseBattery=>L.T("Mando PlayStation"),IndicatorId.MouseBattery=>L.T("Ratón"),_=>L.T("Dispositivo inalámbrico")});
            Header(panel,id,title,pal);
            Hero(panel,(d?.BatteryLabel("-") ?? "-"),d?.BatteryFromGHub==true?"G HUB":d?.BatteryIsEstimate==true?L.T("estimado por voltaje"):L.T("ahora mismo"),pal);
            if(d is null){panel.Children.Add(T(L.T("No hay ningún dispositivo conectado."),12,pal.Muted));return box;}
            if(d.BatteryPercent is not int level){panel.Children.Add(T(L.T("Sin lectura de batería."),12,pal.Muted));return box;}
            var remain=d.IsCharging?L.T("Cargando"):d.EstimatedRemaining is TimeSpan t && t.TotalMinutes>0 ?
                L.F($"Quedan unas {(int)t.TotalHours} h {t.Minutes:00} min"):L.T("Aún no hay datos para estimar la duración");
            panel.Children.Add(T(remain,12,pal.Light,true));
            var meter=new System.Windows.Controls.ProgressBar{Height=7,Minimum=0,Maximum=100,Value=Math.Clamp(level,0,100),Foreground=pal.Green,Background=pal.Track,BorderThickness=new Thickness(0),Margin=new Thickness(0,8,0,8)};
            panel.Children.Add(meter);
            panel.Children.Add(T(d.ConnectionType+(d.VoltageMv is int mv?$" · {mv} mV":""),11.5,pal.Muted));
            var label=T(L.T("Últimas 12 horas · previsión si hay historial"),11.5,pal.Light,true);
            label.Margin=new Thickness(0,13,0,7);panel.Children.Add(label);
            AddBatteryChart(panel,d,level,pal);
            return box;
        }
        var (name,value,label2,detail)=id switch{
            IndicatorId.CpuTemp=>(L.T("Temperatura CPU"),N(hw.CpuTempC," °C"),hw.CpuName,L.F($"Uso: {N(hw.CpuUsagePercent," %")} · {N(hw.CpuClockMhz," MHz")}")),
            IndicatorId.CpuUsage=>(L.T("Uso CPU"),N(hw.CpuUsagePercent," %"),hw.CpuName,L.F($"Temperatura: {N(hw.CpuTempC," °C")} · {N(hw.CpuClockMhz," MHz")}")),
            IndicatorId.GpuTemp=>(L.T("Temperatura GPU"),N(hw.GpuTempC," °C"),hw.GpuName,L.F($"Uso: {N(hw.GpuUsagePercent," %")} · {N(hw.GpuClockMhz," MHz")}")),
            IndicatorId.GpuUsage=>(L.T("Uso GPU"),N(hw.GpuUsagePercent," %"),hw.GpuName,L.F($"Temperatura: {N(hw.GpuTempC," °C")}")),
            IndicatorId.RamUsage=>(L.T("Memoria RAM"),N(hw.RamUsedGb," GB"),$"Total: {N(hw.RamTotalGb," GB")}",L.F($"Disponible: {N(hw.RamAvailableGb," GB")}")),
            IndicatorId.VramUsage=>(L.T("Memoria de la gráfica"),N(hw.VramUsedMb/1024," GB"),hw.GpuName,$"Total: {N(hw.VramTotalMb/1024," GB")}"),
            _=>("—","—","","")
        };
        Header(panel,id,name,pal);Hero(panel,value,L.T("ahora mismo"),pal);panel.Children.Add(T(label2,12,pal.Light,true));panel.Children.Add(T(detail,11.5,pal.Muted));
        if(id==IndicatorId.CpuTemp && hw.CpuTempC is null)
        {
            var why=T(Services.Hardware.HardwareMonitorService.CpuTempHelp()+L.T(" Haz clic para verlo."),11.5,pal.Muted);
            why.TextWrapping=TextWrapping.Wrap;panel.Children.Add(why);
        }
        if(id is IndicatorId.CpuUsage or IndicatorId.CpuTemp or IndicatorId.RamUsage) AddProcesses(panel,hw,id==IndicatorId.RamUsage,pal);
        return box;
    }
    internal static FrameworkElement BuildConnectionDetails(IndicatorId id,ConnectionSnapshot data)
    {
        var panel=new StackPanel{Margin=new Thickness(18)};
        FillConnections(panel,id,data,int.MaxValue,Palette(null));
        return panel;
    }

    private static void FillConnections(StackPanel panel,IndicatorId id,ConnectionSnapshot data,int limit,CardPalette pal)
    {
        var list=data.For(id);
        Header(panel,id,ConnectionSnapshot.Title(id),pal);
        Hero(panel,list?.Count.ToString()??L.T("N/D"),id==IndicatorId.DisplayConnections?L.T("en uso"):"detectados",pal);
        if(list is null){panel.Children.Add(T(L.T("Windows no dio una lectura disponible."),12,pal.Muted));return;}
        if(id==IndicatorId.DisplayConnections)
        {
            panel.Children.Add(T($"HDMI: {list.Count(x=>x.Kind=="HDMI")}   DisplayPort: {list.Count(x=>x.Kind.StartsWith("DisplayPort"))}",12,pal.Light,true));
        }
        else if(id==IndicatorId.UsbConnections)panel.Children.Add(T(L.T("Puede incluir dispositivos internos y hubs."),11,pal.Muted));
        else panel.Children.Add(T(L.T("Solo conexiones activas, no emparejamientos."),11,pal.Muted));
        if(list.Count==0){panel.Children.Add(T(L.T("No hay conexiones detectadas."),12,pal.Muted));return;}
        foreach(var x in list.Take(limit))
        {
            var label=T(x.Name+(string.IsNullOrEmpty(x.Kind)?"":"  ·  "+x.Kind),12,pal.Light);
            label.Margin=new Thickness(0,4,0,1);label.ToolTip=x.Name;
            panel.Children.Add(label);
        }
        if(list.Count>limit)panel.Children.Add(T(L.F($"+{list.Count-limit} más. Pulsa el indicador para verlos."),11,pal.Muted));
    }

    private static void AddProcesses(StackPanel panel,HardwareSnapshot hw,bool ram,CardPalette pal)
    {
        var heading=T(ram?L.T("Procesos por consumo de RAM"):L.T("Procesos por uso de CPU"),11.5,pal.Muted,true);
        heading.Margin=new Thickness(0,12,0,5);panel.Children.Add(heading);
        var metrics=ram?hw.TopProcesses.OrderByDescending(x=>x.RamMb):hw.TopProcesses.OrderByDescending(x=>x.CpuPercent);
        foreach(var x in metrics.Take(5)){
          var row=new DockPanel{Margin=new Thickness(0,4,0,4)};
          var val=T(ram?$"{x.RamMb:0} MB":$"{x.CpuPercent:0.#}%   {x.RamMb:0} MB",10,pal.Accent,true,true);
          DockPanel.SetDock(val,Dock.Right);val.Margin=new Thickness(8,0,0,0);row.Children.Add(val);
          row.Children.Add(T(x.Name,11,pal.Light));panel.Children.Add(row);
        }
    }
    private static string N(double? value,string unit)=>value.HasValue?$"{value.Value:0.#}{unit}":"—";
    private static void Header(StackPanel p,IndicatorId id,string text,CardPalette pal)
    {
        var row=new DockPanel();
        var icon=TaskbarStripWindow.BuildMinimalVectorIcon(id,18,pal.Light);
        icon.Margin=new Thickness(0,0,8,0);DockPanel.SetDock(icon,Dock.Left);row.Children.Add(icon);
        row.Children.Add(T(text,15,pal.Light,true));p.Children.Add(row);
    }
    private static void Hero(StackPanel p,string value,string caption,CardPalette pal)
    {
        var row=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,7,0,7)};
        row.Children.Add(T(value,28,pal.Light,true,true));var c=T(caption,11,pal.Muted);
        c.VerticalAlignment=VerticalAlignment.Center;c.Margin=new Thickness(8,3,0,0);row.Children.Add(c);p.Children.Add(row);
    }
    private static void AddBatteryChart(StackPanel panel,WirelessDeviceInfo d,int level,CardPalette pal)
    {
        DateTime now=DateTime.UtcNow;
        var points=d.History.Where(h=>h.Timestamp>=now.AddHours(-12)&&h.Timestamp<=now&&h.BatteryPercent.HasValue&&h.BatteryFromGHub==d.BatteryFromGHub).OrderBy(h=>h.Timestamp).ToArray();
        bool canForecast=!d.IsCharging && d.DischargeRatePercentPerHour is double rate && double.IsFinite(rate) && rate>0 && points.Count(h=>!h.IsCharging)>=2;
        if(points.Length<2&&!canForecast){panel.Children.Add(T(L.T("Historial todavía insuficiente."),11,pal.Muted));return;}
        var canvas=new Canvas{Width=299,Height=88,Margin=new Thickness(0,0,0,3)};
        double X(double hours)=>4+291*Math.Clamp((hours+12)/24.0,0,1);
        double Y(double pct)=>81-.75*Math.Clamp(pct,0,100);
        for(int i=0;i<3;i++){double y=6+i*37.5;canvas.Children.Add(new Line{X1=4,X2=295,Y1=y,Y2=y,Stroke=pal.Muted,Opacity=.28,StrokeThickness=1,StrokeDashArray=new DoubleCollection{2,4}});}
        var hist=new Polyline{Stroke=pal.Green,StrokeThickness=2};
        foreach(var h in points)hist.Points.Add(new System.Windows.Point(X((h.Timestamp-now).TotalHours),Y(h.BatteryPercent!.Value)));
        hist.Points.Add(new System.Windows.Point(X(0),Y(level)));canvas.Children.Add(hist);
        if(canForecast && d.DischargeRatePercentPerHour is double r){
            var forecast=new Polyline{Stroke=pal.Light,StrokeThickness=1.8,StrokeDashArray=new DoubleCollection{3,3}};
            forecast.Points.Add(new System.Windows.Point(X(0),Y(level)));
            double zero=level/r;
            if(zero<12)forecast.Points.Add(new System.Windows.Point(X(zero),Y(0)));
            forecast.Points.Add(new System.Windows.Point(X(12),Y(Math.Max(0,level-12*r))));canvas.Children.Add(forecast);
        }
        panel.Children.Add(canvas);
        var marks=new Grid();for(int i=0;i<3;i++)marks.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        string[] labels={L.T("hace 12 h"),L.T("Ahora"),"en 12 h"};
        for(int i=0;i<3;i++){var t=T(labels[i],10,pal.Muted);t.HorizontalAlignment=i==0?HorizontalAlignment.Left:i==1?HorizontalAlignment.Center:HorizontalAlignment.Right;Grid.SetColumn(t,i);marks.Children.Add(t);}
        panel.Children.Add(marks);
    }
}