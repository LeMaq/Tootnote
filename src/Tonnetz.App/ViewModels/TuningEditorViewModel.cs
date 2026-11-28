using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tonnetz.App.Localization;
using Tonnetz.Theory;

namespace Tonnetz.App.ViewModels;

/// <summary>One string in the editor: its open note, a semitone up or down, play it, remove it.</summary>
public sealed partial class StringSlot : ObservableObject
{
    private readonly TuningEditorViewModel _owner;

    public StringSlot(TuningEditorViewModel owner, int midi) { _owner = owner; Midi = midi; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Name), nameof(Hz))]
    public partial int Midi { get; set; }

    [ObservableProperty] public partial int Number { get; set; }

    public string Name => Pitch.FromMidi(Midi, SpellingPreference.Flats).Name;
    public string Hz => $"{440 * Math.Pow(2, (Midi - 69) / 12.0):0.00} Hz";

    [RelayCommand] private void Up() { if (Midi < TuningEditorViewModel.Highest) { Midi++; _owner.Changed(this); } }
    [RelayCommand] private void Down() { if (Midi > TuningEditorViewModel.Lowest) { Midi--; _owner.Changed(this); } }
    [RelayCommand] private void Remove() => _owner.RemoveString(this);
}

/// <summary>
/// Make a tuning: start from the one in use, move any string by semitones (each one plays as you change it), add or
/// remove strings (3–8), name it, and set the capo. Saved tunings appear in the tuning list for this instrument.
/// </summary>
public sealed partial class TuningEditorViewModel : ObservableObject
{
    public const int Lowest = 21, Highest = 81;     // A0 … A5
    public const int MinStrings = 3, MaxStrings = 8;
    private readonly MainViewModel _main;
    private readonly Tuning _start;

    public TuningEditorViewModel(MainViewModel main)
    {
        _main = main;
        _start = main.SelectedTuning ?? Tuning.GuitarStandard;
        Kind = main.Instrument == Instrument.Bass ? InstrumentKind.Bass : _start.Instrument == InstrumentKind.Bass ? InstrumentKind.Guitar : _start.Instrument;
        foreach (var p in _start.Strings) Strings.Add(new StringSlot(this, p.Midi));
        Renumber();
        Name = main.IsCustomTuning ? _start.Name : L.F("My {0}", _start.Name);
        Capo = main.Capo;
    }

    public InstrumentKind Kind { get; }
    public ObservableCollection<StringSlot> Strings { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UseCommand))]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CapoText))]
    public partial int Capo { get; set; }

    public string CapoText => Capo == 0 ? L.T("No capo") : L.F("Capo {0}", Capo);
    public string Notation => string.Join(" ", Strings.Select(s => Pitch.FromMidi(s.Midi).Note.Name));
    public bool CanDelete => _main.IsCustomTuning;
    public bool CanAdd => Strings.Count < MaxStrings;

    [RelayCommand] private void CapoUp() => Capo = Math.Min(12, Capo + 1);
    [RelayCommand] private void CapoDown() => Capo = Math.Max(0, Capo - 1);

    internal void Changed(StringSlot slot)
    {
        _main.PlayOpenString(slot.Midi);
        OnPropertyChanged(nameof(Notation));
    }

    internal void RemoveString(StringSlot slot)
    {
        if (Strings.Count <= MinStrings) return;
        Strings.Remove(slot);
        Renumber();
    }

    /// <summary>A new low string a fourth below the lowest (B on a 7-string, B on a 5-string bass).</summary>
    [RelayCommand]
    private void AddLow()
    {
        if (Strings.Count >= MaxStrings) return;
        Strings.Insert(0, new StringSlot(this, Math.Max(Lowest, Strings[0].Midi - 5)));
        Renumber();
    }

    /// <summary>A new high string a fourth above the highest (C on a 6-string bass).</summary>
    [RelayCommand]
    private void AddHigh()
    {
        if (Strings.Count >= MaxStrings) return;
        Strings.Add(new StringSlot(this, Math.Min(Highest, Strings[^1].Midi + 5)));
        Renumber();
    }

    private void Renumber()
    {
        // conventional numbering: the thinnest (highest) string is 1
        for (int i = 0; i < Strings.Count; i++) Strings[i].Number = Strings.Count - i;
        OnPropertyChanged(nameof(Notation));
        OnPropertyChanged(nameof(CanAdd));
    }

    [RelayCommand] private void Hear() => _main.PlayStrum(Strings.Select(s => s.Midi).ToList());

    private bool CanUse() => Name.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanUse))]
    private void Use()
    {
        var pitches = Strings.Select(s => Pitch.FromMidi(s.Midi)).ToList();
        string name = Name.Trim();
        bool same = pitches.Select(p => p.Midi).SequenceEqual(_start.Strings.Select(p => p.Midi));
        // unchanged strings: keep using the tuning as it is (just the capo may have changed)
        if (!same || _main.IsCustomTuning && name != _start.Name)
        {
            if (Tuning.Presets.Any(t => t.Name == name)) name = L.F("{0} (mine)", name);
            _main.UseCustomTuning(new Tuning(name, Kind, pitches, Kind == InstrumentKind.Bass ? 24 : _start.Frets));
        }
        _main.Capo = Capo;
        _main.CloseOverlayCommand.Execute(null);
    }

    [RelayCommand]
    private void Delete()
    {
        if (_main.SelectedTuning is { } t) _main.DeleteCustomTuning(t);
        _main.CloseOverlayCommand.Execute(null);
    }

    [RelayCommand] private void Cancel() => _main.CloseOverlayCommand.Execute(null);
}
