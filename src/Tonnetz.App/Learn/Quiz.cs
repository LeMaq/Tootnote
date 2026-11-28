using Tonnetz.App.Localization;
using Tonnetz.Theory;

namespace Tonnetz.App.Learn;

/// <summary>One multiple-choice question. <see cref="Sound"/> is set for ear questions (steps of MIDI keys).</summary>
public sealed record Question(string Concept, string Prompt, IReadOnlyList<string> Options, int Answer, string Explanation,
    IReadOnlyList<IReadOnlyList<int>>? Sound = null, double StepBeats = 1)
{
    public bool IsEar => Sound is not null;
}

/// <summary>
/// Question generators, one per concept. Every question is built from the theory engine (no fixed answer list),
/// so they vary each time and are always right. Texts go through the translation tables.
/// </summary>
public sealed class QuestionBank
{
    private readonly Random _r;
    private readonly bool _ear;

    public QuestionBank(int seed, bool ear) { _r = new Random(seed); _ear = ear; }

    private static readonly string[] Roots = { "C", "D", "E", "F", "G", "A", "B♭", "E♭", "A♭", "D♭" };
    private static readonly string[] MajorKeys = { "C", "G", "D", "A", "E", "F", "B♭", "E♭", "A♭" };

    public static readonly (Interval I, string Name)[] Intervals =
    {
        (Interval.m2, "minor 2nd"), (Interval.M2, "major 2nd"), (Interval.m3, "minor 3rd"), (Interval.M3, "major 3rd"),
        (Interval.P4, "perfect 4th"), (Interval.A4, "tritone"), (Interval.P5, "perfect 5th"), (Interval.m6, "minor 6th"),
        (Interval.M6, "major 6th"), (Interval.m7, "minor 7th"), (Interval.M7, "major 7th"),
    };

    private static readonly (string Suffix, string Name)[] Triads =
        { ("", "major"), ("m", "minor"), ("dim", "diminished"), ("aug", "augmented") };

    private static readonly (string Suffix, string Name)[] Sevenths =
        { ("maj7", "major 7th"), ("7", "dominant 7th"), ("m7", "minor 7th"), ("m7b5", "half-diminished (m7♭5)") };

    private T Pick<T>(IReadOnlyList<T> list) => list[_r.Next(list.Count)];

    /// <summary>Options in random order with the right one marked.</summary>
    private (IReadOnlyList<string>, int) Shuffle(string right, IEnumerable<string> wrong)
    {
        var all = wrong.Where(w => w != right).Distinct().Take(3).Append(right).OrderBy(_ => _r.Next()).ToList();
        return (all, all.IndexOf(right));
    }

    private static int Midi(Note n, int around = 60) => around - 6 + ((n.PitchClass - (around - 6)) % 12 + 12) % 12;

    public Question Make(string concept) => concept switch
    {
        "pitch" => Pitch(),
        "interval" => Interval_(),
        "scale" => ScaleQ(),
        "chord" => ChordQ(),
        "key-signature" => KeySig(),
        "chord-quality" => QualityQ(),
        "inversion" => Inversion(),
        "degree-roman" => Roman(),
        "function" => Function(),
        "circle-of-fifths" => CircleQ(),
        "voicing" => VoicingQ(),
        "mode" => ModeQ(),
        "secondary-dominant" => Secondary(),
        "borrowed-chord" => Borrowed(),
        "voice-leading" => Plr(),
        "chord-scale" => ChordScale(),
        _ => Approach(),
    };

    private Question Pitch()
    {
        int octave = _r.Next(2, 6);                   // A2 … A5
        double hz = 440 * Math.Pow(2, octave - 4);
        string right = $"{hz:0.##} Hz";
        var (o, a) = Shuffle(right, new[] { $"{hz * 1.5:0.##} Hz", $"{hz * 2:0.##} Hz", $"{hz / 2:0.##} Hz", $"{hz * Math.Pow(2, 1 / 12.0):0.##} Hz" });
        return new Question("pitch", L.F("A4 = 440 Hz. What is the frequency of A{0}?", octave), o, a,
            L.F("Every octave doubles the frequency: A{0} = 440 × 2^({1}) = {2}.", octave, octave - 4, right));
    }

