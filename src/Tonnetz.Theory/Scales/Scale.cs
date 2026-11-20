namespace Tonnetz.Theory;

public enum ScaleFamily { Major, MelodicMinor, HarmonicMinor, HarmonicMajor, DoubleHarmonic, Symmetric, Pentatonic, Blues, Bebop, Japanese }

/// <summary>
/// A scale type defined by its degree formula. Modes are not typed in: they are rotations of their parent
/// (Dorian = Ionian started on degree 2), so their spelling and relationships are always consistent.
/// </summary>
public sealed class ScaleType
{
    public string Name { get; }
    public IReadOnlyList<string> AltNames { get; }
    public IReadOnlyList<Interval> Intervals { get; }
    public ScaleFamily Family { get; }

    /// <summary>1-based mode number within its parent (Lydian = 4). 0 for scales that are not modes of a 7-note parent.</summary>
    public int ModeNumber { get; }

    /// <summary>The first mode of the family (Ionian for Lydian, Melodic minor for Altered). Null for the parent itself and non-modal scales.</summary>
    public ScaleType? Parent { get; internal set; }

    public int Commonness { get; }
    public int Mask { get; }

    internal ScaleType(string name, IEnumerable<Interval> intervals, ScaleFamily family, int modeNumber, int commonness, params string[] altNames)
    {
        Name = name;
        Intervals = intervals.ToList();
        Family = family;
        ModeNumber = modeNumber;
        Commonness = commonness;
        AltNames = altNames;
        Mask = Intervals.Aggregate(0, (m, i) => m | 1 << i.PitchClassOffset);
    }

    public bool IsHeptatonic => Intervals.Count == 7 && Intervals.Select(i => i.Steps).Distinct().Count() == 7;
    public string Formula => Intervals.Select(i => i.Degree).Join(" ");

    /// <summary>Step pattern in semitones, e.g. Ionian = 2 2 1 2 2 2 1.</summary>
    public IReadOnlyList<int> StepPattern
    {
        get
        {
            var s = Intervals.Select(i => i.Semitones).Append(12).ToList();
            return s.Zip(s.Skip(1), (a, b) => b - a).ToList();
        }
    }

    public string FullName => AltNames.Count > 0 ? $"{Name} ({AltNames.Join(", ")})" : Name;
    public override string ToString() => Name;
}

/// <summary>
/// A key signature as a position on the circle of fifths: +n = n sharps, −n = n flats.
/// </summary>
public readonly record struct KeySignature(int Fifths)
{
    private static readonly Letter[] SharpOrder = { Letter.F, Letter.C, Letter.G, Letter.D, Letter.A, Letter.E, Letter.B };
    private static readonly Letter[] FlatOrder = { Letter.B, Letter.E, Letter.A, Letter.D, Letter.G, Letter.C, Letter.F };

    public int Sharps => Math.Max(0, Fifths);
    public int Flats => Math.Max(0, -Fifths);

    /// <summary>The accidentals in the order they are written on the staff.</summary>
    public IReadOnlyList<Note> Accidentals
        => Fifths >= 0
            ? SharpOrder.Take(Fifths).Select(l => new Note(l, 1)).ToList()
            : FlatOrder.Take(-Fifths).Select(l => new Note(l, -1)).ToList();

    /// <summary>The accidental this signature applies to a letter (0, +1 or −1).</summary>
    public int AccidentalFor(Letter letter)
    {
        if (Fifths > 0) return Array.IndexOf(SharpOrder, letter) < Fifths ? 1 : 0;
        if (Fifths < 0) return Array.IndexOf(FlatOrder, letter) < -Fifths ? -1 : 0;
        return 0;
    }

    public Note MajorKey => FromFifths(Fifths);
    public Note MinorKey => MajorKey.Transpose(Interval.M6);

    private static Note FromFifths(int fifths)
    {
        var n = new Note(Letter.C, 0);
        var step = fifths >= 0 ? Interval.P5 : Interval.P4;
        for (int i = 0; i < Math.Abs(fifths); i++) n = n.Transpose(step);
        return n;
    }

    public string Description
    {
        get
        {
            if (Fifths == 0) return "No sharps or flats";
            int n = Math.Abs(Fifths);
            string kind = Fifths > 0 ? (n == 1 ? "sharp" : "sharps") : (n == 1 ? "flat" : "flats");
            return $"{n} {kind} ({Accidentals.Select(a => a.Name).Join(", ")})";
        }
    }

    public override string ToString() => Description;

    /// <summary>Key signature of a major key (works for theoretical keys too, e.g. G♯ major = 8 sharps).</summary>
    public static KeySignature OfMajor(Note tonic) => new(tonic.FifthsPosition);

    /// <summary>
    /// The signature (−7…+7) that writes the given notes with the fewest extra accidentals.
    /// Modes of the major scale always come out exact (F Lydian → no sharps or flats).
    /// </summary>
    public static KeySignature BestFor(IEnumerable<Note> notes, out IReadOnlyList<Note> extraAccidentals)
    {
        var list = notes.ToList();
        KeySignature best = new(0);
        List<Note> bestExtras = list.Where(n => n.Accidental != 0).ToList();
        for (int k = -7; k <= 7; k++)
        {
            var sig = new KeySignature(k);
            var extras = list.Where(n => n.Accidental != sig.AccidentalFor(n.Letter)).ToList();
            if (extras.Count < bestExtras.Count || (extras.Count == bestExtras.Count && Math.Abs(k) < Math.Abs(best.Fifths)))
            {
                best = sig;
                bestExtras = extras;
            }
        }
        extraAccidentals = bestExtras;
        return best;
    }
}

