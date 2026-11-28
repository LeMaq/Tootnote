using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using Avalonia.Data;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;

namespace Tonnetz.App.Localization;

/// <summary>A language the app is translated into.</summary>
public sealed record Language(string Code, string NativeName, string EnglishName)
{
    public override string ToString() => NativeName;
}

/// <summary>One translatable text; bindings follow <see cref="Value"/>, which changes with the language.</summary>
public sealed class LocString : INotifyPropertyChanged
{
    internal LocString(string key) { Key = key; }
    public string Key { get; }
    public string Value => Loc.Instance.Get(Key);
    public event PropertyChangedEventHandler? PropertyChanged;
    internal void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
    public override string ToString() => Value;
}

/// <summary>
/// Translations, gettext style: the English text is the key, each language file maps it to its translation, and
/// anything missing falls back to English. Language changes apply at once (every bound text updates).
/// Files: Assets/i18n/&lt;code&gt;.json.
/// </summary>
public sealed class Loc
{
    public static readonly IReadOnlyList<Language> Languages = new[]
    {
        new Language("en", "English", "English"),
        new Language("pt-PT", "Português (Portugal)", "Portuguese (Portugal)"),
        new Language("pt-BR", "Português (Brasil)", "Portuguese (Brazil)"),
        new Language("es", "Español", "Spanish"),
        new Language("fr", "Français", "French"),
        new Language("de", "Deutsch", "German"),
        new Language("it", "Italiano", "Italian"),
        new Language("uk", "Українська", "Ukrainian"),
        new Language("ru", "Русский", "Russian"),
        new Language("ja", "日本語", "Japanese"),
        new Language("zh", "中文（简体）", "Chinese (Simplified)"),
    };

    public static Loc Instance { get; } = new();

    private readonly Dictionary<string, LocString> _entries = new();
    private Dictionary<string, string> _table = new();
    public Language Current { get; private set; } = Languages[0];

    /// <summary>Raised after the language changed (view models rebuild the texts they compose).</summary>
    public event Action? LanguageChanged;

    public string Get(string key) => _table.TryGetValue(key, out var v) && v.Length > 0 ? v : key;

    public LocString Entry(string key)
    {
        if (!_entries.TryGetValue(key, out var e)) _entries[key] = e = new LocString(key);
        return e;
    }

    public void SetLanguage(string? code)
    {
        var lang = Languages.FirstOrDefault(l => l.Code == code) ?? Languages[0];
        _table = lang.Code == "en" ? new Dictionary<string, string>() : LoadTable(lang.Code);
        Current = lang;
        foreach (var e in _entries.Values) e.Changed();
        LanguageChanged?.Invoke();
    }

    /// <summary>The language matching the system, or English.</summary>
    public static string SystemDefault()
    {
        var c = CultureInfo.CurrentUICulture;
        if (c.Name.StartsWith("pt", StringComparison.OrdinalIgnoreCase))
            return c.Name.EndsWith("BR", StringComparison.OrdinalIgnoreCase) ? "pt-BR" : "pt-PT";
        if (c.TwoLetterISOLanguageName == "zh") return "zh";
        return Languages.FirstOrDefault(l => l.Code == c.TwoLetterISOLanguageName)?.Code ?? "en";
    }

    public static Dictionary<string, string> LoadTable(string code)
    {
        try
        {
            using var s = AssetLoader.Open(new Uri($"avares://Tonnetz.App/Assets/i18n/{code}.json"));
            return JsonSerializer.Deserialize<Dictionary<string, string>>(s) ?? new();
        }
        catch { return new(); }
    }
}

/// <summary>Short helpers for code: <c>L.T("Play")</c>, <c>L.F("{0} bars", n)</c>.</summary>
public static class L
{
    public static string T(string english) => Loc.Instance.Get(english);
    public static string F(string english, params object?[] args) => string.Format(Loc.Instance.Get(english), args);
}

/// <summary>XAML: <c>Text="{l:T 'Add a chord'}"</c> — follows the language.</summary>
public sealed class T : MarkupExtension
{
    public T() { }
    public T(string key) { Key = key; }
    public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new ReflectionBinding(nameof(LocString.Value)) { Source = Loc.Instance.Entry(Key), Mode = BindingMode.OneWay };
}
