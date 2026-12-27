using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PinkTara.GamingMonitor.Models;
using PinkTara.GamingMonitor.Services;
using PinkTara.GamingMonitor.Services.Taskbar;
using Brush=System.Windows.Media.Brush;
using Brushes=System.Windows.Media.Brushes;
using Button=System.Windows.Controls.Button;
using Orientation=System.Windows.Controls.Orientation;
using HorizontalAlignment=System.Windows.HorizontalAlignment;

namespace PinkTara.GamingMonitor.Views;

/// <summary>El panel del temporizador: sale encima de la barra al pulsar su widget.</summary>
internal sealed class PowerWindow : Window
{
    private readonly PowerTimerService _power;
    private readonly TextBlock _big;
    private readonly StackPanel _body=new();
    private TimeSpan _pick=TimeSpan.FromHours(1);
    private bool _days,_wasDue;
    private static readonly Brush Soft=Tint.Of("#2A242B"),Edge=Tint.Of("#3A323B"),Muted=Tint.Of("#A5A0A8");

    public PowerWindow(PowerTimerService power,System.Windows.Media.FontFamily font)
    {
        _power=power;
        Title="Power Manager";Width=404;SizeToContent=SizeToContent.Height;WindowStyle=WindowStyle.None;AllowsTransparency=true;
        Background=Brushes.Transparent;ShowInTaskbar=false;Topmost=true;ResizeMode=ResizeMode.NoResize;
        WindowStartupLocation=WindowStartupLocation.Manual;FontFamily=font;
        _big=Words("",44,true);_big.HorizontalAlignment=HorizontalAlignment.Center;_big.Margin=new Thickness(0,8,0,10);
        System.Windows.Documents.Typography.SetNumeralAlignment(_big,FontNumeralAlignment.Tabular);
        Content=new Border{Background=Tint.Of("#F5161217"),BorderBrush=Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(20),Padding=new Thickness(20,16,20,18),Child=_body};
        _days=power.Settings.WeeklyEnabled;
        Build();
        _power.Changed+=Refresh;
        if(WindowsUpdateService.Current is WindowsUpdateService u){u.Changed+=Build;Closed+=(_,_)=>u.Changed-=Build;}
        Closed+=(_,_)=>_power.Changed-=Refresh;
        Deactivated+=(_,_)=>{if(IsVisible&&!_closing)Close();};
        Closing+=(_,_)=>_closing=true;
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape)Close();};
        SizeChanged+=(_,_)=>Place();
        Loaded+=(_,_)=>{Place();Activate();};
    }
    private bool _closing;

    internal static TextBlock Words(string s,double size,bool bold=false,Brush? ink=null)=>new(){Text=s,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Foreground=ink??Brushes.White};
    internal static Button Chip(string text,bool on,Action click,double min=0)
    {
        var border=new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty,new CornerRadius(11));
        border.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
        border.SetBinding(Border.PaddingProperty,new System.Windows.Data.Binding("Padding"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
        var inside=new FrameworkElementFactory(typeof(ContentPresenter));
        inside.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);inside.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);
        border.AppendChild(inside);
        var b=new Button{Content=text,Template=new ControlTemplate(typeof(Button)){VisualTree=border},Background=on?Tint.Of("#F9A8D4"):Soft,Foreground=on?Tint.Of("#1B1016"):Brushes.White,
            FontWeight=FontWeights.SemiBold,FontSize=13,Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,0,7,7),MinWidth=min,Cursor=System.Windows.Input.Cursors.Hand,FocusVisualStyle=null};
        b.MouseEnter+=(_,_)=>b.Opacity=.82;b.MouseLeave+=(_,_)=>b.Opacity=1;
        b.Click+=(_,_)=>click();
        return b;
    }

    private void Build()
    {
        var s=_power.Settings;
        bool due=_wasDue=_power.Due.HasValue;
        if(_big.Parent is System.Windows.Controls.Panel was)was.Children.Remove(_big);
        _body.Children.Clear();

        var head=new DockPanel();
        var x=Chip("×",false,Close);x.FontSize=19;x.Background=Brushes.Transparent;x.Padding=new Thickness(8,3,8,3);x.Margin=new Thickness(0);DockPanel.SetDock(x,Dock.Right);head.Children.Add(x);
        var name=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        var icon=TaskbarStripWindow.BuildMinimalVectorIcon(IndicatorId.PowerTimer,18,Tint.Of("#F9A8D4"));icon.Margin=new Thickness(0,0,9,0);
        name.Children.Add(icon);name.Children.Add(Words("Power Manager",16,true));head.Children.Add(name);
        name.Background=Brushes.Transparent;
        name.MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2){_sea=!_sea;Build();}};      // Hibermar vive aquí
        _body.Children.Add(head);
        var sub=Words(due?_power.Detail():L.T("Programar apagado"),12.5,false,Muted);sub.Margin=new Thickness(0,8,0,0);sub.TextWrapping=TextWrapping.Wrap;_body.Children.Add(sub);
        _body.Children.Add(_big);

        if(!due)
        {
            var quick=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=new Thickness(0,0,-7,0)};
            foreach(var (text,min) in new[]{("30 min",30),(L.T("1 hora"),60),(L.T("2 horas"),120)})
                quick.Children.Add(Chip(text,_pick==TimeSpan.FromMinutes(min),()=>{_pick=TimeSpan.FromMinutes(min);Build();}));
            _body.Children.Add(quick);
            var own=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
            own.Children.Add(Step(()=>(int)_pick.TotalHours,v=>{_pick=new TimeSpan(v,_pick.Minutes,0);Refresh();},0,23,1," h"));
            own.Children.Add(Step(()=>_pick.Minutes,v=>{_pick=new TimeSpan((int)_pick.TotalHours,v,0);Refresh();},0,59,5," min"));
            _body.Children.Add(own);
        }

        var actions=new System.Windows.Controls.Primitives.UniformGrid{Columns=2,Margin=new Thickness(0,0,-7,0)};
        foreach(var a in Enum.GetValues<PowerAction>().Where(a=>s.ShowSleep||a is PowerAction.Shutdown or PowerAction.Restart))
        {
            bool sea=a==PowerAction.Hibernate&&(_sea||DateTime.Today is {Month:12,Day:28});
            actions.Children.Add(Chip(sea?L.T("Hibermar"):PowerTimerService.Verb(a).Replace("rn","r\u200An"),s.Action==a,()=>
            {
                bool same=s.Action==a;
                _sea=a==PowerAction.Hibernate&&!_sea&&(same||sea);
                if(!same){s.Action=a;_power.Save();}      // la broma no guarda ni toca el temporizador
                Build();
            }));
        }
        _body.Children.Add(actions);
        if(_sea)_body.Children.Add(Sea());

        if(WindowsUpdateService.Current is WindowsUpdateService up)
        {
            bool ready=up.State==UpdateState.RestartPending,some=ready||up.State==UpdateState.Available;
            var box=new StackPanel();
            box.Children.Add(Words(L.T("Actualizaciones de Windows"),12.5,true));
            var t=Words(up.Searching?L.T("Buscando… puede tardar un poco."):up.Text()+(up.Checked is DateTime at&&!some?L.F($" Mirado a las {at:H:mm}."):""),12.5,false,some?Tint.Of("#93C5FD"):Muted);
            t.TextWrapping=TextWrapping.Wrap;t.Margin=new Thickness(0,3,0,8);box.Children.Add(t);
            if(ready)
            {
                if(s.Action is PowerAction.Shutdown or PowerAction.Restart)box.Children.Add(Chip(s.FinishUpdates?L.T("Terminarla a esa hora:  Sí"):L.T("Terminarla a esa hora:  No"),s.FinishUpdates,()=>{s.FinishUpdates=!s.FinishUpdates;_power.Save();Build();}));
                else{var n=Words(L.T("Para terminarla, elige Apagar o Reiniciar."),12,false,Muted);n.Margin=new Thickness(0,0,0,8);box.Children.Add(n);}
            }
            var two=new System.Windows.Controls.Primitives.UniformGrid{Columns=2,Margin=new Thickness(0,0,-7,0)};
            var look=Chip(L.T("Buscar ahora"),false,async()=>await up.CheckAsync(true));look.IsEnabled=!up.Searching;look.Opacity=up.Searching?.5:1;
            two.Children.Add(look);two.Children.Add(Chip(L.T("Abrir Windows Update"),false,WindowsUpdateService.OpenSettings));
            foreach(Button b in two.Children){b.FontSize=12;b.Padding=new Thickness(6,7,6,7);}
            box.Children.Add(two);
            _body.Children.Add(new Border{Background=Tint.Of("#1E1920"),BorderBrush=some?Tint.Of("#93C5FD"):Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(13),Padding=new Thickness(13,11,13,5),Margin=new Thickness(0,4,0,9),Child=box});
        }

        if(!due)
        {
            var go=Chip(L.T("Programar"),true,()=>{if(_pick>TimeSpan.Zero)_power.Start(_pick);});go.Background=Tint.Rainbow;go.Padding=new Thickness(12,12,12,12);go.FontSize=14.5;go.Margin=new Thickness(0,2,0,4);
            _body.Children.Add(go);
        }
        else
        {
            var no=Chip(_power.Manual?L.T("Cancelar cuenta atrás"):L.T("Saltar esta vez"),true,()=>_power.Cancel());no.Padding=new Thickness(12,12,12,12);no.FontSize=14.5;no.Margin=new Thickness(0,2,0,4);
            _body.Children.Add(no);
        }

        var more=Chip(_days?L.T("Ocultar los días"):L.T("Programar por días"),false,()=>{_days=!_days;Build();});more.Background=Brushes.Transparent;more.Foreground=Muted;more.Margin=new Thickness(0);
        _body.Children.Add(more);
        if(_days)
        {
            var days=new System.Windows.Controls.Primitives.UniformGrid{Columns=7,Margin=new Thickness(0,4,-6,0)};
            foreach(var (text,day) in L.Days)
            {
                var c=Chip(text,s.Days.Contains(day),()=>{if(!s.Days.Remove(day))s.Days.Add(day);_power.Save();Build();});
                c.Padding=new Thickness(2,8,2,8);c.Margin=new Thickness(0,0,6,7);days.Children.Add(c);
            }
            _body.Children.Add(days);
            var time=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
            time.Children.Add(Step(()=>s.Hour,v=>{s.Hour=v;_power.Save();},0,23,1," h"));
            time.Children.Add(Step(()=>s.Minute,v=>{s.Minute=v;_power.Save();},0,55,5," min"));
            time.Children.Add(Chip(s.WeeklyEnabled?L.T("Activado"):L.T("Activar"),s.WeeklyEnabled,()=>
            {
                s.WeeklyEnabled=!s.WeeklyEnabled;
                if(s.WeeklyEnabled&&s.Days.Count==0)foreach(var d in Enum.GetValues<DayOfWeek>())s.Days.Add(d);
                _power.Save();Build();
            }));
            _body.Children.Add(time);
        }
        var sleep=Chip(s.ShowSleep?L.T("Ocultar Suspender e Hiber\u200Anar"):L.T("Mostrar Suspender e Hiber\u200Anar"),false,()=>{s.ShowSleep=!s.ShowSleep;_sea=false;_power.Save();Build();});
        sleep.Background=Brushes.Transparent;sleep.Foreground=Muted;sleep.FontSize=11.5;sleep.FontWeight=FontWeights.Normal;sleep.Padding=new Thickness(6,2,6,4);sleep.Margin=new Thickness(0);
        _body.Children.Add(sleep);
        var note=Words(L.T("Un minuto antes te avisa. No cierra nada a la fuerza."),11.5,false,Muted);
        note.HorizontalAlignment=HorizontalAlignment.Center;note.Margin=new Thickness(0,6,0,0);_body.Children.Add(note);
        Refresh();
    }

    private bool _sea;
    /// <summary>Hibermar: una broma de la casa. Solo es un dibujo; el botón sigue siendo el de hibernar.</summary>
    private static UIElement Sea()
    {
        var sea=new Canvas{Height=96,ClipToBounds=true};
        void Wave(string color,double top,double seconds,double opacity)
        {
            var g=new StreamGeometry();
            using(var c=g.Open())
            {
                c.BeginFigure(new System.Windows.Point(-80,8),true,true);
                for(int x=-80;x<480;x+=40)c.QuadraticBezierTo(new System.Windows.Point(x+20,(x/40)%2==0?-6:22),new System.Windows.Point(x+40,8),true,true);
                c.LineTo(new System.Windows.Point(480,110),true,false);c.LineTo(new System.Windows.Point(-80,110),true,false);
            }
            var p=new System.Windows.Shapes.Path{Data=g,Fill=Tint.Of(color),Opacity=opacity};Canvas.SetTop(p,top);
            var move=new TranslateTransform();p.RenderTransform=move;
            move.BeginAnimation(TranslateTransform.XProperty,new System.Windows.Media.Animation.DoubleAnimation(0,80,TimeSpan.FromSeconds(seconds)){RepeatBehavior=System.Windows.Media.Animation.RepeatBehavior.Forever});
            sea.Children.Add(p);
        }
        Wave("#93C5FD",52,3.4,.55);Wave("#7DD3FC",62,2.4,.75);Wave("#C4B5FD",74,3,.8);
        var text=new StackPanel{Width=362};
        var one=Words(L.T("Tu PC se ha ido a la playa"),17,true);one.HorizontalAlignment=HorizontalAlignment.Center;text.Children.Add(one);
        var two=Words(L.T("Volverá cuando termine sus vacaciones."),12,false,Muted);two.HorizontalAlignment=HorizontalAlignment.Center;text.Children.Add(two);
        Canvas.SetTop(text,8);sea.Children.Add(text);
        return new Border{Background=Tint.Of("#10202C"),CornerRadius=new CornerRadius(13),Margin=new Thickness(0,2,0,9),Child=sea,Clip=new RectangleGeometry(new Rect(0,0,362,96),13,13)};
    }

    /// <summary>Un número con − y +. También vale la rueda del ratón.</summary>
    private static UIElement Step(Func<int> get,Action<int> set,int from,int to,int by,string unit)
    {
        var value=Words(get()+unit,13.5,true);value.MinWidth=46;value.TextAlignment=TextAlignment.Center;value.VerticalAlignment=VerticalAlignment.Center;
        void Move(int n){int v=get()+n*by;if(v>to)v=from;if(v<from)v=to-(to-from)%by;set(v);value.Text=get()+unit;}
        Button B(string t,int n){var b=Chip(t,false,()=>Move(n));b.Background=Brushes.Transparent;b.Padding=new Thickness(8,5,8,5);b.Margin=new Thickness(0);return b;}
        var row=new StackPanel{Orientation=Orientation.Horizontal};row.Children.Add(B("−",-1));row.Children.Add(value);row.Children.Add(B("+",1));
        var box=new Border{Background=Soft,CornerRadius=new CornerRadius(11),Margin=new Thickness(0,0,7,7),Padding=new Thickness(2,2,2,2),Child=row};
        box.MouseWheel+=(_,e)=>{Move(e.Delta>0?1:-1);e.Handled=true;};
        return box;
    }

    private void Refresh()
    {
        if(_power.Due.HasValue!=_wasDue){Build();return;}
        _big.Text=PowerTimerService.Clock(_power.Due is DateTime d?d-DateTime.Now:_pick);
        _big.Foreground=_power.Due.HasValue?Tint.Of("#F9A8D4"):Brushes.White;
    }

    private void Place()
    {
        var cursor=System.Windows.Forms.Cursor.Position;
        var screen=System.Windows.Forms.Screen.FromPoint(cursor);var a=screen.WorkingArea;
        double k=TaskbarBandService.ScaleForScreen(screen);
        if(_anchor is null)_anchor=cursor.X/k;
        Left=Math.Clamp(_anchor.Value-ActualWidth/2,a.Left/k+8,Math.Max(a.Left/k+8,a.Right/k-ActualWidth-8));
        Top=Math.Max(a.Top/k+8,a.Bottom/k-ActualHeight-10);
    }
    private double? _anchor;
}

