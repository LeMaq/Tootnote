using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Tonnetz.App.Theme;
using Tonnetz.Theory;

namespace Tonnetz.App.Controls;

public enum DiagramLabels { Degrees, Notes, Fingers }

/// <summary>
/// Vertical chord box (strings low → high, left → right) drawn from a <see cref="FrettedVoicing"/>.
/// It is laid out in fixed design units and scaled uniformly to the space it gets, so it never draws outside its box.
/// </summary>
public sealed class ChordDiagram : Control
{
    public static readonly StyledProperty<FrettedVoicing?> VoicingProperty =
        AvaloniaProperty.Register<ChordDiagram, FrettedVoicing?>(nameof(Voicing));
    public static readonly StyledProperty<DiagramLabels> LabelsProperty =
        AvaloniaProperty.Register<ChordDiagram, DiagramLabels>(nameof(Labels));
    public static readonly StyledProperty<bool> CompactProperty =
        AvaloniaProperty.Register<ChordDiagram, bool>(nameof(Compact));
    public static readonly StyledProperty<bool> ShowFooterProperty =
        AvaloniaProperty.Register<ChordDiagram, bool>(nameof(ShowFooter));
    /// <summary>Largest scale factor relative to the design size (1 = design size).</summary>
    public static readonly StyledProperty<double> MaxScaleProperty =
        AvaloniaProperty.Register<ChordDiagram, double>(nameof(MaxScale), 1.0);

    public FrettedVoicing? Voicing { get => GetValue(VoicingProperty); set => SetValue(VoicingProperty, value); }
    public DiagramLabels Labels { get => GetValue(LabelsProperty); set => SetValue(LabelsProperty, value); }
    public bool Compact { get => GetValue(CompactProperty); set => SetValue(CompactProperty, value); }
    public bool ShowFooter { get => GetValue(ShowFooterProperty); set => SetValue(ShowFooterProperty, value); }
    public double MaxScale { get => GetValue(MaxScaleProperty); set => SetValue(MaxScaleProperty, value); }

    static ChordDiagram()
    {
        AffectsRender<ChordDiagram>(VoicingProperty, LabelsProperty, CompactProperty, ShowFooterProperty);
        AffectsMeasure<ChordDiagram>(VoicingProperty, CompactProperty, ShowFooterProperty, MaxScaleProperty);
    }

    private readonly record struct Geo(int N, int Rows, int First, double PadL, double Top, double Fh, double Sp,
        double R, double W, double H, double Font);