/// <summary>A scale on a specific tonic, e.g. F Lydian.</summary>
public sealed record Scale(Note Tonic, ScaleType Type)
{
    public IReadOnlyList<Note> Notes => Type.Intervals.Select(Tonic.Transpose).ToList();
    public int Mask => M.RotateMask(Type.Mask, Tonic.PitchClass);
    public string Name => $"{Tonic.Name} {Type.Name}";
    public override string ToString() => Name;

    /// <summary>The parent scale this is a mode of: F Lydian → C Ionian; B Altered → C Melodic minor.</summary>
    public Scale? Parent
    {
        get
        {
            if (Type.Parent is null || Type.ModeNumber <= 1) return null;
            var offset = Type.Parent.Intervals[Type.ModeNumber - 1];
            return new Scale(Tonic.Transpose(offset.Negate()), Type.Parent);
        }
    }

    /// <summary>Signature that writes this scale with the fewest extra accidentals, plus the extras.</summary>
    public KeySignature KeySignature => KeySignature.BestFor(Notes, out _);

    public IReadOnlyList<Note> AccidentalsOutsideSignature
    {
        get
        {
            KeySignature.BestFor(Notes, out var extras);
            return extras;
        }
    }

    /// <summary>Human-readable notation summary: "F Lydian — no sharps or flats (same notes as C major)".</summary>
    public string NotationSummary
    {
        get
        {
            var sig = KeySignature.BestFor(Notes, out var extras);
            var s = $"{Name}: {sig.Description}";
            if (extras.Count > 0) s += $" + {extras.Select(e => e.Name).Join(", ")}";
            if (Parent is { } p) s += $" — mode {Type.ModeNumber} of {p.Name}";
            return s;
        }
    }

    public bool Contains(Note n) => (Mask & 1 << n.PitchClass) != 0;
    public bool ContainsAll(int mask) => (Mask & mask) == mask;

    /// <summary>Scale notes in a given octave range as pitches (for keyboard/fretboard drawing and audio).</summary>
    public IEnumerable<Pitch> PitchesFrom(int octave, int octaves = 1)
    {
        var start = new Pitch(Tonic, octave);
        for (int o = 0; o < octaves; o++)
            foreach (var i in Type.Intervals)
                yield return start.Transpose(new Interval(i.Steps + 7 * o, i.Semitones + 12 * o));
        yield return start.Transpose(new Interval(7 * octaves, 12 * octaves));
    }

