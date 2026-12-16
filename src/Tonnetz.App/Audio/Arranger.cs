namespace Tonnetz.App.Audio;

/// <summary>MIDI channels used by the app. Channel 10 (index 9) is the General MIDI drum channel: the drums and the click.</summary>
public static class Channels
{
    public const int Piano = 0, Guitar = 1, Bass = 2, Live = 3, Drums = 9, Click = 9;
}

/// <summary>One note: when (in beats from the start), for how long (beats), where (MIDI channel), what (MIDI key) and how hard.</summary>
public readonly record struct PlannedNote(double Beat, double Length, int Channel, int Key, int Velocity);

/// <summary>"Bar <see cref="Bar"/> starts here" — lets the UI highlight the bar being played.</summary>
public readonly record struct PlannedMarker(double Beat, int Bar);

/// <summary>Everything to play, in beats. The engine turns beats into samples at <see cref="Bpm"/>; MIDI export into ticks.</summary>
public sealed record PlaybackPlan(IReadOnlyList<PlannedNote> Notes, IReadOnlyList<PlannedMarker> Markers, double LengthBeats, double Bpm)
{
    public static readonly PlaybackPlan Empty = new(Array.Empty<PlannedNote>(), Array.Empty<PlannedMarker>(), 0, 120);
    public double SecondsPerBeat => 60.0 / Bpm;
    public double LengthSeconds => LengthBeats * SecondsPerBeat;
}

public enum Rhythm
{
    /// <summary>One hit at the start of each bar, held for the whole bar.</summary>
    WholeBar,
    /// <summary>One hit (strum) on every beat.</summary>
    EveryBeat,
    /// <summary>Folk strum D · D U · U D U (eighths): down strokes low → high, up strokes on the top strings, softer.</summary>
    Strum,
    /// <summary>Picked eighth notes, low → high, repeating; each note rings until it is picked again.</summary>
    ArpeggioUp,
    /// <summary>Picked eighth notes up and back down (1 2 3 4 3 2 …).</summary>
    ArpeggioUpDown,
    /// <summary>Bass note on beats 1 and 3, the rest of the chord on 2 and 4 ("boom-chick").</summary>
    BassChord,
}

/// <summary>A rhythm as shown in the settings.</summary>
public sealed record RhythmOption(Rhythm Rhythm, string Name, string Hint)
{
    public static readonly IReadOnlyList<RhythmOption> All = new[]
    {
        new RhythmOption(Rhythm.WholeBar, "Hold", "one chord per bar, held"),
        new RhythmOption(Rhythm.EveryBeat, "Beats", "a strum on every beat"),
        new RhythmOption(Rhythm.Strum, "Strum", "D · D U · U D U"),
        new RhythmOption(Rhythm.ArpeggioUp, "Pick up", "notes one by one, low to high"),
        new RhythmOption(Rhythm.ArpeggioUpDown, "Pick up-down", "low to high and back"),
        new RhythmOption(Rhythm.BassChord, "Bass + chord", "bass on 1 and 3, chord on 2 and 4"),
    };

    public override string ToString() => Name;
}

/// <summary>A bar to play: its notes from low to high (string order for fretted instruments) and its length.</summary>
public sealed record PlayBar(IReadOnlyList<int> Keys, double Beats);

/// <summary>
/// Turns chords into notes in time. Pure arithmetic, no audio: the same plan is played by the engine and written
/// to MIDI files, and it is what the tests check (exact beat positions, strum spacing, lengths).
/// </summary>
public static class Arranger
{
    /// <summary>Gap left before the next hit so notes don't overlap their own re-attack (beats).</summary>
    private const double Gap = 0.02;

    /// <summary>A strum offset in milliseconds, expressed in beats at <paramref name="bpm"/>.</summary>
    public static double MsToBeats(double ms, double bpm) => ms / 1000.0 * bpm / 60.0;

    /// <summary>
    /// One chord, heard once (tapping a shape or a bar). Strummed low → high when <paramref name="strumMs"/> &gt; 0.
    /// Planned at 60 BPM, so one beat is exactly one second.
    /// </summary>
    public static PlaybackPlan Chord(IReadOnlyList<int> keys, int channel, double strumMs, double seconds = 2.4, int velocity = 96)
    {
        const double bpm = 60;
        var notes = new List<PlannedNote>(keys.Count);
        double step = MsToBeats(strumMs, bpm);
        for (int i = 0; i < keys.Count; i++)
        {
            double start = i * step;
            notes.Add(new PlannedNote(start, Math.Max(0.05, seconds - start), channel, keys[i], velocity));
        }
        return new PlaybackPlan(notes, Array.Empty<PlannedMarker>(), seconds, bpm);
    }

    /// <summary>One note (tapping a piano key or a fretboard dot).</summary>
    public static PlaybackPlan Note(int key, int channel, double seconds = 1.6, int velocity = 100)
        => new(new[] { new PlannedNote(0, seconds, channel, key, velocity) }, Array.Empty<PlannedMarker>(), seconds, 60);

