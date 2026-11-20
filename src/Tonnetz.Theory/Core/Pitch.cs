using System.Text;

namespace Tonnetz.Theory;

/// <summary>The seven note letters. The numeric value is the diatonic index (C = 0 … B = 6).</summary>
public enum Letter { C, D, E, F, G, A, B }

/// <summary>Which enharmonic spelling to use when a pitch class has no context (e.g. 1 → C♯ or D♭).</summary>
public enum SpellingPreference { Flats, Sharps }

internal static class M
{
    public static int Mod(int a, int n) => ((a % n) + n) % n;

    /// <summary>Value of a mod n mapped into [-n/2, n/2).</summary>
    public static int SignedMod(int a, int n)
    {
        var r = Mod(a, n);
        return r >= n / 2 ? r - n : r;
    }

    public static int FloorDiv(int a, int n) => (int)Math.Floor(a / (double)n);

    public static int PopCount(int mask) => System.Numerics.BitOperations.PopCount((uint)mask);

    /// <summary>Semitones of the major scale for diatonic step 0..6 (the reference for all degree labels).</summary>
    public static readonly int[] MajorSemis = { 0, 2, 4, 5, 7, 9, 11 };

    public static int RotateMask(int mask, int semitones)
    {
        semitones = Mod(semitones, 12);
        return ((mask << semitones) | (mask >> (12 - semitones))) & 0xFFF;
    }
}

/// <summary>
/// A spelled pitch class: a letter plus an accidental (−2 = 𝄫 … +2 = 𝄪).
/// Spelling matters: C♯ and D♭ share a pitch class but are different notes in theory.
/// </summary>
public readonly record struct Note(Letter Letter, int Accidental)
{
    internal static readonly int[] NaturalPc = { 0, 2, 4, 5, 7, 9, 11 };

    public int PitchClass => M.Mod(NaturalPc[(int)Letter] + Accidental, 12);

    /// <summary>Display name with real accidental glyphs (♯ ♭ 𝄪 𝄫).</summary>
    public string Name => Letter + AccidentalText(Accidental, ascii: false);

    /// <summary>ASCII name (#, b, ##, bb) for file formats and parsing round-trips.</summary>
    public string AsciiName => Letter + AccidentalText(Accidental, ascii: true);

    public override string ToString() => Name;

    /// <summary>Position on the circle of fifths (C = 0, G = 1, F = −1, F♯ = 6 …).</summary>
    public int FifthsPosition
    {
        get
        {
            int basePos = Letter switch
            {
                Letter.F => -1, Letter.C => 0, Letter.G => 1, Letter.D => 2,
                Letter.A => 3, Letter.E => 4, _ => 5
            };
            return basePos + 7 * Accidental;
        }
    }

    public static string AccidentalText(int acc, bool ascii)
    {
        if (acc == 0) return "";
        if (ascii) return acc > 0 ? new string('#', acc) : new string('b', -acc);
        return acc switch
        {
            1 => "♯", -1 => "♭", 2 => "𝄪", -2 => "𝄫",
            > 0 => new string('♯', acc),
            _ => new string('♭', -acc)
        };
    }

    public static Note C => new(Letter.C, 0);

    /// <summary>Parses "C", "c#", "Bb", "E♭", "F𝄪", "Gbb", "Fx".</summary>
    public static Note Parse(string text)
    {
        if (!TryParse(text, out var note)) throw new FormatException($"Not a note name: '{text}'");
        return note;
    }

    public static bool TryParse(string? text, out Note note)
    {
        note = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = text.Trim().Replace("𝄪", "x").Replace("𝄫", "bb").Replace("♯", "#").Replace("♭", "b");
        var letterChar = char.ToUpperInvariant(s[0]);
        if (letterChar < 'A' || letterChar > 'G') return false;
        var letter = Enum.Parse<Letter>(letterChar.ToString());
        int acc = 0;
        for (int i = 1; i < s.Length; i++)
        {
            switch (s[i])
            {
                case '#': acc++; break;
                case 'x': acc += 2; break;
                case 'b': acc--; break;
                default: return false;
            }
        }
        if (acc is < -3 or > 3) return false;
        note = new Note(letter, acc);
        return true;
    }

    /// <summary>Spells a pitch class without context. Uses naturals where possible.</summary>
    public static Note FromPitchClass(int pc, SpellingPreference pref = SpellingPreference.Flats)
    {
        pc = M.Mod(pc, 12);
        for (int l = 0; l < 7; l++)
            if (NaturalPc[l] == pc) return new Note((Letter)l, 0);
        if (pref == SpellingPreference.Sharps)
        {
            for (int l = 0; l < 7; l++)
                if (M.Mod(NaturalPc[l] + 1, 12) == pc) return new Note((Letter)l, 1);
        }
        for (int l = 0; l < 7; l++)
            if (M.Mod(NaturalPc[l] - 1, 12) == pc) return new Note((Letter)l, -1);
        throw new InvalidOperationException("unreachable");
    }

    /// <summary>The conventional "nice" spelling of a pitch class for chord roots: C D♭ D E♭ E F F♯ G A♭ A B♭ B.</summary>
    public static Note Conventional(int pc) => M.Mod(pc, 12) == 6 ? new Note(Letter.F, 1) : FromPitchClass(pc, SpellingPreference.Flats);

    /// <summary>
    /// Transposes keeping spelling correct: the letter moves by the interval's diatonic steps,
    /// and the accidental is whatever makes the pitch class land on the right semitone.
    /// C + m3 = E♭ (not D♯); E + M3 = G♯ (not A♭).
    /// </summary>
    public Note Transpose(Interval interval)
    {
        int letter = M.Mod((int)Letter + interval.Steps, 7);
        int target = PitchClass + interval.Semitones;
        int acc = M.SignedMod(target - NaturalPc[letter], 12);
        return new Note((Letter)letter, acc);
    }

    /// <summary>The ascending simple interval from this note up to <paramref name="other"/> (within one octave).</summary>
    public Interval IntervalTo(Note other)
    {
        int steps = M.Mod((int)other.Letter - (int)Letter, 7);
        int raw = M.Mod(other.PitchClass - PitchClass, 12);
        int baseSemis = M.MajorSemis[steps];
        int semis = baseSemis + M.SignedMod(raw - baseSemis, 12);
        return new Interval(steps, semis);
    }

    /// <summary>Respells awkward notes (E♯, B♯, F♭, C♭, any double accidental) to the simplest enharmonic.</summary>
    public Note Simplified()
    {
        bool awkward = Math.Abs(Accidental) >= 2
                       || (Accidental == 1 && Letter is Letter.E or Letter.B)
                       || (Accidental == -1 && Letter is Letter.F or Letter.C);
        if (!awkward) return this;
        return FromPitchClass(PitchClass, Accidental > 0 ? SpellingPreference.Sharps : SpellingPreference.Flats);
    }

    /// <summary>All reasonable spellings of the same pitch class (accidentals within ±2).</summary>
    public static IEnumerable<Note> Enharmonics(int pc)
    {
        for (int l = 0; l < 7; l++)
        {
            int acc = M.SignedMod(pc - NaturalPc[l], 12);
            if (Math.Abs(acc) <= 2) yield return new Note((Letter)l, acc);
        }
    }
}

