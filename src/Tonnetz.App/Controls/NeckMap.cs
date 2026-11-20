using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Tonnetz.App.Theme;
using Tonnetz.Theory;

namespace Tonnetz.App.Controls;

public enum NeckMarkKind { ChordTone, ScaleTone, Characteristic }

public sealed record NeckMark(int StringIndex, int Fret, string Label, NeckMarkKind Kind);

/// <summary>Horizontal fretboard (thinnest string on top, like tab) showing chord tones and scale tones.</summary>
public sealed class NeckMap : Control
{
    public static readonly StyledProperty<Tuning?> TuningProperty = AvaloniaProperty.Register<NeckMap, Tuning?>(nameof(Tuning));
    public static readonly StyledProperty<IReadOnlyList<NeckMark>?> MarksProperty =
        AvaloniaProperty.Register<NeckMap, IReadOnlyList<NeckMark>?>(nameof(Marks));
    public static readonly StyledProperty<int> FretsProperty = AvaloniaProperty.Register<NeckMap, int>(nameof(Frets), 12);

    public Tuning? Tuning { get => GetValue(TuningProperty); set => SetValue(TuningProperty, value); }
    public IReadOnlyList<NeckMark>? Marks { get => GetValue(MarksProperty); set => SetValue(MarksProperty, value); }
    public int Frets { get => GetValue(FretsProperty); set => SetValue(FretsProperty, value); }

    public static readonly StyledProperty<ICommand?> NoteCommandProperty = AvaloniaProperty.Register<NeckMap, ICommand?>(nameof(NoteCommand));
    /// <summary>Executed with the MIDI note of the string + fret that was tapped (open string left of the nut).</summary>
    public ICommand? NoteCommand { get => GetValue(NoteCommandProperty); set => SetValue(NoteCommandProperty, value); }

    // geometry of the last render, for hit testing
    private double _top = Top, _gap = StringGap, _fw;

    static NeckMap()
    {
        AffectsRender<NeckMap>(TuningProperty, MarksProperty, FretsProperty);
        AffectsMeasure<NeckMap>(TuningProperty, FretsProperty);
    }

    private const double StringGap = 24, Top = 14, Bottom = 24, LeftPad = 50, RightPad = 10, DotR = 9.5;

    protected override Size MeasureOverride(Size availableSize)
    {
        int n = Tuning?.StringCount ?? 6;
        double w = double.IsInfinity(availableSize.Width) ? 600 : availableSize.Width;
        double h = Top + (n - 1) * StringGap + Bottom;
        return new Size(Math.Floor(w), Math.Floor(h));
    }

    public override void Render(DrawingContext ctx)
    {
        var tuning = Tuning;
        if (tuning is null || Bounds.Width < 80) return;
        int n = tuning.StringCount, frets = Frets;
        double fw = (Bounds.Width - LeftPad - RightPad) / frets;
        // given more height than it needs, the neck spreads its strings (up to 1.5×) and centres itself
        double natural = Top + (n - 1) * StringGap + Bottom;
        double gap = Bounds.Height > natural ? Math.Min(StringGap * 1.5, (Bounds.Height - Top - Bottom) / (n - 1)) : StringGap;
        double top = Top + Math.Max(0, (Bounds.Height - (Top + (n - 1) * gap + Bottom)) / 2);
        (_top, _gap, _fw) = (top, gap, fw);
        double Y(int stringIndex) => top + (n - 1 - stringIndex) * gap;
        double FretX(int k) => LeftPad + k * fw;
        double DotX(int fret) => fret == 0 ? LeftPad - 18 : LeftPad + (fret - 0.5) * fw;

        var inlay = Palette.Brush(Color.Parse("#262C36"));
        double mid = (Y(0) + Y(n - 1)) / 2;
        foreach (var k in new[] { 3, 5, 7, 9, 15, 17, 19, 21 }.Where(k => k <= frets))
            ctx.DrawEllipse(inlay, null, new Point(DotX(k), mid), 4, 4);
        foreach (var k in new[] { 12, 24 }.Where(k => k <= frets))
        {
            ctx.DrawEllipse(inlay, null, new Point(DotX(k), mid - gap), 4, 4);
            ctx.DrawEllipse(inlay, null, new Point(DotX(k), mid + gap), 4, 4);
        }

        for (int k = 0; k <= frets; k++)
        {
            ctx.DrawLine(new Pen(k == 0 ? Palette.Brush(Palette.Fifth) : Palette.Line2Brush, k == 0 ? 4 : 1.2),
                new Point(FretX(k), Y(n - 1)), new Point(FretX(k), Y(0)));
            if (k > 0)
                Palette.DrawCentered(ctx, k.ToString(), new Point(FretX(k) - fw / 2, Y(0) + Bottom - 9), Palette.Mono, 10, Palette.FaintBrush);
        }
        for (int i = 0; i < n; i++)
            ctx.DrawLine(new Pen(Palette.GridBrush, 1 + (n - 1 - i) * 0.25), new Point(LeftPad, Y(i)), new Point(Bounds.Width - RightPad, Y(i)));

        // open-string names, left of the open-string dots
        for (int i = 0; i < n; i++)
            Palette.DrawCentered(ctx, tuning.Strings[i].Note.Name, new Point(10, Y(i)), Palette.Mono, 10, Palette.FaintBrush);

        foreach (var m in Marks ?? Array.Empty<NeckMark>())
        {
            if (m.Fret > frets || m.StringIndex >= n) continue;
            var c = new Point(DotX(m.Fret), Y(m.StringIndex));
            double r = Math.Min(Math.Min(DotR * gap / StringGap, 12), fw * 0.42);
            if (m.Kind == NeckMarkKind.ChordTone)
            {
                ctx.DrawEllipse(Palette.DegreeBrush(m.Label), null, c, r, r);
                Palette.DrawCentered(ctx, m.Label, c, Palette.Head, m.Label.Length >= 3 ? 8.5 : 10, Palette.InkBrush, FontWeight.Bold);
            }
            else
            {
                bool ch = m.Kind == NeckMarkKind.Characteristic;
                var stroke = ch ? Palette.Brush(Palette.Tension) : Palette.Brush(Color.Parse("#6A7383"));
                ctx.DrawEllipse(Palette.PanelBrush, new Pen(stroke, ch ? 2 : 1.2), c, r - 0.5, r - 0.5);
                Palette.DrawCentered(ctx, m.Label, c, Palette.Head, m.Label.Length >= 3 ? 8 : 9.5,
                    ch ? Palette.Brush(Palette.Tension) : Palette.MutedBrush, FontWeight.SemiBold);
            }
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (NoteCommand is null || Tuning is not { } tuning || _fw <= 0) return;
        var p = e.GetPosition(this);
        int n = tuning.StringCount;
        int row = (int)Math.Round((p.Y - _top) / _gap);              // 0 = top line = highest string
        if (row < 0 || row >= n || Math.Abs(p.Y - (_top + row * _gap)) > _gap * 0.5) return;
        int stringIndex = n - 1 - row;
        int fret = p.X < LeftPad ? 0 : Math.Min(Frets, (int)Math.Floor((p.X - LeftPad) / _fw) + 1);
        int midi = tuning.Strings[stringIndex].Midi + fret;
        if (NoteCommand.CanExecute(midi)) NoteCommand.Execute(midi);
    }
}
