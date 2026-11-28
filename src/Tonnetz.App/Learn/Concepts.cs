using System.Text.Json;
using Avalonia.Platform;
using Tonnetz.App.Localization;

namespace Tonnetz.App.Learn;

public enum Level { Beginner = 1, Player = 2, Nerd = 3 }

/// <summary>Where "Try it" takes you.</summary>
public enum TryIt { None, Keyboard, TheoryChord, KeyPanel, Circle, CircleDominants, CircleBorrowed, LabAdd, LabMove, Picker, Progression, TheoryNext, TheoryInto, TheoryScales, ModeChange, Shape }

/// <summary>One idea the app can explain and test, and what you should know first.</summary>
public sealed record Concept(string Id, Level Level, string[] Needs, TryIt Try);

/// <summary>A concept's text in the current language.</summary>
public sealed record ConceptText(string Title, string What, string Why, string How);

/// <summary>
/// The map every learning feature reads from: the ? badges open a concept, the tour walks a few, the test asks
/// questions per concept, and "learn next" picks the first concept you have not mastered whose prerequisites you have.
/// Text lives in Assets/learn/&lt;language&gt;.json (English is the fallback).
/// </summary>
public static class Concepts
{
    public static readonly IReadOnlyList<Concept> All = new Concept[]
    {
        new("pitch", Level.Beginner, Array.Empty<string>(), TryIt.Keyboard),
        new("interval", Level.Beginner, new[] { "pitch" }, TryIt.TheoryChord),
        new("scale", Level.Beginner, new[] { "interval" }, TryIt.KeyPanel),
        new("chord", Level.Beginner, new[] { "interval" }, TryIt.LabAdd),
        new("key-signature", Level.Player, new[] { "scale" }, TryIt.Circle),
        new("chord-quality", Level.Player, new[] { "chord" }, TryIt.Picker),
        new("inversion", Level.Player, new[] { "chord" }, TryIt.Picker),
        new("degree-roman", Level.Player, new[] { "scale", "chord" }, TryIt.Progression),
        new("function", Level.Player, new[] { "degree-roman" }, TryIt.TheoryNext),
        new("circle-of-fifths", Level.Player, new[] { "key-signature" }, TryIt.Circle),
        new("voicing", Level.Player, new[] { "chord" }, TryIt.Shape),
        new("mode", Level.Player, new[] { "scale", "circle-of-fifths" }, TryIt.ModeChange),
        new("secondary-dominant", Level.Nerd, new[] { "function", "circle-of-fifths" }, TryIt.CircleDominants),
        new("borrowed-chord", Level.Nerd, new[] { "mode" }, TryIt.CircleBorrowed),
        new("voice-leading", Level.Nerd, new[] { "chord", "interval" }, TryIt.LabMove),
        new("chord-scale", Level.Nerd, new[] { "mode", "chord-quality" }, TryIt.TheoryScales),
        new("approach", Level.Nerd, new[] { "secondary-dominant" }, TryIt.TheoryInto),
    };

    public static Concept? Find(string id) => All.FirstOrDefault(c => c.Id == id);

    private static Dictionary<string, ConceptText>? _english, _current;
    private static string? _currentCode;

    public static ConceptText Text(string id)
    {
        _english ??= Load("en");
        string code = Loc.Instance.Current.Code;
        if (_currentCode != code) { _current = code == "en" ? _english : Load(code); _currentCode = code; }
        if (_current!.TryGetValue(id, out var t)) return t;
        return _english.TryGetValue(id, out var e) ? e : new ConceptText(id, "", "", "");
    }

    public static string Title(string id) => Text(id).Title;

    private static Dictionary<string, ConceptText> Load(string code)
    {
        try
        {
            using var s = AssetLoader.Open(new Uri($"avares://Tonnetz.App/Assets/learn/{code}.json"));
            var raw = JsonSerializer.Deserialize<Dictionary<string, string[]>>(s) ?? new();
            return raw.Where(kv => kv.Value.Length == 4)
                .ToDictionary(kv => kv.Key, kv => new ConceptText(kv.Value[0], kv.Value[1], kv.Value[2], kv.Value[3]));
        }
        catch { return new(); }
    }

    /// <summary>The first concept (in teaching order) not yet mastered whose prerequisites are.</summary>
    public static Concept? LearnNext(IReadOnlyDictionary<string, Mastery> mastery)
    {
        bool Known(string id) => mastery.TryGetValue(id, out var m) && m.IsMastered;
        return All.FirstOrDefault(c => !Known(c.Id) && c.Needs.All(Known)) ?? All.FirstOrDefault(c => !Known(c.Id));
    }
}

/// <summary>Right / asked answers for one concept; mastered at 2 right and ≥ 70 %.</summary>
public sealed class Mastery
{
    public int Right { get; set; }
    public int Asked { get; set; }
    public double Ratio => Asked == 0 ? 0 : Right / (double)Asked;
    public bool IsMastered => Right >= 2 && Ratio >= 0.7;
}
