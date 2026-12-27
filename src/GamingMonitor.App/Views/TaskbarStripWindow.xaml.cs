using PinkTara.GamingMonitor.Services;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using PinkTara.GamingMonitor.Models;
using PinkTara.GamingMonitor.Services.Taskbar;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using Cursors = System.Windows.Input.Cursors;
using Orientation = System.Windows.Controls.Orientation;
using FontFamily = System.Windows.Media.FontFamily;

namespace PinkTara.GamingMonitor.Views;

public partial class TaskbarStripWindow : Window
{
    private readonly Dictionary<IndicatorId,TextBlock> _values = new();
    private string? _layoutKey;
    private bool _dockVisible;
    private double _size=1;
    // Watch Explorer's stacking independently of potentially slow hardware/device reads.
    private readonly System.Windows.Threading.DispatcherTimer _dockWatch =
        new(System.Windows.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
    internal bool Usable { get; private set; } = true;
    public event Action<IndicatorId>? IndicatorClicked;
    internal Func<IndicatorId,FrameworkElement>? HoverCard;
    internal bool IconOnly {get;set;}

    public TaskbarStripWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => TaskbarBandService.ApplyToolWindowStyle(this, clickThrough: false);
        _dockWatch.Tick += (_,_) => RefreshDock();
        IsVisibleChanged += (_,_) =>
        {
            if(IsVisible){RefreshDock();_dockWatch.Start();}
            else _dockWatch.Stop();
        };
        Closed += (_,_) => { Usable=false; _dockWatch.Stop(); };
    }

