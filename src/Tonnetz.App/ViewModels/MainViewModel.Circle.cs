using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tonnetz.App.Audio;
using Tonnetz.App.Controls;
using Tonnetz.Theory;

using Tonnetz.App.Localization;

namespace Tonnetz.App.ViewModels;

/// <summary>Theory › Circle: the circle of fifths with the key, the progression's path and tap-to-use chords.</summary>
public partial class MainViewModel
{
    [ObservableProperty] public partial Scale? CircleKey { get; set; }
    [ObservableProperty] public partial IReadOnlyList<Chord> CirclePath { get; set; } = Array.Empty<Chord>();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CircleShowsKey), nameof(CircleShowsDominants), nameof(CircleShowsBorrowed), nameof(CircleHint))]
    public partial CircleOverlay CircleOverlay { get; set; }

    public bool CircleShowsKey { get => CircleOverlay == CircleOverlay.Key; set { if (value) CircleOverlay = CircleOverlay.Key; } }
    public bool CircleShowsDominants { get => CircleOverlay == CircleOverlay.Dominants; set { if (value) CircleOverlay = CircleOverlay.Dominants; } }
    public bool CircleShowsBorrowed { get => CircleOverlay == CircleOverlay.Borrowed; set { if (value) CircleOverlay = CircleOverlay.Borrowed; } }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCirclePick), nameof(CirclePickText), nameof(CircleHint))]
    public partial CircleCell? CirclePick { get; set; }

    public bool HasCirclePick => CirclePick is not null;

    public string CirclePickText => CirclePick is not { } c ? "" :
        $"{c.Chord.Symbol}  ·  " + (c.Diatonic ? $"{c.Roman} — {L.T(Theme.Palette.FunctionName(c.Function)).ToLowerInvariant()}" : c.Secondary is { } s ? $"{s} — " + L.T("secondary dominant") : c.Borrowed ? $"{c.Roman} — " + L.T("borrowed from the parallel key") : L.T("outside the key"));

    public string CircleHint => CirclePick is not null ? "" : CircleOverlay switch
    {
        CircleOverlay.Dominants => L.T("Dashed: the dominant (V) of each chord in the key — one step clockwise from it."),
        CircleOverlay.Borrowed => L.T("Dashed: chords borrowed from the parallel key (same tonic, major ↔ minor)."),
        _ => L.T("The key’s 7 chords are one wedge. Clockwise: up a 5th, +1 ♯. Tap to hear.")
    };

    private void UpdateCircle()
    {
        CircleKey = KeyForIndex(SelectedIndex);
        CirclePath = Bars.Select(b => b.Chord).ToList();
    }

    [RelayCommand]
    private void PickCircleCell(CircleCell? cell)
    {
        CirclePick = cell;
        if (cell is null || _sound is null) return;
        var keys = KeysForChord(cell.Chord);
        if (keys.Count > 0) _sound.PlayOnce(Arranger.Chord(keys, ChannelFor(Instrument), StrumFor(Instrument)), cut: true);
    }

    [RelayCommand]
    private void CircleReplace()
    {
        if (CirclePick is not { } c || SelectedBar is null) return;
        SelectedBar.Chord = c.Chord;
        _voicingIndex = 0;
        Refresh();
    }

    [RelayCommand]
    private void CircleAdd()
    {
        if (CirclePick is { } c) InsertAfterSelected(c.Chord);
    }
}
