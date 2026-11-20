using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Tonnetz.App.Theme;

namespace Tonnetz.App.Controls;

/// <summary>A marked key: its label (degree), colour, and optionally the note name shown above the label.</summary>
public sealed record KeyMark(int Midi, string Label, Color Fill, string? Note = null);

/// <summary>Piano keyboard. Marked keys are filled with their degree colour and labelled. Optionally clickable.</summary>
public sealed class PianoKeyboard : Control
{
    public static readonly StyledProperty<int> LowMidiProperty = AvaloniaProperty.Register<PianoKeyboard, int>(nameof(LowMidi), 48);
    public static readonly StyledProperty<int> HighMidiProperty = AvaloniaProperty.Register<PianoKeyboard, int>(nameof(HighMidi), 83);
    public static readonly StyledProperty<IReadOnlyList<KeyMark>?> MarksProperty =
        AvaloniaProperty.Register<PianoKeyboard, IReadOnlyList<KeyMark>?>(nameof(Marks));
    public static readonly StyledProperty<int?> BassMidiProperty = AvaloniaProperty.Register<PianoKeyboard, int?>(nameof(BassMidi));
    public static readonly StyledProperty<bool> ShowOctavesProperty = AvaloniaProperty.Register<PianoKeyboard, bool>(nameof(ShowOctaves), true);
    public static readonly StyledProperty<ICommand?> KeyCommandProperty = AvaloniaProperty.Register<PianoKeyboard, ICommand?>(nameof(KeyCommand));
    /// <summary>Tallest the keys may get, px.</summary>
    public static readonly StyledProperty<double> MaxKeyHeightProperty = AvaloniaProperty.Register<PianoKeyboard, double>(nameof(MaxKeyHeight), 150);
    public double MaxKeyHeight { get => GetValue(MaxKeyHeightProperty); set => SetValue(MaxKeyHeightProperty, value); }
    public static readonly StyledProperty<double> KeyAspectProperty = AvaloniaProperty.Register<PianoKeyboard, double>(nameof(KeyAspect), 4.6);
    /// <summary>Smallest white-key width in px. Above 0 the keyboard may be wider than its slot (put it in a scroller).</summary>
    public static readonly StyledProperty<double> MinWhiteKeyWidthProperty = AvaloniaProperty.Register<PianoKeyboard, double>(nameof(MinWhiteKeyWidth));

    public int LowMidi { get => GetValue(LowMidiProperty); set => SetValue(LowMidiProperty, value); }
    public int HighMidi { get => GetValue(HighMidiProperty); set => SetValue(HighMidiProperty, value); }
    public IReadOnlyList<KeyMark>? Marks { get => GetValue(MarksProperty); set => SetValue(MarksProperty, value); }
    public int? BassMidi { get => GetValue(BassMidiProperty); set => SetValue(BassMidiProperty, value); }
    public bool ShowOctaves { get => GetValue(ShowOctavesProperty); set => SetValue(ShowOctavesProperty, value); }
    public ICommand? KeyCommand { get => GetValue(KeyCommandProperty); set => SetValue(KeyCommandProperty, value); }
    /// <summary>White-key height divided by its width.</summary>
    public double KeyAspect { get => GetValue(KeyAspectProperty); set => SetValue(KeyAspectProperty, value); }
    public double MinWhiteKeyWidth { get => GetValue(MinWhiteKeyWidthProperty); set => SetValue(MinWhiteKeyWidthProperty, value); }

    private static readonly int[] White = { 0, 2, 4, 5, 7, 9, 11 };
    private static bool IsWhite(int midi) => Array.IndexOf(White, ((midi % 12) + 12) % 12) >= 0;

    static PianoKeyboard()
    {
        AffectsRender<PianoKeyboard>(MarksProperty, BassMidiProperty, LowMidiProperty, HighMidiProperty);
        AffectsMeasure<PianoKeyboard>(MaxKeyHeightProperty, LowMidiProperty, HighMidiProperty, ShowOctavesProperty, KeyAspectProperty, MinWhiteKeyWidthProperty);
    }

    private int WhiteCount => Enumerable.Range(LowMidi, HighMidi - LowMidi + 1).Count(IsWhite);
    private double LabelBand => ShowOctaves ? 16 : 0;