    /// <summary>The mode starting on a degree (1-based) of this scale, as a member of the same family.</summary>
    public Scale? ModeOnDegree(int degree)
    {
        if (!Type.IsHeptatonic) return null;
        var root = Type.Parent ?? Type;
        int rootIndex = Type.ModeNumber <= 1 ? 0 : Type.ModeNumber - 1;
        int target = (rootIndex + degree - 1) % 7;
        var modeType = ScaleCatalog.ModesOf(root)[target];
        return new Scale(Notes[degree - 1], modeType);
    }

    /// <summary>Chords built by stacking thirds on each degree (heptatonic scales only).</summary>
    public IReadOnlyList<Chord> Harmonize(bool sevenths = true)
    {
        if (!Type.IsHeptatonic) return Array.Empty<Chord>();
        var notes = Notes;
        var chords = new List<Chord>();
        for (int d = 0; d < 7; d++)
        {
            var root = notes[d];
            var idx = sevenths ? new[] { 0, 2, 4, 6 } : new[] { 0, 2, 4 };
            var intervals = idx.Select(k => root.IntervalTo(notes[(d + k) % 7])).ToList();
            var q = ChordCatalog.FindByIntervals(intervals)
                    ?? new ChordQuality("(" + intervals.Select(i => i.DegreeAscii).Join(" ") + ")",
                        "Custom (" + intervals.Select(i => i.Degree).Join(" ") + ")", intervals, 1, composed: true);
            chords.Add(new Chord(root, q));
        }
        return chords;
    }

    /// <summary>Picks the enharmonic tonic spelling that needs the fewest accidentals (A♭ Lydian over G♯ Lydian).</summary>
    public static Scale BestSpelled(int tonicPc, ScaleType type)
    {
        return Note.Enharmonics(tonicPc)
            .Where(n => Math.Abs(n.Accidental) <= 1)
            .Select(n => new Scale(n, type))
            .OrderBy(s => s.Notes.Sum(x => Math.Abs(x.Accidental)) + 3 * s.Notes.Count(x => Math.Abs(x.Accidental) >= 2))
            .ThenBy(s => s.Tonic.Accidental < 0 ? 1 : 0)
            .First();
    }

    public static Scale Parse(string text)
    {
        var t = text.Trim();
        int sp = t.IndexOf(' ');
        if (sp < 0) throw new FormatException($"Expected '<tonic> <scale name>': '{text}'");
        var tonic = Note.Parse(t[..sp]);
        var type = ScaleCatalog.Find(t[(sp + 1)..]) ?? throw new FormatException($"Unknown scale '{t[(sp + 1)..]}'");
        return new Scale(tonic, type);
    }
}

public static class ScaleCatalog
{
    private static readonly List<ScaleType> _all = new();
    private static readonly Dictionary<ScaleType, IReadOnlyList<ScaleType>> _modes = new();

    public static IReadOnlyList<ScaleType> All => _all;

    public static ScaleType Major { get; }
    public static ScaleType MelodicMinor { get; }
    public static ScaleType HarmonicMinor { get; }
    public static ScaleType HarmonicMajor { get; }
    public static ScaleType DoubleHarmonic { get; }

    /// <summary>The 7-note parents used for key/mode detection.</summary>
    public static IReadOnlyList<ScaleType> AnalysisParents { get; }

