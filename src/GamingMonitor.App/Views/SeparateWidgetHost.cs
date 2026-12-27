using PinkTara.GamingMonitor.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PinkTara.GamingMonitor.Models;
using PinkTara.GamingMonitor.Services.Taskbar;
using Brush=System.Windows.Media.Brush;
using Color=System.Windows.Media.Color;
using Brushes=System.Windows.Media.Brushes;
using FontFamily=System.Windows.Media.FontFamily;
using Orientation=System.Windows.Controls.Orientation;
namespace PinkTara.GamingMonitor.Views;

internal sealed class SeparateIndicatorWindow : Window
{
    internal const double TileWidth=121, TileHeight=36;
    private readonly TextBlock _value;
    private readonly Border _shell;
    private readonly FrameworkElement _icon; private readonly TextBlock _label;
    private bool _locked;
    private readonly System.Windows.Shapes.Shape? _iconShape;
    private System.Windows.Point? _cursorStart;
    private System.Windows.Point _origin;
    private bool _moved;
    public Action<double,double>? Moved;
    public Action? OpenDetail;
    internal Func<FrameworkElement>? HoverCard;
    public Action? HideRequested;
    public SeparateIndicatorWindow(IndicatorId id)
    {
        WindowStyle=WindowStyle.None;
        AllowsTransparency=true;
        Background=Brushes.Transparent;
        ResizeMode=ResizeMode.NoResize;
        ShowInTaskbar=false;
        ShowActivated=false;
        Topmost=true;
        Width=TileWidth;
        Height=TileHeight;
        WindowStartupLocation=WindowStartupLocation.Manual;

        var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=System.Windows.HorizontalAlignment.Center};
        var icon=_icon=TaskbarStripWindow.BuildMinimalVectorIcon(id,14,Brushes.White);
        icon.Margin=new Thickness(0);
        _iconShape=(icon as Canvas)?.Children.OfType<System.Windows.Shapes.Shape>().FirstOrDefault();
        _value=new TextBlock{Text="—",FontFamily=new FontFamily("Cascadia Mono, Consolas"),Foreground=Brushes.White,FontSize=12,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
        var glyph=TaskbarStripWindow.BuildLabeledGlyph(id,icon,Brushes.White,true);
        _label=(TextBlock)glyph.Children[1];
        glyph.Margin=new Thickness(0,0,5,0);
        row.Children.Add(glyph);row.Children.Add(_value);
        var shell=new Border{Background=new SolidColorBrush(Color.FromArgb(240,15,16,23)),BorderBrush=new SolidColorBrush(Color.FromArgb(98,236,72,153)),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Child=row,Cursor=System.Windows.Input.Cursors.SizeAll};
        Content=_shell=shell;
        HoverPreview.Attach(shell,()=>HoverCard?.Invoke() ?? new TextBlock{Text=_value.Text});
        var menu=new System.Windows.Controls.ContextMenu();
        var open=new System.Windows.Controls.MenuItem{Header=L.T("Ver detalle")};open.Click+=(_,_)=>OpenDetail?.Invoke();
        var hide=new System.Windows.Controls.MenuItem{Header=L.T("Ocultar este widget")};hide.Click+=(_,_)=>HideRequested?.Invoke();
        menu.Items.Add(open);menu.Items.Add(hide);shell.ContextMenu=menu;
        SourceInitialized+=(_,_)=>TaskbarBandService.ApplyToolWindowStyle(this);
        shell.MouseLeftButtonDown+=(_,e)=>{
            if(e.ClickCount>1){e.Handled=true;return;}
            _cursorStart=CursorPixels();_origin=new System.Windows.Point(Left,Top);_moved=false;
            shell.CaptureMouse();e.Handled=true;
        };
        shell.MouseMove+=(_,e)=>{
            if(_cursorStart is not System.Windows.Point start || e.LeftButton!=MouseButtonState.Pressed)return;
            var current=CursorPixels();
            var transform=PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            var d=transform.Transform(current-start);
            if(_locked || (!_moved && d.Length<4))return;
            _moved=true;Left=_origin.X+d.X;Top=_origin.Y+d.Y;
        };
        shell.MouseLeftButtonUp+=(_,e)=>{
            if(_cursorStart is null)return;
            _cursorStart=null;shell.ReleaseMouseCapture();
            if(_moved)Moved?.Invoke(Left,Top);else OpenDetail?.Invoke();
            e.Handled=true;
        };
        shell.LostMouseCapture+=(_,_)=>{ if(_cursorStart.HasValue&&_moved)Moved?.Invoke(Left,Top);_cursorStart=null; };
    }

