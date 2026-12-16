using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Tonnetz.App.Theme;

namespace Tonnetz.App.Controls;

/// <summary>A bar as the sheet shows it: its chord (in its function's colour), its words, where it starts (beats).</summary>
public sealed record SheetBar(int Index, double Start, double Beats, string Symbol, Color ChordColor, string Lyric, bool NewLine, string? Section)
{
    public double End => Start + Beats;
}

/// <summary>
/// The song as a musician's sheet: each chord printed over the word where it changes, lines as written, section names
/// above them. While it plays, the line being sung sits a third of the way down (the view scrolls smoothly to keep it
/// there), its bar is lit with a bar running under it to show how far into the bar we are; lines already played fade.
/// Long lines wrap at word boundaries. Drawn, not built from controls: one layout per width, then only colours change.
/// </summary>
public sealed class LyricSheet : Control
{
    public static readonly StyledProperty<IReadOnlyList<SheetBar>?> BarsProperty =
        AvaloniaProperty.Register<LyricSheet, IReadOnlyList<SheetBar>?>(nameof(Bars));
    public static readonly StyledProperty<double> BeatProperty =
        AvaloniaProperty.Register<LyricSheet, double>(nameof(Beat), -1);

    public IReadOnlyList<SheetBar>? Bars { get => GetValue(BarsProperty); set => SetValue(BarsProperty, value); }
    /// <summary>Where the music is, in beats from bar 1 (one round); negative before it starts.</summary>
    public double Beat { get => GetValue(BeatProperty); set => SetValue(BeatProperty, value); }

    static LyricSheet()
    {
        AffectsRender<LyricSheet>(BarsProperty, BeatProperty);
        ClipToBoundsProperty.OverrideDefaultValue<LyricSheet>(true);
        BarsProperty.Changed.AddClassHandler<LyricSheet>((s, _) => { s._layoutWidth = -1; s._scroll = double.NaN; });
    }

    private sealed record Item(double X, string? Chord, string Words, int Bar, double ChordWidth, double WordsWidth);
    private sealed class Row
    {
        public List<Item> Items { get; } = new();
        public string? Header;
        public double Top, Height;
    }

    private List<Row> _rows = new();
    private double _layoutWidth = -1, _lyricSize, _chordSize, _scroll = double.NaN;

    protected override Size MeasureOverride(Size available) =>
        new(double.IsInfinity(available.Width) ? 600 : available.Width, double.IsInfinity(available.Height) ? 400 : available.Height);

    /// <summary>Text size follows the width: 17 px on a phone … 30 px on a wide screen.</summary>
    public static double LyricSizeFor(double width) => Math.Clamp(width / 30, 17, 30);

    private double Width(string text, FontFamily family, double size, FontWeight weight = FontWeight.Normal) =>
        text.Length == 0 ? 0 : Palette.Format(text, family, size, Brushes.White, weight).WidthIncludingTrailingWhitespace;

    private void Layout(double width)
    {
        _layoutWidth = width;
        _lyricSize = LyricSizeFor(width);
        _chordSize = Math.Round(_lyricSize * 0.78);
        double gap = _lyricSize * 0.5;
        _rows = new List<Row>();
        var bars = Bars;
        if (bars is null) return;

        Row? row = null;
        double x = 0, chordEnd = 0;      // chordEnd: where the chord line is free again, so two chords never touch
        void NewRow() { row = new Row(); _rows.Add(row); x = 0; chordEnd = 0; }

        foreach (var bar in bars)
        {
            if (!string.IsNullOrWhiteSpace(bar.Section))
            {
                _rows.Add(new Row { Header = bar.Section.Trim().ToUpperInvariant() });
                NewRow();
            }
            else if (row is null || bar.NewLine) NewRow();

            double chordW = Width(bar.Symbol, Palette.Head, _chordSize, FontWeight.Bold);
            bool chordPending = true;
            var parts = bar.Lyric.Split('\n');
            for (int p = 0; p < parts.Length; p++)
            {
                if (p > 0) NewRow();
                var words = Tokens(parts[p]);
                if (words.Count == 0 && chordPending)
                {
                    double at = Math.Max(x, chordEnd);
                    if (at + chordW > width && row!.Items.Count > 0) { NewRow(); at = 0; }
                    row!.Items.Add(new Item(at, bar.Symbol, "", bar.Index, chordW, 0));
                    x = chordEnd = at + chordW + gap;
                    chordPending = false;
                }
                foreach (var word in words)
                {
                    double w = Width(word, Palette.Body, _lyricSize);
                    // a chord that would run into the one before moves right, and its word with it (as chord sheets do)
                    double at = chordPending ? Math.Max(x, chordEnd) : x;
                    double need = chordPending ? Math.Max(w, chordW) : w;
                    if (at + need > width && row!.Items.Count > 0) { NewRow(); at = 0; }
                    row!.Items.Add(new Item(at, chordPending ? bar.Symbol : null, word, bar.Index, chordPending ? chordW : 0, w));
                    double next = at + w;
                    if (chordPending)
                    {
                        next = Math.Max(next, at + chordW + gap * 0.6);    // the next word starts clear of the chord
                        chordEnd = at + chordW + gap * 0.6;
                    }
                    chordPending = false;
                    x = next;
                }
            }
        }

        double top = 0;
        foreach (var r in _rows)
        {
            r.Top = top;
            r.Height = r.Header is not null ? _lyricSize * 1.5 : _chordSize * 1.3 + _lyricSize * 1.45;
            top += r.Height;
        }
    }