    public void RenderIndicators(
        ThemeProfile theme,
        IReadOnlyList<(IndicatorId Id, string IconGlyph, string ValueText, string Tooltip, string AccentHex)> items)
    {
        ChooseInk();
        string key=FormattableString.Invariant($"{_dark}|{_plate}|{IconOnly}|{theme.Mode}|{theme.BorderlessWhiteIcons}|{theme.GlassOpacity}|{theme.SurfaceHex}|{theme.FontFamily}|{theme.FontSizePx}|{theme.IconSizePx}|") + string.Join(";", System.Linq.Enumerable.Select(items,item=>$"{item.Id}:{item.AccentHex}:{theme.HasIndicatorColor(item.Id)}:{item.Tooltip}:{item.Id==IndicatorId.PowerTimer&&item.ValueText.Contains(':')}"));
        if(key==_layoutKey)
        {
            bool textChanged=false;
            foreach(var item in items)
                if(_values.TryGetValue(item.Id,out var text)&&text.Text!=item.ValueText)
                { text.Text=item.ValueText; textChanged=true; }
            if(textChanged && !IconOnly) FitToIndicators();
            RefreshDock();
            return;
        }
        IndicatorsPanel.Children.Clear();
        _values.Clear();

        if (theme.BorderlessWhiteIcons)
        {
            // El borde ocupa siempre lo mismo, para que los números no se muevan al ponerse o quitarse la tirita.
            RootBorder.Background = _plate ? new SolidColorBrush(Color.FromArgb(208, 8, 7, 11)) : Brushes.Transparent;
            RootBorder.BorderBrush = _plate ? new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)) : Brushes.Transparent;
            RootBorder.BorderThickness = new Thickness(1);
            RootBorder.CornerRadius = new CornerRadius(12);
        }
        else
        {
            byte alpha = theme.Mode == VisualMode.LiquidGlass ? (byte)Math.Clamp(Math.Round(theme.GlassOpacity * 255),0,255) : (byte)255;
            var bgColor = (Color)ColorConverter.ConvertFromString(theme.SurfaceHex);
            RootBorder.Background = new SolidColorBrush(Color.FromArgb(alpha, bgColor.R, bgColor.G, bgColor.B));
            RootBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
            RootBorder.BorderThickness = new Thickness(1);
            RootBorder.CornerRadius = new CornerRadius(10);
        }

        foreach (var item in items)
        {
            // #01000000 keeps hit-testing active across transparent area without any visible box
            var btn = new Button
            {
                Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(7, 2, 7, 2),
                Cursor = Cursors.Hand,
                Template = (ControlTemplate)FindResource("TaskbarIndicatorTemplate"),
                FocusVisualStyle = null,
                ToolTip = item.Tooltip
            };

            var stack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Brush iconBrush = theme.BorderlessWhiteIcons && !theme.HasIndicatorColor(item.Id)
                ? (_dark || theme.Mode == VisualMode.LightMinimal && !theme.BorderlessWhiteIcons ? Brushes.Black : Brushes.White)
                : new SolidColorBrush(_dark ? Deep((Color)ColorConverter.ConvertFromString(item.AccentHex)) : (Color)ColorConverter.ConvertFromString(item.AccentHex));

            var iconElement = BuildMinimalVectorIcon(item.Id, theme.IconSizePx, iconBrush);
            var labeledIcon = BuildLabeledGlyph(item.Id, iconElement, iconBrush, !IconOnly, theme.FontSizePx);
            labeledIcon.Margin = new Thickness(0, 0, IconOnly?0:4, 0);

            var valueText = new TextBlock
            {
                Text = item.ValueText,
                FontFamily = MainWindow.VisualFont(theme.FontFamily),
                FontSize = Math.Clamp(theme.FontSizePx, 9, 15),
                FontWeight = FontWeights.Normal,
                Foreground = _dark || theme.Mode == VisualMode.LightMinimal && !theme.BorderlessWhiteIcons ? Brushes.Black : Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            };

            System.Windows.Documents.Typography.SetNumeralAlignment(valueText,FontNumeralAlignment.Tabular);
            if(item.Id==IndicatorId.PowerTimer&&item.ValueText.Contains(':'))valueText.Foreground=iconBrush;
            stack.Children.Add(labeledIcon);
            stack.Children.Add(valueText);
            if(IconOnly)valueText.Visibility=Visibility.Collapsed;
            _values[item.Id]=valueText;
            btn.MinWidth = IconOnly ? 22 : 54;
            btn.Content = stack;
            var captured = item.Id;
            HoverPreview.Attach(btn,()=>HoverCard?.Invoke(captured) ?? new TextBlock{Text=valueText.Text});
            btn.Click += (_, _) => { if(btn.ToolTip is System.Windows.Controls.ToolTip open)open.IsOpen=false; IndicatorClicked?.Invoke(captured); };

            IndicatorsPanel.Children.Add(btn);
        }

        // Un cerco oscuro muy fino alrededor de letras e iconos, para fondos con dibujo.
        IndicatorsPanel.Effect=_dark||!theme.BorderlessWhiteIcons?null:new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=4,ShadowDepth=0,Opacity=.95,Color=Colors.Black};
        _layoutKey=key;
        FitToIndicators();
        RefreshDock();
    }

    internal BarInk Ink {get;set;}
    internal BarBack Back {get;set;}
    private bool _dark,_plate;
    /// <summary>Números negros si la barra está clara. Con margen entre los dos cambios, para que no vaya y venga.</summary>
    private void ChooseInk()
    {
        var seen=Ink==BarInk.Auto||Back==BarBack.Auto?TaskbarBandService.Behind(this):null;
        // Clara y lisa (la barra blanca de Windows): números negros. Clara pero con dibujo (mármol, oro, flores): tirita oscura.
        if(seen is {} s)
        {
            bool plain=s.Spread<(_dark?44:34);
            bool dark=plain&&(_dark?s.Light>135:s.Light>160);
            if(Ink==BarInk.Auto)_dark=dark;
            if(Back==BarBack.Auto)_plate=!dark&&(_plate?s.Bright>.08:s.Bright>.16);
        }
        if(Ink!=BarInk.Auto)_dark=Ink==BarInk.Black;
        if(Back!=BarBack.Auto)_plate=Back==BarBack.Always;
        if(_plate&&Ink==BarInk.Auto)_dark=false;
        if(_dark&&Back==BarBack.Auto)_plate=false;
    }
    /// <summary>El mismo color, más oscuro: los pasteles no se ven sobre una barra clara.</summary>
    private static Color Deep(Color c)=>Color.FromRgb((byte)(c.R*.5),(byte)(c.G*.46),(byte)(c.B*.5));

    private void RefreshDock()
    {
        if(!IsVisible)return;
        double size=TaskbarBandService.SizeForTaskbar();
        if(size!=_size)
        {
            _size=size;
            IndicatorsPanel.LayoutTransform=new ScaleTransform(size,size);
            FitToIndicators();
        }
        // A native hide keeps the WPF window and its watcher alive for automatic restore.
        var visible=TaskbarBandService.DockNextToClock(this,Width);
        if(_dockVisible && !visible)
        {
            foreach(var child in IndicatorsPanel.Children)
                if(child is Button {ToolTip: System.Windows.Controls.ToolTip {IsOpen:true} tip})
                    tip.IsOpen=false;
        }
        _dockVisible=visible;
    }

    private void FitToIndicators()
    {
        // Measure the actual buttons rather than reserving a fixed 83 DIPs each.
        // Measure the content, not the Window, whose current Width is already set.
        RootBorder.Measure(new System.Windows.Size(double.PositiveInfinity,double.PositiveInfinity));
        double width=Math.Max(32,Math.Ceiling(RootBorder.DesiredSize.Width)+2);
        if(Math.Abs(Width-width)>.5)Width=width;
    }

    internal static string ShortIndicator(IndicatorId id) => id switch
    {
        IndicatorId.CpuTemp or IndicatorId.CpuUsage => "CPU",
        IndicatorId.GpuTemp or IndicatorId.GpuUsage => "GPU",
        IndicatorId.RamUsage => "RAM", IndicatorId.VramUsage => "VRAM",
        IndicatorId.HeadsetBattery => L.T("CASCOS"),
        IndicatorId.XboxBattery => "XBOX", IndicatorId.DualSenseBattery => "PS", IndicatorId.MouseBattery => L.T("RATÓN"),
        IndicatorId.UsbConnections => "USB", IndicatorId.DisplayConnections => L.T("PANT."),
        IndicatorId.BluetoothConnections => "BT", IndicatorId.PowerTimer => L.T("APAGAR"), IndicatorId.GameMode => L.T("MODO"), _ => "BAT"
    };

    internal static StackPanel BuildLabeledGlyph(IndicatorId id, FrameworkElement glyph, Brush brush, bool showLabel, double textSize=13)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        glyph.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
        stack.Children.Add(glyph);
        if(showLabel) stack.Children.Add(new TextBlock{Text=ShortIndicator(id),Foreground=brush,
            FontSize=LabelSize(textSize),FontWeight=FontWeights.Bold,TextAlignment=TextAlignment.Center});
        return stack;
    }

    internal static double LabelSize(double textSize)=>Math.Clamp(7.5+(textSize-13)*.40,6,9);
    internal static FrameworkElement BuildMinimalVectorIcon(IndicatorId id, double size, Brush strokeBrush)
    {
        var canvas = new Canvas
        {
            Width = size,
            Height = size,
            VerticalAlignment = VerticalAlignment.Center
        };

        string pathData = id switch
        {
            // Minimal thermometer outline (matches screenshot)
            IndicatorId.CpuTemp => "M10,3 A2,2 0 0 1 14,3 L14,13.2 A3.5,3.5 0 1 1 10,13.2 Z M12,7 L12,15",
            // Minimal GPU / flame thermometer
            IndicatorId.GpuTemp => "M10,3 A2,2 0 0 1 14,3 L14,13.2 A3.5,3.5 0 1 1 10,13.2 Z M15,6 L18,6 M15,9 L17,9",
            // Minimal CPU chip outline
            IndicatorId.CpuUsage => "M7,7 H17 V17 H7 Z M9,3 V6 M15,3 V6 M9,18 V21 M15,18 V21 M3,9 H6 M3,15 H6 M18,9 H21 M18,15 H21",
            // Minimal GPU card outline
            IndicatorId.GpuUsage => "M3,7 H20 V16 H3 Z M8,11.5 A2.5,2.5 0 1 0 13,11.5 A2.5,2.5 0 1 0 8,11.5 M3,16 V19",
            // Minimal RAM stick
            IndicatorId.RamUsage => "M4,8 H20 V15 H4 Z M7,15 V18 M10,15 V18 M14,15 V18 M17,15 V18",
            // Minimal VRAM blocks
            IndicatorId.VramUsage => "M5,5 H11 V11 H5 Z M13,5 H19 V11 H13 Z M5,13 H11 V19 H5 Z M13,13 H19 V19 H13 Z",
            // Minimal headset outline (matches screenshot)
            IndicatorId.HeadsetBattery => "M5,14 V11 A7,7 0 0 1 19,11 V14 M5,14 H7.5 V18 H5 A1.5,1.5 0 0 1 3.5,16.5 V15.5 A1.5,1.5 0 0 1 5,14 Z M16.5,14 H19 A1.5,1.5 0 0 1 20.5,15.5 V16.5 A1.5,1.5 0 0 1 19,18 H16.5 Z",
            // Minimal gamepad outline
            IndicatorId.MouseBattery => "M12,3 A6,6 0 0 1 18,9 V15 A6,6 0 0 1 6,15 V9 A6,6 0 0 1 12,3 Z M12,3 V10 M6,10 H18",
            IndicatorId.XboxBattery or IndicatorId.DualSenseBattery => "M6,9 H18 L20,17 A2,2 0 0 1 16.5,18 L14.5,15 H9.5 L7.5,18 A2,2 0 0 1 4,17 Z M8,11 V13 M7,12 H9",
            IndicatorId.UsbConnections => "M12,21 V3 M10,5 L12,3 L14,5 M12,14 L6,10 V7 M12,17 L18,12 V9 M16,7 H20 V9 H16 Z M4,5 H8 V7 H4 Z",
            IndicatorId.DisplayConnections => "M3,5 H21 V16 H3 Z M12,16 V20 M7,20 H17",
            IndicatorId.BluetoothConnections => "M12,3 V21 L17,16 L7,7 M12,3 L17,8 L7,17",
            IndicatorId.PowerTimer => "M9.5,2.5 H14.5 M12,2.5 V5.5 M12,13.5 V9.5 M18.2,7.2 L19.6,5.8 M4.5,13.5 A7.5,7.5 0 1 0 19.5,13.5 A7.5,7.5 0 1 0 4.5,13.5",
            IndicatorId.GameMode => "M13,3 L5,13.5 H11 L10,21 L19,9.5 H13 Z",
            // Minimal battery outline
            _ => "M4,8 H18 V16 H4 Z M18,10.5 H20 V13.5 H18 Z"
        };

        var path = new Path
        {
            Data = Geometry.Parse(pathData),
            Stroke = strokeBrush,
            StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Stretch = Stretch.Uniform,
            Width = size,
            Height = size
        };

        canvas.Children.Add(path);
        return canvas;
    }
}
