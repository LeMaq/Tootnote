using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Tonnetz.App.Theme;
using Tonnetz.Theory;

namespace Tonnetz.App.Controls;

public enum CircleRing { Major, Minor, Diminished }

/// <summary>One cell of the circle: a triad, where it sits, and what it is in the current key.</summary>
public sealed record CircleCell(CircleRing Ring, int Position, Chord Chord, bool Diatonic, string Roman, HarmonicFunction Function,
    string? Secondary, bool Borrowed);

public enum CircleOverlay { Key, Dominants, Borrowed }

/// <summary>
/// The circle of fifths with three rings: major chords outside, their relative minors in the middle and the diminished
/// chord of each key inside. The current key's seven chords form one wedge (three neighbours on each ring); the
/// progression is drawn as a path through the cells. Neighbouring keys share six of their seven notes; one step
/// clockwise adds a sharp (or removes a flat). Tap a cell to use it.
/// </summary>
public sealed class CircleOfFifths : Control
{
    public static readonly StyledProperty<Scale?> KeyProperty = AvaloniaProperty.Register<CircleOfFifths, Scale?>(nameof(Key));
    public static readonly StyledProperty<IReadOnlyList<Chord>?> PathProperty =
        AvaloniaProperty.Register<CircleOfFifths, IReadOnlyList<Chord>?>(nameof(Path));
    public static readonly StyledProperty<int> SelectedIndexProperty = AvaloniaProperty.Register<CircleOfFifths, int>(nameof(SelectedIndex), -1);
    public static readonly StyledProperty<int> PlayingIndexProperty = AvaloniaProperty.Register<CircleOfFifths, int>(nameof(PlayingIndex), -1);
    public static readonly StyledProperty<CircleOverlay> OverlayProperty = AvaloniaProperty.Register<CircleOfFifths, CircleOverlay>(nameof(Overlay));
    public static readonly StyledProperty<CircleCell?> PickedProperty = AvaloniaProperty.Register<CircleOfFifths, CircleCell?>(nameof(Picked),
        defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);
    public static readonly StyledProperty<ICommand?> CellCommandProperty = AvaloniaProperty.Register<CircleOfFifths, ICommand?>(nameof(CellCommand));

    public Scale? Key { get => GetValue(KeyProperty); set => SetValue(KeyProperty, value); }
    public IReadOnlyList<Chord>? Path { get => GetValue(PathProperty); set => SetValue(PathProperty, value); }
    public int SelectedIndex { get => GetValue(SelectedIndexProperty); set => SetValue(SelectedIndexProperty, value); }
    public int PlayingIndex { get => GetValue(PlayingIndexProperty); set => SetValue(PlayingIndexProperty, value); }
    public CircleOverlay Overlay { get => GetValue(OverlayProperty); set => SetValue(OverlayProperty, value); }
    public CircleCell? Picked { get => GetValue(PickedProperty); set => SetValue(PickedProperty, value); }
    /// <summary>Runs with the tapped <see cref="CircleCell"/>.</summary>
    public ICommand? CellCommand { get => GetValue(CellCommandProperty); set => SetValue(CellCommandProperty, value); }

    static CircleOfFifths()
    {
        AffectsRender<CircleOfFifths>(KeyProperty, PathProperty, SelectedIndexProperty, PlayingIndexProperty, OverlayProperty, PickedProperty);
    }

    public CircleOfFifths() => ClipToBounds = true;

    // ───────────────────────── model ─────────────────────────

    /// <summary>Major-key roots clockwise from the top, spelled the usual way.</summary>
    private static readonly string[] MajorRoots = { "C", "G", "D", "A", "E", "B", "F#", "Db", "Ab", "Eb", "Bb", "F" };

    public static int PositionOfMajorRoot(int pc) => (pc * 7) % 12;               // C 0, G 1, D 2 … F 11

    public static Chord ChordAt(CircleRing ring, int position)
    {
        var major = Note.Parse(MajorRoots[((position % 12) + 12) % 12]);
        bool sharpSide = position is >= 1 and <= 6;
        return ring switch
        {
            CircleRing.Major => new Chord(major, ChordCatalog.Major),
            CircleRing.Minor => new Chord(Spell(major.PitchClass + 9, sharpSide || position == 0, major, Interval.M6), ChordCatalog.Find("m")!),
            _ => new Chord(Spell(major.PitchClass + 11, sharpSide || position == 0, major, Interval.M7), ChordCatalog.Find("dim")!),
        };
    }

