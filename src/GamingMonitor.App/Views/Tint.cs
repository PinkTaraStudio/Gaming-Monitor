using System.Windows.Media;
using PinkTara.GamingMonitor.Models;
using Brush=System.Windows.Media.Brush;
using Color=System.Windows.Media.Color;
using ColorConverter=System.Windows.Media.ColorConverter;
using Point=System.Windows.Point;

namespace PinkTara.GamingMonitor.Views;

/// <summary>Colores compartidos por todas las ventanas: multicolor pastel o los del perfil.</summary>
internal static class Tint
{
    public static readonly string[] Pastel={"#F9A8D4","#C4B5FD","#93C5FD","#86EFAC","#FDE68A","#FDBA9A","#7DD3FC","#F0ABFC"};
    public static bool Multi { get; private set; }
    public static readonly Brush Rainbow=MakeRainbow();

    private static Brush MakeRainbow()
    {
        var b=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0)};
        foreach(var (hex,at) in new[]{("#F9A8D4",0.0),("#C4B5FD",.28),("#93C5FD",.52),("#86EFAC",.76),("#FDE68A",1.0)})
            b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(hex),at));
        b.Freeze();return b;
    }
    public static Brush Of(string hex){var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();return b;}
    public static Color Accent => Multi?Color.FromRgb(0xC4,0xB5,0xFD):Color.FromRgb(236,72,153);

    public static void Apply(ThemeProfile theme)
    {
        Multi=theme.Multicolor;
        var r=System.Windows.Application.Current?.Resources;if(r is null)return;
        r["ActBrush"]=Multi?Rainbow:Of("#EC4899");
        r["ActInk"]=Of(Multi?"#111111":"#FFFFFF");
        r["ActSoft"]=Of(Multi?"#2A2733":"#4C2240");
        r["ActChip"]=Of(Multi?"#141414":"#1B101A");
        r["ActChipEdge"]=Of(Multi?"#333333":"#804A2854");
        r["SheetBrush"]=Of(Multi?"#141414":"#161822");
    }
}
