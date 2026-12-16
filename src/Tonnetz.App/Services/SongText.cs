using System.Text;
using System.Text.RegularExpressions;
using Tonnetz.Theory;

namespace Tonnetz.App.Services;

/// <summary>
/// Songs as text: ChordPro (<c>[Am]words</c>, <c>{c: Chorus}</c>, <c>{start_of_verse}</c>) and the "chords over lyrics"
/// sheets of chord sites (a line of chords, the words under it, each chord at the column where it changes).
/// A song is the bar list with three things added per bar: the section that starts there, the words sung over it,
/// and whether a lyric line starts there. Words are kept exactly as written (spaces included), so a word split by a
/// chord change joins up again; a "\n" inside a bar's words is a new lyric line that starts in that bar
/// (a pick-up: "And [C]then …" sings "And" at the end of the bar before).
/// </summary>
public static partial class SongText
{
    public sealed record Result(string? Title, int? Bpm, IReadOnlyList<BarData> Bars, IReadOnlyList<string> Unknown);

    private static readonly string[] SectionWords =
        { "intro", "verse", "pre-chorus", "prechorus", "chorus", "refrain", "bridge", "solo", "instrumental", "interlude",
          "outro", "coda", "hook", "tag", "break", "riff", "ending", "post-chorus" };

    [GeneratedRegex(@"\[([^\]]*)\]")] private static partial Regex InlineChord();
    [GeneratedRegex(@"\S+")] private static partial Regex Token();
    [GeneratedRegex(@"^\{\s*([A-Za-z_\-]+)\s*(?::\s*(.*?))?\s*\}$")] private static partial Regex Directive();

    private static bool IsChord(string token, out Chord? chord)
    {
        chord = null;
        return token.Length <= 16 && Chord.TryParse(token, out chord) && chord is not null;
    }

    /// <summary>Tokens a chord line may hold besides chords: bar lines, repeats, "no chord".</summary>
    private static bool IsFiller(string token) =>
        token is "|" or "||" or "|:" or ":|" or "-" or "/" or "%" or "N.C." or "NC" or "N.C" or "(N.C.)" ||
        Regex.IsMatch(token, @"^\(?[xX×]\d+\)?$") || Regex.IsMatch(token, @"^\(?\d+[xX×]\)?$");

    /// <summary>A line made only of chords (at least one) and bar-line / repeat marks.</summary>
    public static bool IsChordLine(string line)
    {
        bool any = false;
        foreach (Match m in Token().Matches(line))
        {
            string t = m.Value.Trim('|');
            if (t.Length == 0 || IsFiller(m.Value)) continue;
            if (!IsChord(t, out _)) return false;
            any = true;
        }
        return any;
    }

    /// <summary>"[Verse 1]", "[Chorus]", "Chorus:", "Pre-Chorus 2" … → the section name; null if the line is not a heading.</summary>
    public static string? SectionHeading(string line)
    {
        string t = line.Trim();
        if (t.Length == 0 || t.Length > 40) return null;
        bool bracketed = t.StartsWith('[') && t.EndsWith(']') && t.IndexOf(']') == t.Length - 1;
        if (bracketed)
        {
            string inner = t[1..^1].Trim();
            return inner.Length > 0 && !IsChord(inner, out _) ? inner : null;
        }
        string word = t.TrimEnd(':').Trim();
        string first = word.Split(' ', 2)[0].ToLowerInvariant();
        return SectionWords.Contains(first) && (t.EndsWith(':') || word.Split(' ').Length <= 2) && !IsChordLine(t) ? word : null;
    }