    private static System.Windows.Point CursorPixels()
    {
        var p=System.Windows.Forms.Cursor.Position;
        return new System.Windows.Point(p.X,p.Y);
    }
    internal void UpdateAppearance(FloatingWidgetSettings settings,ThemeProfile theme)
    {
        if(_locked!=settings.LockPosition){_locked=settings.LockPosition;_shell.Cursor=_locked?System.Windows.Input.Cursors.Hand:System.Windows.Input.Cursors.SizeAll;}
        double opacity=Math.Clamp(settings.Opacity,.25,1);
        if(Opacity!=opacity)Opacity=opacity;
        if(Topmost!=settings.AlwaysOnTop)Topmost=settings.AlwaysOnTop;
        var state=settings.IconOnly?Visibility.Collapsed:Visibility.Visible;
        if(_value.Visibility!=state){_value.Visibility=state;Width=settings.IconOnly?42:TileWidth;_label.Visibility=state;}
        if(settings.BorderlessTransparent && _shell.BorderThickness.Left>0){
            _shell.Background=new SolidColorBrush(Color.FromArgb(1,0,0,0));_shell.BorderThickness=new Thickness(0);
        }else if(!settings.BorderlessTransparent&&_shell.BorderThickness.Left==0){_shell.Background=new SolidColorBrush(Color.FromArgb(240,15,16,23));_shell.BorderThickness=new Thickness(1);}
        if(_value.FontSize!=theme.FontSizePx)_value.FontSize=theme.FontSizePx; _label.FontSize=TaskbarStripWindow.LabelSize(theme.FontSizePx);
        var font=MainWindow.VisualFont(theme.FontFamily);
        if(!_value.FontFamily.Equals(font))_value.FontFamily=font;
        double scale=Math.Clamp(theme.IconSizePx,12,22)/14;
        if(_icon.LayoutTransform is not ScaleTransform sc || sc.ScaleX!=scale)_icon.LayoutTransform=new ScaleTransform(scale,scale);
        TaskbarBandService.ApplyToolWindowStyle(this,settings.ClickThrough);
        TaskbarBandService.AttachIfOnTaskbar(this);
    }
    public void SetReading(string text,string label,string accent)
    {
        if(_value.Text!=text)_value.Text=text;
        string tip=label+L.T(" · Arrastra para mover · Clic: tarjeta de detalle");
        if(!Equals(ToolTip,tip))ToolTip=tip;
        if(_iconShape!=null && BrushColor(accent) is Color c && !(_iconShape.Stroke is SolidColorBrush b && b.Color==c))
            _iconShape.Stroke=new SolidColorBrush(c);
    }
    private static Color? BrushColor(string hex)
    {
        try{return (Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);}
        catch{return null;}
    }
}

