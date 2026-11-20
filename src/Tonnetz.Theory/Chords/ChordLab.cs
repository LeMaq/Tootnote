namespace Tonnetz.Theory;

public enum ChordChangeKind { Add, Drop, Move }

/// <summary>
/// One chord reached from another by changing a single note: adding one, dropping one, or moving one by a step.
/// <see cref="FromPc"/> / <see cref="ToPc"/> are the pitch classes involved (−1 when none), so a voicing can be changed
/// in place to hear exactly that one note move.
/// </summary>
public sealed record ChordChange(
    ChordChangeKind Kind,
    Chord From,
    Chord To,
    int FromPc,
    int ToPc,
    int Semitones,
    string Degree,
    string Change,
    string Explanation,
    string? Transform,
    double Score)
{
    public override string ToString() => $"{Change} → {To.Symbol}: {Explanation}";
}

/// <summary>
/// The neighbourhood of a chord: every named chord one note away. This is the idea behind the Tonnetz itself —
/// chords that share all but one note sound closely related, and moving one voice by a semitone or a tone
/// (the neo-Riemannian P, L and R moves between major and minor triads) is the smoothest change there is.
/// </summary>
public static class ChordLab
{
    public static IReadOnlyList<ChordChange> Neighbours(Chord chord, int max = 60)
    {
        var from = chord.WithBass(null);
        var list = new List<ChordChange>();

        // ── add a note (same root, exactly one more pitch class) ──
        for (int rel = 1; rel < 12; rel++)
        {
            if ((from.Quality.Mask & 1 << rel) != 0) continue;
            var q = ChordCatalog.FindByMask(from.Quality.Mask | 1 << rel).OrderByDescending(x => x.Commonness).FirstOrDefault();
            if (q is null) continue;
            var to = new Chord(from.Root, q);
            int pc = Mod(from.Root.PitchClass + rel);
            if (to.ToneFor(pc) is not { } t) continue;
            list.Add(new ChordChange(ChordChangeKind.Add, from, to, -1, pc, 0, t.Label,
                $"+ {t.Note.Name}", $"adds the {Word(t.Interval)} — {q.Name}", null, q.Commonness));
        }

        var tones = from.Tones;
        // ── drop a note ──
        foreach (var t in tones)
        {
            if (t.Interval.Semitones == 0 || tones.Count < 3) continue;
            var rest = tones.Where(x => x.Interval != t.Interval).Select(x => x.Note).ToList();
            if (Name(from.Root, from.Quality.Mask & ~(1 << t.Interval.PitchClassOffset), rest) is not { } to) continue;
            if (to.Quality.Intervals.Count < 2 || to.AsciiSymbol == from.AsciiSymbol) continue;
            list.Add(new ChordChange(ChordChangeKind.Drop, from, to, t.Note.PitchClass, -1, 0, t.Label,
                $"− {t.Note.Name}", $"drops the {Word(t.Interval)} — {to.Quality.Name}", null, to.Quality.Commonness - 1));
        }

        // ── move a note by a semitone (and the R move by a tone) ──
        foreach (var t in tones)
            foreach (int d in new[] { -1, 1, -2, 2 })
            {
                int pc = Mod(t.Note.PitchClass + d);
                if (tones.Any(x => x.Note.PitchClass == pc)) continue;
                var moved = Respell(t.Note, d, pc);
                var notes = tones.Select(x => x.Interval == t.Interval ? moved : x.Note).ToList();
                Chord? to;
                if (t.Interval.Semitones != 0)
                {
                    int mask = (from.Quality.Mask & ~(1 << t.Interval.PitchClassOffset)) | 1 << Mod(pc - from.Root.PitchClass);
                    to = Name(from.Root, mask, notes);
                }
                else to = Name(null, 0, notes);
                if (to is null || to.AsciiSymbol == from.AsciiSymbol) continue;
                string? transform = Neo(from, to);
                if (Math.Abs(d) == 2 && transform != "R") continue;      // whole-tone moves only for R
                string verb = d > 0 ? "raises" : "lowers";
                string step = Math.Abs(d) == 1 ? "a semitone" : "a tone";
                string what = transform switch
                {
                    "P" => " — P (parallel): same root, major ↔ minor",
                    "L" => " — L (leading-tone exchange)",
                    "R" => " — R (relative major / minor)",
                    _ => $" — {to.Quality.Name}"
                };
                string rooted = to.Root.PitchClass != from.Root.PitchClass ? $", now rooted on {to.Root.Name}" : "";
                if (to.ToneFor(pc) is { } spelled) moved = spelled.Note;           // spell it the way the new chord does
                list.Add(new ChordChange(ChordChangeKind.Move, from, to, t.Note.PitchClass, pc, d, t.Label,
                    $"{t.Note.Name} → {moved.Name}", $"{verb} the {Word(t.Interval)} {step}{rooted}{what}", transform,
                    to.Quality.Commonness + (transform is null ? 0 : 4) - (Math.Abs(d) - 1) * 2));
            }

        return list.GroupBy(c => (c.Kind, c.To.AsciiSymbol)).Select(g => g.OrderByDescending(c => c.Score).First())
            .OrderByDescending(c => c.Score).Take(max).ToList();
    }