    private Question Interval_()
    {
        var root = Note.Parse(Pick(new[] { "C", "D", "E", "F", "G", "A" }));
        var (iv, name) = Pick(Intervals);
        var top = root.Transpose(iv);
        var (o, a) = Shuffle(L.T(name), Intervals.Where(x => Math.Abs(x.I.Semitones - iv.Semitones) <= 3).Select(x => L.T(x.Name)).OrderBy(_ => _r.Next()));
        string why = L.F("{0} → {1} is {2} semitones: a {3}.", root.Name, top.Name, iv.Semitones, L.T(name));
        if (_ear && _r.Next(2) == 0)
        {
            int lo = Midi(root);
            return new Question("interval", L.T("Listen. Which interval is it?"), o, a, why,
                new[] { new[] { lo }, new[] { lo + iv.Semitones }, new[] { lo, lo + iv.Semitones } });
        }
        return new Question("interval", L.F("What interval is {0} → {1} (going up)?", root.Name, top.Name), o, a, why);
    }

    private Question ScaleQ()
    {
        var key = Scale.Parse($"{Pick(MajorKeys)} major");
        var inside = key.Notes.OrderBy(_ => _r.Next()).Take(3).Select(n => n.Name).ToList();
        var outside = Enumerable.Range(0, 12).Where(pc => (key.Mask & 1 << ((pc - key.Tonic.PitchClass + 12) % 12)) == 0)
            .Select(pc => Note.FromPitchClass(pc, key.KeySignature.Fifths >= 0 ? SpellingPreference.Sharps : SpellingPreference.Flats).Name).ToList();
        string right = Pick(outside);
        var (o, a) = Shuffle(right, inside);
        return new Question("scale", L.F("Which note is NOT in {0} major?", key.Tonic.Name), o, a,
            L.F("{0} major: {1}.", key.Tonic.Name, string.Join(" ", key.Notes.Select(n => n.Name))));
    }

    private Question ChordQ()
    {
        var root = Note.Parse(Pick(new[] { "C", "D", "E", "F", "G", "A" }));
        var (suffix, name) = Pick(Triads);
        var chord = new Chord(root, ChordCatalog.Find(suffix)!);
        var (o, a) = Shuffle(L.T(name), Triads.Select(t => L.T(t.Name)));
        var steps = chord.Tones.Zip(chord.Tones.Skip(1), (x, y) => (y.Interval.Semitones - x.Interval.Semitones).ToString());
        string why = L.F("{0}: thirds of {1} semitones = {2}.", string.Join(" ", chord.Notes.Select(n => n.Name)), string.Join(" + ", steps), L.T(name));
        if (_ear && _r.Next(2) == 0)
        {
            int lo = Midi(root);
            var keys = chord.Tones.Select(t => lo + t.Interval.Semitones).ToList();
            return new Question("chord", L.T("Listen. Which kind of triad is it?"), o, a, why, new[] { keys, (IReadOnlyList<int>)keys });
        }
        return new Question("chord", L.F("{0} is a … triad", string.Join(" ", chord.Notes.Select(n => n.Name))), o, a, why);
    }

    private Question KeySig()
    {
        var keyName = Pick(MajorKeys.Concat(new[] { "B", "D♭" }).ToList());
        int f = Scale.Parse($"{keyName} major").KeySignature.Fifths;
        string Fmt(int x) => x == 0 ? L.T("none") : x > 0 ? $"{x} ♯" : $"{-x} ♭";
        var (o, a) = Shuffle(Fmt(f), new[] { Fmt(-f == f ? 1 : -f), Fmt(f + 1), Fmt(f - 1), Fmt(f + 2) });
        return new Question("key-signature", L.F("How many sharps or flats does {0} major have?", keyName), o, a,
            L.F("{0} major is {1} step(s) {2} on the circle of fifths: {3}.", keyName, Math.Abs(f), f >= 0 ? L.T("clockwise") : L.T("anticlockwise"), Fmt(f)));
    }

    private Question QualityQ()
    {
        var root = Note.Parse(Pick(new[] { "C", "D", "F", "G", "A" }));
        var (suffix, name) = Pick(Sevenths);
        var chord = new Chord(root, ChordCatalog.Find(suffix)!);
        var (o, a) = Shuffle(L.T(name), Sevenths.Select(s => L.T(s.Name)));
        string why = L.F("{0} = {1}: {2}.", chord.Symbol, chord.Quality.Formula, string.Join(" ", chord.Notes.Select(n => n.Name)));
        if (_ear && _r.Next(2) == 0)
        {
            int lo = Midi(root, 55);
            var keys = chord.Tones.Select(t => lo + t.Interval.Semitones).ToList();
            return new Question("chord-quality", L.T("Listen. Which seventh chord is it?"), o, a, why, new[] { keys, (IReadOnlyList<int>)keys });
        }
        return new Question("chord-quality", L.F("{0} ({1}) is a … chord", string.Join(" ", chord.Notes.Select(n => n.Name)), root.Name), o, a, why);
    }