    /// <summary>Does this text look like a song (chords with words, or ChordPro), rather than a bare chord chart?</summary>
    public static bool LooksLikeSong(string text)
    {
        var lines = text.Replace("\r", "").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string l = lines[i];
            if (Directive().IsMatch(l.Trim())) return true;
            var inline = InlineChord().Matches(l);
            if (inline.Count > 0 && inline.Any(m => IsChord(m.Groups[1].Value.Trim(), out _)) && InlineChord().Replace(l, "").Trim().Length > 0)
                return true;
            if (IsChordLine(l) && !l.Contains('|') && i + 1 < lines.Length && IsLyricLine(lines[i + 1])) return true;
        }
        return false;
    }

    private static bool IsLyricLine(string line) =>
        line.Trim().Length > 0 && !IsChordLine(line) && SectionHeading(line) is null && !Directive().IsMatch(line.Trim())
        && !InlineChord().Matches(line).Any(m => IsChord(m.Groups[1].Value.Trim(), out _));

    /// <summary>
    /// Words typed into one bar end with a space, so the next bar's words don't run into them ("love" + "you" would
    /// show as "loveyou" with the two chords crammed together). A trailing "-" or space keeps the bar as written
    /// ("beau-" + "tiful" is one word split across a chord change).
    /// </summary>
    public static string EndBarWords(string? words)
    {
        if (string.IsNullOrEmpty(words) || words.Trim().Length == 0) return words ?? "";
        char last = words[^1];
        return char.IsWhiteSpace(last) || last == '-' ? words : words + " ";
    }

    public static Result Read(string text)
    {
        var bars = new List<BarData>();
        var unknown = new List<string>();
        string? title = null, pendingSection = null, pickup = null;
        int? bpm = null;
        List<double>? beats = null;
        var lines = text.Replace("\r", "").Split('\n');

        void AddBar(Chord chord, string lyric, bool newLine)
        {
            var bar = new BarData { Symbol = chord.AsciiSymbol, Beats = 4, Lyric = lyric.Length == 0 ? null : lyric, NewLine = newLine };
            if (pendingSection is not null) { bar.Section = pendingSection; bar.NewLine = true; pendingSection = null; }
            if (pickup is not null) { bar.Lyric = pickup + (bar.Lyric ?? ""); bar.NewLine = true; pickup = null; }
            bars.Add(bar);
        }

        // words before the first chord of a line are sung at the end of the bar before: they start a new line inside it
        bool Pickup(string words)
        {
            if (words.Trim().Length == 0) return false;
            if (bars.Count == 0 || pendingSection is not null) { pickup = (pickup ?? "") + words; return true; }
            var last = bars[^1];
            last.Lyric = (last.Lyric ?? "") + "\n" + words;
            return true;
        }

        for (int i = 0; i < lines.Length; i++)
        {
            string raw = lines[i].TrimEnd();
            string line = raw.Trim();
            if (line.Length == 0) continue;

            // {directives}
            var d = Directive().Match(line);
            if (d.Success)
            {
                string name = d.Groups[1].Value.ToLowerInvariant(), value = d.Groups[2].Value.Trim();
                switch (name)
                {
                    case "title" or "t": title = value; break;
                    case "tempo": if (int.TryParse(value, out int t)) bpm = t; break;
                    case "c" or "comment" or "ci" or "comment_italic" or "cb" or "comment_box": if (value.Length > 0) pendingSection = value; break;
                    case "x_tootnote_beats":
                        beats = value.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                            .Select(v => double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var b) ? b : 4).ToList();
                        break;
                    default:
                        if (name.StartsWith("start_of_") || name is "sov" or "soc" or "sob" or "sot")
                        {
                            string part = name switch { "sov" => "verse", "soc" => "chorus", "sob" => "bridge", "sot" => "tab", _ => name["start_of_".Length..] };
                            if (part is not ("tab" or "grid" or "abc" or "ly" or "svg" or "textblock"))
                                pendingSection = value.Length > 0 ? value : char.ToUpperInvariant(part[0]) + part[1..];
                        }
                        break;
                }
                continue;
            }

            if (SectionHeading(line) is { } heading) { pendingSection = heading; continue; }

            // ChordPro: [C]words [G]more words
            var inline = InlineChord().Matches(raw);
            if (inline.Count > 0)
            {
                bool first = true;
                string carry = "";
                bool pickedUp = Pickup(raw[..inline[0].Index].TrimStart());
                for (int k = 0; k < inline.Count; k++)
                {
                    var m = inline[k];
                    int end = k + 1 < inline.Count ? inline[k + 1].Index : raw.Length;
                    string words = raw[(m.Index + m.Length)..end];
                    string symbol = m.Groups[1].Value.Trim();
                    if (IsChord(symbol, out var chord))
                    {
                        AddBar(chord!, carry + words, newLine: first && !pickedUp);
                        first = false;
                        carry = "";
                    }
                    else
                    {
                        if (symbol.Length > 0 && !IsFiller(symbol)) unknown.Add(symbol);
                        if (bars.Count > 0 && !first) bars[^1].Lyric = (bars[^1].Lyric ?? "") + words;
                        else carry += words;
                    }
                }
                continue;
            }

            // a line of chords: with the words under it, each chord takes the words from its column on
            if (IsChordLine(raw))
            {
                var chords = Token().Matches(raw).Where(m => !IsFiller(m.Value) && m.Value.Trim('|').Length > 0)
                    .Select(m => (Column: m.Index, Chord: Chord.Parse(m.Value.Trim('|')))).ToList();
                string lyric = i + 1 < lines.Length && IsLyricLine(lines[i + 1]) ? lines[++i].TrimEnd() : "";
                bool pickedUp = lyric.Length > 0 && Pickup(lyric[..Math.Min(chords[0].Column, lyric.Length)]);
                for (int k = 0; k < chords.Count; k++)
                {
                    // the first chord also takes blank space before it (unless that held a pick-up)
                    int from = k == 0 && !pickedUp ? 0 : Math.Min(chords[k].Column, lyric.Length);
                    int to = k + 1 < chords.Count ? Math.Min(chords[k + 1].Column, lyric.Length) : lyric.Length;
                    string words = to > from ? lyric[from..to] : "";
                    AddBar(chords[k].Chord, k == 0 ? words.TrimStart() : words, newLine: k == 0 && !pickedUp);
                }
                continue;
            }

            // words with no chord: the chord before goes on under them
            if (bars.Count > 0 && pendingSection is null) bars[^1].Lyric = (bars[^1].Lyric ?? "") + "\n" + raw.Trim();
            else pickup = (pickup ?? "") + raw.Trim() + " ";
        }

        if (beats is not null && beats.Count == bars.Count)
            for (int k = 0; k < bars.Count; k++) bars[k].Beats = Math.Clamp(beats[k], 0.5, 32);
        foreach (var b in bars)
            if (b.Lyric is { } l && l.Trim().Length == 0) b.Lyric = null;
        if (bars.Count > 0) bars[0].NewLine = true;
        return new Result(title, bpm, bars, unknown);
    }

    /// <summary>The song as ChordPro: sections as comments, each lyric line with its chords in brackets.</summary>
    public static string Write(string? title, int bpm, IReadOnlyList<BarData> bars)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(title)) sb.Append("{title: ").Append(title.Trim()).AppendLine("}");
        sb.Append("{tempo: ").Append(bpm).AppendLine("}");
        if (bars.Any(b => b.Beats != 4))
            sb.Append("{x_tootnote_beats: ")
              .Append(string.Join(" ", bars.Select(b => b.Beats.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture))))
              .AppendLine("}");

        var line = new StringBuilder();
        void Flush() { if (line.Length > 0) sb.AppendLine(line.ToString().TrimEnd()); line.Clear(); }

        foreach (var b in bars)
        {
            if (!string.IsNullOrWhiteSpace(b.Section))
            {
                Flush();
                sb.AppendLine().Append("{c: ").Append(b.Section.Trim()).AppendLine("}");
            }
            else if (b.NewLine) Flush();
            var parts = (b.Lyric ?? "").Split('\n');
            line.Append('[').Append(b.Symbol).Append(']').Append(parts[0]);
            for (int p = 1; p < parts.Length; p++) { Flush(); line.Append(parts[p]); }
        }
        Flush();
        return sb.ToString().TrimEnd() + "\n";
    }
}
