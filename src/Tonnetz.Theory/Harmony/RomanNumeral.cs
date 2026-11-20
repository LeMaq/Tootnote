namespace Tonnetz.Theory;

public enum HarmonicFunction { Tonic, Predominant, Dominant, Chromatic }

public static class RomanNumeral
{
    private static readonly string[] Upper = { "I", "II", "III", "IV", "V", "VI", "VII" };

    /// <summary>Numeral without the quality suffix, e.g. "♭VI", "ii", "V".</summary>
    public static string Numeral(Chord chord, Note tonic)
    {
        var iv = tonic.IntervalTo(chord.Root);
        int steps = M.Mod(iv.Steps, 7);
        string acc = iv.Alteration == 0 ? "" : Note.AccidentalText(iv.Alteration, ascii: false);
        string n = Upper[steps];
        bool lower = chord.Quality.HasMinorThird;
        return acc + (lower ? n.ToLowerInvariant() : n);
    }

    /// <summary>Full numeral with quality and inversion: "ii7", "V7", "♭VImaj7", "viiø7", "I⁶₄".</summary>
    public static string For(Chord chord, Note tonic)
    {
        var q = chord.Quality;
        string suffix = q.Family switch
        {
            ChordFamily.HalfDiminished => q.Symbol == "m7b5" ? "ø7" : "ø" + StringExt.Pretty(q.Symbol.Replace("b5", "").TrimStart('m')),
            ChordFamily.Diminished => q.Symbol switch { "dim" => "°", "dim7" => "°7", _ => "°" + StringExt.Pretty(q.Symbol.Replace("dim", "")) },
            ChordFamily.Augmented when q.Symbol == "aug" => "+",
            _ when q.HasMinorThird => q.Symbol switch
            {
                "m" => "",
                _ => StringExt.Pretty(q.Symbol.StartsWith('m') ? q.Symbol[1..] : q.Symbol)
            },
            _ => q.DisplaySymbol
        };
        return Numeral(chord, tonic) + suffix + InversionFigure(chord);
    }

    private static string InversionFigure(Chord chord)
    {
        if (!chord.HasSlashBass) return "";
        var bass = chord.Bass!.Value;
        if (chord.ToneFor(bass.PitchClass) is not { } tone) return "/" + bass.Name;
        bool seventh = chord.Quality.Seventh is not null;
        return (M.Mod(tone.Interval.Steps, 7), seventh) switch
        {
            (2, false) => "⁶",
            (4, false) => "⁶₄",
            (2, true) => "⁶₅",
            (4, true) => "⁴₃",
            (6, true) => "⁴₂",
            _ => "/" + tone.Label
        };
    }

    public static HarmonicFunction FunctionOf(Chord chord, Note tonic)
    {
        int off = M.Mod(chord.Root.PitchClass - tonic.PitchClass, 12);
        bool dom = chord.Quality.IsDominant;
        if (dom && off is 7 or 1) return HarmonicFunction.Dominant;
        return off switch
        {
            0 or 3 or 4 or 9 => HarmonicFunction.Tonic,
            2 or 5 or 8 => HarmonicFunction.Predominant,
            7 or 10 or 11 => HarmonicFunction.Dominant,
            1 => HarmonicFunction.Predominant, // Neapolitan
            _ => HarmonicFunction.Chromatic
        };
    }
}

/// <summary>A note a scale adds on top of a chord, labelled as a tension (9, 11, 13 …) or flagged as an avoid note.</summary>
public sealed record Tension(Note Note, string Label, bool IsAvoid, string? Why);

/// <summary>Chord-scale theory: which scales fit a chord, which tensions they give, which notes to avoid.</summary>
public static class ChordScaleAdvisor
{
    /// <summary>
    /// Scale notes that are not chord tones, labelled as tensions. An "avoid note" is a half step above a chord tone
    /// (it clashes as a sustained note), except the ♭9 on a dominant chord, which is a standard tension.
    /// </summary>
    public static IReadOnlyList<Tension> Tensions(Chord chord, Scale scale)
    {
        int chordMask = chord.ChordMask;
        var list = new List<Tension>();
        foreach (var n in scale.Notes)
        {
            if ((chordMask & 1 << n.PitchClass) != 0) continue;
            var iv = chord.Root.IntervalTo(n);
            int s = M.Mod(iv.Steps, 7);
            var compound = s is 1 or 3 or 5 ? new Interval(iv.Steps + 7, iv.Semitones + 12) : iv;
            int below = M.Mod(n.PitchClass - 1, 12);
            bool halfStepAboveChordTone = (chordMask & 1 << below) != 0;
            bool isFlatNine = s == 1 && iv.Semitones == 1;
            bool avoid = halfStepAboveChordTone && !(chord.Quality.IsDominant && isFlatNine);
            string? why = null;
            if (avoid)
            {
                var clash = chord.Tones.First(t => t.Note.PitchClass == below);
                why = $"a half step above the chord's {clash.Label} ({clash.Note.Name})";
            }
            list.Add(new Tension(n, compound.Degree, avoid, why));
        }
        return list;
    }

    /// <summary>Scales on the chord's root that contain the chord, ranked by fit with a key (if given) and how common they are.</summary>
    public static IReadOnlyList<Scale> ScalesFor(Chord chord, Scale? key = null, Chord? resolvesTo = null, int max = 6)
    {
        int keyMask = key?.Mask ?? 0;
        int targetMask = 0;
        if (resolvesTo is { } target)
        {
            var targetType = target.Quality.HasMinorThird ? ScaleCatalog.HarmonicMinor : ScaleCatalog.Major;
            targetMask = new Scale(target.Root, targetType).Mask;
        }
        return ScaleCatalog.ScalesForChord(chord)
            .OrderByDescending(s => Fit(s, keyMask) + Fit(s, targetMask) - 1.5 * Math.Max(0, s.Type.Intervals.Count - 7) + s.Type.Commonness * 0.12)
            .Take(max)
            .ToList();
    }

    /// <summary>Notes shared with a context minus a penalty for notes that clash with it (0 when there is no context).</summary>
    private static double Fit(Scale s, int contextMask)
        => contextMask == 0 ? 0 : M.PopCount(s.Mask & contextMask) - 1.5 * M.PopCount(s.Mask & ~contextMask);
}
