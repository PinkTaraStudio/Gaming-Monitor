using PinkTara.GamingMonitor.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using PinkTara.GamingMonitor.Models;

namespace PinkTara.GamingMonitor.Services.Taskbar;

/// <summary>
/// Manages the main PinkTara Studio NotifyIcon and optional dynamic GDI+ tray icons
/// showing numeric readings directly inside the Windows system tray.
/// </summary>
public sealed class TrayIconManager : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private readonly NotifyIcon _mainTray;
    private readonly Dictionary<IndicatorId, NotifyIcon> _dynamicIcons = new();
    private bool _disposed;
    private readonly Dictionary<IndicatorId,string> _badgeKeys=new();

    public event Action? OpenMainWindowRequested;
    public event Action<IndicatorId>? IndicatorClicked;
    public event Action<IndicatorId>? IndicatorHovered;
    public event Action? ExitRequested;
    public event Action? UpdateRequested;

    public TrayIconManager()
    {
        _mainTray = new NotifyIcon
        {
            Text = "Gaming Monitor — PinkTara Studio",
            Visible = true,
            Icon = AppIcon()
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add(L.T("Abrir Gaming Monitor"), null, (_, _) => OpenMainWindowRequested?.Invoke());
        menu.Items.Add(L.T("Actualizar"), null, (_, _) => UpdateRequested?.Invoke());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(L.T("Salir"), null, (_, _) => ExitRequested?.Invoke());
        _mainTray.ContextMenuStrip = menu;
        _mainTray.DoubleClick += (_, _) => OpenMainWindowRequested?.Invoke();
    }

    public void UpdateDynamicTrayIcons(bool enabled, bool transparent, bool iconOnly, IReadOnlyList<(IndicatorId Id, string Label, string ValueText, string HexColor)> items)
    {
        if (!enabled)
        {
            foreach (var icon in _dynamicIcons.Values)
            {
                icon.Visible = false;
                icon.Icon?.Dispose();
                icon.Dispose();
            }
            _dynamicIcons.Clear();
            _badgeKeys.Clear();
            return;
        }

        var activeIds = new HashSet<IndicatorId>();
        foreach (var item in items)
        {
            activeIds.Add(item.Id);
            if (!_dynamicIcons.TryGetValue(item.Id, out var notifyIcon))
            {
                notifyIcon = new NotifyIcon();
                var capturedId = item.Id;
                notifyIcon.Click += (_, _) => IndicatorClicked?.Invoke(capturedId);
                notifyIcon.MouseMove += (_, _) => IndicatorHovered?.Invoke(capturedId);
                _dynamicIcons[item.Id] = notifyIcon;
            }

            string tooltip=$"{item.Label}: {item.ValueText}";
            if(tooltip.Length>63)tooltip=tooltip[..63];
            if(notifyIcon.Text!=tooltip)notifyIcon.Text=tooltip;
            string badge=item.ValueText.Replace("°C","").Replace("%","").Trim();
            string key=badge+"|"+item.HexColor+"|"+transparent+"|"+iconOnly;
            if(!_badgeKeys.TryGetValue(item.Id,out var prior)||prior!=key)
            {
                var oldIcon=notifyIcon.Icon;
                notifyIcon.Icon=CreateBadgeIcon(badge,item.HexColor,item.Id,transparent,iconOnly);
                _badgeKeys[item.Id]=key;
                oldIcon?.Dispose();
            }
            if(!notifyIcon.Visible)notifyIcon.Visible=true;
        }

        var toRemove = new List<IndicatorId>();
        foreach (var kv in _dynamicIcons)
        {
            if (!activeIds.Contains(kv.Key))
            {
                kv.Value.Visible = false;
                kv.Value.Icon?.Dispose();
                kv.Value.Dispose();
                toRemove.Add(kv.Key);
            }
        }
        foreach (var id in toRemove) { _dynamicIcons.Remove(id); _badgeKeys.Remove(id); }
    }

    /// <summary>El icono del propio programa; si no se puede leer, la insignia de siempre.</summary>
    private static Icon AppIcon()
    {
        try
        {
            if (Environment.ProcessPath is string exe && Icon.ExtractAssociatedIcon(exe) is Icon icon) return icon;
        }
        catch { }
        return CreateBadgeIcon("GM", "#EC4899");
    }

    private static Icon CreateBadgeIcon(string text, string hexColor, IndicatorId? id=null, bool transparent=false, bool iconOnly=false)
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);

        Color accent = ColorTranslator.FromHtml(hexColor);
        using var bgBrush = new SolidBrush(Color.FromArgb(230, 14, 15, 22));
        using var borderPen = new Pen(accent, 2f);
        if(!transparent) g.FillRoundedRectangle(bgBrush, 1, 1, 30, 30, 7);
        if(!transparent) g.DrawRoundedRectangle(borderPen, 1, 1, 29, 29, 7);

        string display = text.Length > 3 ? text[..3] : text;
        using var font = new Font("Segoe UI", display.Length >= 3 ? 9.5f : 11f, FontStyle.Bold);
        using var textBrush = new SolidBrush(Color.White);
        var size = g.MeasureString(display, font);
        if(id is IndicatorId indicator)
        {
            var glyph=PinkTara.GamingMonitor.Views.TaskbarStripWindow.BuildMinimalVectorIcon(indicator,iconOnly?29:19,System.Windows.Media.Brushes.White);
            var extent=iconOnly?29:19;
            glyph.Measure(new System.Windows.Size(extent,extent));
            glyph.Arrange(new System.Windows.Rect(0,0,extent,extent));
            var rendered=new System.Windows.Media.Imaging.RenderTargetBitmap(extent,extent,96,96,System.Windows.Media.PixelFormats.Pbgra32);
            rendered.Render(glyph);
            var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rendered));
            using var png=new System.IO.MemoryStream();
            encoder.Save(png);png.Position=0;
            using var iconImage=new Bitmap(png);
            g.DrawImageUnscaled(iconImage,(32-extent)/2,iconOnly?1:0);
            if(!iconOnly)
            {
                using var family=new Font("Segoe UI",8f,FontStyle.Bold,GraphicsUnit.Pixel);
                using var reading=new Font("Segoe UI",10.5f,FontStyle.Bold,GraphicsUnit.Pixel);
                using var center=new StringFormat{Alignment=StringAlignment.Center};
                var label=PinkTara.GamingMonitor.Views.TaskbarStripWindow.ShortIndicator(indicator);
                if(label==L.T("CASCOS"))label="AUD";
                g.DrawString(label,family,textBrush,new System.Drawing.PointF(16,14),center);
                g.DrawString(display,reading,textBrush,new System.Drawing.PointF(16,21),center);
            }
        }
        else g.DrawString(display,font,textBrush,(32-size.Width)/2f,(32-size.Height)/2f);

        IntPtr hIcon = bmp.GetHicon();
        try { using var borrowed=Icon.FromHandle(hIcon); return (Icon)borrowed.Clone(); }
        finally { if(hIcon!=IntPtr.Zero)DestroyIcon(hIcon); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _mainTray.Visible = false;
        _mainTray.Icon?.Dispose();
        _mainTray.Dispose();
        foreach (var icon in _dynamicIcons.Values)
        {
            icon.Visible = false;
            icon.Dispose();
        }
        _dynamicIcons.Clear();
    }
}

internal static class GraphicsExtensions
{
    public static void FillRoundedRectangle(this Graphics g, Brush brush, float x, float y, float w, float h, float r)
    {
        using var path = CreateRoundedRect(x, y, w, h, r);
        g.FillPath(brush, path);
    }

    public static void DrawRoundedRectangle(this Graphics g, Pen pen, float x, float y, float w, float h, float r)
    {
        using var path = CreateRoundedRect(x, y, w, h, r);
        g.DrawPath(pen, path);
    }

    private static GraphicsPath CreateRoundedRect(float x, float y, float w, float h, float r)
    {
        var path = new GraphicsPath();
        float d = r * 2;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
