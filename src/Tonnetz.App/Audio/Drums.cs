namespace Tonnetz.App.Audio;

/// <summary>General MIDI percussion keys (channel 10) used by the drum patterns.</summary>
public static class GmDrum
{
    public const int Sticks = 31, Kick = 36, SideStick = 37, Snare = 38, Clap = 39, FloorTom = 43, ClosedHat = 42,
        PedalHat = 44, LowTom = 45, OpenHat = 46, MidTom = 47, Crash = 49, HighTom = 50, Ride = 51, RideBell = 53, Shaker = 70;
}

public enum DrumStyle { Rock, Pop, Funk, Disco, HalfTime, HipHop, Shuffle, Swing, Bossa, Reggae, Ballad, Waltz }

public enum DrumIntensity { Soft, Groove, Busy }

/// <summary>A drum style as shown in the drums panel, with the swing it sounds right with (0.5 = straight).</summary>
public sealed record DrumStyleOption(DrumStyle Style, string Name, double Swing)
{
    public static readonly IReadOnlyList<DrumStyleOption> All = new[]
    {
        new DrumStyleOption(DrumStyle.Rock, "Rock", 0.5),
        new DrumStyleOption(DrumStyle.Pop, "Pop", 0.5),
        new DrumStyleOption(DrumStyle.Funk, "Funk", 0.54),
        new DrumStyleOption(DrumStyle.Disco, "Disco", 0.5),
        new DrumStyleOption(DrumStyle.HalfTime, "Half-time", 0.5),
        new DrumStyleOption(DrumStyle.HipHop, "Hip-hop", 0.58),
        new DrumStyleOption(DrumStyle.Shuffle, "Shuffle", 0.66),
        new DrumStyleOption(DrumStyle.Swing, "Swing", 0.66),
        new DrumStyleOption(DrumStyle.Bossa, "Bossa", 0.5),
        new DrumStyleOption(DrumStyle.Reggae, "Reggae", 0.56),
        new DrumStyleOption(DrumStyle.Ballad, "Ballad", 0.5),
        new DrumStyleOption(DrumStyle.Waltz, "Waltz", 0.5),
    };

    public static DrumStyleOption Of(DrumStyle style) => All.First(o => o.Style == style);
    public override string ToString() => Name;
}

/// <summary>A drum kit of the SoundFont: a program on the percussion channel (GS bank 128).</summary>
public sealed record DrumKitOption(int Program, string Name)
{
    public static readonly IReadOnlyList<DrumKitOption> All = new[]
    {
        new DrumKitOption(0, "Standard"),
        new DrumKitOption(8, "Room"),
        new DrumKitOption(16, "Power"),
        new DrumKitOption(24, "Electronic"),
        new DrumKitOption(25, "808 / 909"),
        new DrumKitOption(32, "Jazz"),
        new DrumKitOption(40, "Brushes"),
    };

    public override string ToString() => Name;
}

/// <summary>How the drums play under the chords. <see cref="Swing"/>: where the off-beat eighth falls, 0.5 (straight) … 0.75.</summary>
public sealed record DrumSettings(
    DrumStyle Style = DrumStyle.Rock,
    DrumIntensity Intensity = DrumIntensity.Groove,
    double Swing = 0.5,
    int FillEvery = 0,
    bool FillAtEnd = true,
    bool Crash = true,
    bool FillBeforeSections = true);

/// <summary>Where a hit is drawn in the drum lane.</summary>
public enum DrumRow { Cymbal, Snare, Kick }

/// <summary>A drum hit for drawing: when (beats), which row, how hard (0…1), and whether it is a fill or a crash.</summary>
public readonly record struct DrumHit(double Beat, DrumRow Row, double Strength, bool Accent);

/// <summary>One line of the pattern preview: its 16 steps, 0 (rest) … 1 (accent).</summary>
public sealed record DrumGridRow(string Name, DrumRow Row, IReadOnlyList<double> Steps);

/// <summary>
/// Drum patterns in time. Like <see cref="Arranger"/> this is arithmetic only: the same notes are played by the
/// engine, written to MIDI files and checked by the tests. A pattern is a row of steps per drum, four steps a beat
/// (sixteenths): <c>X</c> accent, <c>x</c> normal, <c>o</c> ghost, <c>.</c> rest. Bars of any length use the
/// pattern from its start, repeated or cut. Swing moves the off-beat eighth (and the sixteenths around it) later.
/// </summary>
public static class Drums
{
    private const int StepsPerBeat = 4;

