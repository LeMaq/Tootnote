namespace Tonnetz.Theory;

public sealed record ChordMatch(
    Chord Chord,
    double Score,
    double Confidence,
    IReadOnlyList<ChordTone> Omitted,
    bool IsRootless,
    string Explanation);

public sealed record ChordCompletion(Chord Chord, IReadOnlyList<ChordTone> Added, double Score)
{
    public string Description => $"add {Added.Select(a => a.Note.Name).Join(" + ")} → {Chord.Symbol}";
}

/// <summary>
/// Names chords from raw notes, in any order or inversion. For each possible root it rotates the note set and
/// checks it against every chord formula (a 12-bit subset test), allowing only the tones that standard practice omits.
/// </summary>
public static class ChordIdentifier
{
    /// <summary>Notes from lowest to highest; the first note is taken as the bass.</summary>
    public static IReadOnlyList<ChordMatch> Identify(IReadOnlyList<Note> notesLowToHigh, bool allowRootless = true, int max = 12)
    {
        var notes = DistinctByPitchClass(notesLowToHigh);
        if (notes.Count < 2) return Array.Empty<ChordMatch>();

        int set = notes.Aggregate(0, (m, n) => m | 1 << n.PitchClass);
        var bass = notes[0];
        var raw = new List<(Chord chord, double score, List<ChordTone> omitted, bool rootless)>();

        Collect(raw, notes, set, bass, slashBass: null, allowRootless);

        // Slash chords whose bass is not a chord tone: identify the upper notes, keep the bass as "/X".
        if (notes.Count >= 4)
        {
            var upper = notes.Skip(1).ToList();
            int upperSet = upper.Aggregate(0, (m, n) => m | 1 << n.PitchClass);
            if ((upperSet & 1 << bass.PitchClass) == 0)
                Collect(raw, upper, upperSet, upper[0], slashBass: bass, allowRootless: false);
        }

        var best = raw
            .GroupBy(r => r.chord.AsciiSymbol)
            .Select(g => g.OrderByDescending(r => r.score).First())
            .OrderByDescending(r => r.score)
            .Take(max)
            .ToList();

        if (best.Count == 0) return Array.Empty<ChordMatch>();
        double top = best[0].score;
        var weights = best.Select(r => Math.Exp((r.score - top) / 6.0)).ToList();
        double sum = weights.Sum();

        return best.Select((r, i) => new ChordMatch(
            r.chord, Math.Round(r.score, 2), weights[i] / sum, r.omitted, r.rootless,
            Explain(r.chord, r.omitted, r.rootless))).ToList();
    }

    public static IReadOnlyList<ChordMatch> Identify(IEnumerable<Pitch> pitches, bool allowRootless = true, int max = 12)
        => Identify(pitches.OrderBy(p => p.Midi).Select(p => p.Note).ToList(), allowRootless, max);

    /// <summary>Convenience: "G C E" or "G,C,E" (lowest first).</summary>
    public static IReadOnlyList<ChordMatch> Identify(string notes, bool allowRootless = true, int max = 12)
        => Identify(ParseNoteList(notes), allowRootless, max);

