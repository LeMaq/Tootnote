namespace Tonnetz.Theory;

/// <summary>What happened to one chord when the progression moved to another mode.</summary>
public enum ShiftNote
{
    /// <summary>Same chord: none of its notes change between the two modes.</summary>
    Same,
    /// <summary>Rebuilt on the same scale degree with the new mode's notes.</summary>
    Changed,
    /// <summary>Some extension had no named chord in the new mode and was left out.</summary>
    Simplified,
    /// <summary>A secondary dominant: kept pointing at its (moved) target.</summary>
    FollowsTarget,
    /// <summary>Outside the key before: left as it was.</summary>
    Kept,
}

public sealed record ShiftedChord(Chord From, Chord To, ShiftNote Note, string Explanation, bool Clash)
{
    public bool Differs => From.AsciiSymbol != To.AsciiSymbol;
}

/// <summary>
/// Moves a progression to another mode with the same tonic ("parallel": C Ionian → C Dorian). Every chord in the key
/// is rebuilt on its own scale degree from the new mode's notes, keeping its size (triad, 7th, extensions) — so
/// Ionian I–vi–IV–V becomes Dorian i–vi°–IV–v. A secondary dominant keeps pointing at its target; other chords from
/// outside the key are left alone. A result with an extension a semitone above a chord tone (a ♭9 clash, like the
/// natural 11 over a major 3rd) is flagged.
/// The "relative" move — same notes, another note as home — changes no chord, only what each one means, so it is
/// just a new key: <see cref="Relative"/>.
/// </summary>
public static class ModeShift
{
    public static readonly string[] Modes =
        { "Lydian", "Ionian", "Mixolydian", "Dorian", "Aeolian", "Phrygian", "Locrian", "Harmonic minor", "Melodic minor" };

    /// <summary>The seven church modes from brightest to darkest: each step lowers one note (one step anticlockwise on the circle).</summary>
    public static readonly string[] Brightness = { "Lydian", "Ionian", "Mixolydian", "Dorian", "Aeolian", "Phrygian", "Locrian" };

    public static bool CanShift(Scale key) => key.Notes.Count == 7;

    public static IReadOnlyList<ShiftedChord> Parallel(IReadOnlyList<Chord> chords, Scale from, ScaleType to)
    {
        if (!CanShift(from) || to.Intervals.Count != 7) throw new ArgumentException("both modes need seven notes");
        var target = new Scale(from.Tonic, to);
        return chords.Select(c => Shift(c, from, target)).ToList();
    }

