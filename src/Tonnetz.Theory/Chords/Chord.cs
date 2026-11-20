using System.Text.RegularExpressions;

namespace Tonnetz.Theory;

/// <summary>One tone of a chord: the spelled note and its interval above the root.</summary>
public readonly record struct ChordTone(Note Note, Interval Interval)
{
    /// <summary>Degree label: "1", "♭3", "♯11" …</summary>
    public string Label => Interval.Degree;
}

/// <summary>A concrete chord: root + quality (+ optional slash bass). All notes are computed from the formula.</summary>
public sealed record Chord(Note Root, ChordQuality Quality, Note? Bass = null)
{
    public IReadOnlyList<ChordTone> Tones => Quality.Intervals.Select(i => new ChordTone(Spell(i), i)).ToList();

    /// <summary>Theoretical spelling, except double sharps/flats are respelled (F♯7♯9 → A, not G𝄪) — the 𝄫7 of a dim7 is kept.</summary>
    private Note Spell(Interval i)
    {
        var n = Root.Transpose(i);
        if (Math.Abs(n.Accidental) >= 2 && !(i.Steps == 6 && i.Semitones == 9)) n = n.Simplified();
        return n;
    }
    public IReadOnlyList<Note> Notes => Tones.Select(t => t.Note).ToList();

    public string Symbol => Root.Name + Quality.DisplaySymbol + (Bass is { } b ? "/" + b.Name : "");
    public string AsciiSymbol => Root.AsciiName + Quality.Symbol + (Bass is { } b ? "/" + b.AsciiName : "");
    public override string ToString() => Symbol;

    public Note BassNote => Bass ?? Root;

    /// <summary>The chord tone with this pitch class, or null. (Never compare a ChordTone to default: C's root equals it.)</summary>
    public ChordTone? ToneFor(int pitchClass)
    {
        foreach (var t in Tones) if (t.Note.PitchClass == pitchClass) return t;
        return null;
    }

    /// <summary>Pitch classes of the chord tones (absolute, 12-bit).</summary>
    public int ChordMask => M.RotateMask(Quality.Mask, Root.PitchClass);

    /// <summary>Chord tones plus the slash bass.</summary>
    public int Mask => ChordMask | (Bass is { } b ? 1 << b.PitchClass : 0);

    public bool HasSlashBass => Bass is { } b && b.PitchClass != Root.PitchClass;
    public bool BassIsChordTone => Bass is not { } b || (ChordMask & 1 << b.PitchClass) != 0;

    /// <summary>Describes the inversion implied by the bass note.</summary>
    public string Inversion
    {
        get
        {
            if (!HasSlashBass) return "Root position";
            var bass = Bass!.Value;
            if (ToneFor(bass.PitchClass) is not { } tone) return $"Slash chord — {bass.Name} in the bass is not a chord tone";
            return M.Mod(tone.Interval.Steps, 7) switch
            {
                2 => "1st inversion (3rd in the bass)",
                4 => "2nd inversion (5th in the bass)",
                6 => "3rd inversion (7th in the bass)",
                _ => $"{tone.Label} in the bass"
            };
        }
    }

    public Chord Transpose(Interval interval) => new(Root.Transpose(interval), Quality, Bass?.Transpose(interval));

    /// <summary>Chromatic transposition; the new root gets the conventional spelling (D♭ not C♯, F♯ not G♭).</summary>
    public Chord TransposeSemitones(int semitones)
    {
        var newRoot = Note.Conventional(Root.PitchClass + semitones);
        var iv = Root.IntervalTo(newRoot);
        return new Chord(newRoot, Quality, Bass?.Transpose(iv));
    }

    public Chord WithBass(Note? bass) => this with { Bass = bass is { } b && b.PitchClass == Root.PitchClass ? null : bass };

    public static Chord Parse(string symbol) => ChordParser.Parse(symbol);
    public static bool TryParse(string symbol, out Chord? chord) => ChordParser.TryParse(symbol, out chord, out _);
}

/// <summary>
/// Parses chord symbols. Known names come from the catalog (with many spellings: Cmaj7, CΔ7, CM7, C-7, Cø, C°7 …).
/// Anything else is composed from a known base plus modifiers (b5, #5, b9, #9, #11, b13, add9, omit5, sus4 …),
/// so symbols like C7♭9♯11♭13 or Cm11(omit9) always work.
/// </summary>
public static class ChordParser
{
    private static readonly Regex ModToken = new(@"^(add|omit|no|sus)?([b#]*)(13|11|9|7|6|5|4|3|2)", RegexOptions.Compiled);

    public static Chord Parse(string symbol)
    {
        if (!TryParse(symbol, out var chord, out var error)) throw new FormatException(error);
        return chord!;
    }