/// <summary>El aviso del último minuto.</summary>
internal sealed class PowerWarning : Window
{
    public PowerWarning(PowerTimerService power,System.Windows.Media.FontFamily font)
    {
        Title=L.T("Aviso de apagado");SizeToContent=SizeToContent.WidthAndHeight;WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
        ShowInTaskbar=false;Topmost=true;ShowActivated=false;ResizeMode=ResizeMode.NoResize;WindowStartupLocation=WindowStartupLocation.CenterScreen;FontFamily=font;
        var big=new TextBlock{FontSize=46,FontWeight=FontWeights.Bold,Foreground=Tint.Rainbow,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,4,0,14)};
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        Button B(string t,bool on,Action a){var b=new Button{Content=t,FontSize=15,FontWeight=FontWeights.SemiBold,Padding=new Thickness(20,11,20,11),Margin=new Thickness(5,0,5,0),Cursor=System.Windows.Input.Cursors.Hand,
            Background=on?Tint.Rainbow:Tint.Of("#242429"),Foreground=on?Brushes.Black:Brushes.White,BorderThickness=new Thickness(0)};
            var f=new FrameworkElementFactory(typeof(Border));f.SetValue(Border.CornerRadiusProperty,new CornerRadius(13));
            f.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
            f.SetBinding(Border.PaddingProperty,new System.Windows.Data.Binding("Padding"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
            f.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));b.Template=new ControlTemplate(typeof(Button)){VisualTree=f};
            b.Click+=(_,_)=>{a();Close();};return b;}
        row.Children.Add(B(L.T("Cancelar"),true,power.Cancel));
        row.Children.Add(B(L.T("15 minutos más"),false,()=>power.Later(TimeSpan.FromMinutes(15))));
        row.Children.Add(B(PowerTimerService.Verb(power.Settings.Action)+" ya",false,power.Now));
        var body=new StackPanel();
        body.Children.Add(new TextBlock{Text=power.Settings.Action switch{PowerAction.Restart=>L.T("El PC se va a reiniciar"),PowerAction.Sleep=>L.T("El PC se va a suspender"),PowerAction.Hibernate=>L.T("El PC va a hibernar"),_=>L.T("El PC se va a apagar")}+(power.Settings.FinishUpdates&&(power.Settings.Action is PowerAction.Shutdown or PowerAction.Restart)&&WindowsUpdateService.Current?.State==UpdateState.RestartPending?L.T(" y a actualizar"):""),
            FontSize=20,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,HorizontalAlignment=HorizontalAlignment.Center});
        body.Children.Add(big);body.Children.Add(row);
        Content=new Border{Background=Tint.Of("#F2101013"),BorderBrush=Tint.Rainbow,BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(24),Padding=new Thickness(30,24,30,26),Child=body};
        void Refresh()
        {
            if(power.Due is not DateTime d || d-DateTime.Now>TimeSpan.FromSeconds(61)){Close();return;}
            big.Text=PowerTimerService.Clock(d-DateTime.Now);
        }
        power.Changed+=Refresh;Closed+=(_,_)=>power.Changed-=Refresh;Refresh();
    }
}