    private Geo Layout()
    {
        var v = Voicing;
        int n = v?.Frets.Count ?? 6;
        int first = v is null ? 1 : v.BaseFret;
        int max = v?.MaxFret ?? 0;
        int rows = Math.Max(4, max - first + 1);
        if (Compact)
        {
            double padL = 30, padR = 8, top = 18, fh = 21, sp = n > 4 ? 14 : 18, r = 6.5;
            return new Geo(n, rows, first, padL, top, fh, sp, r, padL + padR + (n - 1) * sp, top + rows * fh + 5, 0);
        }
        else
        {
            double padL = 50, padR = 22, top = 44, fh = 54, sp = 46, r = 16;
            double footer = ShowFooter ? 60 : 12;
            return new Geo(n, rows, first, padL, top, fh, sp, r, padL + padR + (n - 1) * sp, top + rows * fh + footer, 14);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var g = Layout();
        double s = MaxScale;
        if (!double.IsInfinity(availableSize.Width)) s = Math.Min(s, availableSize.Width / g.W);
        if (!double.IsInfinity(availableSize.Height)) s = Math.Min(s, availableSize.Height / g.H);
        s = Math.Max(0, s);
        return new Size(Math.Floor(g.W * s), Math.Floor(g.H * s));
    }

    public override void Render(DrawingContext ctx)
    {
        var g = Layout();
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        double s = Math.Min(Bounds.Width / g.W, Bounds.Height / g.H);
        double ox = (Bounds.Width - g.W * s) / 2, oy = (Bounds.Height - g.H * s) / 2;
        using var _ = ctx.PushTransform(Matrix.CreateScale(s, s) * Matrix.CreateTranslation(ox, oy));

        var v = Voicing;
        int n = g.N;
        double X(int i) => g.PadL + i * g.Sp;
        double bottom = g.Top + g.Rows * g.Fh;
        var gridPen = new Pen(Palette.Line2Brush, Compact ? 1 : 1.5);
        var stringPen = new Pen(Palette.GridBrush, Compact ? 1 : 1.4);

        for (int k = 0; k <= g.Rows; k++)
            ctx.DrawLine(gridPen, new Point(X(0), g.Top + k * g.Fh), new Point(X(n - 1), g.Top + k * g.Fh));
        for (int i = 0; i < n; i++)
            ctx.DrawLine(stringPen, new Point(X(i), g.Top), new Point(X(i), bottom));

        if (g.First == 1)
        {
            double nut = Compact ? 3 : 6;
            ctx.DrawRectangle(Palette.Brush(Palette.Fifth), null, new Rect(X(0) - 1, g.Top - nut, X(n - 1) - X(0) + 2, nut), 1, 1);
        }
        else
        {
            var ft = Palette.Format($"{g.First}fr", Palette.Mono, Compact ? 8.5 : 14, Palette.MutedBrush);
            double right = X(0) - g.R - (Compact ? 2 : 4);   // clear of a dot on the first string
            ctx.DrawText(ft, new Point(Math.Max(0, right - ft.Width), g.Top + g.Fh / 2 - ft.Height / 2));
        }
        if (v is null) return;

        double my = g.Top - (Compact ? 8 : 18);
        double mr = Compact ? 3.4 : 7;
        for (int i = 0; i < n; i++)
        {
            var f = v.Frets[i];
            if (f is null)
            {
                var pen = new Pen(Palette.FaintBrush, Compact ? 1.4 : 2, lineCap: PenLineCap.Round);
                ctx.DrawLine(pen, new Point(X(i) - mr, my - mr), new Point(X(i) + mr, my + mr));
                ctx.DrawLine(pen, new Point(X(i) + mr, my - mr), new Point(X(i) - mr, my + mr));
            }
            else if (f == 0)
            {
                ctx.DrawEllipse(null, new Pen(Palette.DegreeBrush(v.Labels[i]), Compact ? 1.5 : 2.2), new Point(X(i), my), mr, mr);
            }
        }

        if (v.Barre is { } b)
        {
            double y = g.Top + (b.Fret - g.First + 0.5) * g.Fh;
            var rect = new Rect(X(b.FromStringIndex) - g.R, y - g.R * 0.82, X(b.ToStringIndex) - X(b.FromStringIndex) + 2 * g.R, g.R * 1.64);
            ctx.DrawRectangle(Palette.Brush(Color.Parse("#3B4352")), null, rect, g.R * 0.82, g.R * 0.82);
        }

        for (int i = 0; i < n; i++)
        {
            if (v.Frets[i] is not { } f || f == 0) continue;
            var c = new Point(X(i), g.Top + (f - g.First + 0.5) * g.Fh);
            ctx.DrawEllipse(Palette.DegreeBrush(v.Labels[i]), null, c, g.R, g.R);
            if (Compact) continue;
            string text = Labels switch
            {
                DiagramLabels.Fingers => v.Fingers[i]?.ToString() ?? "",
                DiagramLabels.Notes => v.Pitches[i]?.Note.Name ?? "",
                _ => v.Labels[i] ?? ""
            };
            double size = text.Length >= 3 ? g.Font - 3 : g.Font;
            Palette.DrawCentered(ctx, text, c, Palette.Head, size, Palette.InkBrush, FontWeight.Bold);
        }

        if (!Compact && ShowFooter)
        {
            double y1 = bottom + 22, y2 = y1 + 22;
            Palette.DrawCentered(ctx, "finger", new Point(X(0) - 32, y1), Palette.Body, 11, Palette.FaintBrush);
            Palette.DrawCentered(ctx, "note", new Point(X(0) - 32, y2), Palette.Body, 11, Palette.FaintBrush);
            for (int i = 0; i < n; i++)
            {
                var fg = v.Fingers[i];
                string ftxt = fg is null ? "" : fg == 0 ? "–" : fg.ToString()!;
                Palette.DrawCentered(ctx, ftxt, new Point(X(i), y1), Palette.Mono, 12, Palette.FaintBrush);
                if (v.Pitches[i] is { } p)
                    Palette.DrawCentered(ctx, p.Name, new Point(X(i), y2), Palette.Body, 12, Palette.TextBrush, FontWeight.SemiBold);
            }
        }
    }
}
