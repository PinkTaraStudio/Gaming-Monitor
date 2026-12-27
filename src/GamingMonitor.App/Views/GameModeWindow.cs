using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PinkTara.GamingMonitor.Models;
using PinkTara.GamingMonitor.Services;
using PinkTara.GamingMonitor.Services.Taskbar;
using Brush=System.Windows.Media.Brush;
using Brushes=System.Windows.Media.Brushes;
using Orientation=System.Windows.Controls.Orientation;
using HorizontalAlignment=System.Windows.HorizontalAlignment;

namespace PinkTara.GamingMonitor.Views;

/// <summary>El panel de Modo Juego: sale encima de la barra al pulsar su widget.</summary>
internal sealed class GameModeWindow : Window
{
    private readonly GameModeService _game;
    private readonly StackPanel _body=new();
    private List<OpenApp>? _apps;
    private GameModeResult? _done;
    private string? _problem;
    private bool _working,_closing;
    private double? _anchor;
    private static readonly Brush Edge=Tint.Of("#3A323B"),Muted=Tint.Of("#A5A0A8"),Pink=Tint.Of("#F9A8D4");

    public GameModeWindow(GameModeService game,System.Windows.Media.FontFamily font)
    {
        _game=game;
        Title=L.T("Modo Juego");Width=404;SizeToContent=SizeToContent.Height;WindowStyle=WindowStyle.None;AllowsTransparency=true;
        Background=Brushes.Transparent;ShowInTaskbar=false;Topmost=true;ResizeMode=ResizeMode.NoResize;
        WindowStartupLocation=WindowStartupLocation.Manual;FontFamily=font;
        Content=new Border{Background=Tint.Of("#F5161217"),BorderBrush=Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(20),Padding=new Thickness(20,16,20,18),Child=_body};
        Build();
        Deactivated+=(_,_)=>{if(IsVisible&&!_closing&&!_working&&_done is null)Close();};
        Closing+=(_,_)=>_closing=true;
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape)Close();};
        SizeChanged+=(_,_)=>Place();
        Loaded+=async(_,_)=>{Place();Activate();await Look();};
    }

    private async Task Look()
    {
        try{_apps=await Task.Run(GameModeService.Open);}
        catch(Exception e){_apps=new();_problem=L.T("No he podido mirar los programas abiertos, así que no se cierra nada. (")+e.GetType().Name+")";}
        if(!_closing)Build();
    }

    private async Task Go(List<OpenApp> chosen)
    {
        if(_working||chosen.Count==0)return;
        _working=true;Build();
        try{_done=await _game.CloseAsync(chosen);}
        catch(Exception e){_problem=L.T("Algo ha fallado y me he parado. (")+e.GetType().Name+")";}
        _working=false;
        if(!_closing)Build();
    }

    private static TextBlock Words(string s,double size,bool bold=false,Brush? ink=null)=>PowerWindow.Words(s,size,bold,ink);
    private static TextBlock Para(string s,Brush? ink=null){var t=Words(s,12.5,false,ink??Muted);t.TextWrapping=TextWrapping.Wrap;t.Margin=new Thickness(0,0,0,8);return t;}

    private void Build()
    {
        _body.Children.Clear();
        var head=new DockPanel();
        var x=PowerWindow.Chip("×",false,Close);x.FontSize=19;x.Background=Brushes.Transparent;x.Padding=new Thickness(8,3,8,3);x.Margin=new Thickness(0);DockPanel.SetDock(x,Dock.Right);head.Children.Add(x);
        var name=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        var icon=TaskbarStripWindow.BuildMinimalVectorIcon(IndicatorId.GameMode,18,Pink);icon.Margin=new Thickness(0,0,9,0);
        name.Children.Add(icon);name.Children.Add(Words(L.T("Modo Juego"),16,true));head.Children.Add(name);
        _body.Children.Add(head);

        var big=Words($"{(_done?.After??GameModeService.FreeGb()):0.0} GB",44,true,_done is null?Brushes.White:Pink);big.HorizontalAlignment=HorizontalAlignment.Center;big.Margin=new Thickness(0,8,0,0);_body.Children.Add(big);
        var under=Words(_done is null?L.T("memoria libre ahora"):L.F($"memoria libre · antes había {_done.Before:0.0} GB"),12.5,false,Muted);under.HorizontalAlignment=HorizontalAlignment.Center;under.Margin=new Thickness(0,0,0,14);_body.Children.Add(under);


        if(_problem is not null){_body.Children.Add(Para(_problem,Tint.Of("#FDBA9A")));return;}
        if(_working){_body.Children.Add(Para(L.T("Cerrando con cuidado… tarda unos segundos.")));return;}
        if(_done is not null)
        {
            if(_done.Closed.Count>0)_body.Children.Add(Para(L.T("Cerrados: ")+string.Join(", ",_done.Closed),Tint.Of("#86EFAC")));
            if(_done.Waiting.Count>0)_body.Children.Add(Para(L.T("Siguen abiertos: ")+string.Join(", ",_done.Waiting)+L.T(". Mira si te preguntan si quieres guardar."),Tint.Of("#FDE68A")));
            if(_done.Failed.Count>0)_body.Children.Add(Para(L.T("Se han vuelto a abrir o no se dejan cerrar: ")+string.Join(", ",_done.Failed),Muted));
            _body.Children.Add(Big(L.T("¡A jugar!"),Close));
            return;
        }
        if(_apps is null){_body.Children.Add(Para(L.T("Mirando qué tienes abierto…")));return;}
        if(_apps.Count==0){_body.Children.Add(Para(L.T("No hay nada que cerrar. ¡A jugar!")));return;}

        _body.Children.Add(Para(L.T("Se cierran los que están en rosa. Pulsa para cambiarlos; se acuerda para la próxima vez.")));
        var rows=new StackPanel();
        foreach(var app in _apps)
        {
            bool on=_game.Marked(app.Key);
            var line=new DockPanel{Width=318};
            var mb=Words(app.Mb>=1024?$"{app.Mb/1024:0.0} GB":$"{app.Mb:0} MB",12.5,true,on?Tint.Of("#1B1016"):Muted);DockPanel.SetDock(mb,Dock.Right);line.Children.Add(mb);
            var t=Words((on?"✓  ":"")+app.Name,13,true,on?Tint.Of("#1B1016"):Brushes.White);t.TextTrimming=TextTrimming.CharacterEllipsis;t.Margin=new Thickness(0,0,10,0);line.Children.Add(t);
            var chip=PowerWindow.Chip("",on,()=>{_game.Mark(app.Key,!on);Build();});chip.Content=line;chip.Margin=new Thickness(0,0,0,6);chip.ToolTip=app.Key;
            rows.Children.Add(chip);
        }
        var scroll=new ScrollViewer{MaxHeight=290,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=rows,Margin=new Thickness(0,0,0,8)};
        scroll.ScrollChanged+=(_,_)=>_scroll=scroll.VerticalOffset;
        double keep=_scroll;scroll.Loaded+=(_,_)=>scroll.ScrollToVerticalOffset(keep);
        _body.Children.Add(scroll);

        var chosen=_apps.Where(a=>_game.Marked(a.Key)).ToList();
        var go=Big(chosen.Count==0?L.T("Marca algo para cerrar"):chosen.Count==1?L.T("Modo Juego · cerrar 1"):L.F($"Modo Juego · cerrar {chosen.Count}"),async()=>await Go(chosen));
        if(chosen.Count==0){go.IsEnabled=false;go.Opacity=.45;}
        _body.Children.Add(go);
        var note=Words(L.T("No toca Windows, tus juegos, Discord ni el sonido."),11.5,false,Muted);note.HorizontalAlignment=HorizontalAlignment.Center;note.Margin=new Thickness(0,6,0,0);_body.Children.Add(note);
    }
    private double _scroll;

    private static System.Windows.Controls.Button Big(string text,Action click)
    {
        var b=PowerWindow.Chip(text,true,click);b.Background=Tint.Rainbow;b.Padding=new Thickness(12);b.FontSize=14.5;b.Margin=new Thickness(0,2,0,4);return b;
    }

    private void Place()
    {
        var cursor=System.Windows.Forms.Cursor.Position;
        var screen=System.Windows.Forms.Screen.FromPoint(cursor);
        _where??=screen;var a=_where.WorkingArea;double k=TaskbarBandService.ScaleForScreen(_where);
        _anchor??=cursor.X/k;
        Left=Math.Clamp(_anchor.Value-ActualWidth/2,a.Left/k+8,Math.Max(a.Left/k+8,a.Right/k-ActualWidth-8));
        Top=Math.Max(a.Top/k+8,a.Bottom/k-ActualHeight-10);
    }
    private System.Windows.Forms.Screen? _where;
}
