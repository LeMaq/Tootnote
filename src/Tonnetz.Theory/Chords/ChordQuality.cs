namespace Tonnetz.Theory;

public enum ChordFamily { Major, Minor, Dominant, HalfDiminished, Diminished, Augmented, Suspended, Power }

/// <summary>
/// A chord type defined only by its interval formula (e.g. 1 3 5 ♭7 ♯9).
/// Every property (family, omittable tones, tensions…) is derived from the intervals — nothing is hand-tagged.
/// </summary>
public sealed class ChordQuality
{
    public string Symbol { get; }
    public string Name { get; }
    public IReadOnlyList<Interval> Intervals { get; }
    public IReadOnlyList<string> Aliases { get; }

    /// <summary>0–10: how common the name is. Only used to break ties when several names fit the same notes.</summary>
    public int Commonness { get; }

    /// <summary>True when built by the parser from a base + modifiers instead of coming from the catalog.</summary>
    public bool IsComposed { get; }

    /// <summary>12-bit set of pitch-class offsets above the root.</summary>
    public int Mask { get; }

    public ChordQuality(string symbol, string name, IEnumerable<Interval> intervals, int commonness,
        IEnumerable<string>? aliases = null, bool composed = false)
    {
        Symbol = symbol;
        Name = name;
        Intervals = intervals.OrderBy(i => i.Steps).ThenBy(i => i.Semitones).ToList();
        Commonness = commonness;
        Aliases = aliases?.ToList() ?? new List<string>();
        IsComposed = composed;
        Mask = Intervals.Aggregate(0, (m, i) => m | 1 << i.PitchClassOffset);
    }

    public string DisplaySymbol => StringExt.Pretty(Symbol);
    public string Formula => Intervals.Select(i => i.Degree).Join(" ");

    private Interval? FindByStepsMod7(int simpleSteps)
        => Intervals.Cast<Interval?>().FirstOrDefault(i => M.Mod(i!.Value.Steps, 7) == simpleSteps && i.Value.Steps < 7);

    public Interval? Third => Intervals.Cast<Interval?>().FirstOrDefault(i => i!.Value.Steps == 2);
    public Interval? Fifth => Intervals.Cast<Interval?>().FirstOrDefault(i => i!.Value.Steps == 4);
    public Interval? Seventh => Intervals.Cast<Interval?>().FirstOrDefault(i => i!.Value.Steps == 6);
    public Interval? Sixth => Intervals.Cast<Interval?>().FirstOrDefault(i => i!.Value.Steps == 5);

    public bool HasMajorThird => Third is { Semitones: 4 };
    public bool HasMinorThird => Third is { Semitones: 3 };
    public bool IsSuspended => Third is null && Intervals.Any(i => i.Steps is 1 or 3);

    /// <summary>Has a major 3rd (or sus) and a minor 7th: behaves as a dominant.</summary>
    public bool IsDominant => (HasMajorThird || IsSuspended) && Seventh is { Semitones: 10 };

    public ChordFamily Family
    {
        get
        {
            var fifth = Fifth?.Semitones;
            var seventh = Seventh?.Semitones;
            if (Intervals.Count <= 2 && Third is null) return ChordFamily.Power;
            if (IsDominant) return ChordFamily.Dominant;
            if (IsSuspended || Third is null) return ChordFamily.Suspended;
            if (HasMinorThird)
            {
                if (fifth == 6 && seventh == 10) return ChordFamily.HalfDiminished;
                if (fifth == 6) return ChordFamily.Diminished;
                return ChordFamily.Minor;
            }
            if (fifth == 8 && seventh is null) return ChordFamily.Augmented;
            return ChordFamily.Major;
        }
    }

    /// <summary>
    /// Tones that may be left out of a voicing (and still be identified as this chord), derived by standard practice:
    /// the natural 5th when there are ≥ 4 tones; the 9th when an 11th or 13th is present; the 11th under a 13th.
    /// The root is handled separately (rootless voicings).
    /// </summary>
    public IReadOnlyList<Interval> Omittable
    {
        get
        {
            var list = new List<Interval>();
            bool has11 = Intervals.Any(i => i.Steps == 10 && i.Semitones == 17); // natural 11 only: in ♯11 chords the 9 stays
            bool has13 = Intervals.Any(i => i.Steps == 12);
            foreach (var i in Intervals)
            {
                if (i.Steps == 4 && i.Semitones == 7 && Intervals.Count >= 4) list.Add(i);
                else if (i.Steps == 8 && i.Semitones == 14 && (has11 || has13)) list.Add(i);
                else if (i.Steps == 10 && i.Semitones == 17 && has13) list.Add(i);
            }
            return list;
        }
    }

    public int OmittableMask => Omittable.Aggregate(0, (m, i) => m | 1 << i.PitchClassOffset);

    /// <summary>Root, 3rd (or sus tone), 7th (or 6th): the tones that define the chord's function.</summary>
    public IReadOnlyList<Interval> GuideTones
    {
        get
        {
            var list = new List<Interval> { Interval.P1 };
            if (Third is { } t) list.Add(t);
            else list.AddRange(Intervals.Where(i => i.Steps is 1 or 3).Take(1));
            if (Seventh is { } s) list.Add(s);
            else if (Sixth is { } six) list.Add(six);
            if (Fifth is { } f && f.Semitones != 7) list.Add(f); // altered 5ths are characteristic
            return list;
        }
    }

