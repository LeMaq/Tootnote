using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Tonnetz.App.Controls;

/// <summary>Line icon drawn from a 24×24 path, stroked with the inherited text colour.</summary>
public sealed class StrokeIcon : Control
{
    public static readonly StyledProperty<string?> KindProperty = AvaloniaProperty.Register<StrokeIcon, string?>(nameof(Kind));
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<StrokeIcon>();

    public string? Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    static StrokeIcon()
    {
        AffectsRender<StrokeIcon>(KindProperty, ForegroundProperty);
    }

    public StrokeIcon()
    {
        Width = 18;
        Height = 18;
    }

    private static readonly Dictionary<string, (string path, bool filled)> Paths = new()
    {
        ["play"] = ("M8 5.5 L8 18.5 L19 12 Z", true),
        ["plus"] = ("M12 5 L12 19 M5 12 L19 12", false),
        ["copy"] = ("M9 9 L20 9 L20 20 L9 20 Z M5 15 L5 6 Q5 4 7 4 L16 4", false),
        ["trash"] = ("M4 7 L20 7 M9 7 L9 4 L15 4 L15 7 M6.5 7 L7.5 20 L16.5 20 L17.5 7", false),
        ["left"] = ("M15 18 L9 12 L15 6", false),
        ["right"] = ("M9 18 L15 12 L9 6", false),
        ["replace"] = ("M5 8 L17 8 L14 5 M19 16 L7 16 L10 19", false),
        ["down"] = ("M6 9 L12 15 L18 9", false),
        ["close"] = ("M6 6 L18 18 M18 6 L6 18", false),
        ["up"] = ("M6 15 L12 9 L18 15", false),
        ["identify"] = ("M3 6 L21 6 L21 18 L3 18 Z M7.5 6 L7.5 13 M12 6 L12 18 M16.5 6 L16.5 13", false),
        ["speaker"] = ("M4 10 L8 10 L13 6 L13 18 L8 14 L4 14 Z M16.5 9 Q19 12 16.5 15", false),
        ["beats"] = ("M5 5 L5 19 M10 9 L10 19 M15 7 L15 19 M20 11 L20 19", false),
        ["check"] = ("M5 12.5 L9.5 17 L19 7.5", false),
        ["unfullscreen"] = ("M9 4 L9 9 L4 9 M15 4 L15 9 L20 9 M9 20 L9 15 L4 15 M15 20 L15 15 L20 15", false),
        ["minus"] = ("M5 12 L19 12", false),
        ["lyrics"] = ("M4 6.5 L14 6.5 M4 11.5 L12 11.5 M4 16.5 L9.5 16.5 M18 4.5 L18 15 M18 4.5 L21 6 M18 15 A2.3 2.3 0 1 1 15.7 17.3 A2.3 2.3 0 0 1 18 15", false),
        ["drum"] = ("M4 10 A8 3 0 0 1 20 10 A8 3 0 0 1 4 10 M4 10 L4 17 A8 3 0 0 0 20 17 L20 10 M8 12.5 L8 19.5 M16 12.5 L16 19.5 M7 3 L11 8 M17 3 L13 8", false),
        ["stage"] = ("M3 5 L14 5 L14 19 L3 19 Z M17 7 L21 7 L21 17 L17 17", false),
        ["stop"] = ("M6.5 6.5 L17.5 6.5 L17.5 17.5 L6.5 17.5 Z", true),
        ["sound"] = ("M4 9.5 L8 9.5 L13 5 L13 19 L8 14.5 L4 14.5 Z M16.5 9 A4 4 0 0 1 16.5 15 M19 6.5 A7.5 7.5 0 0 1 19 17.5", false),
        ["export"] = ("M12 4 L12 15 M7.5 10.5 L12 15 L16.5 10.5 M5 19.5 L19 19.5", false),
        ["tune"] = ("M6 4 L6 20 M12 4 L12 20 M18 4 L18 20 M3.5 9 L8.5 9 M9.5 15 L14.5 15 M15.5 7 L20.5 7", false),
        ["share"] = ("M12 3.5 L12 14.5 M7.5 8 L12 3.5 L16.5 8 M5.5 11.5 L5.5 20 L18.5 20 L18.5 11.5", false),
        ["paste"] = ("M9 3.5 L15 3.5 L15 6.5 L9 6.5 Z M7 5 L4.5 5 L4.5 20.5 L19.5 20.5 L19.5 5 L17 5 M8.5 12 L15.5 12 M8.5 16 L13.5 16", false),
        ["folder"] = ("M3.5 6.5 L9.5 6.5 L11.5 8.5 L20.5 8.5 L20.5 18.5 L3.5 18.5 Z", false),
        ["shape"] = ("M6 4 L18 4 M6 4 L6 20 M10 4 L10 20 M14 4 L14 20 M18 4 L18 20 M6 9 L18 9 M6 14.5 L18 14.5", false),
        ["neck"] = ("M3 7 L21 7 M3 12 L21 12 M3 17 L21 17 M8 4.5 L8 19.5 M15 4.5 L15 19.5", false),
        ["piano"] = ("M3 5 L21 5 L21 19 L3 19 Z M7.5 5 L7.5 13 M12 5 L12 19 M16.5 5 L16.5 13", false),
        ["key"] = ("M10 4 L9 20 M15.5 4 L14.5 20 M5.5 10 L19.5 8 M4.5 16 L18.5 14", false),
        ["theory"] = ("M5 6 L19 6 M5 11 L19 11 M5 16 L12 16 M15 16 L19 16 M15 20 L19 20", false),
        ["info"] = ("M12 3 A9 9 0 1 1 11.99 3 Z M12 11 L12 16.5 M12 7.6 L12 7.8", false),
        ["more"] = ("M4.4 12 A1.7 1.7 0 1 0 7.8 12 A1.7 1.7 0 1 0 4.4 12 Z M10.3 12 A1.7 1.7 0 1 0 13.7 12 A1.7 1.7 0 1 0 10.3 12 Z M16.2 12 A1.7 1.7 0 1 0 19.6 12 A1.7 1.7 0 1 0 16.2 12 Z", true),
    };

    public override void Render(DrawingContext ctx)
    {
        if (Kind is null || !Paths.TryGetValue(Kind, out var p)) return;
        var geo = Geometry.Parse(p.path);
        double s = Math.Min(Bounds.Width, Bounds.Height) / 24.0;
        using var _ = ctx.PushTransform(Matrix.CreateScale(s, s));
        var brush = Foreground ?? Brushes.White;
        if (p.filled) ctx.DrawGeometry(brush, null, geo);
        else ctx.DrawGeometry(null, new Pen(brush, 1.9 / Math.Max(0.5, s) * Math.Max(0.5, s), lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), geo);
    }
}