    private static readonly Dictionary<DrumStyle, (int Key, string Steps)[]> Patterns = new()
    {
        [DrumStyle.Rock] = new[]
        {
            (GmDrum.ClosedHat, "X.x.X.x.X.x.X.x."),
            (GmDrum.Snare,     "....X.......X..."),
            (GmDrum.Kick,      "X.......X.x....."),
        },
        [DrumStyle.Pop] = new[]
        {
            (GmDrum.ClosedHat, "XoxoXoxoXoxoXoxo"),
            (GmDrum.Snare,     "....X.......X..."),
            (GmDrum.Kick,      "X.....x.X.......") ,
        },
        [DrumStyle.Funk] = new[]
        {
            (GmDrum.ClosedHat, "XoxoXoxoXoxoXo.o"),
            (GmDrum.OpenHat,   "..............x."),
            (GmDrum.Snare,     "....X..o.o..X..o"),
            (GmDrum.Kick,      "X.x....x..x....."),
        },
        [DrumStyle.Disco] = new[]
        {
            (GmDrum.ClosedHat, "x...x...x...x..."),
            (GmDrum.OpenHat,   "..x...x...x...x."),
            (GmDrum.Snare,     "....X.......X..."),
            (GmDrum.Kick,      "X...X...X...X..."),
        },
        [DrumStyle.HalfTime] = new[]
        {
            (GmDrum.ClosedHat, "X.x.x.x.X.x.x.x."),
            (GmDrum.Snare,     "........X......."),
            (GmDrum.Kick,      "X.....x...x....."),
        },
        [DrumStyle.HipHop] = new[]
        {
            (GmDrum.ClosedHat, "x.x.x.x.x.x.x.x."),
            (GmDrum.Snare,     "....X.......X..."),
            (GmDrum.Kick,      "X......xX.x....."),
        },
        [DrumStyle.Shuffle] = new[]
        {
            (GmDrum.ClosedHat, "X.x.X.x.X.x.X.x."),
            (GmDrum.Snare,     "....X.......X..."),
            (GmDrum.Kick,      "X.....x.X.....x."),
        },
        [DrumStyle.Swing] = new[]
        {
            (GmDrum.Ride,      "X...x.x.X...x.x."),
            (GmDrum.PedalHat,  "....x.......x..."),
            (GmDrum.Snare,     ".......o.......o"),
            (GmDrum.Kick,      "o...o...o...o..."),
        },
        [DrumStyle.Bossa] = new[]
        {
            (GmDrum.ClosedHat, "x.x.x.x.x.x.x.x."),
            (GmDrum.SideStick, "x..x..x...x..x.."),
            (GmDrum.Kick,      "X..xX..xX..xX..x"),
        },
        [DrumStyle.Reggae] = new[]
        {
            (GmDrum.ClosedHat, "x.x.x.x.x.x.x.x."),
            (GmDrum.SideStick, "........X......."),
            (GmDrum.Kick,      "........X......."),
        },
        [DrumStyle.Ballad] = new[]
        {
            (GmDrum.ClosedHat, "x.x.x.x.x.x.x.x."),
            (GmDrum.SideStick, "....x.......x..."),
            (GmDrum.Kick,      "X.......X.x....."),
        },
        [DrumStyle.Waltz] = new[]                  // 3 beats (12 steps)
        {
            (GmDrum.ClosedHat, "x...x...x..."),
            (GmDrum.Snare,     "....x...x..."),
            (GmDrum.Kick,      "X..........."),
        },
    };

    public static DrumRow RowOf(int key) => key switch
    {
        GmDrum.Kick or 35 => DrumRow.Kick,
        GmDrum.Snare or GmDrum.SideStick or GmDrum.Clap or 40 or GmDrum.FloorTom or GmDrum.LowTom or GmDrum.MidTom or GmDrum.HighTom or 41 or 48 => DrumRow.Snare,
        _ => DrumRow.Cymbal,
    };

    private static int Velocity(char c) => c switch { 'X' => 112, 'x' => 92, 'o' => 50, _ => 0 };

