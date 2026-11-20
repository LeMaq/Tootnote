using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Tonnetz.Theory;

namespace Tonnetz.App.Theme;

/// <summary>
/// The app's colours and fonts. Each chord degree keeps one colour everywhere (root amber, 3rd blue, 5th grey,
/// 7th violet, tensions coral). Every coloured mark also prints its degree, so colour is never the only cue.
/// </summary>
public static class Palette
{
    public static readonly Color Bg = Color.Parse("#0E1014");
    public static readonly Color Panel = Color.Parse("#161A21");
    public static readonly Color Panel2 = Color.Parse("#1D222B");
    public static readonly Color Line = Color.Parse("#2A303B");
    public static readonly Color Line2 = Color.Parse("#353C49");
    public static readonly Color Text = Color.Parse("#ECEEF2");
    public static readonly Color Muted = Color.Parse("#A3ABB9");
    public static readonly Color Faint = Color.Parse("#8891A0");
    public static readonly Color Accent = Color.Parse("#F4B740");
    public static readonly Color Ink = Color.Parse("#12141A");
    public static readonly Color Grid = Color.Parse("#4A5262");

    public static readonly Color Root = Color.Parse("#F4B740");
    public static readonly Color Third = Color.Parse("#6CB8FF");
    public static readonly Color Fifth = Color.Parse("#D5DAE3");
    public static readonly Color Seventh = Color.Parse("#B69CFF");
    public static readonly Color Tension = Color.Parse("#FF8F6B");
    public static readonly Color Other = Color.Parse("#8891A0");

    public static readonly Color TonicColor = Color.Parse("#4FD1C5");
    public static readonly Color PredominantColor = Color.Parse("#E6C35C");
    public static readonly Color DominantColor = Color.Parse("#FF7A6B");

    public static IBrush Brush(Color c) => new ImmutableSolidColorBrush(c);

    public static readonly IBrush TextBrush = Brush(Text), MutedBrush = Brush(Muted), FaintBrush = Brush(Faint),
        InkBrush = Brush(Ink), PanelBrush = Brush(Panel), Panel2Brush = Brush(Panel2), AccentBrush = Brush(Accent),
        GridBrush = Brush(Grid), LineBrush = Brush(Line), Line2Brush = Brush(Line2), BgBrush = Brush(Bg),
        TonicBrush = Brush(TonicColor), TensionBrush = Brush(Tension), TopBarBrush = Brush(Color.Parse("#11141A")),
        FooterBrush = Brush(Color.Parse("#12151B")), ScrimBrush = Brush(Color.Parse("#C00A0C10"));

    public const string FontRoot = "avares://Tonnetz.App/Assets/Fonts#";
    public static readonly FontFamily Head = new($"{FontRoot}Space Grotesk, {FontRoot}Noto Music");
    public static readonly FontFamily Mono = new($"{FontRoot}JetBrains Mono, {FontRoot}Noto Music");
    public static readonly FontFamily Body = new($"avares://Avalonia.Fonts.Inter/Assets#Inter, {FontRoot}Noto Music");
    public static readonly FontFamily Music = new($"{FontRoot}Noto Music");

    /// <summary>Colour for a chord-degree label ("1", "♭3", "♯11", "7" …). Anything else (a slash bass note) is grey.</summary>
    public static Color DegreeColor(string? label)
    {
        if (string.IsNullOrEmpty(label)) return Other;
        var l = label.Replace("♭", "").Replace("♯", "").Replace("𝄫", "");
        return l switch
        {
            "1" => Root,
            "3" or "2" or "4" => Third,
            "5" => Fifth,
            "7" or "6" => Seventh,
            "9" or "11" or "13" => Tension,
            _ => Other
        };
    }

    public static IBrush DegreeBrush(string? label) => Brush(DegreeColor(label));

    public static Color FunctionColor(HarmonicFunction f) => f switch
    {
        HarmonicFunction.Tonic => TonicColor,
        HarmonicFunction.Predominant => PredominantColor,
        HarmonicFunction.Dominant => DominantColor,
        _ => Faint
    };

    public static string FunctionShort(HarmonicFunction f) => f switch
    {
        HarmonicFunction.Tonic => "T", HarmonicFunction.Predominant => "PD", HarmonicFunction.Dominant => "D", _ => "—"
    };

    public static string FunctionName(HarmonicFunction f) => f switch
    {
        HarmonicFunction.Tonic => "Tonic", HarmonicFunction.Predominant => "Predominant",
        HarmonicFunction.Dominant => "Dominant", _ => "Chromatic"
    };

    /// <summary>Text for custom-drawn controls.</summary>
    public static FormattedText Format(string text, FontFamily family, double size, IBrush brush, FontWeight weight = FontWeight.Normal)
        => new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(family, FontStyle.Normal, weight), size, brush);

    public static void DrawCentered(DrawingContext ctx, string text, Point center, FontFamily family, double size, IBrush brush,
        FontWeight weight = FontWeight.Normal)
    {
        var ft = Format(text, family, size, brush, weight);
        ctx.DrawText(ft, new Point(center.X - ft.Width / 2, center.Y - ft.Height / 2));
    }
}