    /// <summary>Name a set of notes: same root first (by formula), otherwise whatever it is as a complete chord.</summary>
    private static Chord? Name(Note? root, int relMask, IReadOnlyList<Note> notes)
    {
        if (root is { } r)
        {
            var q = ChordCatalog.FindByMask(relMask).OrderByDescending(x => x.Commonness).FirstOrDefault();
            if (q is not null) return new Chord(r, q);
        }
        int set = notes.Aggregate(0, (m, n) => m | 1 << n.PitchClass);
        var match = ChordIdentifier.Identify(notes, allowRootless: false, max: 12)
            .FirstOrDefault(m => m.Omitted.Count == 0 && !m.IsRootless && m.Chord.ChordMask == set);
        return match?.Chord.WithBass(null);
    }

    /// <summary>P, L or R when both chords are plain major / minor triads related that way.</summary>
    public static string? Neo(Chord a, Chord b)
    {
        bool Maj(Chord c) => c.Quality.Mask == 0b10010001;   // 1 3 5
        bool Min(Chord c) => c.Quality.Mask == 0b10001001;   // 1 ♭3 5
        if (!(Maj(a) || Min(a)) || !(Maj(b) || Min(b)) || Maj(a) == Maj(b)) return null;
        int d = Mod(b.Root.PitchClass - a.Root.PitchClass);
        if (d == 0) return "P";
        if (Maj(a)) return d == 4 ? "L" : d == 9 ? "R" : null;
        return d == 8 ? "L" : d == 3 ? "R" : null;
    }

    /// <summary>B → B♭, F → F♯, but E + 1 → F (not E♯) and C − 1 → B (not C♭).</summary>
    private static Note Respell(Note n, int d, int pc)
    {
        bool white = pc is 0 or 2 or 4 or 5 or 7 or 9 or 11;
        var same = new Note(n.Letter, n.Accidental + d);
        if (Math.Abs(same.Accidental) <= 1 && same.PitchClass == pc && !(white && same.Accidental != 0)) return same;
        return Note.FromPitchClass(pc, d > 0 ? SpellingPreference.Sharps : SpellingPreference.Flats);
    }

    /// <summary>"root", "3rd", "♭7th", "♯11th" …</summary>
    public static string Word(Interval i)
    {
        if (i.Steps == 0 && i.Semitones == 0) return "root";
        int n = i.Number;
        string w = n switch { 2 => "2nd", 3 => "3rd", _ => $"{n}th" };
        string deg = i.Degree;
        return deg.StartsWith('♭') || deg.StartsWith('♯') ? deg[0] + w : w;
    }

    private static int Mod(int x) => ((x % 12) + 12) % 12;
}
