using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Tonnetz.App.Controls;

public enum TootMood { Idle, Point, Cheer, Puzzled, Listen }
public enum TootColor { Yellow, Red, Blue }

/// <summary>
/// Toot, the mascot (Rafa's design), always drawn in profile: one teardrop whose back rises out of the round butt into
/// a point (a note's stem, an upside-down comma), the prism on that point, defining strokes on the butt, two small arms,
/// and white sphere eyes that look where his mood points. Rafa's sketches and renders are the reference.
/// </summary>
public sealed class TootView : Control
{
    public static readonly StyledProperty<TootMood> MoodProperty = AvaloniaProperty.Register<TootView, TootMood>(nameof(Mood));
    public static readonly StyledProperty<TootColor> ColorProperty = AvaloniaProperty.Register<TootView, TootColor>(nameof(Color));

    public TootMood Mood { get => GetValue(MoodProperty); set => SetValue(MoodProperty, value); }
    public TootColor Color { get => GetValue(ColorProperty); set => SetValue(ColorProperty, value); }

    static TootView() => AffectsRender<TootView>(MoodProperty, ColorProperty);

    protected override Size MeasureOverride(Size available)
    {
        double w = double.IsInfinity(available.Width) ? 100 : available.Width;
        double h = double.IsInfinity(available.Height) ? 120 : available.Height;
        double s = Math.Min(w / 100, h / 120);
        if (double.IsNaN(s) || s <= 0) s = 1;
        return new Size(100 * s, 120 * s);
    }

    private static (Color main, Color dark, Color gem) Colors(TootColor c) => c switch
    {
        TootColor.Red => (Avalonia.Media.Color.Parse("#E5304A"), Avalonia.Media.Color.Parse("#A8102E"), Avalonia.Media.Color.Parse("#D63DD0")),
        TootColor.Blue => (Avalonia.Media.Color.Parse("#4250E0"), Avalonia.Media.Color.Parse("#1B2390"), Avalonia.Media.Color.Parse("#5B4BF0")),
        _ => (Avalonia.Media.Color.Parse("#F4B740"), Avalonia.Media.Color.Parse("#C9841A"), Avalonia.Media.Color.Parse("#F6E3C0")),
    };

    // Side view, facing right, as in Rafa's renders: one continuous teardrop. The back rises straight out of the round
    // butt and keeps going up to a point (the note's stem, the comma's tail); the front comes down from that point in a
    // hollow curve onto the round head and belly. The prism sits on the point. Two strokes define the butt; two small
    // arms (no legs); the eyes are white spheres that look where the mood says.
    private const double Cx = 55, Cy = 76, R = 30;
    private static readonly Point Tip = new(21, 17);

    private static Point OnBody(double degrees, double r = R) =>
        new(Cx + r * Math.Cos(degrees * Math.PI / 180), Cy + r * Math.Sin(degrees * Math.PI / 180));

    /// <summary>Where Toot looks: forward, at what he points at, up at a question, up while listening.</summary>
    private static Vector Gaze(TootMood mood) => mood switch
    {
        TootMood.Point => new Vector(1, 0.25),
        TootMood.Puzzled => new Vector(0.45, -0.9),
        TootMood.Listen => new Vector(0.3, -0.7),
        _ => new Vector(1, -0.1),
    };