    public static bool TryParse(string symbol, out Chord? chord, out string? error)
    {
        chord = null;
        error = null;
        var s = (symbol ?? "").Trim().Replace(" ", "");
        if (s.Length == 0) { error = "Empty chord symbol"; return false; }

        // Root: letter + accidentals
        int i = 1;
        while (i < s.Length && "#b♯♭x𝄪𝄫".Contains(s[i]))
        {
            // "Cb5" etc.: an accidental is always part of the root (standard convention)
            i++;
            if (char.IsSurrogate(s[i - 1]) && i < s.Length) i++;
        }
        if (!Note.TryParse(s[..i], out var root)) { error = $"Bad root in '{symbol}'"; return false; }
        var rest = s[i..];

        // Slash bass: last '/' followed by a valid note (6/9 is not a slash chord)
        Note? bass = null;
        int slash = rest.LastIndexOf('/');
        if (slash >= 0 && Note.TryParse(rest[(slash + 1)..], out var b))
        {
            bass = b;
            rest = rest[..slash];
        }

        var quality = ParseQuality(rest, out error);
        if (quality is null) return false;
        chord = new Chord(root, quality, bass is { } bb && bb.PitchClass == root.PitchClass ? null : bass);
        return true;
    }

    public static ChordQuality? ParseQuality(string suffix, out string? error)
    {
        error = null;
        var norm = NormalizeSuffix(suffix);
        if (ChordCatalog.Find(norm) is { } exact) return exact;

        // Longest known base prefix, then modifiers.
        ChordQuality? baseQ = null;
        int baseLen = 0;
        for (int len = norm.Length; len >= 0; len--)
        {
            if (ChordCatalog.Find(norm[..len]) is { } q) { baseQ = q; baseLen = len; break; }
        }
        if (baseQ is null) { error = $"Unknown chord type '{suffix}'"; return null; }

        var intervals = baseQ.Intervals.ToList();
        var rest = norm[baseLen..];
        while (rest.Length > 0)
        {
            var m = ModToken.Match(rest);
            if (!m.Success) { error = $"Cannot read '{rest}' in chord type '{suffix}'"; return null; }
            var kind = m.Groups[1].Value;
            var acc = m.Groups[2].Value;
            int number = int.Parse(m.Groups[3].Value);
            rest = rest[m.Length..];

            switch (kind)
            {
                case "sus":
                    intervals.RemoveAll(x => x.Steps == 2);
                    intervals.Add(number == 2 ? Interval.M2 : Interval.P4);
                    break;
                case "omit":
                case "no":
                    intervals.RemoveAll(x => x.Number == number || (number == 3 && x.Steps == 2));
                    break;
                case "add":
                {
                    int n = number switch { 2 => 9, 4 => 11, _ => number };
                    intervals.Add(Interval.FromDegree(acc + n));
                    break;
                }
                default:
                {
                    if (acc.Length == 0)
                    {
                        // bare number: 7 means minor 7th in chord-symbol convention; 9/11/13 natural
                        intervals.Add(number == 7 ? Interval.m7 : Interval.FromDegree(number.ToString()));
                    }
                    else
                    {
                        var alt = Interval.FromDegree(acc + number);
                        if (number == 5) intervals.RemoveAll(x => x.Steps == 4);
                        else intervals.RemoveAll(x => x.Steps == alt.Steps && x.Alteration == 0);
                        intervals.Add(alt);
                    }
                    break;
                }
            }
        }

        intervals = intervals.GroupBy(x => x.PitchClassOffset).Select(g => g.First()).ToList();
        if (!intervals.Any(x => x.Semitones == 0)) intervals.Add(Interval.P1);

        if (ChordCatalog.FindByIntervals(intervals) is { } known) return known;
        var formula = intervals.OrderBy(x => x.Steps).ThenBy(x => x.Semitones).Select(x => x.Degree).Join(" ");
        return new ChordQuality(norm, "Custom (" + formula + ")", intervals, commonness: 1, composed: true);
    }

    /// <summary>Converts the many ways of writing a chord suffix into one canonical ASCII form.</summary>
    public static string NormalizeSuffix(string suffix)
    {
        var s = (suffix ?? "").Trim().Replace(" ", "")
            .Replace("♯", "#").Replace("♭", "b").Replace("𝄫", "bb").Replace("𝄪", "##");

        s = Regex.Replace(s, "ø(9|11|13)", "m$1b5");
        s = s.Replace("ø7", "m7b5").Replace("ø", "m7b5");
        s = Regex.Replace(s, "Δ(?=\\d)", "maj");
        s = s.Replace("Δ", "maj7");
        s = s.Replace("°7", "dim7").Replace("°", "dim");
        s = Regex.Replace(s, "^o7", "dim7");
        s = Regex.Replace(s, "^omaj7", "dimmaj7");
        s = Regex.Replace(s, "^o$", "dim");
        s = Regex.Replace(s, "^-", "m");
        s = s.Replace("(", "").Replace(")", "").Replace(",", "");
        s = s.Replace("6/9", "69");
        s = s.Replace("min", "m");
        s = Regex.Replace(s, "mi(?=\\d|$|maj)", "m");
        s = Regex.Replace(s, "(Maj|MA|Ma|ma)(?=\\d|$)", "maj");
        s = Regex.Replace(s, "M(?=\\d|$)", "maj");
        s = Regex.Replace(s, "^\\+", "aug");
        s = Regex.Replace(s, "\\+(?=\\d)", "#");
        s = Regex.Replace(s, "\\+$", "#5");
        if (s == "alt") s = "7alt";
        s = Regex.Replace(s, "sus(?![24])", "sus4");
        if (s == "dom") s = "7";
        s = Regex.Replace(s, "^dom(?=\\d)", "");
        return s;
    }
}