    static ScaleCatalog()
    {
        Major = AddFamily(ScaleFamily.Major, "1 2 3 4 5 6 7", new[]
        {
            ("Ionian", 10, new[] { "Major" }), ("Dorian", 8, Array.Empty<string>()), ("Phrygian", 6, Array.Empty<string>()),
            ("Lydian", 7, Array.Empty<string>()), ("Mixolydian", 8, Array.Empty<string>()), ("Aeolian", 9, new[] { "Natural minor" }),
            ("Locrian", 5, Array.Empty<string>())
        });
        MelodicMinor = AddFamily(ScaleFamily.MelodicMinor, "1 2 b3 4 5 6 7", new[]
        {
            ("Melodic minor", 7, new[] { "Jazz minor" }), ("Dorian ♭2", 4, new[] { "Phrygian ♮6" }), ("Lydian augmented", 5, Array.Empty<string>()),
            ("Lydian dominant", 7, new[] { "Overtone", "Lydian ♭7" }), ("Mixolydian ♭6", 5, new[] { "Aeolian dominant" }),
            ("Locrian ♮2", 6, new[] { "Half-diminished" }), ("Altered", 7, new[] { "Super Locrian" })
        });
        HarmonicMinor = AddFamily(ScaleFamily.HarmonicMinor, "1 2 b3 4 5 b6 7", new[]
        {
            ("Harmonic minor", 8, Array.Empty<string>()), ("Locrian ♮6", 3, Array.Empty<string>()), ("Ionian ♯5", 3, new[] { "Ionian augmented" }),
            ("Dorian ♯4", 4, new[] { "Ukrainian Dorian" }), ("Phrygian dominant", 7, new[] { "Spanish Phrygian" }),
            ("Lydian ♯2", 3, Array.Empty<string>()), ("Altered 𝄫7", 2, new[] { "Ultralocrian" })
        });
        HarmonicMajor = AddFamily(ScaleFamily.HarmonicMajor, "1 2 3 4 5 b6 7", new[]
        {
            ("Harmonic major", 4, Array.Empty<string>()), ("Dorian ♭5", 2, Array.Empty<string>()), ("Phrygian ♭4", 2, Array.Empty<string>()),
            ("Lydian ♭3", 2, Array.Empty<string>()), ("Mixolydian ♭2", 2, Array.Empty<string>()),
            ("Lydian augmented ♯2", 1, Array.Empty<string>()), ("Locrian 𝄫7", 1, Array.Empty<string>())
        });
        DoubleHarmonic = AddFamily(ScaleFamily.DoubleHarmonic, "1 b2 3 4 5 b6 7", new[]
        {
            ("Double harmonic major", 3, new[] { "Byzantine" }), ("Lydian ♯2 ♯6", 1, Array.Empty<string>()), ("Ultraphrygian", 1, Array.Empty<string>()),
            ("Hungarian minor", 3, new[] { "Double harmonic minor" }), ("Oriental", 1, Array.Empty<string>()),
            ("Ionian ♯2 ♯5", 1, Array.Empty<string>()), ("Locrian 𝄫3 𝄫7", 1, Array.Empty<string>())
        });

        AddSingle("Whole tone", "1 2 3 #4 #5 b7", ScaleFamily.Symmetric, 6);
        AddSingle("Diminished (half-whole)", "1 b2 #2 3 #4 5 6 b7", ScaleFamily.Symmetric, 7, "Dominant diminished");
        AddSingle("Diminished (whole-half)", "1 2 b3 4 b5 b6 6 7", ScaleFamily.Symmetric, 6);
        AddSingle("Augmented", "1 #2 3 5 #5 7", ScaleFamily.Symmetric, 3);
        AddSingle("Major pentatonic", "1 2 3 5 6", ScaleFamily.Pentatonic, 9);
        AddSingle("Minor pentatonic", "1 b3 4 5 b7", ScaleFamily.Pentatonic, 9);
        AddSingle("Dominant pentatonic", "1 2 3 5 b7", ScaleFamily.Pentatonic, 4);
        AddSingle("Suspended pentatonic", "1 2 4 5 b7", ScaleFamily.Pentatonic, 3, "Egyptian");
        AddSingle("Blues", "1 b3 4 b5 5 b7", ScaleFamily.Blues, 8, "Minor blues");
        AddSingle("Major blues", "1 2 b3 3 5 6", ScaleFamily.Blues, 6);
        AddSingle("Bebop dominant", "1 2 3 4 5 6 b7 7", ScaleFamily.Bebop, 6);
        AddSingle("Bebop major", "1 2 3 4 5 #5 6 7", ScaleFamily.Bebop, 5);
        AddSingle("Bebop dorian", "1 2 b3 3 4 5 6 b7", ScaleFamily.Bebop, 5);
        AddSingle("Bebop melodic minor", "1 2 b3 4 5 #5 6 7", ScaleFamily.Bebop, 4);
        AddSingle("Hirajoshi", "1 2 b3 5 b6", ScaleFamily.Japanese, 3);
        AddSingle("In-sen", "1 b2 4 5 b7", ScaleFamily.Japanese, 3);

        AnalysisParents = new[] { Major, MelodicMinor, HarmonicMinor, HarmonicMajor };
    }