    /// <summary>
    /// The groove of a bar as steps (sixteenths from the bar start), before swing: the style's pattern changed for
    /// the intensity. Soft: no ghost notes, hats on eighths, side stick instead of snare. Busy: sixteenth hats,
    /// an open hat on the "and" of 4 (more notes, not harder ones: density alone makes it about 2 dB louder).
    /// </summary>
    private static IEnumerable<(int Step, int Key, int Velocity)> Groove(DrumStyle style, DrumIntensity intensity, int steps)
    {
        var rows = Patterns[style];
        bool swung = DrumStyleOption.Of(style).Swing >= 0.6;
        bool hasOpenHat = rows.Any(r => r.Key == GmDrum.OpenHat);
        for (int i = 0; i < steps; i++)
        {
            foreach (var (key, pattern) in rows)
            {
                char c = pattern[i % pattern.Length];
                int k = key, v = Velocity(c);
                bool hat = key is GmDrum.ClosedHat or GmDrum.Ride;
                switch (intensity)
                {
                    case DrumIntensity.Soft:
                        if (c == 'o') v = 0;
                        if (key is GmDrum.ClosedHat or GmDrum.OpenHat && i % 2 == 1) v = 0;
                        if (key == GmDrum.OpenHat) k = GmDrum.ClosedHat;
                        if (key == GmDrum.Snare) k = GmDrum.SideStick;
                        v = v * 4 / 5;
                        break;
                    case DrumIntensity.Busy:
                        if (hat && v == 0 && !swung && key == GmDrum.ClosedHat && pattern.Length == 16) v = 46;
                        if (key == GmDrum.ClosedHat && !hasOpenHat && pattern.Length == 16 && i % 16 == 14) { k = GmDrum.OpenHat; v = Math.Max(v, 88); }
                        break;
                }
                if (v > 0) yield return (i, k, v);
            }
        }
    }

    /// <summary>Beat position of a step after swing: the off-beat eighth moves to <paramref name="swing"/> of the beat.</summary>
    public static double SwungBeat(int step, double swing)
    {
        int beat = step / StepsPerBeat, sub = step % StepsPerBeat;
        double s = Math.Clamp(swing, 0.5, 0.75);
        double within = sub switch { 0 => 0, 1 => s / 2, 2 => s, _ => s + (1 - s) / 2 };
        return beat + within;
    }

    private static double LengthOf(int key) => key switch
    {
        GmDrum.Crash => 2,
        GmDrum.Ride => 1,
        GmDrum.OpenHat => 0.5,
        _ => 0.25,
    };

    /// <summary>A small, repeatable variation of loudness, so the same hit is not identical every time (±4).</summary>
    private static int Humanize(int velocity, int bar, int step, int key)
    {
        int h = ((bar * 31 + step * 17 + key * 7) % 9) - 4;
        return Math.Clamp(velocity + h, 1, 127);
    }

    /// <summary>
    /// Drum notes for bars of the given lengths (beats). The last bar gets a fill when <see cref="DrumSettings.FillAtEnd"/>
    /// (it leads into bar 1 again when looping), every <see cref="DrumSettings.FillEvery"/> bars, and the bar before each
    /// of <paramref name="sectionStarts"/> (bar indexes where a verse, chorus … begins); a crash marks bar 1 and the bar after each fill.
    /// </summary>
    public static List<PlannedNote> Bars(IReadOnlyList<double> barBeats, DrumSettings s, IReadOnlyCollection<int>? sectionStarts = null)
    {
        var notes = new List<PlannedNote>();
        double at = 0;
        bool afterFill = false;
        for (int b = 0; b < barBeats.Count; b++)
        {
            double beats = barBeats[b];
            bool fill = beats >= 2 && (
                (s.FillEvery > 0 && (b + 1) % s.FillEvery == 0) ||
                (s.FillBeforeSections && sectionStarts is not null && b + 1 < barBeats.Count && sectionStarts.Contains(b + 1)) ||
                (s.FillAtEnd && b == barBeats.Count - 1 && barBeats.Count >= 2));
            bool crash = s.Crash && (b == 0 || afterFill);
            Bar(notes, at, beats, b, s, fill, crash);
            afterFill = fill;
            at += beats;
        }
        notes.Sort((x, y) => x.Beat.CompareTo(y.Beat));
        return notes;
    }

    /// <summary>How many beats a fill takes at the end of a bar.</summary>
    public static double FillBeats(DrumIntensity intensity, double barBeats) =>
        Math.Min(intensity == DrumIntensity.Busy ? 2 : 1, barBeats / 2);