    private Question Inversion()
    {
        var chord = new Chord(Note.Parse(Pick(new[] { "C", "F", "G", "D" })), ChordCatalog.Major);
        var n = chord.Notes;
        int inv = _r.Next(3);
        var order = n.Skip(inv).Concat(n.Take(inv)).Select(x => x.Name);
        string[] names = { L.T("root position"), L.T("1st inversion"), L.T("2nd inversion") };
        string right = $"{chord.Symbol}, {names[inv]}";
        var wrong = names.Where((_, i) => i != inv).Select(x => $"{chord.Symbol}, {x}").Append($"{n[1].Name}m");
        var (o, a) = Shuffle(right, wrong);
        return new Question("inversion", L.F("The notes {0} (low to high) are …", string.Join(" ", order)), o, a,
            L.F("The lowest note is {0}: {1}. As a slash chord: {2}.", n[inv].Name, names[inv], inv == 0 ? chord.Symbol : $"{chord.Symbol}/{n[inv].Name}"));
    }

    private Question Roman()
    {
        var key = Scale.Parse($"{Pick(MajorKeys)} major");
        var chords = key.Harmonize(false);
        int d = _r.Next(1, 7);
        var chord = chords[d];
        var numerals = chords.Select(c => RomanNumeral.Numeral(c, key.Tonic)).ToList();
        var (o, a) = Shuffle(numerals[d], numerals.Where((_, i) => i != d).OrderBy(_ => _r.Next()));
        return new Question("degree-roman", L.F("In {0} major, what is {1}?", key.Tonic.Name, chord.Symbol), o, a,
            L.F("{0} is built on degree {1} of {2} major: {3}.", chord.Symbol, d + 1, key.Tonic.Name, numerals[d]));
    }

    private Question Function()
    {
        var key = Scale.Parse($"{Pick(MajorKeys)} major");
        var chords = key.Harmonize(false);
        var (o, a) = Shuffle(chords[4].Symbol, new[] { chords[3].Symbol, chords[5].Symbol, chords[1].Symbol });
        return new Question("function", L.F("Which chord is the dominant (V) in {0} major?", key.Tonic.Name), o, a,
            L.F("{0} contains {1}, the leading tone, a semitone below {2}: it pulls home.", chords[4].Symbol, key.Notes[6].Name, key.Tonic.Name));
    }

    private Question CircleQ()
    {
        var key = Scale.Parse($"{Pick(MajorKeys)} major");
        var rel = key.Notes[5].Name + "m";
        var (o, a) = Shuffle(rel, new[] { key.Notes[2].Name + "m", key.Notes[1].Name + "m", key.Tonic.Name + "m" });
        return new Question("circle-of-fifths", L.F("What is the relative minor of {0} major?", key.Tonic.Name), o, a,
            L.F("Same notes, home on the 6th degree: {0}. On the circle it sits just inside {1}.", rel, key.Tonic.Name));
    }

    private Question VoicingQ()
    {
        var chord = new Chord(Note.Parse(Pick(new[] { "C", "F", "G" })), ChordCatalog.Find("maj7")!);
        var n = chord.Notes.Select(x => x.Name).ToList();
        string spread = $"{n[0]} {n[2]} {n[3]} {n[1]}";
        var close = new[] { string.Join(" ", n), $"{n[1]} {n[2]} {n[3]} {n[0]}", $"{n[2]} {n[3]} {n[0]} {n[1]}" };
        var (o, a) = Shuffle(spread, close);
        return new Question("voicing", L.F("Which is a spread voicing of {0} (wider than one octave)?", chord.Symbol), o, a,
            L.F("{0}: root, 5th, 7th, then the 3rd an octave up. The others stay within one octave (close voicings).", spread));
    }

    private Question ModeQ()
    {
        var modes = new (string Name, string Note)[] { ("Lydian", "♯4"), ("Mixolydian", "♭7"), ("Dorian", "♭3 ♭7"), ("Aeolian", "♭3 ♭6 ♭7"), ("Phrygian", "♭2 ♭3 ♭6 ♭7") };
        var (mode, note) = Pick(modes);
        var (o, a) = Shuffle(note, modes.Select(m => m.Note));
        string why = L.F("{0} = the major scale with {1}. Brightest to darkest: Lydian, Ionian, Mixolydian, Dorian, Aeolian, Phrygian, Locrian.", mode, note);
        if (_ear && _r.Next(3) == 0)
        {
            var scale = new Scale(Note.Parse("C"), ScaleCatalog.Get(mode));
            var keys = scale.Type.Intervals.Select(i => 60 + i.Semitones).Append(72).Select(k => (IReadOnlyList<int>)new[] { k }).ToList();
            var (o2, a2) = Shuffle(mode, modes.Select(m => m.Name));
            return new Question("mode", L.T("Listen. Which mode is this scale (on C)?"), o2, a2, why, keys, 0.5);
        }
        return new Question("mode", L.F("What sets {0} apart from the major scale?", mode), o, a, why);
    }