/// <summary>A note in a specific octave (scientific pitch notation: middle C = C4 = MIDI 60).</summary>
public readonly record struct Pitch(Note Note, int Octave)
{
    public int Midi => 12 * (Octave + 1) + Note.NaturalPc[(int)Note.Letter] + Note.Accidental;

    /// <summary>12-TET frequency in Hz. Default reference A4 = 440 Hz.</summary>
    public double Frequency(double a4 = 440.0) => Tuning12Tet.Frequency(Midi, a4);

    public string Name => Note.Name + Octave;
    public override string ToString() => Name;

    public static Pitch FromMidi(int midi, SpellingPreference pref = SpellingPreference.Flats)
        => FromMidi(midi, Note.FromPitchClass(M.Mod(midi, 12), pref));

    /// <summary>Builds a pitch for a MIDI number using a given spelling (octave is derived so B♯3 = MIDI 60).</summary>
    public static Pitch FromMidi(int midi, Note spelling)
    {
        int naturalPart = Note.NaturalPc[(int)spelling.Letter] + spelling.Accidental;
        int octave = M.FloorDiv(midi - naturalPart, 12) - 1;
        return new Pitch(spelling, octave);
    }

    public Pitch Transpose(Interval interval) => FromMidi(Midi + interval.Semitones, Note.Transpose(interval));

    public static Pitch Parse(string text)
    {
        var t = text.Trim();
        int i = t.Length;
        while (i > 0 && (char.IsDigit(t[i - 1]) || (t[i - 1] == '-' && i - 1 > 0))) i--;
        var note = Note.Parse(t[..i]);
        return new Pitch(note, int.Parse(t[i..]));
    }
}

public static class Tuning12Tet
{
    /// <summary>f = a4 · 2^((midi − 69) / 12).</summary>
    public static double Frequency(int midi, double a4 = 440.0) => a4 * Math.Pow(2.0, (midi - 69) / 12.0);
}

