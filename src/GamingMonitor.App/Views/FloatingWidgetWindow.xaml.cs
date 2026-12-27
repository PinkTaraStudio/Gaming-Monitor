using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using PinkTara.GamingMonitor.Models;
using PinkTara.GamingMonitor.Services.Taskbar;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using FontFamily = System.Windows.Media.FontFamily;
using Orientation = System.Windows.Controls.Orientation;

namespace PinkTara.GamingMonitor.Views;

public partial class FloatingWidgetWindow : Window
{
    private FloatingWidgetSettings _settings = new();
    private readonly Dictionary<IndicatorId,TextBlock> _values=new();
    private string? _layoutKey;
    private bool _applyingSettings;

    public event Action<double, double, double, double>? GeometryChanged;

    internal Func<IndicatorId,FrameworkElement>? ConnectionHover;
    public FloatingWidgetWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => TaskbarBandService.ApplyToolWindowStyle(this, _settings.ClickThrough);
        MouseLeftButtonDown += (_, e) =>
        {
            if (!_settings.LockPosition && !_settings.ClickThrough && e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
                GeometryChanged?.Invoke(Left, Top, Width, Height);
            }
        };
        SizeChanged += (_, _) =>
        {
            if (IsLoaded && !_applyingSettings)
                GeometryChanged?.Invoke(Left, Top, Width, Height);
        };
    }

    public void ApplySettings(FloatingWidgetSettings settings, ThemeProfile theme)
    {
        _applyingSettings=true;
        try {
        _settings = settings;
        Topmost = settings.AlwaysOnTop;
        Opacity = Math.Clamp(settings.Opacity, 0.25, 1.0);
        ResizeMode = settings.LockPosition || settings.ClickThrough ? ResizeMode.NoResize : ResizeMode.CanResizeWithGrip;
        MetricsPanel.Orientation = settings.Orientation == WidgetOrientation.Vertical
            ? Orientation.Vertical
            : Orientation.Horizontal;

        var targetScreen = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == settings.TargetMonitorDeviceName)
                           ?? Screen.PrimaryScreen;

        if (targetScreen is not null)
        {
            var area = targetScreen.WorkingArea;
            Left = Math.Clamp(settings.Left, area.Left, Math.Max(area.Left,area.Right - Math.Max(120, settings.Width)));
            Top = Math.Clamp(settings.Top, area.Top, Math.Max(area.Top,area.Bottom - Math.Max(36, settings.Height)));
        }
        else
        {
            Left = settings.Left;
            Top = settings.Top;
        }

        Width = settings.Width;
        Height = settings.Height;

        if (settings.BorderlessTransparent)
        {
            // Minimal #01000000 keeps drag hit-test functional while visually 100% transparent & borderless
            GlassContainer.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            GlassContainer.BorderThickness = new Thickness(0);
            GlassContainer.CornerRadius = new CornerRadius(0);
        }
        else
        {
            var bg = (Color)ColorConverter.ConvertFromString(theme.SurfaceHex);
            GlassContainer.Background = new SolidColorBrush(Color.FromArgb(theme.Mode==VisualMode.LiquidGlass?(byte)Math.Clamp(Math.Round(theme.GlassOpacity*255),0,255):(byte)255, bg.R, bg.G, bg.B));
            GlassContainer.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(theme.PrimaryAccentHex));
            GlassContainer.BorderThickness = new Thickness(1);
            GlassContainer.CornerRadius = new CornerRadius(14);
        }

        TaskbarBandService.ApplyToolWindowStyle(this, settings.ClickThrough);
        } finally { _applyingSettings=false; }
    }

    public void UpdateMetrics(
        ThemeProfile theme,
        IReadOnlyList<(IndicatorId Id, string Label, string ValueText, string AccentHex)> items)
    {
        string key=FormattableString.Invariant($"{theme.Mode}|{theme.BorderlessWhiteIcons}|{_settings.BorderlessTransparent}|{_settings.IconOnly}|{theme.FontFamily}|{theme.FontSizePx}|{theme.IconSizePx}|") + string.Join(";", items.Select(item=>$"{item.Id}:{item.AccentHex}:{theme.HasIndicatorColor(item.Id)}"));
        if(key==_layoutKey)
        {
            foreach(var item in items)
                if(_values.TryGetValue(item.Id,out var text)&&text.Text!=item.ValueText)text.Text=item.ValueText;
            return;
        }
        MetricsPanel.Children.Clear();_values.Clear();
        bool pureWhite = _settings.BorderlessTransparent || theme.BorderlessWhiteIcons;
        Brush fgBrush = theme.Mode == VisualMode.LightMinimal && !_settings.BorderlessTransparent ? Brushes.Black : Brushes.White;

        var subtleShadow = new DropShadowEffect
        {
            Color = Colors.Black,
            BlurRadius = 4,
            ShadowDepth = 1,
            Opacity = 0.65
        };

        foreach (var item in items)
        {
            var stack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 2, 16, 2),
                VerticalAlignment = VerticalAlignment.Center
            };

            Brush iconBrush = pureWhite && !theme.HasIndicatorColor(item.Id)
                ? fgBrush
                : new SolidColorBrush((Color)ColorConverter.ConvertFromString(item.AccentHex));

            var iconEl = TaskbarStripWindow.BuildMinimalVectorIcon(item.Id, theme.IconSizePx, iconBrush);
            var labeledIcon = TaskbarStripWindow.BuildLabeledGlyph(item.Id,iconEl,iconBrush,!_settings.IconOnly,theme.FontSizePx);
            HoverPreview.Attach(stack,()=>ConnectionHover?.Invoke(item.Id)??new TextBlock{Text=item.Label});
            labeledIcon.Margin = new Thickness(0,0,_settings.IconOnly?0:5,0);
            if (_settings.BorderlessTransparent) iconEl.Effect = subtleShadow;

            var valueBlock = new TextBlock
            {
                Text = item.ValueText,
                FontFamily = MainWindow.VisualFont(theme.FontFamily),
                FontSize = theme.FontSizePx,
                FontWeight = FontWeights.Normal,
                Foreground = fgBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Effect = _settings.BorderlessTransparent ? subtleShadow : null
            };

            stack.Children.Add(labeledIcon);
            valueBlock.Visibility=_settings.IconOnly?Visibility.Collapsed:Visibility.Visible;
            stack.Children.Add(valueBlock);
            _values[item.Id]=valueBlock;
            MetricsPanel.Children.Add(stack);
        }
        _layoutKey=key;
    }
}