    /// <summary>Tensions and alterations: everything above the 7th, plus added tones.</summary>
    public IReadOnlyList<Interval> ColorTones
        => Intervals.Where(i => i.Steps >= 7 || (i.Steps is 1 or 3 && Third is not null)).ToList();

    public override string ToString() => string.IsNullOrEmpty(Symbol) ? "(major)" : Symbol;
}

public static class ChordCatalog
{
    private static readonly List<ChordQuality> _all = new();
    private static readonly Dictionary<string, ChordQuality> _byAlias = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, ChordQuality> _byIntervals = new();

    public static IReadOnlyList<ChordQuality> All => _all;
    public static ChordQuality Major => _byAlias[""];

    static ChordCatalog()
    {
        // symbol, name, formula, commonness, aliases
        Add("", "Major", "1 3 5", 10, "maj", "M", "major");
        Add("m", "Minor", "1 b3 5", 10, "min", "mi", "-", "minor");
        Add("dim", "Diminished", "1 b3 b5", 7, "o", "°", "mb5");
        Add("aug", "Augmented", "1 3 #5", 6, "+", "#5", "+5");
        Add("sus4", "Suspended fourth", "1 4 5", 8, "sus");
        Add("sus2", "Suspended second", "1 2 5", 8);
        Add("5", "Power chord", "1 5", 6);
        Add("(b5)", "Major flat five", "1 3 b5", 2, "b5");

        Add("6", "Major sixth", "1 3 5 6", 8, "maj6", "M6", "add6");
        Add("m6", "Minor sixth", "1 b3 5 6", 7, "min6", "-6");
        Add("6/9", "Six-nine", "1 3 5 6 9", 7, "69", "6add9");
        Add("m6/9", "Minor six-nine", "1 b3 5 6 9", 5, "m69", "-69");
        Add("add9", "Added ninth", "1 3 5 9", 8, "add2");
        Add("madd9", "Minor added ninth", "1 b3 5 9", 7, "madd2", "-add9");
        Add("add11", "Added eleventh", "1 3 5 11", 4, "add4");
        Add("madd11", "Minor added eleventh", "1 b3 5 11", 4, "madd4");
        Add("add#11", "Added sharp eleventh", "1 3 5 #11", 3);
        Add("sus4add9", "Suspended fourth added ninth", "1 4 5 9", 3, "sus24");

        Add("maj7", "Major seventh", "1 3 5 7", 10, "M7", "ma7", "Δ7", "Δ", "j7");
        Add("7", "Dominant seventh", "1 3 5 b7", 10, "dom7", "dom");
        Add("m7", "Minor seventh", "1 b3 5 b7", 10, "min7", "mi7", "-7");
        Add("m(maj7)", "Minor-major seventh", "1 b3 5 7", 6, "mmaj7", "mM7", "minmaj7", "-maj7", "mΔ7", "-Δ7", "mma7");
        Add("m7b5", "Half-diminished seventh", "1 b3 b5 b7", 8, "ø", "ø7", "-7b5", "min7b5");
        Add("dim7", "Diminished seventh", "1 b3 b5 bb7", 7, "o7", "°7");
        Add("dim(maj7)", "Diminished major seventh", "1 b3 b5 7", 2, "dimmaj7", "°maj7", "omaj7");
        Add("7sus4", "Dominant seventh, suspended fourth", "1 4 5 b7", 8, "7sus");
        Add("7sus2", "Dominant seventh, suspended second", "1 2 5 b7", 3);
        Add("maj7sus4", "Major seventh, suspended fourth", "1 4 5 7", 2);
        Add("7#5", "Augmented seventh", "1 3 #5 b7", 6, "aug7", "+7", "7+5", "7+");
        Add("maj7#5", "Augmented major seventh", "1 3 #5 7", 5, "augmaj7", "+maj7", "maj7+5", "Δ#5", "maj7+");
        Add("7b5", "Dominant seventh flat five", "1 3 b5 b7", 5);
        Add("maj7b5", "Major seventh flat five", "1 3 b5 7", 3);
        Add("m7#5", "Minor seventh sharp five", "1 b3 #5 b7", 2);

        Add("maj9", "Major ninth", "1 3 5 7 9", 8, "M9", "Δ9", "ma9");
        Add("9", "Dominant ninth", "1 3 5 b7 9", 9);
        Add("m9", "Minor ninth", "1 b3 5 b7 9", 8, "min9", "-9");
        Add("m(maj9)", "Minor-major ninth", "1 b3 5 7 9", 4, "mmaj9", "mM9", "-maj9");
        Add("m9b5", "Half-diminished ninth", "1 b3 b5 b7 9", 4, "ø9");
        Add("9sus4", "Dominant ninth, suspended fourth", "1 4 5 b7 9", 6, "9sus");
        Add("7b9", "Dominant seventh flat nine", "1 3 5 b7 b9", 8);
        Add("7#9", "Dominant seventh sharp nine", "1 3 5 b7 #9", 8);
        Add("9#5", "Dominant ninth sharp five", "1 3 #5 b7 9", 3, "aug9", "+9");
        Add("9b5", "Dominant ninth flat five", "1 3 b5 b7 9", 3);
        Add("7b5b9", "Dominant seventh flat five flat nine", "1 3 b5 b7 b9", 3);
        Add("7b5#9", "Dominant seventh flat five sharp nine", "1 3 b5 b7 #9", 3);
        Add("7#5b9", "Dominant seventh sharp five flat nine", "1 3 #5 b7 b9", 4);
        Add("7#5#9", "Dominant seventh sharp five sharp nine", "1 3 #5 b7 #9", 4);
        Add("7b9#9", "Dominant seventh flat & sharp nine", "1 3 5 b7 b9 #9", 3);
        Add("7sus4b9", "Suspended flat nine (Phrygian dominant)", "1 4 5 b7 b9", 4, "7susb9", "susb9");

        Add("11", "Dominant eleventh", "1 3 5 b7 9 11", 4);
        Add("m11", "Minor eleventh", "1 b3 5 b7 9 11", 7, "min11", "-11");
        Add("m11b5", "Half-diminished eleventh", "1 b3 b5 b7 9 11", 3, "ø11");
        Add("maj7#11", "Major seventh sharp eleven (Lydian)", "1 3 5 7 #11", 7, "Δ#11");
        Add("maj9#11", "Major ninth sharp eleven", "1 3 5 7 9 #11", 5, "Δ9#11");
        Add("7#11", "Dominant seventh sharp eleven (Lydian dominant)", "1 3 5 b7 #11", 6);
        Add("9#11", "Dominant ninth sharp eleven", "1 3 5 b7 9 #11", 6);
        Add("7b9#11", "Dominant seventh flat nine sharp eleven", "1 3 5 b7 b9 #11", 3);
        Add("7#9#11", "Dominant seventh sharp nine sharp eleven", "1 3 5 b7 #9 #11", 3);

        Add("maj13", "Major thirteenth", "1 3 5 7 9 13", 6, "M13", "Δ13");
        Add("maj13#11", "Major thirteenth sharp eleven", "1 3 5 7 9 #11 13", 4);
        Add("13", "Dominant thirteenth", "1 3 5 b7 9 13", 8);
        Add("13#11", "Dominant thirteenth sharp eleven", "1 3 5 b7 9 #11 13", 5);
        Add("13b9", "Dominant thirteenth flat nine", "1 3 5 b7 b9 13", 5);
        Add("13#9", "Dominant thirteenth sharp nine", "1 3 5 b7 #9 13", 4);
        Add("13sus4", "Dominant thirteenth, suspended fourth", "1 4 5 b7 9 13", 4, "13sus");
        Add("m13", "Minor thirteenth", "1 b3 5 b7 9 11 13", 5, "min13", "-13");
        Add("7b13", "Dominant seventh flat thirteen", "1 3 5 b7 b13", 4);
        Add("7b9b13", "Dominant seventh flat nine flat thirteen", "1 3 5 b7 b9 b13", 4);
        Add("7#9b13", "Dominant seventh sharp nine flat thirteen", "1 3 5 b7 #9 b13", 4);
        Add("7alt", "Altered dominant", "1 3 b7 b9 #9 #11 b13", 7, "alt");
    }

