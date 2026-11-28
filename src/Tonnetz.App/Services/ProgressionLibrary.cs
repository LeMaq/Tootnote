using System.Text;
using System.Text.Json;
using Tonnetz.Theory;

namespace Tonnetz.App.Services;

/// <summary>One saved progression: its bars, key and tempo.</summary>
public sealed class ProgressionFile
{
    public string Name { get; set; } = "";
    public DateTime Saved { get; set; }
    public List<BarData> Bars { get; set; } = new();
    public bool AutoKey { get; set; } = true;
    public string Tonic { get; set; } = "C";
    public string Mode { get; set; } = "Ionian";
    public int Bpm { get; set; } = 90;
}

/// <summary>
/// The user's saved progressions: one JSON file each in a "progressions" folder next to the session (kept in memory
/// when nothing is stored, e.g. in tests). Names are free text; the file name is a cleaned-up copy of it.
/// </summary>
public sealed class ProgressionLibrary
{
    private readonly string? _folder;
    private readonly Dictionary<string, ProgressionFile> _memory = new(StringComparer.OrdinalIgnoreCase);

    public ProgressionLibrary(string? folder) => _folder = folder;

    public IReadOnlyList<ProgressionFile> All()
    {
        if (_folder is null) return _memory.Values.OrderByDescending(f => f.Saved).ToList();
        if (!Directory.Exists(_folder)) return Array.Empty<ProgressionFile>();
        var list = new List<ProgressionFile>();
        foreach (var path in Directory.GetFiles(_folder, "*.json"))
            if (Read(path) is { } f) list.Add(f);
        return list.OrderByDescending(f => f.Saved).ToList();
    }

    public ProgressionFile? Get(string name) => All().FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));

    public void Save(ProgressionFile file)
    {
        file.Name = file.Name.Trim();
        file.Saved = DateTime.UtcNow;
        if (_folder is null) { _memory[file.Name] = file; return; }
        Directory.CreateDirectory(_folder);
        string path = PathFor(file.Name);
        File.WriteAllText(path, JsonSerializer.Serialize(file, new JsonSerializerOptions { WriteIndented = true }));
    }

    public bool Delete(string name)
    {
        if (_folder is null) return _memory.Remove(name);
        var path = ExistingPath(name);
        if (path is null) return false;
        File.Delete(path);
        return true;
    }

    private static ProgressionFile? Read(string path)
    {
        try
        {
            var f = JsonSerializer.Deserialize<ProgressionFile>(File.ReadAllText(path));
            return f is { Bars.Count: > 0 } && !string.IsNullOrWhiteSpace(f.Name) ? f : null;
        }
        catch { return null; }    // a damaged file is skipped, never fatal
    }

    private string? ExistingPath(string name) =>
        Directory.Exists(_folder!) ? Directory.GetFiles(_folder!, "*.json")
            .FirstOrDefault(p => Read(p) is { } f && string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)) : null;

    /// <summary>The file that holds this name: the existing one, or a new safe file name (no path characters).</summary>
    private string PathFor(string name)
    {
        if (ExistingPath(name) is { } existing) return existing;
        string stem = FileStem(name);
        string path = Path.Combine(_folder!, stem + ".json");
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(_folder!, $"{stem} ({i}).json");
        return path;
    }

    public static string FileStem(string name)
    {
        var sb = new StringBuilder();
        foreach (char c in name.Trim())
            sb.Append(char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' ? c : '_');
        string stem = sb.ToString().Trim().TrimStart('.');
        if (stem.Length > 60) stem = stem[..60];
        return stem.Length == 0 ? "progression" : stem;
    }
}

/// <summary>
/// Progressions as plain text, to paste into a message or a document and back:
/// <code>
/// Autumn sketch
/// Key: F Lydian · 90 BPM
/// | Fmaj7 | G/F | Em7 | Am7 |
/// | Dm7 G7 | Cmaj7:8 |
/// </code>
/// A bar of 4 beats is "| Chord |"; two chords in one bar share it (2 + 2); "Chord:n" gives n beats. Reading is
/// forgiving: "C Am F G" works too (4 beats each), and other lines are ignored.
/// </summary>
public static class ChordChart
{
    public static string Write(string? title, string keyText, int bpm, IReadOnlyList<(Chord Chord, double Beats)> bars)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(title)) sb.AppendLine(title.Trim());
        sb.AppendLine($"Key: {keyText} · {bpm} BPM");
        var cells = new List<string>();
        int i = 0;
        while (i < bars.Count)
        {
            // two 2-beat chords make one 4-beat bar; four 1-beat chords too
            if (bars[i].Beats == 2 && i + 1 < bars.Count && bars[i + 1].Beats == 2)
            { cells.Add($"{bars[i].Chord.Symbol} {bars[i + 1].Chord.Symbol}"); i += 2; continue; }
            if (bars[i].Beats == 1 && i + 3 < bars.Count && bars.Skip(i).Take(4).All(b => b.Beats == 1))
            { cells.Add(string.Join(" ", bars.Skip(i).Take(4).Select(b => b.Chord.Symbol))); i += 4; continue; }
            cells.Add(bars[i].Beats == 4 ? bars[i].Chord.Symbol : $"{bars[i].Chord.Symbol}:{bars[i].Beats:0.##}");
            i++;
        }
        for (int row = 0; row < cells.Count; row += 4)
            sb.AppendLine("| " + string.Join(" | ", cells.Skip(row).Take(4)) + " |");
        return sb.ToString().TrimEnd();
    }

    public sealed record Result(string? Title, IReadOnlyList<(Chord Chord, double Beats)> Bars, IReadOnlyList<string> Unknown);

    public static Result Read(string text)
    {
        var bars = new List<(Chord, double)>();
        var unknown = new List<string>();
        string? title = null;
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("Key:", StringComparison.OrdinalIgnoreCase)) continue;
            bool isChart = line.Contains('|');
            var cells = isChart ? line.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : new[] { line };
            var parsedLine = new List<(Chord, double)>();
            var badLine = new List<string>();
            foreach (var cell in cells)
            {
                var tokens = cell.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
                if (tokens.Length == 0) continue;
                // in a chart, chords in one bar share its 4 beats; in a plain list each chord is a bar
                double share = isChart ? 4.0 / tokens.Length : 4;
                foreach (var token in tokens)
                {
                    string sym = token;
                    double beats = share;
                    int colon = token.LastIndexOf(':');
                    if (colon > 0 && double.TryParse(token[(colon + 1)..], System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var b) && b is > 0 and <= 16)
                    { sym = token[..colon]; beats = b; }
                    if (Chord.TryParse(sym, out var chord) && chord is not null) parsedLine.Add((chord, beats));
                    else badLine.Add(sym);
                }
            }
            // a line with no chords at all (and no bar lines) is a title or a comment
            if (!isChart && parsedLine.Count == 0)
            {
                if (bars.Count == 0 && title is null) title = line;
                continue;
            }
            bars.AddRange(parsedLine);
            unknown.AddRange(badLine);
        }
        return new Result(title, bars, unknown);
    }
}

/// <summary>Set by a platform host that has a share sheet (Android): title, text.</summary>
public static class SharePlatform
{
    public static Action<string, string>? ShareText { get; set; }
}
