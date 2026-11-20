using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Tonnetz.App.Theme;
using Tonnetz.Theory;

namespace Tonnetz.App.Controls;

public sealed record StaffNote(Pitch Pitch, string Label);

/// <summary>
/// Grand staff (treble + bass) with key signature and a chord written as stacked whole notes.
/// Notes from middle C up go on the treble staff. Labels are placed in their own column and pushed apart
/// so they never overlap, even for clusters.
/// </summary>
public sealed class GrandStaff : Control
{
    public static readonly StyledProperty<IReadOnlyList<StaffNote>?> NotesProperty =
        AvaloniaProperty.Register<GrandStaff, IReadOnlyList<StaffNote>?>(nameof(Notes));
    public static readonly StyledProperty<int> KeyFifthsProperty = AvaloniaProperty.Register<GrandStaff, int>(nameof(KeyFifths));

    public IReadOnlyList<StaffNote>? Notes { get => GetValue(NotesProperty); set => SetValue(NotesProperty, value); }
    public int KeyFifths { get => GetValue(KeyFifthsProperty); set => SetValue(KeyFifthsProperty, value); }

    static GrandStaff()
    {
        AffectsRender<GrandStaff>(NotesProperty, KeyFifthsProperty);
        AffectsMeasure<GrandStaff>(MaxScaleProperty);
    }

    private const double DesignW = 330, DesignH = 236, S = 10;   // S = line spacing
    private const double TrebleBottom = 92, BassBottom = 184;    // y of E4 line and G2 line
    private const double Left = 8;

