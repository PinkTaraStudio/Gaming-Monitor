using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace PinkTara.GamingMonitor.Services.Taskbar;

/// <summary>
/// Positions a compact Liquid Glass indicator strip aligned next to the Windows 11/10
/// system tray clock (TrayNotifyWnd), DPI-aware across multi-monitor and ultrawide (21:9, 32:9) setups.
/// </summary>
public sealed class TaskbarBandService
{
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WS_EX_TRANSPARENT = 0x00000020;

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint SWP_HIDEWINDOW = 0x0080;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint GW_HWNDPREV = 3;
    private const int Direct3DExclusiveFullscreen = 3;
    private const int DwmExtendedFrameBounds = 9;
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetDesktopWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd,System.Text.StringBuilder name,int size);
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out RECT value,int size);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_NOOWNERZORDER = 0x0200;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string? lpszWindow);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(System.Drawing.Point point,uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor,int kind,out uint x,out uint y);
    internal static double ScaleForScreen(System.Windows.Forms.Screen screen)
    {
        var b=screen.Bounds;var point=new System.Drawing.Point(b.Left+b.Width/2,b.Top+b.Height/2);
        try{return GetDpiForMonitor(MonitorFromPoint(point,2),0,out uint dpi,out _)==0 && dpi>0?dpi/96.0:1;}catch{return 1;}
    }
    public static void ApplyToolWindowStyle(Window window, bool clickThrough = false)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        int original = GetWindowLong(hwnd, GWL_EXSTYLE);
        int exStyle = original;
        exStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
        if (clickThrough)
            exStyle |= WS_EX_TRANSPARENT;
        else
            exStyle &= ~WS_EX_TRANSPARENT;

        if(original!=exStyle)SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);
    }

    private static System.Drawing.Rectangle ConvertRect(RECT r) =>
        System.Drawing.Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);

    // Keep the 1.0 strip centered ON the horizontal taskbar, just left of the clock.
    // If Explorer auto-hides it, there is no desktop fallback to a corner.
    internal static System.Drawing.Rectangle? CalculateClassicBounds(
        System.Drawing.Rectangle taskbar, System.Drawing.Rectangle screen, int trayLeft,
        double widthDip, double scale)
    {
        if(taskbar.Width < 160 || taskbar.Height > taskbar.Width || taskbar.Height < 16)
            return null;
        var onScreen=System.Drawing.Rectangle.Intersect(taskbar,screen);
        if(onScreen.Height < taskbar.Height / 2 || onScreen.Width < 120) return null;
        int pad=Math.Max(4,(int)Math.Round(8*scale));
        int right=Math.Clamp(trayLeft,onScreen.Left,onScreen.Right)-pad;
        int available=right-onScreen.Left-pad;
        if(available<32)return null;
        int width=Math.Min(available,Math.Max(32,(int)Math.Ceiling(widthDip*scale)));
        int height=onScreen.Height-Math.Min(pad,onScreen.Height/4);
        return new System.Drawing.Rectangle(right-width,onScreen.Top+(onScreen.Height-height)/2,width,height);
    }

    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd,int index,IntPtr value);
    [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr hwnd);
    private const int GWLP_HWNDPARENT = -8;
    private const uint GW_OWNER = 4;

    /// <summary>
    /// La barra pasa a ser la dueña de la tira. Windows mantiene siempre una ventana por delante de su dueña y las mueve juntas,
    /// así que al pinchar un programa ya no se queda detrás ni parpadea mientras alguien la vuelve a subir.
    /// </summary>
    /// <summary>
    /// Lo clara que se ve la barra detrás de la tira, de 0 a 255. Mira dos filas finas de píxeles, por encima y por debajo de los
    /// números, para no confundirse con ellos. No guarda ninguna imagen. null si ahora no se puede saber.
    /// </summary>
    internal static (double Light,double Spread,double Bright)? Behind(Window strip)
    {
        var hwnd=new WindowInteropHelper(strip).Handle;var bar=FindWindow("Shell_TrayWnd",null);
        if(hwnd==IntPtr.Zero||bar==IntPtr.Zero||!IsWindowVisible(hwnd)||!GetWindowRect(hwnd,out var a)||!GetWindowRect(bar,out var b))return null;
        int top=(b.Top+a.Top)/2,low=(a.Bottom+b.Bottom)/2,wide=a.Right-a.Left;
        if(top>=a.Top||low<a.Bottom||wide<8)return null;
        try
        {
            using var one=new System.Drawing.Bitmap(wide,2,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            using(var g=System.Drawing.Graphics.FromImage(one))
            {
                g.CopyFromScreen(a.Left,top,0,0,new System.Drawing.Size(wide,1));
                g.CopyFromScreen(a.Left,low,0,1,new System.Drawing.Size(wide,1));
            }
            double sum=0,squares=0;int n=0,bright=0;
            for(int y=0;y<2;y++)for(int x=0;x<wide;x+=6){var c=one.GetPixel(x,y);double l=.299*c.R+.587*c.G+.114*c.B;sum+=l;squares+=l*l;if(l>78)bright++;n++;}
            double mean=sum/n;return (mean,Math.Sqrt(Math.Max(0,squares/n-mean*mean)),bright/(double)n);
        }
        catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or ExternalException or ArgumentException){return null;}
    }

    /// <summary>Cuánto agrandar los widgets según lo alta que sea la barra. 1 = la barra normal de Windows (48).</summary>
    internal static double SizeForTaskbar()
    {
        var bar=FindWindow("Shell_TrayWnd",null);
        if(bar==IntPtr.Zero || !GetWindowRect(bar,out var r) || r.Right-r.Left<r.Bottom-r.Top)return 1;
        uint dpi=GetDpiForWindow(bar);
        double tall=(r.Bottom-r.Top)/(dpi>0?dpi/96.0:1);
        return Math.Round(Math.Clamp(tall/48,.75,2.4)*20)/20;      // de 5 en 5 %, para que no baile
    }
    internal static bool HasTaskbar()=>FindWindow("Shell_TrayWnd",null)!=IntPtr.Zero;
    internal static void AttachToTaskbar(IntPtr strip,IntPtr taskbar)
    {
        if(taskbar!=IntPtr.Zero && GetWindow(strip,GW_OWNER)!=taskbar)SetWindowLongPtr(strip,GWLP_HWNDPARENT,taskbar);
    }

    /// <summary>Un widget suelto colocado encima de la barra se engancha a ella; si lo sacas de ahí, se suelta.</summary>
    internal static void AttachIfOnTaskbar(Window window)
    {
        var hwnd=new WindowInteropHelper(window).Handle;
        var bar=FindWindow("Shell_TrayWnd",null);
        if(hwnd==IntPtr.Zero || bar==IntPtr.Zero || !GetWindowRect(hwnd,out var a) || !GetWindowRect(bar,out var b))return;
        bool on=ConvertRect(b).Contains((a.Left+a.Right)/2,(a.Top+a.Bottom)/2) && window.Topmost;
        if(on)AttachToTaskbar(hwnd,bar);
        else if(GetWindow(hwnd,GW_OWNER)==bar)SetWindowLongPtr(hwnd,GWLP_HWNDPARENT,IntPtr.Zero);
    }

    private static bool FullscreenApp(IntPtr strip,IntPtr taskbar,System.Drawing.Rectangle screen)
    {
        if(SHQueryUserNotificationState(out int state)==0 && state==Direct3DExclusiveFullscreen)
            return true;

        var foreground=GetForegroundWindow();
        if(foreground==IntPtr.Zero || foreground==strip || foreground==taskbar ||
           foreground==GetDesktopWindow() || foreground==GetShellWindow() ||
           !IsWindowVisible(foreground) || IsIconic(foreground))
            return false;

        // Explorer's desktop and secondary taskbars are not game/application surfaces.
        var className=new System.Text.StringBuilder(64);
        GetClassName(foreground,className,className.Capacity);
        // Tampoco el menú Inicio, Alt+Tab ni la vista de tareas, que ocupan la pantalla un momento.
        if(className.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow"
            or "XamlExplorerHostIslandWindow" or "MultitaskingViewFrame" or "ForegroundStaging" or "TaskSwitcherWnd" or "TaskListThumbnailWnd")
            return false;

        // The DWM frame is in physical pixels and excludes invisible resize margins.
        if(DwmGetWindowAttribute(foreground,DwmExtendedFrameBounds,out var frame,16)!=0 &&
           !GetWindowRect(foreground,out frame))
            return false;
        return CoversScreen(ConvertRect(frame),screen);
    }

    // Solo un juego o un vídeo a pantalla completa. Una ventana maximizada o que roza la barra no la esconde.
    internal static bool CoversScreen(System.Drawing.Rectangle foreground,System.Drawing.Rectangle screen) =>
        screen.Width>0 && foreground.Left<=screen.Left+1 && foreground.Top<=screen.Top+1 && foreground.Right>=screen.Right-1 && foreground.Bottom>=screen.Bottom-1;

    private static bool BehindTaskbar(IntPtr strip,IntPtr taskbar)
    {
        // Only raise the strip again when the taskbar moved ahead of it in Z-order.
        var next=GetWindow(strip,GW_HWNDPREV);
        for(int i=0;i<128 && next!=IntPtr.Zero;i++,next=GetWindow(next,GW_HWNDPREV))
            if(next==taskbar)return true;
        return false;
    }

    internal static uint? ClassicDockFlags(bool visible,bool sameBounds,bool behind)
    {
        if(visible && sameBounds && !behind)return null;
        uint flags=SWP_NOACTIVATE | SWP_NOOWNERZORDER;
        if(!visible)flags|=SWP_SHOWWINDOW;
        if(visible && !behind)flags|=SWP_NOZORDER;
        if(sameBounds)flags|=SWP_NOMOVE | SWP_NOSIZE;
        return flags;
    }

    public static bool DockNextToClock(Window stripWindow, double desiredDipWidth)
    {
        var stripHwnd=new WindowInteropHelper(stripWindow).Handle;
        if(stripHwnd==IntPtr.Zero)return false;
        var taskbarHwnd=FindWindow("Shell_TrayWnd",null);
        AttachToTaskbar(stripHwnd,taskbarHwnd);
        System.Drawing.Rectangle? target=null;
        var full=System.Drawing.Rectangle.Empty;
        if(taskbarHwnd!=IntPtr.Zero && IsWindowVisible(taskbarHwnd) && GetWindowRect(taskbarHwnd,out var outer))
        {
            var tb=ConvertRect(outer);
            var screen=full=System.Windows.Forms.Screen.FromHandle(taskbarHwnd).Bounds;
            uint dpi=GetDpiForWindow(taskbarHwnd);
            double scale=dpi>0?dpi/96.0:1.0;
            int edge=tb.Right-(int)(230*scale);
            var tray=FindWindowEx(taskbarHwnd,IntPtr.Zero,"TrayNotifyWnd",null);
            if(tray!=IntPtr.Zero && GetWindowRect(tray,out var r) && r.Left>tb.Left && r.Left<tb.Right)
                edge=r.Left;
            target=CalculateClassicBounds(tb,screen,edge,desiredDipWidth,scale);
        }
        if(target is not null && FullscreenApp(stripHwnd,taskbarHwnd,full))
            target=null;
        return ApplyClassicDock(stripHwnd,taskbarHwnd,target);
    }

    internal static bool ApplyClassicDock(IntPtr stripHwnd, IntPtr taskbarHwnd, System.Drawing.Rectangle? target)
    {
        bool visible=IsWindowVisible(stripHwnd);
        if(target is not System.Drawing.Rectangle b)
        {
            if(visible)SetWindowPos(stripHwnd,IntPtr.Zero,0,0,0,0,SWP_NOMOVE|SWP_NOSIZE|SWP_NOZORDER|SWP_NOACTIVATE|SWP_HIDEWINDOW);
            return false;
        }
        bool sameBounds=GetWindowRect(stripHwnd,out var current) && ConvertRect(current)==b;
        bool behind=visible && BehindTaskbar(stripHwnd,taskbarHwnd);
        var flags=ClassicDockFlags(visible,sameBounds,behind);
        if(flags is uint change)
            SetWindowPos(stripHwnd,(change&SWP_NOZORDER)==0?HWND_TOPMOST:IntPtr.Zero,b.X,b.Y,b.Width,b.Height,change);
        return IsWindowVisible(stripHwnd);
    }
}