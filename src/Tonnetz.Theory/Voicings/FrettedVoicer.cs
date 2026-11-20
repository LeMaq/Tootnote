namespace Tonnetz.Theory;

/// <summary>How much of the chord a voicing contains.</summary>
public enum VoicingLevel
{
    /// <summary>Every tone except the ones standard practice omits (natural 5th, 9th under a 13th …).</summary>
    Full = 0,
    /// <summary>Root, 3rd, 7th, altered 5th + the two most characteristic tensions.</summary>
    Essential = 1,
    /// <summary>Root, 3rd (or sus), 7th (or 6th) only.</summary>
    Guide = 2,
    /// <summary>No root: 3rd + 7th (+ one tension). Standard for jazz comping, and the only option on some tunings.</summary>
    Rootless = 3
}

public sealed record Barre(int Fret, int FromStringIndex, int ToStringIndex);

public sealed record FrettedVoicing(
    Chord Chord,
    Tuning Tuning,
    IReadOnlyList<int?> Frets,
    IReadOnlyList<int?> Fingers,
    Barre? Barre,
    IReadOnlyList<Pitch?> Pitches,
    IReadOnlyList<string?> Labels,
    IReadOnlyList<ChordTone> Omitted,
    VoicingLevel Level,
    double Score,
    int Difficulty)
{
    /// <summary>Lowest fretted fret (open strings ignored); 0 when the shape is all open strings.</summary>
    public int MinFret => Frets.Where(f => f is > 0).Select(f => f!.Value).DefaultIfEmpty(0).Min();
    public int MaxFret => Frets.Where(f => f is > 0).Select(f => f!.Value).DefaultIfEmpty(0).Max();

    /// <summary>The fret to print next to the diagram ("5fr"): 1 when the shape fits in the first frets.</summary>
    public int BaseFret => MaxFret <= 4 ? 1 : MinFret;

    /// <summary>Tab-style string like "x32010" (low → high). Frets ≥ 10 are separated with dashes.</summary>
    public string Tab => Frets.Any(f => f >= 10)
        ? Frets.Select(f => f?.ToString() ?? "x").Join("-")
        : Frets.Select(f => f?.ToString() ?? "x").Join("");

    public IReadOnlyList<Pitch> SoundingPitches => Pitches.Where(p => p is not null).Select(p => p!.Value).OrderBy(p => p.Midi).ToList();

    public string Description
    {
        get
        {
            // the bass is the lowest *pitch*, which is not always the lowest string (open strings, re-entrant tunings)
            var low = Enumerable.Range(0, Frets.Count).Where(i => Pitches[i] is not null).MinBy(i => Pitches[i]!.Value.Midi);
            var bassLabel = Labels[low] ?? "?";
            string what = bassLabel == "1" ? "Root" : $"{bassLabel}";
            string pos = Frets.Any(f => f == 0) && MaxFret <= 4 ? "open position" : $"fret {Math.Max(1, MinFret)}";
            string lvl = Level switch
            {
                VoicingLevel.Full => "",
                VoicingLevel.Essential => " · essential tones",
                VoicingLevel.Guide => " · shell",
                _ => " · rootless"
            };
            return $"{what} on string {Tuning.StringNumber(low)} · {pos}{lvl}";
        }
    }
}

public sealed record VoicerOptions
{
    /// <summary>Highest fret the search may use.</summary>
    public int MaxFret { get; init; } = 15;
    /// <summary>Maximum distance between lowest and highest fretted note (3 = four-fret box).</summary>
    public int MaxSpan { get; init; } = 3;
    public int MaxResults { get; init; } = 24;
    /// <summary>Allow inversions (bass = any chord tone) when the chord has no slash bass.</summary>
    public bool AllowInversions { get; init; }
    /// <summary>Stop lowering the level once at least this many voicings are found.</summary>
    public int Enough { get; init; } = 8;
    public VoicingLevel LowestLevel { get; init; } = VoicingLevel.Rootless;
}