    public static IReadOnlyList<Note> ParseNoteList(string notes)
        => notes.Split(new[] { ' ', ',', '-', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(Note.Parse).ToList();

    private static void Collect(List<(Chord, double, List<ChordTone>, bool)> output, IReadOnlyList<Note> notes, int set,
        Note bass, Note? slashBass, bool allowRootless)
    {
        int count = M.PopCount(set);
        for (int r = 0; r < 12; r++)
        {
            bool rootPresent = (set & 1 << r) != 0;
            if (!rootPresent && !(allowRootless && count >= 3)) continue;
            int rel = M.RotateMask(set, -r);

            foreach (var q in ChordCatalog.All)
            {
                if (q.Family == ChordFamily.Power && count > 2) continue;
                if ((rel & ~q.Mask) != 0) continue; // a played note is not in this chord
                int missing = q.Mask & ~rel;
                int allowedMissing = q.OmittableMask | (rootPresent ? 0 : 1);
                if ((missing & ~allowedMissing) != 0) continue;

                if (!rootPresent)
                {
                    // Rootless only makes sense for 7th/6th chords whose 3rd (or sus) and 7th are played.
                    bool hasGuide = q.Seventh is { } s7 && (rel & 1 << s7.PitchClassOffset) != 0
                                    && (q.Third is not { } t3 || (rel & 1 << t3.PitchClassOffset) != 0);
                    if (!hasGuide) continue;
                }

                var root = SpellRoot(r, q, notes);
                Note? chordBass = slashBass ?? (bass.PitchClass == r ? null : bass);
                var chord = new Chord(root, q, chordBass);
                var omitted = chord.Tones.Where(t => (missing & 1 << t.Interval.PitchClassOffset) != 0).ToList();

                double score = 100 - 10 * M.PopCount(missing) + q.Commonness * 1.2;
                if (!rootPresent) score -= 30;
                if (slashBass is not null) score -= 18;
                else if (bass.PitchClass == r) score += 12;
                else
                {
                    int bassSteps = chord.ToneFor(bass.PitchClass)?.Interval.Steps ?? -1;
                    score -= M.Mod(bassSteps, 7) switch { 2 => 3, 4 => 5, 6 => 7, _ => 10 };
                }

                output.Add((chord, score, omitted, !rootPresent));
            }
        }
    }

    /// <summary>
    /// Every chord the given notes could grow into by adding 1–<paramref name="maxAdded"/> notes.
    /// C E B♭ → add G → C7; add D → C9; add A → C13 …
    /// </summary>
    public static IReadOnlyList<ChordCompletion> Completions(IReadOnlyList<Note> notesLowToHigh, int maxAdded = 2, int max = 24)
    {
        var notes = DistinctByPitchClass(notesLowToHigh);
        if (notes.Count == 0) return Array.Empty<ChordCompletion>();
        int set = notes.Aggregate(0, (m, n) => m | 1 << n.PitchClass);
        var bass = notes[0];
        var results = new List<ChordCompletion>();

        for (int r = 0; r < 12; r++)
        {
            int rel = M.RotateMask(set, -r);
            bool rootPresent = (set & 1 << r) != 0;
            foreach (var q in ChordCatalog.All)
            {
                if (q.Intervals.Count < 3) continue;
                if ((rel & ~q.Mask) != 0) continue;
                int missing = q.Mask & ~rel & ~q.OmittableMask; // the 5th etc. are optional, not "needed"
                int n = M.PopCount(missing);
                if (n == 0 || n > maxAdded) continue;               // n == 0: already a complete voicing of q

                var chord = new Chord(SpellRoot(r, q, notes), q);
                var added = chord.Tones.Where(t => (missing & 1 << t.Interval.PitchClassOffset) != 0).ToList();
                double score = q.Commonness - 3.0 * n + (rootPresent ? 3 : 0) + (bass.PitchClass == r ? 2 : 0);
                results.Add(new ChordCompletion(chord, added, score));
            }
        }

        return results.GroupBy(c => c.Chord.AsciiSymbol).Select(g => g.First())
            .OrderByDescending(c => c.Score).ThenBy(c => c.Added.Count).Take(max).ToList();
    }

    public static IReadOnlyList<ChordCompletion> Completions(string notes, int maxAdded = 2, int max = 24)
        => Completions(ParseNoteList(notes), maxAdded, max);

    private static List<Note> DistinctByPitchClass(IReadOnlyList<Note> notes)
    {
        var seen = new HashSet<int>();
        var list = new List<Note>();
        foreach (var n in notes)
            if (seen.Add(n.PitchClass)) list.Add(n);
        return list;
    }

    /// <summary>
    /// Uses the player's own spelling of the root when it was played; otherwise picks the enharmonic spelling
    /// whose chord tones agree most with how the other notes were written.
    /// </summary>
    private static Note SpellRoot(int pc, ChordQuality q, IReadOnlyList<Note> notes)
    {
        foreach (var n in notes)
            if (n.PitchClass == pc) return n;

        var written = notes.ToHashSet();
        return Note.Enharmonics(pc)
            .Where(n => Math.Abs(n.Accidental) <= 1)
            .OrderByDescending(n => q.Intervals.Count(i => written.Contains(n.Transpose(i))))
            .ThenBy(n => Math.Abs(n.Accidental))
            .ThenBy(n => n.Accidental > 0 ? 1 : 0)
            .First();
    }

    private static string Explain(Chord chord, IReadOnlyList<ChordTone> omitted, bool rootless)
    {
        var parts = new List<string> { $"{chord.Root.Name} {chord.Quality.Name.ToLowerInvariant()}" };
        if (chord.HasSlashBass) parts.Add(chord.Inversion);
        if (rootless) parts.Add($"rootless ({chord.Root.Name} not played)");
        var other = omitted.Where(o => !(rootless && o.Interval.Semitones == 0)).ToList();
        if (other.Count > 0) parts.Add("omits " + other.Select(o => o.Label).Join(", "));
        return parts.Join(" — ");
    }
}
