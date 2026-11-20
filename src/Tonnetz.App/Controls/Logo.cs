using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Tonnetz.App.Theme;

namespace Tonnetz.App.Controls;

/// <summary>The Tonnetz mark: a triangle of the tone lattice (fifths and thirds).</summary>
public sealed class Logo : Control
{
    public Logo()
    {
        Width = 28;
        Height = 28;
    }

    public override void Render(DrawingContext ctx)
    {
        double s = Math.Min(Bounds.Width, Bounds.Height) / 28.0;
        using var _ = ctx.PushTransform(Matrix.CreateScale(s, s));
        var pen = new Pen(Palette.AccentBrush, 2, lineJoin: PenLineJoin.Round);
        var geo = Geometry.Parse("M4 22 L14 4 L24 22 Z M9 13 L19 13 M14 22 L9 13 M14 22 L19 13");
        ctx.DrawGeometry(null, pen, geo);
        ctx.DrawEllipse(Palette.AccentBrush, null, new Point(14, 4), 2.6, 2.6);
        ctx.DrawEllipse(Palette.Brush(Palette.Third), null, new Point(4, 22), 2.6, 2.6);
        ctx.DrawEllipse(Palette.Brush(Palette.Seventh), null, new Point(24, 22), 2.6, 2.6);
    }
}