    public static ShiftedChord Shift(Chord chord, Scale from, Scale to)
    {
        var fromPcs = from.Notes.Select(n => n.PitchClass).ToList();
        var toNotes = to.Notes;
        bool diatonic = (chord.ChordMask & ~from.Mask) == 0;

        if (!diatonic)
        {
            // V7/x: a dominant chord whose root is a fifth above a chord of the key → follow x
            if (chord.Quality.Family == ChordFamily.Dominant || chord.Quality.Mask == ChordCatalog.Major.Mask)
            {
                int targetPc = Mod(chord.Root.PitchClass - 7);
                int degree = fromPcs.IndexOf(targetPc);
                if (degree > 0)
                {
                    var newTarget = toNotes[degree];
                    var root = newTarget.Transpose(Interval.P5);
                    var moved = new Chord(root, chord.Quality, chord.Bass is { } b ? root.Transpose(Interval.FromSemitones(Mod(b.PitchClass - chord.Root.PitchClass))) : null);
                    return new ShiftedChord(chord, moved, ShiftNote.FollowsTarget,
                        $"secondary dominant: still the V of degree {degree + 1}", false);
                }
            }
            return new ShiftedChord(chord, chord, ShiftNote.Kept, "outside the key: left as it was", false);
        }

        int d = fromPcs.IndexOf(chord.Root.PitchClass);
        var newRoot = toNotes[d];
        // each chord tone keeps its scale step above the root
        var tones = new List<(Interval original, int step)>();
        foreach (var t in chord.Tones)
        {
            int idx = fromPcs.IndexOf(t.Note.PitchClass);
            tones.Add((t.Interval, Mod7(idx - d)));
        }
        int Mask(IEnumerable<(Interval original, int step)> set) => set.Aggregate(0, (m, x) =>
            m | 1 << Mod(toNotes[(d + x.step) % 7].PitchClass - newRoot.PitchClass));

        Note? newBass = null;
        if (chord.Bass is { } bass && fromPcs.IndexOf(bass.PitchClass) is var bi and >= 0)
            newBass = toNotes[bi];

        var keep = tones.ToList();
        var note = ShiftNote.Changed;
        ChordQuality? q = null;
        while (keep.Count >= 3)
        {
            q = ChordCatalog.FindByMask(Mask(keep)).OrderByDescending(x => x.Commonness).FirstOrDefault();
            if (q is not null) break;
            // leave out the highest extension and try again
            var drop = keep.OrderByDescending(x => x.original.Semitones).First();
            keep.Remove(drop);
            note = ShiftNote.Simplified;
        }
        if (q is null) return new ShiftedChord(chord, chord, ShiftNote.Kept, "no chord of this size in the new mode: left as it was", false);

        var result = new Chord(newRoot, q, newBass is { } nb && nb.PitchClass != newRoot.PitchClass ? nb : null);
        if (note == ShiftNote.Changed && result.ChordMask == chord.ChordMask && result.Root.PitchClass == chord.Root.PitchClass)
            note = ShiftNote.Same;

        var changed = chord.Tones.Where(t => !result.Tones.Any(r => r.Note.PitchClass == t.Note.PitchClass)).Select(t => t.Note.Name).ToList();
        var added = result.Tones.Where(r => !chord.Tones.Any(t => t.Note.PitchClass == r.Note.PitchClass)).Select(r => r.Note.Name).ToList();
        string explanation = note switch
        {
            ShiftNote.Same => "no note changes",
            ShiftNote.Simplified => $"{string.Join(", ", changed)} → {string.Join(", ", added)}; an extension had no chord here and was left out",
            _ => $"{string.Join(", ", changed)} → {string.Join(", ", added)}",
        };
        return new ShiftedChord(chord, result, note, explanation, HasClash(result));
    }

    /// <summary>An extension (9, 11, 13) a semitone above the root, 3rd, 5th or 7th: the ♭9 rub players avoid.</summary>
    public static bool HasClash(Chord chord)
    {
        var core = chord.Tones.Where(t => t.Interval.Number is 1 or 3 or 5 or 7).Select(t => t.Note.PitchClass).ToList();
        return chord.Tones.Where(t => t.Interval.Number > 7)
            .Any(t => core.Contains(Mod(t.Note.PitchClass - 1)));
    }

    /// <summary>Same notes, another home: the mode that starts on <paramref name="newTonic"/> using <paramref name="key"/>'s notes.</summary>
    public static Scale? Relative(Scale key, Note newTonic)
    {
        if (!CanShift(key)) return null;
        var notes = key.Notes.Select(n => n.PitchClass).ToList();
        int i = notes.IndexOf(newTonic.PitchClass);
        if (i < 0) return null;
        int mask = Enumerable.Range(0, 7).Aggregate(0, (m, k) => m | 1 << Mod(notes[(i + k) % 7] - newTonic.PitchClass));
        var type = ScaleCatalog.All.Where(t => t.Intervals.Count == 7)
            .FirstOrDefault(t => t.Intervals.Aggregate(0, (m, x) => m | 1 << x.PitchClassOffset) == mask);
        return type is null ? null : new Scale(newTonic, type);
    }

    private static int Mod(int x) => ((x % 12) + 12) % 12;
    private static int Mod7(int x) => ((x % 7) + 7) % 7;
}