    protected override Size MeasureOverride(Size availableSize)
    {
        int whites = Math.Max(1, WhiteCount);
        double min = whites * Math.Max(MinWhiteKeyWidth, 0);
        double w = double.IsInfinity(availableSize.Width) ? whites * Math.Max(22, MinWhiteKeyWidth) : Math.Max(availableSize.Width, min);
        double ww = w / whites;
        double h = Math.Clamp(ww * KeyAspect, 60, Math.Max(60, MaxKeyHeight)) + LabelBand;
        if (!double.IsInfinity(availableSize.Height)) h = Math.Min(h, availableSize.Height);
        return new Size(Math.Floor(w), Math.Floor(h));
    }

    private (Dictionary<int, Rect> whites, Dictionary<int, Rect> blacks) Keys()
    {
        var whites = new Dictionary<int, Rect>();
        var blacks = new Dictionary<int, Rect>();
        int count = Math.Max(1, WhiteCount);
        double ww = Bounds.Width / count, h = Bounds.Height - LabelBand;
        double bw = ww * 0.62, bh = h * 0.62;
        int i = 0;
        for (int m = LowMidi; m <= HighMidi; m++)
            if (IsWhite(m)) whites[m] = new Rect(i++ * ww, 0, ww, h);
        for (int m = LowMidi; m <= HighMidi; m++)
            if (!IsWhite(m) && whites.TryGetValue(m - 1, out var left))
                blacks[m] = new Rect(left.Right - bw / 2, 0, bw, bh);
        return (whites, blacks);
    }

    public override void Render(DrawingContext ctx)
    {
        if (Bounds.Width <= 0) return;
        var (whites, blacks) = Keys();
        var marks = (Marks ?? Array.Empty<KeyMark>()).ToDictionary(k => k.Midi);
        var edge = new Pen(new ImmutableSolidColorBrush(Color.Parse("#0B0D11")), 1);
        double ww = whites.Count > 0 ? whites.Values.First().Width : 20;

        foreach (var (m, r) in whites)
        {
            var fill = marks.TryGetValue(m, out var mk) ? Palette.Brush(mk.Fill) : Palette.Brush(Color.Parse("#E9ECF1"));
            ctx.DrawRectangle(fill, edge, r.Deflate(0.5), 3, 3);
            if (mk is not null)
            {
                Palette.DrawCentered(ctx, mk.Label, new Point(r.Center.X, r.Bottom - 12), Palette.Head, Math.Min(12, ww * 0.5), Palette.InkBrush, FontWeight.Bold);
                if (mk.Note is { } note && r.Height > 56)
                    Palette.DrawCentered(ctx, note, new Point(r.Center.X, r.Bottom - 29), Palette.Head, Math.Min(13, ww * 0.55), Palette.InkBrush, FontWeight.Bold);
            }
            if (ShowOctaves && m % 12 == 0)
            {
                var ft = Palette.Format($"C{m / 12 - 1}", Palette.Mono, 10, Palette.FaintBrush);
                ctx.DrawText(ft, new Point(r.X + 2, r.Bottom + 2));
            }
        }
        foreach (var (m, r) in blacks)
        {
            var fill = marks.TryGetValue(m, out var mk) ? Palette.Brush(mk.Fill) : Palette.Brush(Color.Parse("#1A1D24"));
            ctx.DrawRectangle(fill, edge, r, 2, 2);
            if (mk is not null)
            {
                Palette.DrawCentered(ctx, mk.Label, new Point(r.Center.X, r.Bottom - 9), Palette.Head, Math.Min(10, r.Width * 0.55), Palette.InkBrush, FontWeight.Bold);
                if (mk.Note is { } note && r.Height > 40)
                    Palette.DrawCentered(ctx, note, new Point(r.Center.X, r.Bottom - 23), Palette.Head, Math.Min(10, r.Width * 0.55), Palette.InkBrush, FontWeight.Bold);
            }
        }
        if (BassMidi is { } bm && (whites.TryGetValue(bm, out var br) || blacks.TryGetValue(bm, out br)))
        {
            // small accent triangle above the key marks the bass note
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                g.BeginFigure(new Point(br.Center.X - 5, 1), true);
                g.LineTo(new Point(br.Center.X + 5, 1));
                g.LineTo(new Point(br.Center.X, 8));
                g.EndFigure(true);
            }
            ctx.DrawGeometry(Palette.AccentBrush, null, geo);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (KeyCommand is null) return;
        var p = e.GetPosition(this);
        var (whites, blacks) = Keys();
        int? hit = null;
        foreach (var (m, r) in blacks) if (r.Contains(p)) { hit = m; break; }   // black keys sit on top
        if (hit is null) foreach (var (m, r) in whites) if (r.Contains(p)) { hit = m; break; }
        if (hit is { } midi && KeyCommand.CanExecute(midi)) KeyCommand.Execute(midi);
    }
}