    private static Note Spell(int pc, bool sharps, Note major, Interval interval)
    {
        var n = major.Transpose(interval);
        return Math.Abs(n.Accidental) <= 1 ? n : Note.FromPitchClass(((pc % 12) + 12) % 12, sharps ? SpellingPreference.Sharps : SpellingPreference.Flats);
    }

    /// <summary>The cell a chord belongs to (by root and family), or null for chords the rings do not hold.</summary>
    public static (CircleRing ring, int position)? CellOf(Chord chord)
    {
        int r = chord.Root.PitchClass;
        return chord.Quality.Family switch
        {
            ChordFamily.Minor => (CircleRing.Minor, PositionOfMajorRoot(r + 3)),
            ChordFamily.Diminished or ChordFamily.HalfDiminished => (CircleRing.Diminished, PositionOfMajorRoot(r + 1)),
            _ => (CircleRing.Major, PositionOfMajorRoot(r)),
        };
    }

    public static IReadOnlyList<CircleCell> Cells(Scale? key)
    {
        int mask = key?.Mask ?? 0;
        Scale? parallel = null;
        Dictionary<int, string> secondary = new();
        if (key is not null)
        {
            bool majorish = (key.Mask & 1 << ((key.Tonic.PitchClass + 4) % 12)) != 0;
            parallel = new Scale(key.Tonic, majorish ? ScaleCatalog.Get("Aeolian") : ScaleCatalog.Major);
            // V of every diatonic major/minor chord (not of the tonic: that one is already in the key)
            foreach (var ring in new[] { CircleRing.Major, CircleRing.Minor })
                for (int p = 0; p < 12; p++)
                {
                    var c = ChordAt(ring, p);
                    if ((c.ChordMask & ~mask) != 0 || c.Root.PitchClass == key.Tonic.PitchClass) continue;
                    int v = PositionOfMajorRoot(c.Root.PitchClass + 7);
                    var vChord = ChordAt(CircleRing.Major, v);
                    if ((vChord.ChordMask & ~mask) == 0) continue;
                    secondary[v] = "V/" + RomanNumeral.Numeral(c, key.Tonic);
                }
        }

        var cells = new List<CircleCell>();
        foreach (var ring in new[] { CircleRing.Major, CircleRing.Minor, CircleRing.Diminished })
            for (int p = 0; p < 12; p++)
            {
                var chord = ChordAt(ring, p);
                bool diatonic = key is not null && (chord.ChordMask & ~mask) == 0;
                string roman = key is null ? "" : RomanNumeral.Numeral(chord, key.Tonic);
                var function = key is null ? HarmonicFunction.Tonic : RomanNumeral.FunctionOf(chord, key.Tonic);
                bool borrowed = !diatonic && parallel is not null && (chord.ChordMask & ~parallel.Mask) == 0;
                cells.Add(new CircleCell(ring, p, chord, diatonic, roman, function,
                    ring == CircleRing.Major && secondary.TryGetValue(p, out var s) ? s : null, borrowed));
            }
        return cells;
    }

    // ───────────────────────── geometry ─────────────────────────

    private double Radius => Math.Max(10, Math.Min(Bounds.Width, Bounds.Height) / 2 - 2);
    private Point Center => new(Bounds.Width / 2, Bounds.Height / 2);

    private (double inner, double outer) RingRadii(CircleRing ring)
    {
        double r = Radius;
        return ring switch
        {
            CircleRing.Major => (r * 0.70, r),
            CircleRing.Minor => (r * 0.46, r * 0.70),
            _ => (r * 0.28, r * 0.46),
        };
    }

    private static double AngleOf(int position) => (position * 30 - 90) * Math.PI / 180;

    private Point CellCenter(CircleRing ring, int position)
    {
        var (a, b) = RingRadii(ring);
        double rr = (a + b) / 2, ang = AngleOf(position);
        return new Point(Center.X + rr * Math.Cos(ang), Center.Y + rr * Math.Sin(ang));
    }