    /// <summary>Words with the spaces after them, so lines keep their spacing and split words join up.</summary>
    private static List<string> Tokens(string text)
    {
        var list = new List<string>();
        int i = 0;
        while (i < text.Length)
        {
            int start = i;
            while (i < text.Length && text[i] != ' ') i++;
            while (i < text.Length && text[i] == ' ') i++;
            list.Add(text[start..i]);
        }
        return list;
    }

    /// <summary>The bar playing at this beat (0 before bar 1).</summary>
    public static int BarAt(IReadOnlyList<SheetBar> bars, double beat)
    {
        if (bars.Count == 0 || beat < 0) return 0;
        for (int i = 0; i < bars.Count; i++)
            if (beat < bars[i].End) return i;
        return bars.Count - 1;
    }

    /// <summary>For tests: the rows as text (headers in brackets, chords in brackets before their word).</summary>
    public IReadOnlyList<string> RowsText(double width)
    {
        Layout(width);
        return _rows.Select(r => r.Header is not null ? $"<{r.Header}>"
            : string.Concat(r.Items.Select(i => (i.Chord is null ? "" : $"[{i.Chord}]") + i.Words)).TrimEnd()).ToList();
    }

    /// <summary>For tests: each row's chords as (left, right) in pixels.</summary>
    public IReadOnlyList<IReadOnlyList<(double Left, double Right)>> ChordSpans(double width)
    {
        Layout(width);
        return _rows.Where(r => r.Header is null)
            .Select(r => (IReadOnlyList<(double, double)>)r.Items.Where(i => i.Chord is not null).Select(i => (i.X, i.X + i.ChordWidth)).ToList())
            .ToList();
    }

    public override void Render(DrawingContext ctx)
    {
        var bars = Bars;
        double w = Bounds.Width, h = Bounds.Height;
        if (bars is null || bars.Count == 0 || w <= 0) return;
        if (Math.Abs(_layoutWidth - w) > 0.5) Layout(w);
        if (_rows.Count == 0) return;

        int now = BarAt(bars, Beat);
        double progress = Beat < 0 ? 0 : Math.Clamp((Beat - bars[now].Start) / Math.Max(0.01, bars[now].Beats), 0, 1);
        int nowRow = _rows.FindIndex(r => r.Items.Any(i => i.Bar == now));
        if (nowRow < 0) nowRow = 0;

        // keep the line being sung a third of the way down; glide there
        double target = Math.Max(0, _rows[nowRow].Top - h * 0.3);
        double contentHeight = _rows[^1].Top + _rows[^1].Height;
        target = Math.Min(target, Math.Max(0, contentHeight - h * 0.6));
        _scroll = double.IsNaN(_scroll) || Math.Abs(target - _scroll) > h ? target : _scroll + (target - _scroll) * 0.12;
        if (Math.Abs(target - _scroll) > 0.5) Dispatcher_Request();

        for (int r = 0; r < _rows.Count; r++)
        {
            var row = _rows[r];
            double y = row.Top - _scroll;
            if (y + row.Height < 0 || y > h) continue;
            double fade = r == nowRow ? 1 : r < nowRow ? 0.38 : Math.Max(0.45, 0.9 - 0.15 * (r - nowRow - 1));
            using var _ = ctx.PushOpacity(fade);

            if (row.Header is not null)
            {
                var ft = Palette.Format(row.Header, Palette.Body, _lyricSize * 0.55, Palette.AccentBrush, FontWeight.Bold);
                ctx.DrawText(ft, new Point(0, y + row.Height - ft.Height - _lyricSize * 0.2));
                continue;
            }

            double chordY = y, lyricY = y + _chordSize * 1.3;
            foreach (var item in row.Items)
            {
                var bar = bars[item.Bar];
                bool current = r == nowRow && item.Bar == now, past = item.Bar < now;
                if (item.Chord is not null)
                {
                    IBrush chordBrush = current ? Palette.AccentBrush : new SolidColorBrush(bar.ChordColor);
                    ctx.DrawText(Palette.Format(item.Chord, Palette.Head, _chordSize, chordBrush, FontWeight.Bold), new Point(item.X, chordY));
                }
                if (item.Words.Length > 0)
                {
                    IBrush brush = current ? Palette.AccentBrush : past && r == nowRow ? Palette.MutedBrush : Palette.TextBrush;
                    ctx.DrawText(Palette.Format(item.Words, Palette.Body, _lyricSize, brush, current ? FontWeight.SemiBold : FontWeight.Normal),
                        new Point(item.X, lyricY));
                }
            }

            // how far into the bar: a line under the bar's part of this row
            if (r == nowRow && Beat >= 0)
            {
                var mine = row.Items.Where(i => i.Bar == now).ToList();
                double from = mine.Min(i => i.X), to = mine.Max(i => i.X + Math.Max(i.WordsWidth, i.ChordWidth));
                double lineY = lyricY + _lyricSize * 1.3;
                ctx.DrawRectangle(Palette.Panel2Brush, null, new Rect(from, lineY, Math.Max(4, to - from), 4), 2, 2);
                ctx.DrawRectangle(Palette.AccentBrush, null, new Rect(from, lineY, Math.Max(4, (to - from) * progress), 4), 2, 2);
            }
        }
    }

    // the scroll glides between beats too (the view also redraws every frame while playing)
    private void Dispatcher_Request()
    {
        if (TopLevel.GetTopLevel(this) is { } top) top.RequestAnimationFrame(_ => InvalidateVisual());
    }
}