/// <summary>
/// Generates playable chord shapes for any fretted tuning by searching the fretboard — no shape is stored.
/// For each 4-fret window, each string may be muted, open, or fretted on a chord tone. Candidates must contain the
/// required tones, have the right bass, and be fingerable (≤ 4 fingers, with barre detection). They are ranked by
/// stretch, finger count, inner muted strings, position and fullness. If no full voicing exists the requirement is
/// relaxed step by step (Full → Essential → Guide → Rootless), so every chord on every tuning gets a diagram.
/// </summary>
public static class FrettedVoicer
{
    public static IReadOnlyList<FrettedVoicing> Voicings(Chord chord, Tuning tuning, VoicerOptions? options = null)
    {
        var opt = options ?? new VoicerOptions();
        var found = new Dictionary<string, FrettedVoicing>();

        foreach (VoicingLevel level in Enum.GetValues<VoicingLevel>())
        {
            if (level > opt.LowestLevel) break;
            if (found.Count >= opt.Enough) break;
            if (level == VoicingLevel.Essential && SameRequirement(chord, VoicingLevel.Full, VoicingLevel.Essential)) continue;
            if (level == VoicingLevel.Guide && SameRequirement(chord, VoicingLevel.Essential, VoicingLevel.Guide)) continue;
            foreach (var v in Search(chord, tuning, opt, level))
                found.TryAdd(v.Tab, v);
        }

        return Diversify(found.Values.OrderByDescending(v => v.Score).ToList(), opt.MaxResults);
    }

    /// <summary>The single best shape (or null if the tuning can't play the chord at all).</summary>
    public static FrettedVoicing? Best(Chord chord, Tuning tuning, VoicerOptions? options = null)
        => Voicings(chord, tuning, options).FirstOrDefault();

    private static bool SameRequirement(Chord chord, VoicingLevel a, VoicingLevel b) => RequiredMask(chord, a) == RequiredMask(chord, b);

    /// <summary>Pitch classes (absolute) a voicing must contain at a given level.</summary>
    internal static int RequiredMask(Chord chord, VoicingLevel level)
    {
        var q = chord.Quality;
        IEnumerable<Interval> req = level switch
        {
            VoicingLevel.Full => q.Intervals.Except(q.Omittable),
            VoicingLevel.Essential => q.GuideTones.Concat(ColorPriority(q).Take(2)),
            VoicingLevel.Guide => q.GuideTones,
            _ => q.GuideTones.Where(i => i.Semitones != 0).Concat(ColorPriority(q).Take(1))
        };
        var list = req.ToList();
        if (list.Count == 0) list.Add(Interval.P1);
        return list.Aggregate(0, (m, i) => m | 1 << M.Mod(chord.Root.PitchClass + i.Semitones, 12));
    }

    /// <summary>Tensions in order of how much they define the sound: alterations first, then the highest extension.</summary>
    private static IEnumerable<Interval> ColorPriority(ChordQuality q)
    {
        var colors = q.ColorTones.Where(c => !q.GuideTones.Contains(c)).ToList();
        return colors.OrderByDescending(c => c.Alteration != 0 ? 1 : 0).ThenByDescending(c => c.Steps);
    }

