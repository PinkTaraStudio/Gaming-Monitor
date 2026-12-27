using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Threading;
using PinkTara.GamingMonitor.Models;

namespace PinkTara.GamingMonitor.Services;

/// <summary>
/// Cuenta atrás para apagar, reiniciar, suspender o hibernar, y horario por días.
/// Nunca fuerza el cierre: si un programa tiene algo sin guardar, Windows pregunta.
/// </summary>
public sealed class PowerTimerService : IDisposable
{
    private readonly Func<PowerSettings> _settings;
    private readonly Action _save;
    private readonly DispatcherTimer _tick=new(){Interval=TimeSpan.FromSeconds(1)};
    private DateTime? _manual;
    private DateTime? _handled;       // la hora del horario que ya se cumplió o se canceló hoy
    private bool _warned;

    public event Action? Changed;
    public event Action? WarningNeeded;   // queda un minuto

    public static PowerTimerService? Current { get; private set; }

    public PowerTimerService(Func<PowerSettings> settings,Action save)
    {
        _settings=settings;_save=save;Current=this;
        KeepSafe();
        _tick.Tick+=(_,_)=>Tick();
        _tick.Start();
    }

    public PowerSettings Settings=>_settings();
    /// <summary>Si están escondidos no puede quedar elegido uno de ellos sin que se vea.</summary>
    private void KeepSafe(){if(!Settings.ShowSleep && (Settings.Action is PowerAction.Sleep or PowerAction.Hibernate))Settings.Action=PowerAction.Shutdown;}
    public void Save(){KeepSafe();_save();_warned=false;Changed?.Invoke();}
    public bool Manual=>_manual.HasValue;
    /// <summary>Lo que toca antes: la cuenta atrás o el horario.</summary>
    public DateTime? Due
    {
        get
        {
            var week=NextWeekly(Settings,DateTime.Now,_handled);
            if(_manual is not DateTime m)return week;
            return week is DateTime w && w<m ? w : m;
        }
    }

    public void Start(TimeSpan wait){_manual=DateTime.Now+wait;_warned=false;Changed?.Invoke();}
    /// <summary>Cancela lo próximo. Si es del horario, solo salta esa vez.</summary>
    public void Cancel()
    {
        if(_manual.HasValue)_manual=null;
        else if(Due is DateTime d)_handled=d;
        _warned=false;Changed?.Invoke();
    }
    public void Later(TimeSpan more)
    {
        var due=Due;
        if(_manual is null || due!=_manual)_handled=due;
        _manual=(due is DateTime d && d>DateTime.Now?d:DateTime.Now)+more;
        _warned=false;Changed?.Invoke();
    }

    internal static DateTime? NextWeekly(PowerSettings s,DateTime now,DateTime? handled)
    {
        if(!s.WeeklyEnabled || s.Days.Count==0)return null;
        // Desde hace dos minutos, para no saltarse la hora por un segundo.
        for(int i=-1;i<9;i++)
        {
            var day=now.Date.AddDays(i);
            var at=day.AddHours(Math.Clamp(s.Hour,0,23)).AddMinutes(Math.Clamp(s.Minute,0,59));
            if(!s.Days.Contains(day.DayOfWeek) || at<now.AddMinutes(-2) || (handled is DateTime h && at<=h))continue;
            return at;
        }
        return null;
    }

    private void Tick()
    {
        // El PC estaba suspendido cuando tocaba: ya no se apaga de golpe al volver.
        if(_manual is DateTime old && old<DateTime.Now.AddMinutes(-2)){_manual=null;_warned=false;Changed?.Invoke();}
        if(Due is not DateTime due)return;
        var left=due-DateTime.Now;
        if(left<=TimeSpan.Zero){Now();return;}
        if(left<=TimeSpan.FromSeconds(60)&&!_warned){_warned=true;WarningNeeded?.Invoke();}
        if(Manual||left<=TimeSpan.FromHours(6))Changed?.Invoke();
    }

    public void Now()
    {
        var due=Due;
        if(_manual.HasValue && due==_manual)_manual=null;else _handled=due;
        _warned=false;Changed?.Invoke();
        KeepSafe();
        Run(Settings.Action,Settings.FinishUpdates);
    }

    private static void Run(PowerAction action,bool withUpdates)
    {
        // El estado se mira ahora mismo, no el de hace tres horas.
        bool update=withUpdates&&(action is PowerAction.Shutdown or PowerAction.Restart)&&(WindowsUpdateService.RestartPending()||Environment.GetEnvironmentVariable("GM_UPDATE_TEST")=="RestartPending");
        if(Environment.GetEnvironmentVariable("GM_POWER_TEST") is string log)
        {System.IO.File.AppendAllText(log,$"{DateTime.Now:HH:mm:ss} {action} actualizar={update}{Environment.NewLine}");return;}
        if(update && WindowsUpdateService.ShutdownWithUpdates(action==PowerAction.Restart))return;
        switch(action)
        {
            case PowerAction.Sleep:System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend,false,false);break;
            case PowerAction.Hibernate:System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Hibernate,false,false);break;
            default:
                // Con /t 0 y sin /f no se cierra nada a la fuerza.
                Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory,"shutdown.exe"),action==PowerAction.Restart?"/r /t 0":"/s /t 0"){UseShellExecute=false,CreateNoWindow=true})?.Dispose();
                break;
        }
    }

    /// <summary>Lo que se lee en la barra: «1 h 20», «45 min», «30 s» o la hora si es del horario y falta más.</summary>
    public static string Short(TimeSpan left)
    {
        if(left<TimeSpan.Zero)left=TimeSpan.Zero;
        if(left.TotalSeconds<=60)return $"{Math.Ceiling(left.TotalSeconds):0} s";
        int min=(int)Math.Ceiling(left.TotalMinutes);
        return min<60?$"{min} min":min%60==0?$"{min/60} h":$"{min/60} h {min%60:00}";
    }
    public static string Idle=>L.T("Sin programar");
    public string Label()
    {
        if(Due is not DateTime due)return Idle;
        var left=due-DateTime.Now;
        return Manual||left.TotalHours<=6?Clock(left):left.TotalHours<20?due.ToString("H:mm"):due.ToString("ddd H:mm",L.Culture);
    }
    /// <summary>01:25:30</summary>
    public static string Clock(TimeSpan left){if(left<TimeSpan.Zero)left=TimeSpan.Zero;left=TimeSpan.FromSeconds(Math.Ceiling(left.TotalSeconds));return $"{(int)left.TotalHours:00}:{left.Minutes:00}:{left.Seconds:00}";}
    public static string Verb(PowerAction a)=>a switch{PowerAction.Restart=>L.T("Reiniciar"),PowerAction.Sleep=>L.T("Suspender"),PowerAction.Hibernate=>L.T("Hibernar"),_=>L.T("Apagar")};
    public string Detail()
    {
        if(Due is not DateTime due)return L.T("No hay nada programado. Haz clic para poner una cuenta atrás.");
        string day=due.Date==DateTime.Today?L.T("hoy"):due.Date==DateTime.Today.AddDays(1)?L.T("mañana"):due.ToString("dddd",L.Culture);
        return L.F($"{Verb(Settings.Action)} {day} a las {due:H:mm} · faltan {Short(due-DateTime.Now)}");
    }
    public void Dispose(){_tick.Stop();if(ReferenceEquals(Current,this))Current=null;}
}
