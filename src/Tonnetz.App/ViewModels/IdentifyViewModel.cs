using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tonnetz.App.Controls;
using Tonnetz.App.Theme;
using Tonnetz.Theory;

using Tonnetz.App.Localization;

namespace Tonnetz.App.ViewModels;

/// <summary>
/// "What chord is this?" Tap keys (or type note names); the lowest note is the bass.
/// Shows every reading the notes support, best first, and what one more note would turn them into.
/// </summary>
public partial class IdentifyViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly SortedSet<int> _midis = new();
    private bool _syncing;

    public IdentifyViewModel(MainViewModel main)
    {
        _main = main;
        foreach (var m in new[] { 55, 60, 64 }) _midis.Add(m); // G3 C4 E4 — the example from the brief
        Update(fromKeys: true);
        _main.MidiChanged += OnMidi;
        Subtitle = main.MidiDevice is not null
            ? L.T("Play the chord on your keyboard, or tap the keys. The lowest note is the bass.")
            : L.T("Tap the keys you played. The lowest note is the bass.");
    }

    public string Subtitle { get; }

    /// <summary>A chord played on the MIDI keyboard replaces the keys (moved by octaves into the range shown).</summary>
    private void OnMidi()
    {
        if (!ReferenceEquals(_main.Overlay, this)) { _main.MidiChanged -= OnMidi; return; }
        SetFromKeyboard(_main.MidiChord);
    }

    public void SetFromKeyboard(IReadOnlyList<int> keys)
    {
        if (keys.Count == 0) return;
        int shift = 0;
        while (keys[0] + shift < LowMidi) shift += 12;
        while (keys[0] + shift > LowMidi + 11) shift -= 12;
        _midis.Clear();
        foreach (int k in keys)
        {
            int m = k + shift;
            while (m > HighMidi) m -= 12;       // a wide voicing folds into the three octaves
            _midis.Add(m);
        }
        Update(fromKeys: true);
    }

    public int LowMidi => 48;   // C3
    public int HighMidi => 83;  // B5

    [ObservableProperty] public partial IReadOnlyList<KeyMark> Marks { get; set; } = Array.Empty<KeyMark>();
    [ObservableProperty] public partial int? BassMidi { get; set; }
    [ObservableProperty] public partial string Typed { get; set; } = "";
    [ObservableProperty] public partial string Played { get; set; } = "";
    [ObservableProperty] public partial bool HasResult { get; set; }
    [ObservableProperty] public partial string TopSymbol { get; set; } = "";
    [ObservableProperty] public partial string TopConfidence { get; set; } = "";
    [ObservableProperty] public partial string TopExplanation { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<ToneRow> TopTones { get; set; } = Array.Empty<ToneRow>();
    [ObservableProperty] public partial IReadOnlyList<MatchItem> OtherMatches { get; set; } = Array.Empty<MatchItem>();
    [ObservableProperty] public partial IReadOnlyList<AddNoteItem> AddOne { get; set; } = Array.Empty<AddNoteItem>();
    [ObservableProperty] public partial string Hint { get; set; } = "";
    [ObservableProperty] public partial bool HasAddOne { get; set; }
    [ObservableProperty] public partial string AddOneEmptyText { get; set; } = "";

    private Chord? _top;

    [RelayCommand]
    private void ToggleKey(int midi)
    {
        if (!_midis.Remove(midi))
        {
            _midis.Add(midi);
            _main.PlayPianoNote(midi);       // hear the key you just added
        }
        Update(fromKeys: true);
    }

    [RelayCommand]
    private void Clear()
    {
        _midis.Clear();
        Update(fromKeys: true);
    }

    [RelayCommand]
    private void AddToProgression()
    {
        if (_top is not null) _main.ApplyPicked(PickerMode.Append, _top);
    }

    [RelayCommand]
    private void UseCompletion(AddNoteItem? item)
    {
        if (item is null) return;
        // add the suggested notes above the current top note
        int top = _midis.Count > 0 ? _midis.Max : 59;
        foreach (var t in item.Completion.Added)
        {
            int m = top + 1 + ((t.Note.PitchClass - (top + 1)) % 12 + 12) % 12;
            if (m <= HighMidi) _midis.Add(m);
        }
        Update(fromKeys: true);
    }

    [RelayCommand]
    private void Close() => _main.CloseOverlayCommand.Execute(null);

    partial void OnTypedChanged(string value)
    {
        if (_syncing) return;
        // Typed notes without octaves are stacked upward from C3, so the first one is the bass.
        try
        {
            var notes = ChordIdentifier.ParseNoteList(value);
            _midis.Clear();
            int last = LowMidi - 1;
            foreach (var n in notes)
            {
                int m = last + 1 + ((n.PitchClass - (last + 1)) % 12 + 12) % 12;
                if (m > HighMidi) break;
                _midis.Add(m);
                last = m;
            }
            Update(fromKeys: false, typedNotes: notes);
        }
        catch (FormatException)
        {
            Hint = L.F("Can’t read “{0}”. Write notes like: G C E or Bb D F A", value);
        }
    }

    private void Update(bool fromKeys, IReadOnlyList<Note>? typedNotes = null)
    {
        var pitches = _midis.Select(m => Pitch.FromMidi(m, SpellingPreference.Flats)).ToList();
        // keep the user's typed spelling (G♯ stays G♯)
        if (typedNotes is not null)
            pitches = pitches.Select(p => typedNotes.FirstOrDefault(n => n.PitchClass == p.Note.PitchClass) is var n && n != default
                ? Pitch.FromMidi(p.Midi, n) : p).ToList();

        if (fromKeys)
        {
            _syncing = true;
            Typed = string.Join(" ", pitches.Select(p => p.Note.Name));
            _syncing = false;
        }
        Played = pitches.Count == 0 ? L.T("Nothing yet") : string.Join("  ", pitches.Select(p => p.Name));
        BassMidi = pitches.Count > 0 ? pitches[0].Midi : null;

        var matches = pitches.Count >= 2 ? ChordIdentifier.Identify(pitches, max: 6) : Array.Empty<ChordMatch>();
        if (matches.Count == 0)
        {
            _top = null;
            HasResult = false;
            Hint = pitches.Count < 2 ? L.T("Tap at least two notes (or type them).") : L.T("These notes don’t form a chord the catalog knows.");
            Marks = pitches.Select(p => new KeyMark(p.Midi, p.Note.Name, Palette.Other)).ToList();
            OtherMatches = Array.Empty<MatchItem>();
            AddOne = Array.Empty<AddNoteItem>();
            TopTones = Array.Empty<ToneRow>();
            return;
        }

        var best = matches[0];
        _top = best.Chord;
        HasResult = true;
        Hint = "";
        TopSymbol = best.Chord.Symbol;
        TopConfidence = new MatchItem(best).Confidence;
        TopExplanation = best.Explanation;
        Marks = pitches.Select(p =>
        {
            var lbl = best.Chord.ToneFor(p.Note.PitchClass)?.Label ?? p.Note.Name;
            return new KeyMark(p.Midi, lbl, Palette.DegreeColor(lbl));
        }).ToList();
        TopTones = pitches.Select(p =>
        {
            var lbl = best.Chord.ToneFor(p.Note.PitchClass)?.Label ?? p.Note.Name;
            return new ToneRow(lbl, p.Name, "", $"{p.Frequency():0.00} Hz");
        }).ToList();
        OtherMatches = matches.Skip(1).Take(3).Select(m => new MatchItem(m)).ToList();
        AddOne = ChordIdentifier.Completions(pitches.Select(p => p.Note).ToList(), maxAdded: 1, max: 6)
            .Select(c => new AddNoteItem(c)).ToList();
        HasAddOne = AddOne.Count > 0;
        AddOneEmptyText = L.F("No chord in the catalog adds just one note to these {0} notes.", pitches.Select(p => p.Note.PitchClass).Distinct().Count());
    }
}