    public override void Render(DrawingContext ctx)
    {
        double s = Math.Min(Bounds.Width / 100, Bounds.Height / 120);
        if (s <= 0) return;
        double ox = (Bounds.Width - 100 * s) / 2, oy = (Bounds.Height - 120 * s) / 2;
        using var _ = ctx.PushTransform(Matrix.CreateScale(s, s) * Matrix.CreateTranslation(ox, oy));
        var (main, dark, gem) = Colors(Color);
        var mood = Mood;
        var darkBrush = new SolidColorBrush(dark);
        var mainBrush = new SolidColorBrush(main);

        void Arm(Point at, double angle, IBrush fill)
        {
            using (ctx.PushTransform(Matrix.CreateRotation(angle * Math.PI / 180) * Matrix.CreateTranslation(at.X, at.Y)))
                ctx.DrawEllipse(fill, null, new Point(0, 5), 3.4, 6.4);
        }
        // the far arm, behind the body
        Arm(new Point(36, 90), mood == TootMood.Cheer ? 155 : 30, darkBrush);

        // the body: one outline, tip → back → butt → belly → face → head → hollow front → tip
        var body = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(26, 20, RelativeUnit.Absolute),
            EndPoint = new RelativePoint(72, 108, RelativeUnit.Absolute),
            GradientStops = { new GradientStop(Lighten(main, 0.32), 0), new GradientStop(main, 0.45), new GradientStop(dark, 1) },
        };
        var back = OnBody(180);                      // where the straight back meets the round butt (tangent is vertical)
        var head = OnBody(262);                      // where the hollow front leaves the head
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(Tip, true);
            c.CubicBezierTo(new Point(19, 38), new Point(back.X, 56), back);
            c.ArcTo(head, new Size(R, R), 0, true, SweepDirection.CounterClockwise);
            c.CubicBezierTo(new Point(42, 42), new Point(31, 30), Tip);
            c.EndFigure(true);
        }
        ctx.DrawGeometry(body, null, g);

        // the defining strokes on the butt
        var trace = new Pen(new SolidColorBrush(Avalonia.Media.Color.FromArgb(150, dark.R, dark.G, dark.B)), 2.2) { LineCap = PenLineCap.Round };
        void Trace(double from, double to, double r)
        {
            var arc = new StreamGeometry();
            using (var c = arc.Open())
            {
                c.BeginFigure(OnBody(from, r), false);
                c.ArcTo(OnBody(to, r), new Size(r, r), 0, false, SweepDirection.Clockwise);
            }
            ctx.DrawGeometry(null, trace, arc);
        }
        Trace(100, 136, R - 4.5);
        Trace(146, 170, R - 4.5);

        // gloss on the upper back and on the head
        var gloss = new SolidColorBrush(Avalonia.Media.Color.FromArgb(70, 255, 255, 255));
        ctx.DrawEllipse(gloss, null, new Point(28, 42), 2.6, 9);
        ctx.DrawEllipse(gloss, null, new Point(62, 56), 7, 4.5);

        // the near arm
        double nearArm = mood switch { TootMood.Cheer => -150, TootMood.Point => -100, TootMood.Puzzled => -160, _ => -25 };
        Arm(mood == TootMood.Cheer ? new Point(77, 80) : new Point(74, 90), nearArm, mainBrush);

        // the prism on the point, pointing the way the back rises
        var dir = Tip - new Point(26, 42);
        double len = Math.Sqrt(dir.X * dir.X + dir.Y * dir.Y);
        var u = new Vector(dir.X / len, dir.Y / len);
        var n = new Vector(-u.Y, u.X);
        var gc = Tip + u * 5.5;
        var gemGeo = new StreamGeometry();
        using (var c = gemGeo.Open())
        {
            c.BeginFigure(gc + u * 8, true);
            c.LineTo(gc + n * 4.6);
            c.LineTo(gc - u * 6);
            c.LineTo(gc - n * 4.6);
            c.EndFigure(true);
        }
        ctx.DrawGeometry(new SolidColorBrush(gem), new Pen(new SolidColorBrush(Avalonia.Media.Color.FromArgb(170, 255, 255, 255)), 0.8), gemGeo);
        ctx.DrawLine(new Pen(new SolidColorBrush(Avalonia.Media.Color.FromArgb(120, 255, 255, 255)), 0.7), gc + u * 8, gc - u * 6);

        // eyes: white spheres (shaded, with a highlight) standing out of the face; the far one peeks past the front
        if (mood == TootMood.Cheer)
        {
            var pen = new Pen(Brushes.White, 3) { LineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            ctx.DrawLine(pen, new Point(63, 72), new Point(68, 65)); ctx.DrawLine(pen, new Point(68, 65), new Point(73, 72));
            ctx.DrawLine(pen, new Point(77, 68), new Point(80.5, 63)); ctx.DrawLine(pen, new Point(80.5, 63), new Point(84, 68));
        }
        else
        {
            var gz = Gaze(mood);
            var look = new Vector(gz.X * 1.8, gz.Y * 1.8);
            Sphere(ctx, new Point(82, 65) + look * 0.7, 6.6, dark);
            Sphere(ctx, new Point(68, 68) + look, 10, dark);
        }

        if (mood == TootMood.Cheer) Confetti(ctx, gc);
        if (mood == TootMood.Listen)
        {
            var wave = new Pen(mainBrush, 2) { LineCap = PenLineCap.Round };
            for (int i = 0; i < 3; i++)
            {
                double r = 6 + i * 6;
                var arc = new StreamGeometry();
                using (var c = arc.Open())
                {
                    c.BeginFigure(new Point(90 + r * 0.45, 54 - r * 0.6), false);
                    c.ArcTo(new Point(90 + r * 0.45, 54 + r * 0.6), new Size(r, r), 0, false, SweepDirection.Clockwise);
                }
                ctx.DrawGeometry(null, wave, arc);
            }
        }
        if (mood == TootMood.Puzzled)
            ctx.DrawText(new FormattedText("?", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(Tonnetz.App.Theme.Palette.Head, FontStyle.Normal, FontWeight.Bold), 22, mainBrush), new Point(82, 22));
    }

    /// <summary>A white sphere: soft shadow under it, shading toward the lower edge, a bright highlight upper left.</summary>
    private static void Sphere(DrawingContext ctx, Point c, double r, Color body)
    {
        ctx.DrawEllipse(new SolidColorBrush(Avalonia.Media.Color.FromArgb(70, body.R, body.G, body.B)), null, c + new Vector(0.6, 1.4), r, r);
        var shade = new RadialGradientBrush
        {
            Center = new RelativePoint(0.38, 0.32, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.38, 0.32, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.75, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(0.75, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Avalonia.Media.Color.Parse("#FFFFFF"), 0),
                new GradientStop(Avalonia.Media.Color.Parse("#F4F5F8"), 0.55),
                new GradientStop(Avalonia.Media.Color.Parse("#C9CDD6"), 1),
            },
        };
        ctx.DrawEllipse(shade, null, c, r, r);
        ctx.DrawEllipse(Brushes.White, null, c + new Vector(-r * 0.35, -r * 0.38), r * 0.22, r * 0.22);
    }

    private static void Confetti(DrawingContext ctx, Point from)
    {
        var colors = new[] { "#FF4FD8", "#4FE3FF", "#FFE14F", "#7CFF6B", "#FF8A3D" };
        var rnd = new Random(7);
        for (int i = 0; i < 18; i++)
        {
            double a = rnd.NextDouble() * Math.PI * 2, r = 10 + rnd.NextDouble() * 22;
            var p = new Point(from.X + Math.Cos(a) * r, from.Y + Math.Sin(a) * r * 0.75);
            var brush = new SolidColorBrush(Avalonia.Media.Color.Parse(colors[i % colors.Length]));
            ctx.DrawEllipse(brush, null, p, 1.8, 1.8);
            ctx.DrawLine(new Pen(brush, 1.2), p + new Vector(1.6, 0), p + new Vector(1.6, -5));
        }
    }

    private static Color Lighten(Color c, double k) => Avalonia.Media.Color.FromRgb(
        (byte)(c.R + (255 - c.R) * k), (byte)(c.G + (255 - c.G) * k), (byte)(c.B + (255 - c.B) * k));
}
