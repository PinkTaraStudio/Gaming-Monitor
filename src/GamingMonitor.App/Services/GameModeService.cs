using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using PinkTara.GamingMonitor.Models;

namespace PinkTara.GamingMonitor.Services;

public sealed record OpenApp(string Key,string Name,double Mb);
public sealed record GameModeResult(List<string> Closed,List<string> Waiting,List<string> Failed,double Before,double After);

/// <summary>
/// Modo Juego: cierra solo los programas que la persona ha marcado.
/// Nunca toca Windows, servicios, juegos, Discord, sonido, gráfica ni antivirus. No queda nada trabajando en segundo plano.
/// </summary>
public sealed class GameModeService
{
    private static readonly Regex Untouchable=new(@"explorer|vodka|americas|gta|equibop|vesktop|vencord|discord|audio|sound|realtek|rtk|nahimic|voicemeeter|nvidia|^nv|startallback|windhawk|defender|msmpeng|security|powershell|^pwsh$|^cmd$|conhost|openconsole|windowsterminal|ctfmon|textinput|taskmgr|lghub|logi|razer|corsair|icue|steelseries|afterburner|rtss|gamingmonitor|msedgewebview2|widgets|applicationframehost|systemsettings|startmenu|searchhost|shellexperience|lockapp|pawnio",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Compiled);
    private static readonly Regex UntouchableFolder=new(@"grand theft auto|americaslauncher|nvidia|windows defender|\\avast|\\avg|kaspersky|\\eset|malwarebytes|mcafee|norton|bitdefender|panda security|\\steamapps\\common\\|\\xboxgames\\|epic games\\(?!launcher)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Compiled);
    private static readonly HashSet<string> Suggested=new(StringComparer.OrdinalIgnoreCase){"vivaldi","chrome","msedge","brave","firefox","opera"};

    private readonly Func<GameModeSettings> _settings;
    private readonly Action _save;
    public bool Busy { get; private set; }

    public GameModeService(Func<GameModeSettings> settings,Action save){_settings=settings;_save=save;}

    /// <summary>Lo elegido por ella manda. Un programa nuevo sale sin marcar, salvo los navegadores.</summary>
    public bool Marked(string key)=>_settings().Close.TryGetValue(key,out var yes)?yes:Suggested.Contains(key);
    public void Mark(string key,bool close){_settings().Close[key]=close;_save();}

    internal static bool MayTouch(string name,string? path,string windows)=>
        !string.IsNullOrEmpty(path) && !path.StartsWith(windows.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase)
        && !Untouchable.IsMatch(name) && !UntouchableFolder.IsMatch(path);

    private static HashSet<int> ServicePids()
    {
        // Si Windows no responde, se lanza la excepción: sin saber cuáles son servicios no se cierra nada.
        var ids=new HashSet<int>();
        using var search=new ManagementObjectSearcher("SELECT ProcessId FROM Win32_Service WHERE State='Running'");
        using var all=search.Get();
        foreach(ManagementBaseObject o in all)using(o)ids.Add(Convert.ToInt32(o["ProcessId"]));
        return ids;
    }

    /// <summary>Procesos que se pueden cerrar. Quien llama los libera.</summary>
    private static List<(Process P,string Path)> Allowed()
    {
        var services=ServicePids();
        string windows=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        int session;using(var me=Process.GetCurrentProcess())session=me.SessionId;
        var list=new List<(Process,string)>();
        foreach(var p in Process.GetProcesses())
        {
            bool keep=false;
            try
            {
                if(p.Id!=Environment.ProcessId && p.SessionId==session && !services.Contains(p.Id) && !Untouchable.IsMatch(p.ProcessName)
                   && PathOf(p.Id) is string path && MayTouch(p.ProcessName,path,windows))
                {list.Add((p,path));keep=true;}
            }
            catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException){}
            finally{if(!keep)p.Dispose();}
        }
        return list;
    }

