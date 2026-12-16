using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tonnetz.App.Localization;
using Tonnetz.App.Services;
using Tonnetz.Theory;

namespace Tonnetz.App.ViewModels;

/// <summary>Saved progressions (open, save, new) and progressions as text (copy, paste, share).</summary>
public partial class MainViewModel
{
    private ProgressionLibrary? _library;
    private string? _savedSnapshot;

    public ProgressionLibrary Library => _library ??= new ProgressionLibrary(_store.LibraryFolder);

    /// <summary>Name of the open saved progression (null = never saved under a name).</summary>
    [ObservableProperty] public partial string? CurrentName { get; set; }
    /// <summary>The progression header: "PROGRESSION", or the saved name ("•" when changed since saving).</summary>
    [ObservableProperty] public partial string ProgressionTitle { get; set; } = "";

    private string Snapshot() => SnapshotOf(Bars.Select(b => b.ToData()), IsAutoKey, ManualTonic, ManualMode?.Name);

    /// <summary>What "changed since saving" compares: chords, lengths, sections, words and the key.</summary>
    private static string SnapshotOf(IEnumerable<BarData> bars, bool autoKey, string? tonic, string? mode) =>
        string.Join(" ", bars.Select(b => $"{b.Symbol}:{b.Beats}:{b.Section}:{b.NewLine}:{b.Lyric}")) + $"|{autoKey}|{tonic}|{mode}";

    private void UpdateProgressionTitle()
    {
        bool changed = CurrentName is not null && _savedSnapshot is not null && Snapshot() != _savedSnapshot;
        ProgressionTitle = CurrentName is null ? L.T("PROGRESSION") : CurrentName.ToUpperInvariant() + (changed ? "  •" : "");
    }

    [RelayCommand] private void OpenLibrary() => Overlay = new LibraryViewModel(this);
    [RelayCommand] private void OpenSongEditor() => Overlay = new SongEditorViewModel(this);

    private ProgressionFile CurrentFile(string name) => new()
    {
        Name = name,
        Bars = Bars.Select(b => b.ToData()).ToList(),
        AutoKey = IsAutoKey,
        Tonic = ManualTonic,
        Mode = ManualMode?.Name ?? "Ionian",
        Bpm = Bpm,
    };

    public void SaveToLibrary(string name)
    {
        name = name.Trim();
        if (name.Length == 0) return;
        Library.Save(CurrentFile(name));
        CurrentName = name;
        _savedSnapshot = Snapshot();
        Save();
    }

    public bool OpenFromLibrary(string name)
    {
        if (Library.Get(name) is not { } f) return false;
        var bars = f.Bars.Select(BarViewModel.FromData).OfType<BarViewModel>().ToList();
        if (bars.Count == 0) return false;
        _loading = true;
        Bars.Clear();
        foreach (var b in bars) Bars.Add(b);
        ManualTonic = Tonics.Contains(f.Tonic) ? f.Tonic : "C";
        ManualMode = ScaleCatalog.Find(f.Mode) ?? ScaleCatalog.Major;
        IsAutoKey = f.AutoKey;
        Bpm = Math.Clamp(f.Bpm, 30, 300);
        CurrentName = f.Name;
        _loading = false;
        _savedSnapshot = Snapshot();
        SelectBar(Bars[0], audition: false);
        Refresh();
        return true;
    }

    public void DeleteFromLibrary(string name)
    {
        Library.Delete(name);
        if (string.Equals(CurrentName, name, StringComparison.OrdinalIgnoreCase)) { CurrentName = null; Save(); }
    }

    /// <summary>A new, empty progression (one bar of C). The old one stays in the library if it was saved.</summary>
    public void NewProgression() => ReplaceBars(new[] { (Chord.Parse("C"), 4.0) }, name: null, autoKey: true);

    private void ReplaceBars(IReadOnlyList<(Chord Chord, double Beats)> bars, string? name, bool autoKey)
    {
        _loading = true;
        Bars.Clear();
        foreach (var (c, beats) in bars) Bars.Add(new BarViewModel(c, beats));
        IsAutoKey = autoKey;
        CurrentName = name;
        _savedSnapshot = null;
        _loading = false;
        SelectBar(Bars[0], audition: false);
        Refresh();
    }

    /// <summary>
    /// Replaces the progression with a song read from text (ChordPro, or chords over lyrics): chords, words, sections,
    /// and the tempo when the text has one. False (and nothing changed) when there are no chords.
    /// </summary>
    public bool ImportSong(string text, out string? note)
    {
        var r = SongText.Read(text);
        note = r.Unknown.Count == 0 ? null : L.F("Not chords, skipped: {0}", string.Join(" ", r.Unknown.Distinct().Take(6)));
        var bars = r.Bars.Select(BarViewModel.FromData).OfType<BarViewModel>().ToList();
        if (bars.Count == 0)
        {
            note ??= L.T("There are no chords in that text.");
            return false;
        }
        _loading = true;
        Bars.Clear();
        foreach (var b in bars) Bars.Add(b);
        IsAutoKey = true;
        if (r.Bpm is { } bpm) Bpm = Math.Clamp(bpm, 30, 300);
        CurrentName = null;
        _savedSnapshot = null;
        _loading = false;
        SelectBar(Bars[0], audition: false);
        Refresh();
        return true;
    }

    /// <summary>The progression as a ChordPro song (sections, words, chords; lengths in a Tootnote line other apps ignore).</summary>
    public string SongTextNow() => SongText.Write(CurrentName, Bpm, Bars.Select(b => b.ToData()).ToList());

    /// <summary>Some bar has words.</summary>
    public bool HasLyrics => Bars.Any(b => b.HasLyric);

    /// <summary>Words, sections or line breaks were edited: keep them, and show them where the progression plays.</summary>
    public void SongChanged()
    {
        OnPropertyChanged(nameof(HasLyrics));
        Save();
        if (IsPlaying) BuildPlayCards();
        if (DrumsOn) OnPlanChanged();
    }

    /// <summary>The progression as a chord chart (title, key, tempo, bars).</summary>
    public string ChartText() => ChordChart.Write(CurrentName, KeyForIndex(0).Name, Bpm, Bars.Select(b => (b.Chord, b.Beats)).ToList());

    /// <summary>
    /// Replaces the progression with chords read from text. False (and nothing changed) when there are no chords;
    /// <paramref name="note"/> says what was skipped or what went wrong.
    /// </summary>
    public bool ImportChart(string text, out string? note)
    {
        if (SongText.LooksLikeSong(text)) return ImportSong(text, out note);
        var r = ChordChart.Read(text);
        note = r.Unknown.Count == 0 ? null : L.F("Not chords, skipped: {0}", string.Join(" ", r.Unknown.Take(6)));
        if (r.Bars.Count == 0)
        {
            note ??= L.T("There are no chords in that text.");
            return false;
        }
        ReplaceBars(r.Bars, name: null, autoKey: true);
        return true;
    }
}