    private static IEnumerable<FrettedVoicing> Search(Chord chord, Tuning tuning, VoicerOptions opt, VoicingLevel level)
    {
        int n = tuning.StringCount;
        int allowed = chord.Mask;
        int required = RequiredMask(chord, level);
        if (chord.Bass is { } sb) required |= 1 << sb.PitchClass;
        int requiredCount = M.PopCount(required);
        if (requiredCount > n) yield break;

        int? bassPc = level == VoicingLevel.Rootless ? null
            : chord.Bass?.PitchClass ?? (opt.AllowInversions ? null : chord.Root.PitchClass);
        int minSounding = Math.Max(requiredCount, Math.Min(n, n >= 6 ? 3 : 2));
        if (chord.Quality.Intervals.Count >= 4 && n >= 6) minSounding = Math.Max(minSounding, 4);
        minSounding = Math.Min(minSounding, n);

        var openPc = tuning.Strings.Select(s => M.Mod(s.Midi, 12)).ToArray();
        var seen = new HashSet<string>();
        var frets = new int[n];

        for (int w = 1; w + opt.MaxSpan <= Math.Max(opt.MaxFret, 1 + opt.MaxSpan); w++)
        {
            // options per string: -1 muted, 0 open, or a fret in [w, w + span] on a chord tone
            var optionsPerString = new List<int>[n];
            for (int s = 0; s < n; s++)
            {
                var o = new List<int> { -1 };
                if ((allowed & 1 << openPc[s]) != 0) o.Add(0);
                for (int f = w; f <= w + opt.MaxSpan && f <= tuning.Frets; f++)
                    if ((allowed & 1 << M.Mod(openPc[s] + f, 12)) != 0) o.Add(f);
                optionsPerString[s] = o;
            }

            var results = new List<FrettedVoicing>();
            Recurse(0, 0, 0);
            foreach (var r in results) yield return r;

            void Recurse(int s, int covered, int sounding)
            {
                // prune: not enough strings left to cover the missing required tones
                int missing = M.PopCount(required & ~covered);
                if (missing > n - s) return;
                if (sounding + (n - s) < minSounding) return;
                if (s == n)
                {
                    if ((covered & required) != required || sounding < minSounding) return;
                    var key = string.Join(",", frets);
                    if (!seen.Add(key)) return;
                    var v = Evaluate(chord, tuning, frets, level, bassPc, w);
                    if (v is not null) results.Add(v);
                    return;
                }
                foreach (var f in optionsPerString[s])
                {
                    frets[s] = f;
                    int c = f < 0 ? covered : covered | 1 << M.Mod(openPc[s] + f, 12);
                    Recurse(s + 1, c, sounding + (f < 0 ? 0 : 1));
                }
            }
        }
    }

    private static FrettedVoicing? Evaluate(Chord chord, Tuning tuning, int[] frets, VoicingLevel level, int? bassPc, int window)
    {
        _ = window;
        return EvaluateCore(chord, tuning, frets, level, bassPc);
    }

    /// <summary>
    /// Low interval limits (orchestration rule of thumb): the lowest MIDI note at which each interval between
    /// adjacent voices still sounds clear. Below these, close intervals turn to mud (e.g. a M3 under B♭2 = 116.54 Hz).
    /// Index = semitones (1–11).
    /// </summary>
    private static readonly int[] LowIntervalLimit = { 0, 52, 51, 48, 46, 45, 47, 34, 41, 41, 41, 41 };

    internal static int LowIntervalViolations(IEnumerable<int> midiNotes)
    {
        var sorted = midiNotes.Distinct().OrderBy(m => m).ToList();
        int v = 0;
        for (int i = 0; i + 1 < sorted.Count; i++)
        {
            int gap = sorted[i + 1] - sorted[i];
            if (gap is > 0 and < 12 && sorted[i] < LowIntervalLimit[gap]) v++;
        }
        return v;
    }