    public static readonly StyledProperty<double> MaxScaleProperty = AvaloniaProperty.Register<GrandStaff, double>(nameof(MaxScale), 1.0);
    /// <summary>How much larger than its design size the staff may grow when it has the room.</summary>
    public double MaxScale { get => GetValue(MaxScaleProperty); set => SetValue(MaxScaleProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        double s = MaxScale;
        if (!double.IsInfinity(availableSize.Width)) s = Math.Min(s, availableSize.Width / DesignW);
        if (!double.IsInfinity(availableSize.Height)) s = Math.Min(s, availableSize.Height / DesignH);
        return new Size(Math.Floor(DesignW * s), Math.Floor(DesignH * s));
    }

    private static int Step(Pitch p) => p.Octave * 7 + (int)p.Note.Letter;               // diatonic index
    private static double TrebleY(int step) => TrebleBottom - (step - (4 * 7 + 2)) * S / 2;  // E4 = bottom line
    private static double BassY(int step) => BassBottom - (step - (2 * 7 + 4)) * S / 2;      // G2 = bottom line

    // Key signature positions (treble steps / bass steps), in standard order.
    private static readonly (Letter l, int oct)[] SharpTreble = { (Letter.F, 5), (Letter.C, 5), (Letter.G, 5), (Letter.D, 5), (Letter.A, 4), (Letter.E, 5), (Letter.B, 4) };
    private static readonly (Letter l, int oct)[] FlatTreble = { (Letter.B, 4), (Letter.E, 5), (Letter.A, 4), (Letter.D, 5), (Letter.G, 4), (Letter.C, 5), (Letter.F, 4) };

    public override void Render(DrawingContext ctx)
    {
        if (Bounds.Width <= 0) return;
        double s = Math.Min(Bounds.Width / DesignW, Bounds.Height / DesignH);
        using var _ = ctx.PushTransform(Matrix.CreateScale(s, s));

        var line = new Pen(Palette.GridBrush, 1);
        double right = DesignW - 6;
        for (int k = 0; k < 5; k++)
        {
            ctx.DrawLine(line, new Point(Left, TrebleBottom - k * S), new Point(right, TrebleBottom - k * S));
            ctx.DrawLine(line, new Point(Left, BassBottom - k * S), new Point(right, BassBottom - k * S));
        }
        ctx.DrawLine(new Pen(Palette.GridBrush, 1.5), new Point(Left, TrebleBottom - 4 * S), new Point(Left, BassBottom));

        // Clefs (Noto Music). The G clef curls around G4, the F clef's dots straddle F3.
        var g = Palette.Format("𝄞", Palette.Music, 44, Palette.TextBrush);
        ctx.DrawText(g, new Point(Left + 4, TrebleY(4 * 7 + 4) - g.Height * 0.62));
        var f = Palette.Format("𝄢", Palette.Music, 40, Palette.TextBrush);
        ctx.DrawText(f, new Point(Left + 6, BassY(3 * 7 + 3) - f.Height * 0.36));

        // Key signature
        int fifths = Math.Clamp(KeyFifths, -7, 7);
        double x = 54;
        for (int i = 0; i < Math.Abs(fifths); i++)
        {
            var (l, o) = fifths > 0 ? SharpTreble[i] : FlatTreble[i];
            string glyph = fifths > 0 ? "♯" : "♭";
            int ts = o * 7 + (int)l;
            DrawAccidental(ctx, glyph, x, TrebleY(ts));
            DrawAccidental(ctx, glyph, x, BassY(ts - 14));   // same pattern two octaves lower
            x += 9;
        }
        double noteX = Math.Max(110, x + 34);

        var notes = Notes ?? Array.Empty<StaffNote>();
        var sig = new KeySignature(fifths);
        var labels = new List<(double y, string text, Color color)>();
        foreach (var group in notes.GroupBy(n => n.Pitch.Midi >= 60))
        {
            bool treble = group.Key;
            var sorted = group.OrderBy(n => Step(n.Pitch)).ToList();
            int? prevStep = null;
            bool shifted = false;
            int accIndex = 0;
            foreach (var n in sorted)
            {
                int step = Step(n.Pitch);
                double y = treble ? TrebleY(step) : BassY(step);
                // a second above the previous note is written to the right of the stem side
                shifted = prevStep is { } ps && step - ps == 1 && !shifted;
                double nx = noteX + (shifted ? 13 : 0);
                prevStep = step;

                DrawLedgers(ctx, step, treble, nx);
                var color = Palette.DegreeColor(n.Label);
                var head = new EllipseGeometry(new Rect(nx - 6.6, y - 4.6, 13.2, 9.2));
                using (ctx.PushTransform(Matrix.CreateTranslation(-nx, -y) * Matrix.CreateRotation(-0.31) * Matrix.CreateTranslation(nx, y)))
                    ctx.DrawGeometry(Palette.Brush(color), null, head);   // note heads are tilted ~18°

                int expected = sig.AccidentalFor(n.Pitch.Note.Letter);
                if (n.Pitch.Note.Accidental != expected)
                {
                    string glyph = n.Pitch.Note.Accidental switch { 0 => "♮", 1 => "♯", -1 => "♭", 2 => "𝄪", -2 => "𝄫", _ => "" };
                    DrawAccidental(ctx, glyph, noteX - 18 - (accIndex++ % 2) * 11, y);
                }
                labels.Add((y, $"{n.Pitch.Name} · {n.Label}", color));
            }
        }

        // Label column with collision avoidance (min 13 units apart), kept inside the box.
        double lx = noteX + 32;
        var ordered = labels.OrderBy(l => l.y).ToList();
        var ys = ordered.Select(l => l.y).ToArray();
        for (int i = 1; i < ys.Length; i++) ys[i] = Math.Max(ys[i], ys[i - 1] + 13);
        double overflow = ys.Length > 0 ? ys[^1] - (DesignH - 10) : 0;
        if (overflow > 0) for (int i = 0; i < ys.Length; i++) ys[i] -= overflow;
        for (int i = 0; i < ordered.Count; i++)
        {
            var ft = Palette.Format(ordered[i].text, Palette.Body, 11, Palette.Brush(ordered[i].color), FontWeight.SemiBold);
            ctx.DrawText(ft, new Point(lx, ys[i] - ft.Height / 2));
        }
    }

    private static void DrawAccidental(DrawingContext ctx, string glyph, double x, double y)
    {
        var ft = Palette.Format(glyph, Palette.Music, 15, Palette.TextBrush);
        ctx.DrawText(ft, new Point(x - ft.Width / 2, y - ft.Height * 0.62));
    }

    private static void DrawLedgers(DrawingContext ctx, int step, bool treble, double nx)
    {
        var pen = new Pen(Palette.GridBrush, 1);
        int bottom = treble ? 4 * 7 + 2 : 2 * 7 + 4, top = bottom + 8;
        Func<int, double> y = treble ? TrebleY : BassY;
        for (int s = bottom - 2; s >= step; s -= 2) ctx.DrawLine(pen, new Point(nx - 11, y(s)), new Point(nx + 11, y(s)));
        for (int s = top + 2; s <= step; s += 2) ctx.DrawLine(pen, new Point(nx - 11, y(s)), new Point(nx + 11, y(s)));
    }
}