    public static List<OpenApp> Open()
    {
        var found=Allowed();
        try
        {
            var result=new List<OpenApp>();
            foreach(var g in found.GroupBy(x=>x.P.ProcessName.ToLowerInvariant()))
            {
                double mb=0;
                foreach(var x in g)try{mb+=x.P.WorkingSet64/1048576d;}catch(InvalidOperationException){}
                if(mb<40)continue;
                string name=g.First().P.ProcessName;
                try{var d=FileVersionInfo.GetVersionInfo(g.First().Path).FileDescription?.Trim();if(!string.IsNullOrEmpty(d))name=d;}catch(System.IO.IOException){}
                result.Add(new OpenApp(g.Key,name,Math.Round(mb)));
            }
            return result.OrderByDescending(x=>x.Mb).ToList();
        }
        finally{foreach(var x in found)x.P.Dispose();}
    }

    public async Task<GameModeResult> CloseAsync(IReadOnlyList<OpenApp> apps)
    {
        Busy=true;
        try{return await Task.Run(()=>Close(apps));}
        finally{Busy=false;}
    }

    private static GameModeResult Close(IReadOnlyList<OpenApp> apps)
    {
        double before=FreeGb();
        var keys=apps.Select(a=>a.Key).ToHashSet();
        // 1. Con cuidado, como si pulsaras la X.
        Each(keys,p=>{if(p.MainWindowHandle!=IntPtr.Zero)p.CloseMainWindow();});
        for(int i=0;i<14;i++)
        {
            System.Threading.Thread.Sleep(500);
            bool window=false;Each(keys,p=>window|=p.MainWindowHandle!=IntPtr.Zero);
            if(!window)break;
        }
        System.Threading.Thread.Sleep(1500);     // un respiro para que terminen de guardar
        // 2. Los que se quedan escondidos sin ventana se terminan. Si alguno sigue con ventana, quizá pregunta si guardas: no se toca.
        var waiting=new HashSet<string>();
        Each(keys,p=>{if(p.MainWindowHandle!=IntPtr.Zero)waiting.Add(p.ProcessName.ToLowerInvariant());});
        Each(keys.Except(waiting).ToHashSet(),p=>p.Kill());
        System.Threading.Thread.Sleep(1200);
        var left=new HashSet<string>();
        Each(keys,p=>left.Add(p.ProcessName.ToLowerInvariant()));
        return new(apps.Where(a=>!left.Contains(a.Key)).Select(a=>a.Name).ToList(),
            apps.Where(a=>waiting.Contains(a.Key)&&left.Contains(a.Key)).Select(a=>a.Name).ToList(),
            apps.Where(a=>left.Contains(a.Key)&&!waiting.Contains(a.Key)).Select(a=>a.Name).ToList(),before,FreeGb());
    }

    private static void Each(HashSet<string> keys,Action<Process> act)
    {
        if(keys.Count==0)return;
        foreach(var (p,_) in Allowed())
            using(p)
                try{if(keys.Contains(p.ProcessName.ToLowerInvariant())&&!p.HasExited)act(p);}
                catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException){}
    }

    public static (double Total,double Free) Memory(){var m=new MemoryStatus{Length=(uint)Marshal.SizeOf<MemoryStatus>()};return GlobalMemoryStatusEx(ref m)?(m.TotalPhys/1073741824d,m.AvailPhys/1073741824d):(0,0);}
    public static double FreeGb(){var m=new MemoryStatus{Length=(uint)Marshal.SizeOf<MemoryStatus>()};return GlobalMemoryStatusEx(ref m)?m.AvailPhys/1073741824d:0;}

    private static string? PathOf(int pid)
    {
        var h=OpenProcess(0x1000,false,pid);if(h==IntPtr.Zero)return null;
        try{var s=new System.Text.StringBuilder(1024);int n=s.Capacity;return QueryFullProcessImageName(h,0,s,ref n)?s.ToString():null;}
        finally{CloseHandle(h);}
    }
    [StructLayout(LayoutKind.Sequential)] private struct MemoryStatus{public uint Length,Load;public ulong TotalPhys,AvailPhys,TotalPage,AvailPage,TotalVirtual,AvailVirtual,AvailExtended;}
    [DllImport("kernel32.dll",SetLastError=true)] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("kernel32.dll",SetLastError=true)] private static extern IntPtr OpenProcess(int access,bool inherit,int pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] private static extern bool QueryFullProcessImageName(IntPtr handle,int flags,System.Text.StringBuilder name,ref int size);
}