    private static FrettedVoicing? EvaluateCore(Chord chord, Tuning tuning, int[] frets, VoicingLevel level, int? bassPc)
    {
        int n = frets.Length;
        var pitchesMidi = new int?[n];
        for (int s = 0; s < n; s++) pitchesMidi[s] = frets[s] < 0 ? null : tuning.Strings[s].Midi + frets[s];

        // Bass = actually lowest sounding note (works for re-entrant tunings too)
        int lowestMidi = pitchesMidi.Where(p => p is not null).Min(p => p!.Value);
        if (bassPc is { } bp && M.Mod(lowestMidi, 12) != bp) return null;

        // muted strings: only allowed outside the sounding range, plus at most one inside it
        int firstS = Array.FindIndex(frets, f => f >= 0);
        int lastS = Array.FindLastIndex(frets, f => f >= 0);
        int innerMutes = 0;
        for (int s = firstS; s <= lastS; s++) if (frets[s] < 0) innerMutes++;
        if (innerMutes > 1) return null;

        var fretted = Enumerable.Range(0, n).Where(s => frets[s] > 0).Select(s => (s, f: frets[s])).ToList();
        int opens = Enumerable.Range(0, n).Count(s => frets[s] == 0);
        var fingers = new int?[n];
        for (int s = 0; s < n; s++) fingers[s] = frets[s] < 0 ? null : frets[s] == 0 ? 0 : null;
        Barre? barre = null;
        int span = 0;

        if (fretted.Count > 0)
        {
            int minF = fretted.Min(x => x.f);
            span = fretted.Max(x => x.f) - minF;
            // Try plain fingering and a barre on the lowest fret; keep whichever needs fewer fingers.
            var plain = (int?[])fingers.Clone();
            bool plainOk = AssignFingers(fretted, minF, plain, useBarre: false);
            int?[]? barred = null;
            Barre? candidate = null;
            var atMin = fretted.Where(x => x.f == minF).Select(x => x.s).ToList();
            if (atMin.Count >= 2)
            {
                int from = atMin.Min(), to = atMin.Max();
                bool clear = true;
                for (int s = from; s <= to; s++)
                    if (frets[s] < minF) clear = false; // an open or muted string under the barre would sound wrong
                if (clear)
                {
                    candidate = new Barre(minF, from, to);
                    barred = (int?[])fingers.Clone();
                    if (!AssignFingers(fretted, minF, barred, useBarre: true, candidate)) barred = null;
                }
            }
            int Count(int?[] f) => f.Where(x => x is > 0).Distinct().Count();
            if (!plainOk && barred is null) return null;
            if (barred is not null && (!plainOk || Count(barred) < Count(plain)))
            {
                fingers = barred;
                barre = candidate;
            }
            else fingers = plain;
        }

        // labels + spelled pitches
        var toneByPc = chord.Tones.GroupBy(t => t.Note.PitchClass).ToDictionary(g => g.Key, g => g.First());
        var labels = new string?[n];
        var pitches = new Pitch?[n];
        for (int s = 0; s < n; s++)
        {
            if (pitchesMidi[s] is not { } midi) continue;
            int pc = M.Mod(midi, 12);
            if (toneByPc.TryGetValue(pc, out var tone))
            {
                labels[s] = tone.Label;
                pitches[s] = Pitch.FromMidi(midi, tone.Note);
            }
            else
            {
                var b = chord.Bass ?? Note.Conventional(pc);
                labels[s] = b.Name;
                pitches[s] = Pitch.FromMidi(midi, b);
            }
        }

        int coveredMask = pitchesMidi.Where(p => p is not null).Aggregate(0, (m, p) => m | 1 << M.Mod(p!.Value, 12));
        var omitted = chord.Tones.Where(t => (coveredMask & 1 << t.Note.PitchClass) == 0).ToList();
        int sounding = pitchesMidi.Count(p => p is not null);
        int fingersUsed = fingers.Where(f => f is > 0).Distinct().Count();

        // a doubled 7th sounds muddy (doubled 3rds are normal in open-position triads)
        int seventhPc = chord.Quality.Seventh is { } t7 ? M.Mod(chord.Root.PitchClass + t7.Semitones, 12) : -1;
        int doubled = Math.Max(0, pitchesMidi.Count(p => p is { } x && M.Mod(x, 12) == seventhPc) - 1);
        int maxFret = fretted.Count > 0 ? fretted.Max(x => x.f) : 0;
        bool fourFingerNoBarre = barre is null && fingersUsed >= 4;
        int muddy = LowIntervalViolations(pitchesMidi.Where(x => x is not null).Select(x => x!.Value));
        int topMutes = n - 1 - lastS; // muted strings above the highest sounding one

        double score = 10
                       - 0.9 * span
                       - 0.45 * fingersUsed
                       - 2.5 * innerMutes
                       - (barre is null ? 0 : barre.ToStringIndex - barre.FromStringIndex >= 3 ? 0.6 : 0.3)
                       - (fourFingerNoBarre ? 0.8 : 0)
                       - 0.06 * (fretted.Count > 0 ? fretted.Min(x => x.f) : 0)
                       + 0.45 * sounding
                       + (maxFret <= 4 ? 0.4 : -0.7) * opens
                       - 0.4 * omitted.Count
                       - 2.0 * (int)level
                       - 0.6 * doubled
                       - 0.7 * muddy
                       - 0.3 * topMutes;

        int difficulty = 1 + (fingersUsed >= 4 ? 1 : 0) + (barre is not null ? 1 : 0) + (span >= 3 ? 1 : 0) + (innerMutes > 0 ? 1 : 0);

        return new FrettedVoicing(chord, tuning, frets.Select(f => f < 0 ? (int?)null : f).ToList(), fingers.ToList(), barre,
            pitches.ToList(), labels.ToList(), omitted, level, Math.Round(score, 3), Math.Clamp(difficulty, 1, 5));
    }

