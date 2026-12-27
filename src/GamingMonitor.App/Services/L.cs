using System.Globalization;
using System.Windows.Markup;

namespace PinkTara.GamingMonitor.Services;

/// <summary>Textos en español e inglés. El español es el original; aquí se busca su traducción.</summary>
public static partial class L
{
    private static bool _en = Default != "es";
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo(Default == "es" ? "es-ES" : "en-GB");
    public static string Default => CultureInfo.InstalledUICulture.TwoLetterISOLanguageName is "es" or "ca" or "gl" or "eu" ? "es" : "en";
    public static void Use(string? language)
    {
        _en = (string.IsNullOrEmpty(language) ? Default : language) != "es";
        Culture = CultureInfo.GetCultureInfo(_en ? "en-GB" : "es-ES");
    }
    public static string T(string es) => _en && English.TryGetValue(es, out var t) ? t : es;
    public static string F(FormattableString s) => string.Format(CultureInfo.CurrentCulture, T(s.Format), s.GetArguments());
}

/// <summary>Para los textos escritos en XAML: Text="{loc:T Guardar}".</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension : MarkupExtension
{
    public TExtension() { }
    public TExtension(string text) => Text = text;
    [ConstructorArgument("text")] public string Text { get; set; } = "";
    public override object ProvideValue(IServiceProvider services) => L.T(Text);
}

public static partial class L
{
    public static (string Letter, DayOfWeek Day)[] Days => (_en ? "MTWTFSS" : "LMXJVSD")
        .Select((c, i) => (c.ToString(), (DayOfWeek)((i + 1) % 7))).ToArray();
}