    private Geometry Sector(CircleRing ring, int position, double inset = 1.2)
    {
        var (r0, r1) = RingRadii(ring);
        r0 += inset; r1 -= inset;
        double a0 = AngleOf(position) - Math.PI / 12, a1 = AngleOf(position) + Math.PI / 12;
        double pad0 = inset / r0, pad1 = inset / r1;
        Point P(double r, double a) => new(Center.X + r * Math.Cos(a), Center.Y + r * Math.Sin(a));
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(P(r1, a0 + pad1), true);
            ctx.ArcTo(P(r1, a1 - pad1), new Size(r1, r1), 0, false, SweepDirection.Clockwise);
            ctx.LineTo(P(r0, a1 - pad0));
            ctx.ArcTo(P(r0, a0 + pad0), new Size(r0, r0), 0, false, SweepDirection.CounterClockwise);
            ctx.EndFigure(true);
        }
        return g;
    }

    public CircleCell? HitTest(Point p)
    {
        var d = p - Center;
        double dist = Math.Sqrt(d.X * d.X + d.Y * d.Y);
        foreach (var ring in new[] { CircleRing.Major, CircleRing.Minor, CircleRing.Diminished })
        {
            var (r0, r1) = RingRadii(ring);
            if (dist < r0 || dist > r1) continue;
            double deg = Math.Atan2(d.Y, d.X) * 180 / Math.PI + 90;       // 0 at the top, clockwise
            int pos = ((int)Math.Round(deg / 30) % 12 + 12) % 12;
            return Cells(Key).First(c => c.Ring == ring && c.Position == pos);
        }
        return null;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (HitTest(e.GetPosition(this)) is not { } cell) return;
        Picked = cell;
        if (CellCommand?.CanExecute(cell) == true) CellCommand.Execute(cell);
        e.Handled = true;
    }

    protected override Size MeasureOverride(Size available)
    {
        double s = Math.Min(double.IsInfinity(available.Width) ? 360 : available.Width, double.IsInfinity(available.Height) ? 360 : available.Height);
        return new Size(s, s);
    }

    // ───────────────────────── drawing ─────────────────────────

    public override void Render(DrawingContext ctx)
    {
        if (Bounds.Width < 40 || Bounds.Height < 40) return;
        var key = Key;
        var cells = Cells(key);
        double r = Radius;
        double font = Math.Clamp(r * 0.085, 8, 17);
        var edge = new Pen(Palette.BgBrush, 1.5);

        foreach (var cell in cells)
        {
            var geo = Sector(cell.Ring, cell.Position);
            IBrush fill;
            if (cell.Diatonic)
            {
                var c = Palette.FunctionColor(cell.Function);
                bool tonic = key is not null && cell.Chord.Root.PitchClass == key.Tonic.PitchClass;
                fill = Palette.Brush(Color.FromArgb((byte)(tonic ? 255 : 150), c.R, c.G, c.B));
            }
            else fill = cell.Ring == CircleRing.Major ? Palette.Panel2Brush : Palette.PanelBrush;
            ctx.DrawGeometry(fill, edge, geo);

            if (Overlay == CircleOverlay.Dominants && cell.Secondary is not null)
                ctx.DrawGeometry(null, new Pen(Palette.Brush(Palette.DominantColor), 2.2, new DashStyle(new double[] { 3, 2 }, 0)), Sector(cell.Ring, cell.Position, 3));
            if (Overlay == CircleOverlay.Borrowed && cell.Borrowed)
                ctx.DrawGeometry(null, new Pen(Palette.Brush(Palette.Seventh), 2.2, new DashStyle(new double[] { 3, 2 }, 0)), Sector(cell.Ring, cell.Position, 3));

            var at = CellCenter(cell.Ring, cell.Position);
            var ink = cell.Diatonic ? Palette.InkBrush : Palette.MutedBrush;
            double f = cell.Ring switch { CircleRing.Major => font, CircleRing.Minor => font * 0.82, _ => font * 0.7 };
            if (f < 6.5) continue;
            string name = cell.Ring == CircleRing.Diminished ? cell.Chord.Root.Name + "°" : cell.Chord.Symbol;
            string? sub = cell.Diatonic ? cell.Roman
                : Overlay == CircleOverlay.Dominants ? cell.Secondary
                : Overlay == CircleOverlay.Borrowed && cell.Borrowed ? cell.Roman : null;
            bool roomForSub = f >= 9 && sub is not null;
            Palette.DrawCentered(ctx, name, roomForSub ? at.WithY(at.Y - f * 0.45) : at, Palette.Head, f,
                ink, cell.Diatonic ? FontWeight.Bold : FontWeight.SemiBold);
            if (roomForSub)
                Palette.DrawCentered(ctx, sub!, at.WithY(at.Y + f * 0.62), Palette.Head, f * 0.68,
                    cell.Diatonic ? Palette.InkBrush : Palette.TextBrush, FontWeight.SemiBold);
        }

        // centre: the key and its signature
        double rc = r * 0.27;
        ctx.DrawEllipse(Palette.BgBrush, new Pen(Palette.LineBrush, 1), Center, rc, rc);
        if (key is not null)
        {
            var sig = key.KeySignature;
            string sigText = sig.Fifths == 0 ? "no ♯/♭" : sig.Fifths > 0 ? $"{sig.Fifths} ♯" : $"{-sig.Fifths} ♭";
            Palette.DrawCentered(ctx, key.Tonic.Name, Center.WithY(Center.Y - rc * 0.32), Palette.Head, Math.Clamp(rc * 0.42, 9, 26), Palette.TextBrush, FontWeight.Bold);
            Palette.DrawCentered(ctx, sigText, Center.WithY(Center.Y + rc * 0.36), Palette.Mono, Math.Clamp(rc * 0.22, 7, 13), Palette.FaintBrush);
        }

        DrawPath(ctx, font);
    }

    private void DrawPath(DrawingContext ctx, double font)
    {
        var path = Path;
        if (path is null || path.Count == 0) return;
        var points = path.Select(c => CellOf(c) is { } cell ? CellCenter(cell.ring, cell.position) : (Point?)null).ToList();
        var line = new Pen(Palette.Brush(Color.FromArgb(220, 255, 255, 255)), Math.Max(1.5, font * 0.16)) { LineCap = PenLineCap.Round };
        for (int i = 1; i < points.Count; i++)
            if (points[i - 1] is { } a && points[i] is { } b && a != b)
                ctx.DrawLine(line, a, b);

        double dot = Math.Max(4.5, font * 0.45);
        for (int i = 0; i < points.Count; i++)
        {
            if (points[i] is not { } p) continue;
            // several visits to one cell sit side by side along the ring
            int visit = points.Take(i).Count(q => q == p), visits = points.Count(q => q == p);
            var radial = p - Center;
            double len = Math.Max(1, Math.Sqrt(radial.X * radial.X + radial.Y * radial.Y));
            var tangent = new Vector(-radial.Y / len, radial.X / len);
            var at = p + tangent * ((visit - (visits - 1) / 2.0) * dot * 2.2);
            bool selected = i == SelectedIndex, playing = i == PlayingIndex;
            var fill = playing ? Palette.TextBrush : selected ? Palette.AccentBrush : Palette.BgBrush;
            ctx.DrawEllipse(fill, new Pen(selected || playing ? Palette.InkBrush : Palette.TextBrush, 1.2), at, dot, dot);
            Palette.DrawCentered(ctx, (i + 1).ToString(), at, Palette.Mono, dot * 1.15,
                selected || playing ? Palette.InkBrush : Palette.TextBrush, FontWeight.Bold);
        }
        if (SelectedIndex >= 0 && SelectedIndex < path.Count && CellOf(path[SelectedIndex]) is { } sel)
            ctx.DrawGeometry(null, new Pen(Palette.AccentBrush, 2.5), Sector(sel.ring, sel.position, 0.5));
        if (Picked is { } picked)
            ctx.DrawGeometry(null, new Pen(Palette.TextBrush, 2, new DashStyle(new double[] { 2, 2 }, 0)), Sector(picked.Ring, picked.Position, 0.5));
    }
}