    private static ScaleType AddFamily(ScaleFamily family, string parentFormula, (string name, int common, string[] alt)[] modes)
    {
        var p = Interval.FromFormula(parentFormula);
        var types = new List<ScaleType>();
        for (int k = 0; k < 7; k++)
        {
            var iv = new List<Interval>();
            for (int i = 0; i < 7; i++)
            {
                int j = (k + i) % 7;
                int semis = p[j].Semitones - p[k].Semitones + (j < k ? 12 : 0);
                iv.Add(new Interval(i, semis));
            }
            var t = new ScaleType(modes[k].name, iv, family, k + 1, modes[k].common, modes[k].alt);
            types.Add(t);
            _all.Add(t);
        }
        foreach (var t in types.Skip(1)) t.Parent = types[0];
        _modes[types[0]] = types;
        return types[0];
    }

    private static void AddSingle(string name, string formula, ScaleFamily family, int common, params string[] alt)
        => _all.Add(new ScaleType(name, Interval.FromFormula(formula), family, 0, common, alt));

    /// <summary>The 7 modes of a parent, in degree order.</summary>
    public static IReadOnlyList<ScaleType> ModesOf(ScaleType parent) => _modes[parent.Parent ?? parent];

    public static ScaleType? Find(string name)
    {
        var n = name.Trim().Replace("b", "♭", StringComparison.Ordinal).ToLowerInvariant();
        var plain = name.Trim().ToLowerInvariant();
        return _all.FirstOrDefault(t => t.Name.ToLowerInvariant() == plain || t.Name.ToLowerInvariant() == n
                                        || t.AltNames.Any(a => a.ToLowerInvariant() == plain || a.ToLowerInvariant() == n))
               ?? (plain == "major" ? Major : plain is "minor" or "natural minor" ? _all.First(t => t.Name == "Aeolian") : null);
    }

    public static ScaleType Get(string name) => Find(name) ?? throw new KeyNotFoundException(name);

    /// <summary>
    /// All scales on the chord's root that contain every chord tone and do not add the <i>other</i> 3rd or 7th:
    /// a minor chord gets no scale with a major 3rd in it (F Lydian ♯2 over Fm), unless the chord itself contains
    /// that note (G7alt contains ♯9, so the Altered scale fits). Blues and bebop scales are exempt: their extra
    /// notes are deliberate blue notes / passing tones.
    /// </summary>
    public static IReadOnlyList<Scale> ScalesForChord(Chord chord)
        => _all.Where(t => FitsChord(t, chord.Quality))
            .OrderByDescending(t => t.Commonness)
            .Select(t => new Scale(chord.Root, t))
            .ToList();

    internal static bool FitsChord(ScaleType t, ChordQuality q)
    {
        if ((t.Mask & q.Mask) != q.Mask) return false;
        if (t.Family is ScaleFamily.Bebop) return true;                        // passing tones by design
        if (t.Family is ScaleFamily.Blues && q.HasMajorThird) return true;     // blue ♭3 over a major/dominant chord
        foreach (var (a, b) in new[] { (3, 4), (10, 11) })        // minor/major 3rd, minor/major 7th
        {
            bool chordA = (q.Mask & 1 << a) != 0, chordB = (q.Mask & 1 << b) != 0;
            if (chordA == chordB) continue;                       // chord has neither or both: nothing to clash with
            int other = chordA ? b : a;
            if ((t.Mask & 1 << other) != 0) return false;         // the scale adds the clashing 3rd/7th
        }
        return true;
    }
}
