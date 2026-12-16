using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Tonnetz.App.Theme;
using Tonnetz.App.ViewModels;

namespace Tonnetz.App.Controls;

/// <summary>
/// Items panel for the play-along view. Every card has a continuous "slot" s = (its bar − the bar being played) − transition:
/// s = 0 is the big NOW place, 1 the NEXT place, 2 the one after (partly visible), −1 leaving.
/// During the last part of each bar s slides from 1 to 0 for the next chord, so the change is a glide, not a jump,
/// and the next shape is in full view for the whole bar before it — time to get the hand ready.
/// Cards are laid out once at full size; per frame only their transform and opacity change (no re-layout).
/// </summary>
public sealed class PlayLane : Panel
{
    public static readonly StyledProperty<double> BeatProperty =
        AvaloniaProperty.Register<PlayLane, double>(nameof(Beat));

    /// <summary>How many beats before the change the next card starts sliding in (capped at half the bar).</summary>
    public static readonly StyledProperty<double> TransitionBeatsProperty =
        AvaloniaProperty.Register<PlayLane, double>(nameof(TransitionBeats), 1.0);

    public double Beat { get => GetValue(BeatProperty); set => SetValue(BeatProperty, value); }
    public double TransitionBeats { get => GetValue(TransitionBeatsProperty); set => SetValue(TransitionBeatsProperty, value); }

    private static readonly double[] Scales = { 1.0, 0.66, 0.46, 0.32 };
    private static readonly double[] Fades = { 1.0, 0.82, 0.42, 0.0 };
    private const double Gap = 14;

    public bool IsHorizontal { get; private set; }
    public Size CardSize { get; private set; }

    static PlayLane()
    {
        ClipToBoundsProperty.OverrideDefaultValue<PlayLane>(true);
        BeatProperty.Changed.AddClassHandler<PlayLane>((l, _) => l.Place());
    }

    protected override Size MeasureOverride(Size available)
    {
        double w = double.IsInfinity(available.Width) ? 900 : available.Width;
        double h = double.IsInfinity(available.Height) ? 500 : available.Height;
        IsHorizontal = w >= h * 1.05;
        CardSize = IsHorizontal
            ? new Size(Math.Floor(Math.Min(w * 0.54, h * 1.3)), Math.Floor(h))
            : new Size(Math.Floor(w), Math.Floor(Math.Min(h * 0.52, w * 1.15)));
        foreach (var c in Children) c.Measure(CardSize);
        return new Size(w, h);
    }

    protected override Size ArrangeOverride(Size final)
    {
        foreach (var c in Children) c.Arrange(new Rect(CardSize));
        Place();
        return final;
    }

    /// <summary>The bar under the play position and how far the change into the next one has gone (0…1, eased).</summary>
    public static (int index, double progress) Locate(IReadOnlyList<PlayCard> cards, double beat, double transitionBeats)
    {
        for (int i = 0; i < cards.Count; i++)
        {
            var c = cards[i];
            if (beat < c.Start || beat >= c.End) continue;
            double t = Math.Min(transitionBeats, c.Beats * 0.5);
            double remaining = c.End - beat;
            double p = t <= 0 || i == cards.Count - 1 ? 0 : Math.Clamp((t - remaining) / t, 0, 1);
            return (i, p * p * (3 - 2 * p));   // smoothstep: starts and lands gently
        }
        return (cards.Count > 0 && beat >= cards[^1].End ? cards.Count - 1 : 0, 0);
    }

    private (double along, double scale, double fade) Slot(double s)
    {
        double size = IsHorizontal ? CardSize.Width : CardSize.Height;
        if (s <= 0)
        {
            // leaving: drifts back and fades out quickly
            double k = Math.Clamp(-s, 0, 1);
            return (-k * size * 0.35, 1 - 0.12 * k, Math.Max(0, 1 - k * 1.6));
        }
        // positions of the integer slots: each starts where the previous (scaled) one ends
        double pos = 0;
        int i = 0;
        while (i + 1 <= s && i + 1 < Scales.Length) { pos += size * Scales[i] + Gap; i++; }
        if (i >= Scales.Length - 1) return (pos, Scales[^1], 0);
        double f = s - i;
        double nextPos = pos + size * Scales[i] + Gap;
        return (pos + (nextPos - pos) * f,
                Scales[i] + (Scales[i + 1] - Scales[i]) * f,
                Fades[i] + (Fades[i + 1] - Fades[i]) * f);
    }

    private void Place()
    {
        if (Children.Count == 0 || CardSize.Width <= 0) return;
        var cards = Children.Select(c => c.DataContext as PlayCard).ToList();
        if (cards.Any(c => c is null)) return;
        var (index, progress) = Locate(cards!, Beat, TransitionBeats);
        var cross = IsHorizontal ? Bounds.Height : Bounds.Width;

        for (int i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            double s = i - index - progress;
            var (along, scale, fade) = Slot(s);
            bool visible = fade > 0.01;
            child.IsVisible = visible;
            if (!visible) continue;
            double crossSize = (IsHorizontal ? CardSize.Height : CardSize.Width) * scale;
            double offset = Math.Max(0, (cross - crossSize) / 2);
            double x = IsHorizontal ? along : offset, y = IsHorizontal ? offset : along;
            child.RenderTransformOrigin = RelativePoint.TopLeft;
            child.RenderTransform = new MatrixTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y));
            child.Opacity = fade;
            child.ZIndex = 100 - (int)Math.Round(Math.Abs(s) * 10);
            child.IsHitTestVisible = false;
            int slot = (int)Math.Round(s);
            child.Classes.Set("now", slot == 0);
            child.Classes.Set("next", slot == 1);
        }
    }
}