    private static void Add(string symbol, string name, string formula, int commonness, params string[] aliases)
    {
        var q = new ChordQuality(symbol, name, Interval.FromFormula(formula), commonness, aliases);
        _all.Add(q);
        Register(symbol, q);
        foreach (var a in aliases) Register(a, q);
        _byIntervals.TryAdd(IntervalKey(q.Intervals), q);
    }

    private static void Register(string alias, ChordQuality q)
    {
        _byAlias.TryAdd(alias, q);
        var norm = ChordParser.NormalizeSuffix(alias);
        _byAlias.TryAdd(norm, q);
    }

    internal static string IntervalKey(IEnumerable<Interval> intervals)
        => intervals.OrderBy(i => i.Steps).ThenBy(i => i.Semitones).Select(i => $"{i.Steps}:{i.Semitones}").Join(",");

    /// <summary>Looks up a quality by symbol or alias (raw or normalized).</summary>
    public static ChordQuality? Find(string suffix)
        => _byAlias.TryGetValue(suffix, out var q) ? q
         : _byAlias.TryGetValue(ChordParser.NormalizeSuffix(suffix), out q) ? q : null;

    /// <summary>Catalog quality with exactly these spelled intervals, if one exists.</summary>
    public static ChordQuality? FindByIntervals(IEnumerable<Interval> intervals)
        => _byIntervals.TryGetValue(IntervalKey(intervals), out var q) ? q : null;

    /// <summary>Catalog qualities whose pitch-class set (relative to the root) equals the mask.</summary>
    public static IEnumerable<ChordQuality> FindByMask(int mask) => _all.Where(q => q.Mask == mask);
}