internal sealed class SeparateWidgetHost : IDisposable
{
    private readonly AppSettings _settings;
    private readonly Action _save;
    private readonly Dictionary<IndicatorId,SeparateIndicatorWindow> _tiles=new();
    private readonly bool _showWindows;
    public int TileCount=>_tiles.Count;
    internal Action<IndicatorId>? DetailsRequested;
    internal Func<IndicatorId, FrameworkElement>? HoverCard;
    public SeparateWidgetHost(AppSettings settings,Action save,bool showWindows=true){_settings=settings;_save=save;_showWindows=showWindows;}
    public void Sync(IReadOnlyList<(IndicatorId Id,string IconGlyph,string ValueText,string Tooltip,string AccentHex)> readings)
    {
        var target=_settings.SeparateWidgetsEnabled
          ? _settings.Indicators.OrderBy(x=>x.Order).Where(x=>x.Enabled&&_settings.SeparateWidgetIds.Contains(x.Id)).GroupBy(x=>x.Id).Select(x=>x.First()).ToList()
          : new List<IndicatorConfig>();
        // Cada pieza guarda su hueco aunque su aparato aún no esté conectado: así nunca caen dos en el mismo sitio.
        var places=target;target=target.Where(x=>readings.Any(r=>r.Id==x.Id)).ToList();
        foreach(var id in _tiles.Keys.Where(id=>!target.Any(x=>x.Id==id)).ToArray())
        { var gone=_tiles[id];_tiles.Remove(id);gone.Close(); }
        for(int i=0;i<target.Count;i++)
        {
            var conf=target[i];var id=conf.Id;
            if(!_tiles.TryGetValue(id,out var tile))
            {
                tile=new SeparateIndicatorWindow(id);
                ApplyPosition(tile,_settings.SeparatePlacements.TryGetValue(id,out var saved)?saved:PreferredPosition(places.IndexOf(conf),places.Count));
                tile.Moved=(x,y)=>{_settings.SeparatePlacements[id]=new WidgetPosition{Left=x,Top=y};_save();};
                tile.OpenDetail=()=>DetailsRequested?.Invoke(id);
                tile.HoverCard=()=>HoverCard?.Invoke(id) ?? new TextBlock{Text=L.T("Sin lectura")};
                tile.HideRequested=()=>{_settings.SeparateWidgetIds.Remove(id);_save();Sync(readings);};
                tile.Closed+=(_,_)=>{if(_tiles.TryGetValue(id,out var same)&&ReferenceEquals(same,tile))_tiles.Remove(id);};   // se fue con la barra: se hace otro
                _tiles.Add(id,tile);
                if(_showWindows)tile.Show();
            }
            var reading=readings.FirstOrDefault(x=>x.Id==id);
            tile.UpdateAppearance(_settings.FloatingWidget,_settings.ActiveTheme);
            tile.SetReading(reading.ValueText??"—",reading.Tooltip??id.ToString(),_settings.ActiveTheme.IndicatorColor(id,_settings.FloatingWidget.BorderlessTransparent?"#FFFFFF":conf.AccentHex));
        }
    }
    private WidgetPosition PreferredPosition(int i,int count,int requestedRows=1)
    {
        Rect a=SystemParameters.WorkArea;
        var screen=System.Linq.Enumerable.FirstOrDefault(System.Windows.Forms.Screen.AllScreens,x=>x.DeviceName==_settings.FloatingWidget.TargetMonitorDeviceName);
        if(screen!=null&&!screen.Primary){var physical=screen.WorkingArea;var dpi=TaskbarBandService.ScaleForScreen(screen);a=new Rect(physical.X/dpi,physical.Y/dpi,physical.Width/dpi,physical.Height/dpi);}
        double cell=(_settings.FloatingWidget.IconOnly?42:SeparateIndicatorWindow.TileWidth)+7;
        const double row=SeparateIndicatorWindow.TileHeight+7;
        int fit=Math.Max(1,(int)Math.Floor((a.Width-36)/cell));
        int perRow=requestedRows==2 ? Math.Min(fit,Math.Max(1,(count+1)/2)) : fit;
        int inThisRow=Math.Min(perRow,count-(i/perRow)*perRow);
        return new WidgetPosition{Left=a.Right-24-inThisRow*cell+(i%perRow)*cell,Top=a.Bottom-12-(i/perRow+1)*row};
    }
    private static void ApplyPosition(SeparateIndicatorWindow tile,WidgetPosition pos)
    {
        var a=SystemParameters.VirtualScreenWidth<=0 ? SystemParameters.WorkArea :
          new Rect(SystemParameters.VirtualScreenLeft,SystemParameters.VirtualScreenTop,SystemParameters.VirtualScreenWidth,SystemParameters.VirtualScreenHeight);
        if(double.IsFinite(pos.Left)&&double.IsFinite(pos.Top)&&a.Contains(new System.Windows.Point(pos.Left+25,pos.Top+15)))
        {tile.Left=pos.Left;tile.Top=pos.Top;}
        else{tile.Left=SystemParameters.WorkArea.Left+24;tile.Top=SystemParameters.WorkArea.Top+24;}
    }
    public void Arrange(int rows=1)
    {
        int i=0;foreach(var config in _settings.Indicators.OrderBy(x=>x.Order))
        {
            if(!_tiles.TryGetValue(config.Id,out var tile))continue;
            var p=PreferredPosition(i++,_tiles.Count,rows);_settings.SeparatePlacements[config.Id]=p;ApplyPosition(tile,p);
        }
        _save();
    }
    public void Dispose(){foreach(var tile in _tiles.Values.ToArray())tile.Close();_tiles.Clear();}
}