    private static void Bar(List<PlannedNote> notes, double at, double beats, int bar, DrumSettings s, bool fill, bool crash)
    {
        int steps = (int)Math.Round(beats * StepsPerBeat);
        double fillBeats = fill ? FillBeats(s.Intensity, beats) : 0;
        int fillFrom = fill ? steps - (int)Math.Round(fillBeats * StepsPerBeat) : steps;
        bool kickOnOne = false;

        foreach (var (step, key, velocity) in Groove(s.Style, s.Intensity, steps))
        {
            if (step >= fillFrom) continue;
            if (crash && step == 0 && key is GmDrum.ClosedHat or GmDrum.Ride) continue;   // the crash takes the first cymbal
            if (step == 0 && key == GmDrum.Kick) kickOnOne = true;
            notes.Add(new PlannedNote(at + SwungBeat(step, s.Swing), LengthOf(key), Channels.Drums, key, Humanize(velocity, bar, step, key)));
        }

        if (crash)
        {
            notes.Add(new PlannedNote(at, LengthOf(GmDrum.Crash), Channels.Drums, GmDrum.Crash, s.Intensity == DrumIntensity.Soft ? 88 : 108));
            if (!kickOnOne) notes.Add(new PlannedNote(at, 0.25, Channels.Drums, GmDrum.Kick, 100));
        }

        if (fill)
        {
            // around the kit, high to low, getting louder; soft fills play eighths
            int count = steps - fillFrom, every = s.Intensity == DrumIntensity.Soft ? 2 : 1;
            int[] toms = { GmDrum.Snare, GmDrum.HighTom, GmDrum.MidTom, GmDrum.FloorTom };
            for (int i = 0; i < count; i += every)
            {
                int step = fillFrom + i;
                int key = toms[Math.Min(toms.Length - 1, i * toms.Length / count)];
                int velocity = 72 + 40 * i / Math.Max(1, count - 1);
                if (s.Intensity == DrumIntensity.Soft) velocity = velocity * 4 / 5;
                notes.Add(new PlannedNote(at + SwungBeat(step, s.Swing), 0.25, Channels.Drums, key, Humanize(velocity, bar, step, key)));
            }
            notes.Add(new PlannedNote(at + SwungBeat(fillFrom, s.Swing), 0.25, Channels.Drums, GmDrum.Kick, 96));
        }
    }

    /// <summary>A count-in before the music: sticks on every beat, the first one louder.</summary>
    public static PlaybackPlan CountIn(double bpm, double beats = 4)
    {
        int n = Math.Max(1, (int)Math.Round(beats));
        var notes = Enumerable.Range(0, n)
            .Select(i => new PlannedNote(i, 0.25, Channels.Drums, GmDrum.Sticks, i == 0 ? 112 : 92)).ToList();
        return new PlaybackPlan(notes, Array.Empty<PlannedMarker>(), n, bpm);
    }

    /// <summary>Two bars to hear the style: a crash on bar 1, a fill at the end of bar 2.</summary>
    public static PlaybackPlan Preview(DrumSettings s, double bpm)
    {
        double beats = s.Style == DrumStyle.Waltz ? 3 : 4;
        var notes = Bars(new[] { beats, beats }, s with { FillEvery = 0, FillAtEnd = true });
        return new PlaybackPlan(notes, Array.Empty<PlannedMarker>(), beats * 2 + 1, bpm);
    }

    /// <summary>The groove of one bar as a step grid (no fill, no crash), for the drums panel.</summary>
    public static IReadOnlyList<DrumGridRow> Grid(DrumStyle style, DrumIntensity intensity)
    {
        int steps = style == DrumStyle.Waltz ? 12 : 16;
        var hits = Groove(style, intensity, steps).ToList();
        DrumGridRow RowFor(string name, DrumRow row)
        {
            var cells = new double[steps];
            foreach (var (step, key, velocity) in hits.Where(h => RowOf(h.Key) == row))
                cells[step] = Math.Max(cells[step], velocity / 112.0);
            return new DrumGridRow(name, row, cells);
        }
        return new[] { RowFor("Cymbals", DrumRow.Cymbal), RowFor("Snare", DrumRow.Snare), RowFor("Kick", DrumRow.Kick) };
    }

    /// <summary>Drum notes as hits to draw.</summary>
    public static IReadOnlyList<DrumHit> Hits(IEnumerable<PlannedNote> notes) => notes
        .Where(n => n.Channel == Channels.Drums)
        .Select(n => new DrumHit(n.Beat, RowOf(n.Key), n.Velocity / 127.0,
            n.Key is GmDrum.Crash or GmDrum.HighTom or GmDrum.MidTom or GmDrum.FloorTom or GmDrum.LowTom))
        .ToList();
}
