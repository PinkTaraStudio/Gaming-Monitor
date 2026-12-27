using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace PinkTara.GamingMonitor.Services;

public enum UpdateState { Unknown, None, Available, RestartPending }

/// <summary>
/// Mira cómo está Windows Update con sus propias herramientas. Solo lee: no descarga, no instala y no reinicia nada.
/// Pregunta al abrir y luego cada tres horas, sin conectarse a Internet: usa lo que Windows ya ha encontrado por su cuenta.
/// </summary>
public sealed class WindowsUpdateService
{
    private static readonly TimeSpan Every=TimeSpan.FromHours(3);
    private DateTime _next=DateTime.UtcNow.AddSeconds(40);     // deja arrancar el PC tranquilo
    private bool _busy;
    public UpdateState State { get; private set; }
    public int Count { get; private set; }
    /// <summary>Se está preguntando ahora porque lo has pedido tú.</summary>
    public bool Searching { get; private set; }
    public DateTime? Checked { get; private set; }
    public event Action? Changed;
    /// <summary>Hay una actualización instalada a medias que solo espera al reinicio.</summary>
    public event Action? Ready;
    public static WindowsUpdateService? Current { get; private set; }
    public WindowsUpdateService(){Current=this;}

    /// <summary>Se llama a menudo, pero casi siempre no hace nada.</summary>
    public async void Poll()
    {
        if(_busy || DateTime.UtcNow<_next)return;
        await CheckAsync(false);
    }

    /// <summary>online = busca de verdad en Internet, como el botón de Configuración. Solo cuando lo pides.</summary>
    public async Task CheckAsync(bool online)
    {
        if(_busy)return;
        _busy=true;
        if(online){Searching=true;Changed?.Invoke();}
        try
        {
            var (state,count)=await Task.Run(()=>Read(online));
            bool news=state!=State||count!=Count,ready=state==UpdateState.RestartPending&&State!=UpdateState.RestartPending;
            State=state;Count=count;Checked=DateTime.Now;
            if(online)Searching=false;
            if(news||online)Changed?.Invoke();
            if(ready)Ready?.Invoke();
        }
        finally{_busy=false;Searching=false;_next=DateTime.UtcNow+Every;}
    }

    private static (UpdateState,int) Read(bool online)
    {
        if(Environment.GetEnvironmentVariable("GM_UPDATE_TEST") is string fake)return (Enum.Parse<UpdateState>(fake),fake=="None"?0:2);
        bool restart=RestartPending();
        int found=0;bool asked=false;
        object? session=null,searcher=null,result=null,list=null;
        try
        {
            // Agente de Windows Update (WUA), la interfaz oficial.
            if(Type.GetTypeFromProgID("Microsoft.Update.Session") is Type t)
            {
                dynamic s=session=Activator.CreateInstance(t)!;
                s.ClientApplicationID="Gaming Monitor";
                dynamic q=searcher=s.CreateUpdateSearcher();
                q.Online=online;
                dynamic r=result=q.Search("IsInstalled=0 and IsHidden=0 and Type='Software'");
                dynamic u=list=r.Updates;
                found=(int)u.Count;asked=true;
            }
        }
        catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex.Message);}     // sin Windows Update se sigue igual
        finally{foreach(var o in new[]{list,result,searcher,session})if(o is not null&&Marshal.IsComObject(o))Marshal.FinalReleaseComObject(o);}
        if(restart)return (UpdateState.RestartPending,found);
        return !asked?(UpdateState.Unknown,0):found>0?(UpdateState.Available,found):(UpdateState.None,0);
    }

    /// <summary>¿Windows Update está esperando a que se reinicie el PC? Se vuelve a mirar justo antes de apagar.</summary>
    public static bool RestartPending()
    {
        try
        {
            using var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64);
            using var k=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            return k is not null;
        }
        catch(Exception ex) when(ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException){return false;}
    }

    public string Text()=>State switch
    {
        UpdateState.RestartPending=>L.T("Windows tiene una actualización lista: solo falta reiniciar."),
        UpdateState.Available=>Count==1?L.T("Hay una actualización de Windows sin instalar."):L.F($"Hay {Count} actualizaciones de Windows sin instalar."),
        UpdateState.None=>L.T("Windows está al día."),
        _=>Checked is null?L.T("Aún no se ha mirado."):L.T("Windows Update no ha contestado.")
    };

    public static void OpenSettings()
    {
        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:windowsupdate"){UseShellExecute=true})?.Dispose();}
        catch(System.ComponentModel.Win32Exception){}
    }

    // ---------- Apagar o reiniciar terminando la actualización ----------

    [StructLayout(LayoutKind.Sequential)] private struct LUID{public uint Low;public int High;}
    [StructLayout(LayoutKind.Sequential)] private struct TOKEN_PRIVILEGES{public uint Count;public LUID Luid;public uint Attributes;}
    [DllImport("advapi32.dll",SetLastError=true)] private static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
    [DllImport("advapi32.dll",SetLastError=true,CharSet=CharSet.Unicode)] private static extern bool LookupPrivilegeValueW(string? system,string name,out LUID luid);
    [DllImport("advapi32.dll",SetLastError=true)] private static extern bool AdjustTokenPrivileges(IntPtr token,bool off,ref TOKEN_PRIVILEGES state,uint size,IntPtr old,IntPtr needed);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode)] private static extern uint InitiateShutdownW(string? machine,string? message,uint grace,uint flags,uint reason);
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    private const uint Restart=0x4,PowerOff=0x8,InstallUpdates=0x40,PlannedUpdate=0x80020011;

    /// <summary>La función oficial de Windows, sin las opciones de forzar: los programas con cosas sin guardar pueden pararlo.</summary>
    internal static bool ShutdownWithUpdates(bool restart)
    {
        if(!OpenProcessToken(GetCurrentProcess(),0x28,out var token))return false;
        try
        {
            var p=new TOKEN_PRIVILEGES{Count=1,Attributes=2};
            if(!LookupPrivilegeValueW(null,"SeShutdownPrivilege",out p.Luid)||!AdjustTokenPrivileges(token,false,ref p,0,IntPtr.Zero,IntPtr.Zero)||Marshal.GetLastWin32Error()!=0)return false;
        }
        finally{CloseHandle(token);}
        return InitiateShutdownW(null,null,0,(restart?Restart:PowerOff)|InstallUpdates,PlannedUpdate)==0;
    }
}