    /// <summary>
    /// A progression. Each bar's chord is hit once (<see cref="Rhythm.WholeBar"/>) or on every beat
    /// (<see cref="Rhythm.EveryBeat"/>, beat 1 accented), strummed when <paramref name="strumMs"/> &gt; 0.
    /// With <paramref name="click"/> a wood-block metronome plays every beat (high on beat 1); with <paramref name="drums"/>
    /// a drum pattern plays under the chords (<see cref="Drums.Bars"/>).
    /// </summary>
    public static PlaybackPlan Progression(IReadOnlyList<PlayBar> bars, int channel, double bpm, Rhythm rhythm, double strumMs, bool click,
        DrumSettings? drums = null, IReadOnlyCollection<int>? sectionStarts = null)
    {
        var notes = new List<PlannedNote>();
        var markers = new List<PlannedMarker>(bars.Count);
        double step = MsToBeats(strumMs, bpm);
        double at = 0;
        for (int b = 0; b < bars.Count; b++)
        {
            var bar = bars[b];
            markers.Add(new PlannedMarker(at, b));
            if (bar.Keys.Count > 0) Pattern(notes, bar, at, channel, rhythm, step);

            if (click)
                for (double beat = 0; beat < bar.Beats - 1e-9; beat += 1)
                    notes.Add(new PlannedNote(at + beat, 0.1, Channels.Click, beat == 0 ? 76 : 77, beat == 0 ? 110 : 80));
            at += bar.Beats;
        }
        if (drums is not null) notes.AddRange(Drums.Bars(bars.Select(b => b.Beats).ToList(), drums, sectionStarts));
        notes.Sort((x, y) => x.Beat.CompareTo(y.Beat));
        return new PlaybackPlan(notes, markers, at, bpm);
    }

    private static void Pattern(List<PlannedNote> notes, PlayBar bar, double at, int channel, Rhythm rhythm, double step)
    {
        var keys = bar.Keys;
        double end = bar.Beats;

        void Strike(double start, double length, IEnumerable<int> chord, int velocity, double stagger)
        {
            int i = 0;
            foreach (var key in chord)
            {
                double offset = i++ * stagger;
                if (start + offset >= end) break;
                notes.Add(new PlannedNote(at + start + offset, Math.Max(0.05, Math.Min(length, end - start) - offset - Gap), channel, key, velocity));
            }
        }

        switch (rhythm)
        {
            case Rhythm.WholeBar:
                Strike(0, end, keys, 100, step);
                break;

            case Rhythm.EveryBeat:
                for (double beat = 0; beat < end - 1e-9; beat += 1)
                    Strike(beat, 1, keys, beat == 0 ? 100 : 82, step);
                break;

            case Rhythm.Strum:
            {
                // D . D U . U D U  over each 4 beats; up strokes hit the top strings only, reversed and lighter
                var hits = new (double At, bool Down, int Velocity)[]
                    { (0, true, 100), (1, true, 84), (1.5, false, 66), (2.5, false, 70), (3, true, 86), (3.5, false, 64) };
                var top = keys.Skip(Math.Max(0, keys.Count - 4)).Reverse().ToList();
                for (double cycle = 0; cycle < end - 1e-9; cycle += 4)
                    for (int h = 0; h < hits.Length; h++)
                    {
                        double start = cycle + hits[h].At;
                        if (start >= end - 1e-9) break;
                        double next = h + 1 < hits.Length ? cycle + hits[h + 1].At : cycle + 4;
                        if (hits[h].Down) Strike(start, next - start, keys, hits[h].Velocity, step);
                        else Strike(start, next - start, top, hits[h].Velocity, step * 0.7);
                    }
                break;
            }

            case Rhythm.ArpeggioUp:
            case Rhythm.ArpeggioUpDown:
            {
                var order = keys.ToList();
                if (rhythm == Rhythm.ArpeggioUpDown && keys.Count > 2)
                    order.AddRange(keys.Skip(1).Take(keys.Count - 2).Reverse());
                const double eighth = 0.5;
                // a note rings until the same note is picked again (or the bar ends)
                for (int n = 0; n * eighth < end - 1e-9; n++)
                {
                    int key = order[n % order.Count];
                    double start = n * eighth;
                    int again = 1;
                    while (again < order.Count && order[(n + again) % order.Count] != key) again++;
                    double ring = again * eighth;
                    int velocity = n == 0 ? 100 : n % 2 == 0 ? 84 : 74;
                    notes.Add(new PlannedNote(at + start, Math.Max(0.05, Math.Min(ring, end - start) - Gap), channel, key, velocity));
                }
                break;
            }

            case Rhythm.BassChord:
            {
                var upper = keys.Count > 1 ? keys.Skip(1).ToList() : keys.ToList();
                for (double beat = 0; beat < end - 1e-9; beat += 1)
                {
                    bool bassBeat = ((int)beat) % 2 == 0;
                    if (bassBeat) Strike(beat, 1, new[] { keys[0] }, beat == 0 ? 104 : 92, 0);
                    else Strike(beat, 1, upper, 76, step * 0.5);
                }
                break;
            }
        }
    }

    /// <summary>
    /// A scale played up and down in eighth notes over the chord held softly underneath — to hear how the scale
    /// sounds over that chord.
    /// </summary>
    public static PlaybackPlan ScaleOverChord(IReadOnlyList<int> scaleUp, IReadOnlyList<int> chordKeys, int channel, double bpm)
    {
        var run = scaleUp.Concat(scaleUp.Reverse().Skip(1)).ToList();
        const double eighth = 0.5;
        double length = run.Count * eighth + 1;
        var notes = chordKeys.Select(k => new PlannedNote(0, length, channel, k, 52)).ToList();
        for (int i = 0; i < run.Count; i++)
            notes.Add(new PlannedNote(i * eighth, eighth - Gap, channel, run[i], i == 0 ? 104 : 92));
        notes.Sort((x, y) => x.Beat.CompareTo(y.Beat));
        return new PlaybackPlan(notes, Array.Empty<PlannedMarker>(), length, bpm);
    }
}