/// <summary>
/// An interval with both a diatonic size (Steps: 0 = unison, 2 = third, 6 = seventh, 8 = ninth …)
/// and a chromatic size (Semitones). Both are needed to spell correctly: A4 and d5 are both 6 semitones.
/// </summary>
public readonly record struct Interval(int Steps, int Semitones)
{
    public static readonly Interval P1 = new(0, 0), m2 = new(1, 1), M2 = new(1, 2), A2 = new(1, 3),
        m3 = new(2, 3), M3 = new(2, 4), d4 = new(3, 4), P4 = new(3, 5), A4 = new(3, 6), d5 = new(4, 6), P5 = new(4, 7),
        A5 = new(4, 8), m6 = new(5, 8), M6 = new(5, 9), d7 = new(6, 9), m7 = new(6, 10), M7 = new(6, 11),
        P8 = new(7, 12), m9 = new(8, 13), M9 = new(8, 14), A9 = new(8, 15), P11 = new(10, 17), A11 = new(10, 18),
        m13 = new(12, 20), M13 = new(12, 21);

    /// <summary>Diatonic number: 1 = unison, 3 = third, 9 = ninth.</summary>
    public int Number => Steps + 1;

    private int SimpleSteps => M.Mod(Steps, 7);

    /// <summary>Semitones above the major-scale (or perfect) reference of the same number. 0 = major/perfect.</summary>
    public int Alteration
    {
        get
        {
            int baseSemis = M.MajorSemis[SimpleSteps] + 12 * M.FloorDiv(Steps, 7);
            return Semitones - baseSemis;
        }
    }

    public bool IsPerfectType => SimpleSteps is 0 or 3 or 4;

    /// <summary>Quality letter(s): P, M, m, A, d, AA, dd.</summary>
    public string Quality
    {
        get
        {
            int d = Alteration;
            if (IsPerfectType)
                return d switch { 0 => "P", 1 => "A", -1 => "d", 2 => "AA", -2 => "dd", _ => d > 0 ? "A+" : "d-" };
            return d switch { 0 => "M", -1 => "m", 1 => "A", -2 => "d", 2 => "AA", -3 => "dd", _ => "?" };
        }
    }

    /// <summary>"M3", "P5", "m7", "A4", "m9" …</summary>
    public string ShortName => Quality + Number;

    public string LongName
    {
        get
        {
            var q = Quality switch
            {
                "P" => "perfect", "M" => "major", "m" => "minor", "A" => "augmented", "d" => "diminished",
                "AA" => "doubly augmented", "dd" => "doubly diminished", _ => Quality
            };
            string num = Number switch
            {
                1 => "unison", 2 => "second", 3 => "third", 4 => "fourth", 5 => "fifth", 6 => "sixth",
                7 => "seventh", 8 => "octave", 9 => "ninth", 10 => "tenth", 11 => "eleventh", 13 => "thirteenth",
                _ => Number + "th"
            };
            return $"{q} {num}";
        }
    }

    /// <summary>
    /// Chord/scale degree label relative to the major scale: "1", "♭3", "3", "♯5", "♭7", "7", "♭9", "♯11", "13", "𝄫7".
    /// </summary>
    public string Degree => DegreeText(ascii: false);
    public string DegreeAscii => DegreeText(ascii: true);

    private string DegreeText(bool ascii)
    {
        int a = Alteration;
        string acc = a == 0 ? "" : Note.AccidentalText(a, ascii);
        return acc + Number;
    }

    public Interval Negate() => new(-Steps, -Semitones);

    /// <summary>Same interval folded into a single octave (a 9th becomes a 2nd).</summary>
    public Interval Simple
    {
        get
        {
            int oct = M.FloorDiv(Steps, 7);
            return new Interval(Steps - 7 * oct, Semitones - 12 * oct);
        }
    }

    public int PitchClassOffset => M.Mod(Semitones, 12);

    /// <summary>Parses a degree token as used in chord and scale formulas: "1", "b3", "#11", "bb7", "♭9".</summary>
    public static Interval FromDegree(string token)
    {
        var t = token.Trim().Replace("♯", "#").Replace("♭", "b").Replace("𝄫", "bb").Replace("𝄪", "##");
        int acc = 0, i = 0;
        while (i < t.Length && (t[i] == '#' || t[i] == 'b'))
        {
            acc += t[i] == '#' ? 1 : -1;
            i++;
        }
        int number = int.Parse(t[i..]);
        if (number < 1) throw new FormatException($"Bad degree '{token}'");
        int steps = number - 1;
        int semis = M.MajorSemis[M.Mod(steps, 7)] + 12 * (steps / 7) + acc;
        return new Interval(steps, semis);
    }

    public static IReadOnlyList<Interval> FromFormula(string formula)
        => formula.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(FromDegree).ToList();

    /// <summary>Best interval name for a raw semitone distance when no spelling is known (6 → A4).</summary>
    public static Interval FromSemitones(int semitones)
    {
        int s = M.Mod(semitones, 12);
        Interval[] table = { P1, m2, M2, m3, M3, P4, A4, P5, m6, M6, m7, M7 };
        return table[s];
    }

    public override string ToString() => ShortName;
}

internal static class StringExt
{
    public static string Join(this IEnumerable<string> items, string sep) => string.Join(sep, items);

    public static string Pretty(string asciiSymbol)
    {
        // b9 → ♭9, #11 → ♯11 (only accidentals directly before a digit; letters like "sus" are untouched)
        var sb = new StringBuilder(asciiSymbol.Length);
        for (int i = 0; i < asciiSymbol.Length; i++)
        {
            char c = asciiSymbol[i];
            bool beforeDigit = i + 1 < asciiSymbol.Length && char.IsDigit(asciiSymbol[i + 1]);
            if (c == 'b' && beforeDigit) sb.Append('♭');
            else if (c == '#' && beforeDigit) sb.Append('♯');
            else sb.Append(c);
        }
        return sb.ToString();
    }
}