    private Question Secondary()
    {
        var key = Scale.Parse($"{Pick(MajorKeys)} major");
        var chords = key.Harmonize(false);
        int d = Pick(new[] { 1, 2, 3, 5 });
        var target = chords[d];
        string Dom(Note n) => new Chord(n.Transpose(Interval.P5), ChordCatalog.Find("7")!).Symbol;
        string right = Dom(target.Root);
        var (o, a) = Shuffle(right, new[] { Dom(chords[(d + 1) % 7].Root), Dom(chords[(d + 3) % 7].Root), new Chord(target.Root, ChordCatalog.Find("7")!).Symbol });
        string numeral = RomanNumeral.Numeral(target, key.Tonic);
        return new Question("secondary-dominant", L.F("In {0} major, what is V/{1} (the dominant of {2})?", key.Tonic.Name, numeral, target.Symbol), o, a,
            L.F("A fifth above {0} is {1}; as a dominant 7th: {2}.", target.Root.Name, target.Root.Transpose(Interval.P5).Name, right));
    }

    private Question Borrowed()
    {
        var key = Scale.Parse($"{Pick(MajorKeys)} major");
        var minor = new Scale(key.Tonic, ScaleCatalog.Get("Aeolian")).Harmonize(false);
        var major = key.Harmonize(false);
        var right = Pick(new[] { minor[3], minor[5], minor[6] }).Symbol;   // iv, ♭VI, ♭VII
        var (o, a) = Shuffle(right, new[] { major[1].Symbol, major[2].Symbol, major[4].Symbol });
        return new Question("borrowed-chord", L.F("Which chord is borrowed from {0} minor into {0} major?", key.Tonic.Name), o, a,
            L.F("{0} belongs to {1} minor (same home note) but not to {1} major.", right, key.Tonic.Name));
    }

    private Question Plr()
    {
        var c = Chord.Parse(Pick(new[] { "C", "G", "F", "D", "A" }));
        var moves = new[] { ("P", c.Root.Name + "m"), ("L", c.Notes[1].Name + "m"), ("R", c.Root.Transpose(Interval.M6).Name + "m") };
        var (name, target) = Pick(moves);
        var (o, a) = Shuffle(name, new[] { "P", "L", "R", L.T("none: two notes change") });
        return new Question("voice-leading", L.F("{0} → {1}: which Tonnetz move is it?", c.Symbol, target), o, a,
            L.T("P keeps the root and moves the 3rd; L moves the root down a semitone; R moves the 5th up a tone. Each changes one note."));
    }

    private Question ChordScale()
    {
        var key = Scale.Parse($"{Pick(MajorKeys)} major");
        var v = key.Harmonize(true)[4];
        string root = v.Root.Name;
        var (o, a) = Shuffle($"{root} Mixolydian", new[] { $"{root} Ionian", $"{root} Dorian", $"{root} Lydian" });
        return new Question("chord-scale", L.F("Which scale fits {0} in {1} major?", v.Symbol, key.Tonic.Name), o, a,
            L.F("The notes of {0} major starting on {1}: 1 3 5 ♭7 plus 9, 11, 13 — {1} Mixolydian.", key.Tonic.Name, root));
    }

    private Question Approach()
    {
        var target = Note.Parse(Pick(MajorKeys));
        var v = target.Transpose(Interval.P5);
        string Dom(Note n) => new Chord(n, ChordCatalog.Find("7")!).Symbol;
        string right = Dom(target.Transpose(Interval.m2));
        var (o, a) = Shuffle(right, new[] { Dom(target.Transpose(Interval.M2)), Dom(v.Transpose(Interval.P5)), Dom(target.Transpose(Interval.P4)) });
        return new Question("approach", L.F("Which chord is the tritone substitute of {0} (going to {1})?", Dom(v), target.Name), o, a,
            L.F("{0} is a tritone from {1} and shares its 3rd and 7th; its bass slides down a semitone into {2}.", right, Dom(v), target.Name));
    }
}
