using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tonnetz.App.Localization;

namespace Tonnetz.App.ViewModels;

/// <summary>One bar in the lyrics editor: the bar itself (edited in place) and its number.</summary>
public sealed record SongRow(int Number, BarViewModel Bar)
{
    public string NumberText => Number.ToString();
}

/// <summary>
/// Words and sections: each bar holds the words sung over it, may start a section (Verse, Chorus …) and may start a
/// lyric line. Edits go straight into the bars; closing keeps them (saved, and shown where the progression plays).
/// A song can also come in as text (ChordPro, or chords over lyrics from a chord site) and go out as ChordPro.
/// </summary>
public sealed partial class SongEditorViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public SongEditorViewModel(MainViewModel main)
    {
        _main = main;
        Rows = main.Bars.Select((b, i) => new SongRow(i + 1, b)).ToList();
    }

    public IReadOnlyList<SongRow> Rows { get; private set; }

    [ObservableProperty] public partial string Status { get; set; } = "";

    [RelayCommand]
    private void Close() => _main.CloseOverlayCommand.Execute(null);      // closing keeps the words (MainViewModel.OnOverlayChanged)

    /// <summary>The song as ChordPro, for the clipboard (the view does the copying).</summary>
    public string CopyText()
    {
        Status = L.T("Copied as ChordPro: songbook apps and chord sites read it.");
        return _main.SongTextNow();
    }

    /// <summary>A song from the clipboard replaces the progression (the view reads it).</summary>
    public void PasteText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) { Status = L.T("The clipboard has no text."); return; }
        if (!_main.ImportSong(text, out var note)) { Status = note ?? ""; return; }
        Rows = _main.Bars.Select((b, i) => new SongRow(i + 1, b)).ToList();
        OnPropertyChanged(nameof(Rows));
        int words = _main.Bars.Count(b => b.HasLyric), sections = _main.Bars.Count(b => b.HasSection);
        Status = (note is null ? "" : note + " ") + L.F("{0} bars, {1} with words, {2} sections.", _main.Bars.Count, words, sections);
        _main.SongChanged();
    }
}