/// <summary>
/// The whole progression as a strip of bars with a moving play head and the beats of the current bar; with drums,
/// a lane under it with every hit (cymbals, snare, kick): hits already played are lit, a hit just played flashes.
/// </summary>
public sealed class PlayTimeline : Control
{
    public static readonly StyledProperty<IReadOnlyList<Audio.DrumHit>?> DrumsProperty =
        AvaloniaProperty.Register<PlayTimeline, IReadOnlyList<Audio.DrumHit>?>(nameof(Drums));

    public IReadOnlyList<Audio.DrumHit>? Drums { get => GetValue(DrumsProperty); set => SetValue(DrumsProperty, value); }

    public static readonly StyledProperty<IReadOnlyList<PlayCard>?> CardsProperty =
        AvaloniaProperty.Register<PlayTimeline, IReadOnlyList<PlayCard>?>(nameof(Cards));
    public static readonly StyledProperty<double> LengthProperty =
        AvaloniaProperty.Register<PlayTimeline, double>(nameof(Length));
    public static readonly StyledProperty<double> BeatProperty =
        AvaloniaProperty.Register<PlayTimeline, double>(nameof(Beat));

    public IReadOnlyList<PlayCard>? Cards { get => GetValue(CardsProperty); set => SetValue(CardsProperty, value); }
    public double Length { get => GetValue(LengthProperty); set => SetValue(LengthProperty, value); }
    public double Beat { get => GetValue(BeatProperty); set => SetValue(BeatProperty, value); }

    static PlayTimeline()
    {
        AffectsRender<PlayTimeline>(CardsProperty, LengthProperty, BeatProperty, DrumsProperty);
        AffectsMeasure<PlayTimeline>(DrumsProperty);
    }

    private const double BandHeight = 28, DrumLaneHeight = 30;

    protected override Size MeasureOverride(Size available) =>
        new(double.IsInfinity(available.Width) ? 400 : available.Width, 40 + (Drums is { Count: > 0 } ? DrumLaneHeight : 0));

    public override void Render(DrawingContext ctx)
    {
        var cards = Cards;
        double length = Length;
        if (cards is null || cards.Count == 0 || length <= 0 || Bounds.Width <= 0) return;
        double w = Bounds.Width, bandH = BandHeight;
        var line = new Pen(Palette.LineBrush, 1);
        double beat = Beat % length;
        foreach (var c in cards)
        {
            if (c.Start >= length) break;                       // second (loop) round is not drawn
            var r = new Rect(c.Start / length * w + 1, 0, c.Beats / length * w - 2, bandH);
            bool now = beat >= c.Start && beat < c.End;
            var fill = now ? Palette.Brush(Palette.FunctionColor(c.Function)) : Palette.Panel2Brush;
            ctx.DrawRectangle(fill, line, r, 5, 5);
            if (r.Width > 26)
            {
                using (ctx.PushClip(r.Deflate(3)))
                    Palette.DrawCentered(ctx, c.Symbol, r.Center, Palette.Head, Math.Min(13, bandH * 0.5),
                        now ? Palette.InkBrush : Palette.MutedBrush, FontWeight.Bold);
            }
            // beat ticks under the bar
            for (int b = 0; b < (int)Math.Ceiling(c.Beats); b++)
            {
                double x = (c.Start + b) / length * w + 4;
                bool past = now && beat >= c.Start + b;
                ctx.DrawRectangle(past ? Palette.AccentBrush : Palette.Line2Brush, null,
                    new Rect(x, bandH + 5, Math.Max(2, w / length - 8), 4), 2, 2);
            }
        }
        if (Drums is { Count: > 0 } drums) DrawDrums(ctx, drums, length, beat, w, bandH + 14);
        double px = beat / length * w;
        ctx.DrawRectangle(Palette.TextBrush, null, new Rect(px - 1, 0, 2, Bounds.Height), 1, 1);
    }

    private static readonly IBrush[] RowBrushes =
        { Palette.FaintBrush, Palette.TextBrush, Palette.AccentBrush };
    private static readonly double[] RowRadius = { 1.7, 2.3, 2.9 };

    private static void DrawDrums(DrawingContext ctx, IReadOnlyList<Audio.DrumHit> drums, double length, double beat, double w, double top)
    {
        foreach (var hit in drums)
        {
            if (hit.Beat >= length) continue;
            int row = (int)hit.Row;
            double x = hit.Beat / length * w, y = top + row * 8 + 3;
            double since = beat - hit.Beat;
            bool played = since >= 0;
            double r = RowRadius[row] * (0.75 + 0.35 * hit.Strength);
            if (played && since < 0.2) r *= 1.0 + 0.9 * (1 - since / 0.2);        // a hit just played flashes
            IBrush brush = hit.Accent ? Palette.TensionBrush : RowBrushes[row];
            using (ctx.PushOpacity(played ? 1.0 : 0.35))
                ctx.DrawEllipse(brush, null, new Point(x, y), r, r);
        }
    }
}
