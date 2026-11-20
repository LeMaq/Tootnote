namespace Tonnetz.Theory;

/// <summary>A chord (or two) to put in front of a target chord, and why it pulls there.</summary>
public sealed record Approach(string Name, string Label, IReadOnlyList<Chord> Chords, string Explanation, int Order)
{
    public string Symbols => string.Join("  ", Chords.Select(c => c.Symbol));
}

/// <summary>
/// "What goes between this chord and the next?" — the standard ways to lead into a chord: its own dominant,
/// the diminished chord a semitone below it, the tritone substitute, the ii–V, the backdoor dominant,
/// the minor plagal iv, and a chromatic slide. Every explanation names the actual notes that move.
/// </summary>
public static class ApproachChords
{
    private static ChordQuality Q(string s) => ChordCatalog.Find(s) ?? throw new InvalidOperationException(s);

    public static IReadOnlyList<Approach> Into(Chord target, Scale? key = null)
    {
        var t = target.WithBass(null);
        var root = t.Root;
        bool minorTarget = t.Quality.HasMinorThird;
        string tn = t.Symbol;
        var list = new List<Approach>();

        // V7 of the target: its 3rd is the leading tone (up a semitone to the root), its 7th falls to the target's 3rd
        var v7 = new Chord(root.Transpose(Interval.P5), Q("7"));
        var lead = v7.Tones.First(x => x.Interval == Interval.M3).Note;
        var sev = v7.Tones.First(x => x.Interval == Interval.m7).Note;
        var thirds = t.Tones.Where(x => x.Interval.Steps == 2).ToList();
        string third = thirds.Count > 0 ? thirds[0].Note.Name : root.Name;
        list.Add(new Approach("Its own dominant", Label(v7, "V7", key, t), new[] { v7 },
            $"{lead.Name} rises a semitone to {root.Name}, {sev.Name} falls to {third}. The strongest pull into {tn}.", 0));

        // ii–V into the target (iiø7–V7 when the target is minor)
        var ii = new Chord(root.Transpose(Interval.M2), Q(minorTarget ? "m7b5" : "m7"));
        list.Add(new Approach("ii – V", Label(ii, minorTarget ? "iiø7" : "ii7", key, t) + " " + Label(v7, "V7", key, t), new[] { ii, v7 },
            $"{ii.Symbol} → {v7.Symbol} → {tn}: roots fall by fifths ({ii.Root.Name} {v7.Root.Name} {root.Name}). The jazz cadence.", 1));

        // leading-tone diminished seventh
        var dim = new Chord(root.Transpose(Interval.M7), Q("dim7"));
        list.Add(new Approach("Diminished from below", Label(dim, "vii°7", key, t), new[] { dim },
            $"{dim.Root.Name} is a semitone under {root.Name}; every note of {dim.Symbol} steps to a note of {tn}.", 2));

        // tritone substitute
        var sub = new Chord(root.Transpose(Interval.m2), Q("7"));
        list.Add(new Approach("Tritone sub", Label(sub, "subV7", key, t), new[] { sub },
            $"Shares the tritone of {v7.Symbol}; the bass slides {sub.Root.Name} → {root.Name} by a semitone.", 3));

        bool hasFifth = t.Tones.Any(x => x.Interval.Steps == 4);
        if (!minorTarget && hasFifth)
        {
            // backdoor dominant ♭VII7 and minor plagal iv
            var back = new Chord(root.Transpose(Interval.m7), Q("7"));
            list.Add(new Approach("Backdoor dominant", Label(back, "♭VII7", key, t), new[] { back },
                $"Borrowed from the parallel minor: {back.Symbol} lands on {tn} with a softer, bluesy pull.", 4));
            var iv = new Chord(root.Transpose(Interval.P4), Q("m"));
            var flat6 = iv.Tones.First(x => x.Interval == Interval.m3).Note;
            list.Add(new Approach("Minor plagal", Label(iv, "iv", key, t), new[] { iv },
                $"{flat6.Name} sinks a semitone to {t.Tones.First(x => x.Interval.Steps == 4).Note.Name}: the bittersweet \"amen\" into {tn}.", 5));
        }
        else if (minorTarget)
        {
            var v7b9 = new Chord(root.Transpose(Interval.P5), Q("7b9"));
            list.Add(new Approach("Minor dominant", Label(v7b9, "V7♭9", key, t), new[] { v7b9 },
                $"The ♭9 ({v7b9.Tones.First(x => x.Interval == Interval.m9).Note.Name}) falls a semitone to the 5th of {tn}: the harmonic-minor sound.", 4));
        }

        // chromatic slide: same chord a semitone above
        var above = new Chord(root.Transpose(Interval.m2), t.Quality);
        list.Add(new Approach("Chromatic slide", "half-step above", new[] { above },
            $"The whole chord slides down a semitone into {tn}: every voice moves the smallest step.", 6));

        // sus4 → resolve
        var sus = new Chord(root.Transpose(Interval.P5), Q("7sus4"));
        list.Add(new Approach("Suspended dominant", Label(sus, "V7sus4", key, t), new[] { sus },
            $"Holds {sus.Tones.First(x => x.Interval == Interval.P4).Note.Name} instead of the leading tone: a gentler, modern pull into {tn}.", 7));

        return list;
    }

    private static string Label(Chord chord, string relative, Scale? key, Chord target)
    {
        string of = relative.Contains('/') || relative.StartsWith("half") ? relative : $"{relative}/{target.Symbol}";
        if (key is null) return of;
        bool diatonic = (chord.ChordMask & ~key.Mask) == 0;
        return diatonic ? $"{RomanNumeral.For(chord, key.Tonic)} · {of}" : of;
    }
}