    /// <summary>
    /// Assigns fingers 1–4 in order of fret (then string), never using a lower finger on a higher fret.
    /// With a barre, finger 1 holds every string from the barre's first to last string at the barre fret.
    /// </summary>
    private static bool AssignFingers(List<(int s, int f)> fretted, int minF, int?[] fingers, bool useBarre, Barre? barre = null)
    {
        int prev = 0;
        foreach (var (s, f) in fretted.OrderBy(x => x.f).ThenBy(x => x.s))
        {
            if (useBarre && barre is not null && f == barre.Fret && s >= barre.FromStringIndex && s <= barre.ToStringIndex)
            {
                fingers[s] = 1;
                prev = Math.Max(prev, 1);
                continue;
            }
            int finger = Math.Max(prev + 1, f - minF + 1);
            if (finger > 4) return false;
            fingers[s] = finger;
            prev = finger;
        }
        return true;
    }

    /// <summary>Keeps the best shape from each (bass string, neck region) group first, so results cover the whole neck.</summary>
    private static IReadOnlyList<FrettedVoicing> Diversify(List<FrettedVoicing> sorted, int max)
    {
        var groups = sorted
            .GroupBy(v => (bass: v.Frets.ToList().FindIndex(f => f is not null), region: v.MaxFret <= 4 ? 0 : 1 + (v.MinFret - 1) / 3))
            .Select(g => new Queue<FrettedVoicing>(g))
            .OrderByDescending(q => q.Peek().Score)
            .ToList();
        var result = new List<FrettedVoicing>();
        while (result.Count < max && groups.Any(q => q.Count > 0))
        {
            var round = groups.Where(q => q.Count > 0).Select(q => q.Dequeue()).OrderByDescending(v => v.Score);
            foreach (var v in round)
            {
                if (result.Count >= max) break;
                result.Add(v);
            }
        }
        return result;
    }
}

public sealed record FretPosition(int StringIndex, int Fret, Pitch Pitch, string Label, bool IsRoot);

/// <summary>Every place on the neck where a chord's (or scale's) notes can be played — for bass lines and soloing.</summary>
public static class FretboardMap
{
    public static IReadOnlyList<FretPosition> ForChord(Chord chord, Tuning tuning, int maxFret = 15)
    {
        var tones = chord.Tones.GroupBy(t => t.Note.PitchClass).ToDictionary(g => g.Key, g => g.First());
        return Map(tuning, maxFret, pc => tones.TryGetValue(pc, out var t) ? (t.Note, t.Label, t.Interval.Semitones == 0) : null);
    }

    public static IReadOnlyList<FretPosition> ForScale(Scale scale, Tuning tuning, int maxFret = 15)
    {
        var tones = scale.Type.Intervals.Zip(scale.Notes).GroupBy(x => x.Second.PitchClass).ToDictionary(g => g.Key, g => g.First());
        return Map(tuning, maxFret, pc => tones.TryGetValue(pc, out var t) ? (t.Second, t.First.Degree, t.First.Semitones == 0) : null);
    }

    private static IReadOnlyList<FretPosition> Map(Tuning tuning, int maxFret, Func<int, (Note note, string label, bool root)?> lookup)
    {
        var list = new List<FretPosition>();
        for (int s = 0; s < tuning.StringCount; s++)
            for (int f = 0; f <= Math.Min(maxFret, tuning.Frets); f++)
            {
                int midi = tuning.Strings[s].Midi + f;
                if (lookup(M.Mod(midi, 12)) is { } hit)
                    list.Add(new FretPosition(s, f, Pitch.FromMidi(midi, hit.note), hit.label, hit.root));
            }
        return list;
    }
}
