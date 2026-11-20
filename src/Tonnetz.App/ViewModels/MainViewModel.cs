using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tonnetz.App.Controls;
using Tonnetz.App.Services;
using Tonnetz.App.Theme;
using Tonnetz.Theory;

namespace Tonnetz.App.ViewModels;

/// <summary>
/// The workstation: a progression of bars, the detected (or chosen) key, and everything shown for the selected chord.
/// All music data comes from Tonnetz.Theory; this class only arranges it for the views.
/// </summary>
public partial class MainViewModel : ObservableObject
{
    private readonly ProgressionStore _store;
    private ProgressionAnalysis? _analysis;
    private bool _loading;

    public ObservableCollection<BarViewModel> Bars { get; } = new();

    public MainViewModel() : this(ProgressionStore.Default(), Audio.SoundService.Shared) { }

    public MainViewModel(ProgressionStore store, Audio.SoundService? sound = null)
    {
        _store = store;
        _sound = sound;
        ManualMode = ScaleCatalog.Get("Lydian");
        _loading = true;
        var data = store.Load();
        Instrument = Enum.TryParse<Instrument>(data.Instrument, out var ins) ? ins : Instrument.Guitar;
        SetTuning(Tunings.FirstOrDefault(t => t.Name == data.Tuning) ?? Tunings[0], refresh: false);
        IsAutoKey = data.AutoKey;
        ManualTonic = Tonics.Contains(data.Tonic) ? data.Tonic : "C";
        ManualMode = ScaleCatalog.Find(data.Mode) ?? ScaleCatalog.Major;
        foreach (var b in data.Bars)
            if (Chord.TryParse(b.Symbol, out var c) && c is not null)
                Bars.Add(new BarViewModel(c, b.Beats) { ShapeIndex = Math.Max(0, b.Shape), PianoVoicingName = b.PianoVoicing });
        if (Bars.Count == 0) Bars.Add(new BarViewModel(Chord.Parse("Cmaj7"), 4));
        LoadSoundSettings(data.Sound);
        _loading = false;
        SelectBar(Bars[0], audition: false);
        StartSound(data.Sound);
    }

    // ───────────────────────── instrument & tuning ─────────────────────────

    private Instrument _instrument;

    /// <summary>
    /// Order matters: the tuning list is swapped first, then a tuning from the new list is chosen, so the tuning
    /// box never holds a tuning that is not in its list (which would make it push "no selection" back).
    /// </summary>
    public Instrument Instrument
    {
        get => _instrument;
        set
        {
            if (_instrument == value) return;
            _instrument = value;
            OnPropertyChanged(nameof(Instrument));
            OnPropertyChanged(nameof(Tunings));
            if (!Tunings.Contains(_tuning)) SetTuning(Tunings[0], refresh: false);
            foreach (var n in new[] { nameof(IsGuitar), nameof(IsBass), nameof(IsPiano), nameof(IsFretted), nameof(InstrumentTitle) })
                OnPropertyChanged(n);
            Refresh();
        }
    }

    public bool IsGuitar { get => Instrument == Instrument.Guitar; set { if (value) Instrument = Instrument.Guitar; } }
    public bool IsBass { get => Instrument == Instrument.Bass; set { if (value) Instrument = Instrument.Bass; } }
    public bool IsPiano { get => Instrument == Instrument.Piano; set { if (value) Instrument = Instrument.Piano; } }
    public bool IsFretted => Instrument != Instrument.Piano;
    public string InstrumentTitle => Instrument == Instrument.Bass ? "BASS VOICING" : "GUITAR VOICING";

    private static readonly IReadOnlyList<Tuning> BassTunings = Tuning.Presets.Where(t => t.Instrument == InstrumentKind.Bass).ToList();
    private static readonly IReadOnlyList<Tuning> GuitarTunings = Tuning.Presets.Where(t => t.Instrument != InstrumentKind.Bass).ToList();
    public IReadOnlyList<Tuning> Tunings => Instrument == Instrument.Bass ? BassTunings : GuitarTunings;

    private Tuning _tuning = Tuning.GuitarStandard;

    /// <summary>Never null: a list control may briefly report "no selection" while its items change; that is ignored.</summary>
    public Tuning? SelectedTuning
    {
        get => _tuning;
        set { if (value is not null) SetTuning(value, refresh: true); }
    }

    private void SetTuning(Tuning value, bool refresh)
    {
        if (ReferenceEquals(value, _tuning)) return;
        _tuning = value;
        OnPropertyChanged(nameof(SelectedTuning));
        if (refresh) Refresh();
    }

    // ───────────────────────── key ─────────────────────────

    public IReadOnlyList<string> Tonics { get; } = new[] { "C", "C♯", "D♭", "D", "E♭", "E", "F", "F♯", "G♭", "G", "A♭", "A", "B♭", "B" };
    public IReadOnlyList<ScaleType> Modes { get; } = ScaleCatalog.All.Where(t => t.ModeNumber > 0).ToList();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsManualKey), nameof(KeySourceText))]
    public partial bool IsAutoKey { get; set; } = true;

    public bool IsManualKey => !IsAutoKey;
    public string KeySourceText => IsAutoKey ? "KEY · DETECTED FROM THE PROGRESSION" : "KEY · SET BY YOU";

    [ObservableProperty] public partial string ManualTonic { get; set; } = "F";
    [ObservableProperty] public partial ScaleType ManualMode { get; set; }

    partial void OnIsAutoKeyChanged(bool value) => Refresh();
    partial void OnManualTonicChanged(string value) { if (!IsAutoKey) Refresh(); }
    partial void OnManualModeChanged(ScaleType value) { if (value is not null && !IsAutoKey) Refresh(); }

    [RelayCommand]
    private void UseDetectedKey() => IsAutoKey = true;

    [RelayCommand]
    private void ChooseKeyManually()
    {
        // start from what was detected, so switching to manual changes nothing until the user picks
        var k = KeyForIndex(SelectedIndex);
        ManualTonic = Tonics.Contains(k.Tonic.Name) ? k.Tonic.Name : Note.Conventional(k.Tonic.PitchClass).Name;
        ManualMode = k.Type.ModeNumber > 0 ? k.Type : ScaleCatalog.Major;
        IsAutoKey = false;
    }

    private Scale ManualScale => new(Note.Parse(ManualTonic), ManualMode ?? ScaleCatalog.Major);

    private Scale KeyForIndex(int i)
    {
        if (IsAutoKey && _analysis is not null && _analysis.Regions.Count > 0)
            return (_analysis.Regions.FirstOrDefault(r => i >= r.StartIndex && i <= r.EndIndex) ?? _analysis.Regions[0]).Best.Scale;
        return ManualScale;
    }

    [ObservableProperty] public partial string KeyName { get; set; } = "";
    [ObservableProperty] public partial double KeyConfidence { get; set; }
    [ObservableProperty] public partial string KeyConfidenceText { get; set; } = "";
    [ObservableProperty] public partial string KeySignatureText { get; set; } = "";
    [ObservableProperty] public partial string KeyParentText { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<NoteChip> KeyNotes { get; set; } = Array.Empty<NoteChip>();
    [ObservableProperty] public partial string KeyWhy { get; set; } = "";
    [ObservableProperty] public partial string KeyAlso { get; set; } = "";
    [ObservableProperty] public partial string KeyRegionsText { get; set; } = "";
    [ObservableProperty] public partial bool HasKeyRegions { get; set; }
    /// <summary>The explanation lines (parent scale, why, alternatives, modulations) as one list, for the key page.</summary>
    [ObservableProperty] public partial IReadOnlyList<string> KeyDetailLines { get; set; } = Array.Empty<string>();

    // ───────────────────────── selection ─────────────────────────

    [ObservableProperty] public partial BarViewModel? SelectedBar { get; set; }
    private int SelectedIndex => SelectedBar is null ? 0 : Math.Max(0, Bars.IndexOf(SelectedBar));

    [ObservableProperty] public partial string SelectionText { get; set; } = "";
    /// <summary>Index of the selected bar (the progression strip pages to it).</summary>
    [ObservableProperty] public partial int SelectedBarIndex { get; set; }

    [RelayCommand]
    private void SelectBar(BarViewModel? bar) => SelectBar(bar, audition: true);

    private void SelectBar(BarViewModel? bar, bool audition)
    {
        if (bar is null) return;
        foreach (var b in Bars) b.IsSelected = b == bar;
        SelectedBar = bar;
        _voicingIndex = bar.ShapeIndex;
        Refresh();
        if (audition) HearSelection();
    }

    // ───────────────────────── voicings ─────────────────────────

    private int _voicingIndex;
    [ObservableProperty] public partial IReadOnlyList<FrettedVoicing> Voicings { get; set; } = Array.Empty<FrettedVoicing>();
    [ObservableProperty] public partial FrettedVoicing? CurrentVoicing { get; set; }
    [ObservableProperty] public partial string VoicingPosition { get; set; } = "";
    [ObservableProperty] public partial string VoicingDescription { get; set; } = "";
    /// <summary>Every shape of the selected chord, the current one marked.</summary>
    [ObservableProperty] public partial IReadOnlyList<AltItem> AllShapes { get; set; } = Array.Empty<AltItem>();
    [ObservableProperty] public partial string AllShapesText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDegrees), nameof(ShowNotes), nameof(ShowFingers))]
    public partial DiagramLabels LabelMode { get; set; }

    public bool ShowDegrees { get => LabelMode == DiagramLabels.Degrees; set { if (value) LabelMode = DiagramLabels.Degrees; } }
    public bool ShowNotes { get => LabelMode == DiagramLabels.Notes; set { if (value) LabelMode = DiagramLabels.Notes; } }
    public bool ShowFingers { get => LabelMode == DiagramLabels.Fingers; set { if (value) LabelMode = DiagramLabels.Fingers; } }

    [RelayCommand]
    private void NextVoicing() { if (Voicings.Count > 0) ChooseShape((_voicingIndex + 1) % Voicings.Count); }

    [RelayCommand]
    private void PreviousVoicing() { if (Voicings.Count > 0) ChooseShape((_voicingIndex - 1 + Voicings.Count) % Voicings.Count); }

    [RelayCommand]
    private void PickAlternate(AltItem? item) { if (item is not null) ChooseShape(item.Index); }

    /// <summary>The user picked a shape: it becomes this bar's shape (tile, playback, saved session) and is heard.</summary>
    private void ChooseShape(int index)
    {
        _voicingIndex = index;
        ShowVoicing();
        if (SelectedBar is { } bar && CurrentVoicing is { } v)
        {
            bar.ShapeIndex = index;
            bar.Voicing = v;
            Save();
            OnPlanChanged();
        }
        HearSelection();
    }

    // ───────────────────────── piano ─────────────────────────

    [ObservableProperty] public partial IReadOnlyList<PianoVoicingItem> PianoVoicings { get; set; } = Array.Empty<PianoVoicingItem>();
    [ObservableProperty] public partial PianoVoicingItem? SelectedPianoVoicing { get; set; }
    [ObservableProperty] public partial IReadOnlyList<KeyMark> KeyboardMarks { get; set; } = Array.Empty<KeyMark>();
    [ObservableProperty] public partial int? KeyboardBass { get; set; }
    [ObservableProperty] public partial IReadOnlyList<StaffNote> StaffNotes { get; set; } = Array.Empty<StaffNote>();
    [ObservableProperty] public partial int KeyFifths { get; set; }
    [ObservableProperty] public partial IReadOnlyList<ToneRow> PianoRows { get; set; } = Array.Empty<ToneRow>();
    [ObservableProperty] public partial string PianoDescription { get; set; } = "";

    partial void OnSelectedPianoVoicingChanged(PianoVoicingItem? value)
    {
        foreach (var p in PianoVoicings) p.IsSelected = p == value;
        ShowPianoVoicing();
        if (value is null || SelectedBar is not { } bar || _refreshing) return;
        if (bar.PianoVoicingName != value.Name)
        {
            bar.PianoVoicingName = value.Name;
            Save();
            OnPlanChanged();
            if (IsPiano) HearSelection();
        }
    }

    // ───────────────────────── neck ─────────────────────────

    [ObservableProperty] public partial IReadOnlyList<NeckMark> NeckMarks { get; set; } = Array.Empty<NeckMark>();
    [ObservableProperty] public partial string NeckTitle { get; set; } = "";
    [ObservableProperty] public partial string NeckLegendChord { get; set; } = "";
    [ObservableProperty] public partial string NeckLegendCharacteristic { get; set; } = "";
    [ObservableProperty] public partial bool HasCharacteristic { get; set; }

    // ───────────────────────── theory rail ─────────────────────────

    [ObservableProperty] public partial string ChordSymbol { get; set; } = "";
    [ObservableProperty] public partial string ChordName { get; set; } = "";
    [ObservableProperty] public partial string ChordRoman { get; set; } = "";
    [ObservableProperty] public partial string FunctionText { get; set; } = "";
    [ObservableProperty] public partial IBrush FunctionBrush { get; set; } = Palette.FaintBrush;
    [ObservableProperty] public partial string RoleText { get; set; } = "";
    [ObservableProperty] public partial string InversionText { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<ToneRow> ToneRows { get; set; } = Array.Empty<ToneRow>();
    [ObservableProperty] public partial string ToneSourceText { get; set; } = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCompletions))]
    public partial IReadOnlyList<CompletionItem> Completions { get; set; } = Array.Empty<CompletionItem>();
    public bool HasCompletions => Completions.Count > 0;
    [ObservableProperty] public partial IReadOnlyList<ScaleItem> ScaleItems { get; set; } = Array.Empty<ScaleItem>();
    [ObservableProperty] public partial IReadOnlyList<NextItem> NextItems { get; set; } = Array.Empty<NextItem>();

    // ── chord lab: chords one note away ──
    private IReadOnlyList<CompletionItem> _labAll = Array.Empty<CompletionItem>();

    /// <summary>Which change the lab lists: "Add", "Drop" or "Move".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LabAdd), nameof(LabDrop), nameof(LabMove), nameof(LabEmptyText))]
    public partial string LabKind { get; set; } = "Add";

    public bool LabAdd { get => LabKind == "Add"; set { if (value) LabKind = "Add"; } }
    public bool LabDrop { get => LabKind == "Drop"; set { if (value) LabKind = "Drop"; } }
    public bool LabMove { get => LabKind == "Move"; set { if (value) LabKind = "Move"; } }

    public string LabEmptyText => LabKind switch
    {
        "Add" => "No single added note makes another named chord.",
        "Drop" => "Dropping a note does not leave a named chord.",
        _ => "No one-step move makes a named chord."
    };

    partial void OnLabKindChanged(string value) => FilterLab();

    private void FilterLab()
    {
        Completions = _labAll.Where(c => c.Change.Kind.ToString() == LabKind)
            .OrderByDescending(c => c.InKey).ThenByDescending(c => c.Change.Score).Take(12).ToList();
    }

    // ── leading into the next bar ──
    [ObservableProperty] public partial IReadOnlyList<ApproachItem> Approaches { get; set; } = Array.Empty<ApproachItem>();
    [ObservableProperty] public partial string ApproachTarget { get; set; } = "";

    /// <summary>Next tab: "After" (what could follow) or "Into" (what leads into the next bar).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NextShowsAfter), nameof(NextShowsInto))]
    public partial bool NextInto { get; set; }

    public bool NextShowsAfter { get => !NextInto; set { if (value) NextInto = false; } }
    public bool NextShowsInto { get => NextInto; set { if (value) NextInto = true; } }

    [RelayCommand]
    private void UseApproach(ApproachItem? item)
    {
        if (item is null || SelectedBar is null) return;
        int at = SelectedIndex + 1;
        foreach (var chord in item.Approach.Chords)
            Bars.Insert(Math.Min(at++, Bars.Count), new BarViewModel(chord, item.Approach.Chords.Count > 1 ? 2 : 4));
        SelectBar(Bars[at - 1], audition: false);
        OnPropertyChanged(nameof(CanDelete));
    }
    public string ReferencePitchText => "A4 = 440.00 Hz";

    // ───────────────────────── editing ─────────────────────────

    public bool CanDelete => Bars.Count > 1;

    [RelayCommand] private void AddChord() => Overlay = new ChordPickerViewModel(this, PickerMode.Append, null, KeyForIndex(Bars.Count - 1), Bars.Count);
    [RelayCommand] private void ReplaceChord() { if (SelectedBar is { } b) Overlay = new ChordPickerViewModel(this, PickerMode.Replace, b.Chord, KeyForIndex(SelectedIndex), SelectedIndex + 1); }
    [RelayCommand] private void InsertChord() { if (SelectedBar is { } b) Overlay = new ChordPickerViewModel(this, PickerMode.InsertAfter, b.Chord, KeyForIndex(SelectedIndex), SelectedIndex + 1); }
    [RelayCommand] private void OpenIdentify() => Overlay = new IdentifyViewModel(this);
    [RelayCommand] private void CloseOverlay() => Overlay = null;

    [RelayCommand]
    private void Duplicate()
    {
        if (SelectedBar is not { } b) return;
        var copy = new BarViewModel(b.Chord, b.Beats);
        Bars.Insert(SelectedIndex + 1, copy);
        SelectBar(copy);
    }

    [RelayCommand]
    private void Delete()
    {
        if (SelectedBar is not { } b || Bars.Count <= 1) return;
        int i = SelectedIndex;
        Bars.Remove(b);
        SelectBar(Bars[Math.Min(i, Bars.Count - 1)]);
        OnPropertyChanged(nameof(CanDelete));
    }

    [RelayCommand]
    private void MoveLeft()
    {
        int i = SelectedIndex;
        if (SelectedBar is null || i == 0) return;
        Bars.Move(i, i - 1);
        Refresh();
    }

    [RelayCommand]
    private void MoveRight()
    {
        int i = SelectedIndex;
        if (SelectedBar is null || i >= Bars.Count - 1) return;
        Bars.Move(i, i + 1);
        Refresh();
    }

    [RelayCommand]
    private void Transpose(string? semitones)
    {
        if (!int.TryParse(semitones, out int s)) return;
        foreach (var b in Bars) b.Chord = b.Chord.TransposeSemitones(s);
        if (!IsAutoKey)
        {
            var t = Note.Conventional(Note.Parse(ManualTonic).PitchClass + s).Name;
            ManualTonic = Tonics.Contains(t) ? t : ManualTonic;
        }
        Refresh();
    }

    private static readonly double[] BeatCycle = { 4, 2, 1, 8 };

    [RelayCommand]
    private void CycleBeats()
    {
        if (SelectedBar is not { } b) return;
        int k = Array.IndexOf(BeatCycle, b.Beats);
        b.Beats = BeatCycle[(k + 1) % BeatCycle.Length];
        Refresh();
    }

    [RelayCommand]
    private void ApplyCompletion(CompletionItem? item)
    {
        if (item is null || SelectedBar is null) return;
        SelectedBar.Chord = item.Chord;
        _voicingIndex = 0;
        Refresh();
        HearSelection();
    }

    [RelayCommand]
    private void AppendNext(NextItem? item)
    {
        if (item is not null) InsertAfterSelected(item.Chord);
    }

    /// <summary>Called by the chord picker and the identifier.</summary>
    public void ApplyPicked(PickerMode mode, Chord chord)
    {
        switch (mode)
        {
            case PickerMode.Replace when SelectedBar is not null:
                SelectedBar.Chord = chord;
                Refresh();
                break;
            case PickerMode.InsertAfter:
                InsertAfterSelected(chord);
                break;
            default:
                var bar = new BarViewModel(chord, 4);
                Bars.Add(bar);
                SelectBar(bar);
                break;
        }
        Overlay = null;
        OnPropertyChanged(nameof(CanDelete));
    }

    private void InsertAfterSelected(Chord chord)
    {
        var bar = new BarViewModel(chord, 4);
        Bars.Insert(Math.Min(SelectedIndex + 1, Bars.Count), bar);
        SelectBar(bar);
        OnPropertyChanged(nameof(CanDelete));
    }

    // ───────────────────────── overlay (chord picker / identify) ─────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverlayOpen))]
    public partial ObservableObject? Overlay { get; set; }

    public bool IsOverlayOpen => Overlay is not null;

    // ───────────────────────── recompute ─────────────────────────

    /// <summary>Re-analyses the progression and rebuilds every derived view of the selected chord.</summary>
    public void Refresh()
    {
        if (_loading || SelectedBar is null) return;
        var items = Bars.Select(b => new ProgressionChord(b.Chord, b.Beats)).ToList();
        _analysis = ProgressionAnalyzer.Analyze(items);

        for (int i = 0; i < Bars.Count; i++)
        {
            var bar = Bars[i];
            var key = KeyForIndex(i);
            if (IsAutoKey && _analysis.Chords.Count == Bars.Count)
            {
                var c = _analysis.Chords[i];
                bar.Roman = c.Roman;
                bar.Function = c.Function;
                bar.Role = c.Role;
            }
            else
            {
                bar.Roman = RomanNumeral.For(bar.Chord, key.Tonic);
                bar.Function = RomanNumeral.FunctionOf(bar.Chord, key.Tonic);
                bar.Role = (bar.Chord.Mask & ~key.Mask) == 0 ? "Diatonic" : "Outside the key";
            }
            bar.ShowPiano = !IsFretted;
            bar.Voicing = IsFretted ? ShapeFor(bar) : null;
            bar.PianoMarks = IsFretted ? null : CompactPianoMarks(bar.Chord);
            bar.PianoNotes = IsFretted ? "" : string.Join(" ", PianoVoicer.Voicings(bar.Chord)[0].All.Select(p => p.Note.Name));
            if (bar.PianoMarks is { Count: > 0 } pm)
            {
                bar.PianoLow = pm.Min(k => k.Midi) / 12 * 12;        // the C at or below the lowest note
                bar.PianoHigh = Math.Max(bar.PianoLow + 23, (pm.Max(k => k.Midi) / 12 + 1) * 12 - 1);
            }
        }

        int beats = (int)Bars.Sum(b => b.Beats);
        SelectedBarIndex = SelectedIndex;
        SelectionText = $"{Bars.Count} bars · {beats} beats · bar {SelectedIndex + 1}: {SelectedBar.BeatsText}";
        OnPropertyChanged(nameof(CanDelete));
        UpdateKeyCard();
        UpdateCircle();
        UpdateSelectedChord();
        Save();
        OnPlanChanged();
    }

    private static IReadOnlyList<KeyMark> CompactPianoMarks(Chord chord)
    {
        var close = PianoVoicer.Voicings(chord)[0].All;
        return close.Select(p => new KeyMark(p.Midi, "", Palette.DegreeColor(chord.ToneFor(p.Note.PitchClass)?.Label))).ToList();
    }

    private void UpdateKeyCard()
    {
        var key = KeyForIndex(SelectedIndex);
        KeyName = key.Name;
        KeySignatureText = key.KeySignature.Description;
        var extra = key.AccidentalsOutsideSignature;
        if (extra.Count > 0) KeySignatureText += " + " + string.Join(", ", extra.Select(e => e.Name));
        KeyParentText = key.Parent is { } p
            ? $"Mode {key.Type.ModeNumber} of {(p.Type == ScaleCatalog.Major ? p.Tonic.Name + " major" : p.Name)}"
            : key.Type == ScaleCatalog.Major ? "The major scale" : key.Type.Family + " family";

        var characteristic = CharacteristicDegrees(key.Type);
        KeyNotes = key.Type.Intervals.Zip(key.Notes)
            .Select(x => new NoteChip(x.Second.Name, x.First.Degree, characteristic.Contains(x.First.Degree))).ToList();
        if (characteristic.Count > 0)
            KeyParentText += characteristic.Count == 1
                ? $" — the {characteristic[0]} is what makes it {key.Type.Name}"
                : $" — the {string.Join(", ", characteristic.Take(characteristic.Count - 1))} and {characteristic[^1]} are what make it {key.Type.Name}";

        if (IsAutoKey && _analysis is not null)
        {
            var region = _analysis.Regions.FirstOrDefault(r => SelectedIndex >= r.StartIndex && SelectedIndex <= r.EndIndex) ?? _analysis.Regions[0];
            KeyConfidence = region.Best.Confidence;
            KeyConfidenceText = $"{region.Best.Confidence * 100:0} %";
            KeyWhy = "Why: " + string.Join(" · ", region.Best.Reasons.Take(3));
            var alts = region.Candidates.Skip(1).Take(2).Where(c => c.Confidence >= 0.005).ToList();
            KeyAlso = alts.Count == 0 ? (region.IsAmbiguous ? "Ambiguous" : "No close alternative")
                : (region.IsAmbiguous ? "Ambiguous — also: " : "Also possible: ") + string.Join(" · ", alts.Select(a => $"{a.Scale.Name} {a.Confidence * 100:0} %"));
            HasKeyRegions = _analysis.Regions.Count > 1;
            KeyRegionsText = HasKeyRegions
                ? $"The key changes: {string.Join(" → ", _analysis.Regions.Select(r => $"{r.Best.Scale.Name} (bars {r.StartIndex + 1}–{r.EndIndex + 1})"))}"
                : "";
        }
        else
        {
            KeyConfidence = 1;
            KeyConfidenceText = "";
            KeyWhy = "Roman numerals and suggestions use this key.";
            KeyAlso = "";
            HasKeyRegions = false;
            KeyRegionsText = "";
        }
        KeyFifths = key.KeySignature.Fifths;
        KeyDetailLines = new[] { KeyParentText, KeyWhy, IsAutoKey ? KeyAlso : "", KeyRegionsText }
            .Where(s => !string.IsNullOrEmpty(s)).ToList();
    }

    /// <summary>Degrees that differ from the plain major (or natural minor) scale on the same tonic: Lydian → ♯4.</summary>
    private static List<string> CharacteristicDegrees(ScaleType t)
    {
        if (!t.IsHeptatonic) return new List<string>();
        bool major = t.Intervals.Any(i => i.Steps == 2 && i.Semitones == 4);
        var reference = (major ? ScaleCatalog.Major : ScaleCatalog.Get("Aeolian")).Intervals.ToHashSet();
        return t.Intervals.Where(i => !reference.Contains(i)).Select(i => i.Degree).ToList();
    }

    private void UpdateSelectedChord()
    {
        var bar = SelectedBar!;
        var chord = bar.Chord;
        var key = KeyForIndex(SelectedIndex);

        ChordSymbol = chord.Symbol;
        ChordName = $"{chord.Quality.Name} · formula {chord.Quality.Formula}";
        ChordRoman = bar.Roman;
        FunctionText = Palette.FunctionName(bar.Function);
        FunctionBrush = bar.FunctionBrush;
        RoleText = bar.Role;
        InversionText = chord.Inversion;

        // fretted shapes
        if (IsFretted)
        {
            Voicings = FrettedVoicer.Voicings(chord, _tuning);
            if (_voicingIndex >= Voicings.Count) _voicingIndex = 0;
        }
        else Voicings = Array.Empty<FrettedVoicing>();
        ShowVoicing();

        // piano
        var pv = PianoVoicer.Voicings(chord);
        var previous = SelectedPianoVoicing?.Name;
        PianoVoicings = pv.Select(v => new PianoVoicingItem(v.Name, v)).ToList();
        _refreshing = true;
        SelectedPianoVoicing = PianoVoicings.FirstOrDefault(v => v.Name == bar.PianoVoicingName)
                               ?? PianoVoicings.FirstOrDefault(v => v.Name == previous)
                               ?? PianoVoicings.FirstOrDefault(v => v.Name.StartsWith("Spread"))
                               ?? PianoVoicings[0];
        _refreshing = false;
        ShowPianoVoicing();

        // neck: chord tones + the key's other notes (labelled as tensions over this chord)
        var tension = ChordScaleAdvisor.Tensions(chord, key).ToDictionary(t => t.Note.PitchClass);
        var characteristicPcs = CharacteristicDegrees(key.Type)
            .Select(d => key.Notes[key.Type.Intervals.ToList().FindIndex(i => i.Degree == d)].PitchClass).ToHashSet();
        var marks = new List<NeckMark>();
        if (IsFretted)
        {
            for (int s = 0; s < _tuning.StringCount; s++)
                for (int f = 0; f <= 12; f++)
                {
                    int pc = (_tuning.Strings[s].Midi + f) % 12;
                    if (chord.ToneFor(pc) is { } tone) marks.Add(new NeckMark(s, f, tone.Label, NeckMarkKind.ChordTone));
                    else if (tension.TryGetValue(pc, out var t))
                        marks.Add(new NeckMark(s, f, t.Label, characteristicPcs.Contains(pc) ? NeckMarkKind.Characteristic : NeckMarkKind.ScaleTone));
                }
        }
        NeckMarks = marks;
        NeckTitle = $"{key.Name.ToUpperInvariant()} ON THE NECK";
        NeckLegendChord = $"chord tones of {chord.Symbol}";
        var ch = CharacteristicDegrees(key.Type);
        HasCharacteristic = ch.Count > 0 && characteristicPcs.Any(pc => chord.ToneFor(pc) is null);
        NeckLegendCharacteristic = ch.Count > 0 ? $"the {key.Type.Name} note ({string.Join(", ", ch)} of the key)" : "";

        // add a note
        _labAll = ChordLab.Neighbours(chord)
            .Select(c => new CompletionItem(c, (c.To.ChordMask & ~key.Mask) == 0))
            .ToList();
        FilterLab();

        // scales to play over it
        IReadOnlyList<Scale> scales = IsAutoKey && _analysis is not null && _analysis.Chords.Count == Bars.Count
            ? _analysis.Chords[SelectedIndex].ChordScales
            : ChordScaleAdvisor.ScalesFor(chord, key);
        ScaleItems = scales.Take(3).Select(s =>
        {
            var tens = ChordScaleAdvisor.Tensions(chord, s);
            var good = string.Join(" · ", tens.Where(t => !t.IsAvoid).Select(t => t.Label));
            var bad = tens.Where(t => t.IsAvoid).ToList();
            string avoid = bad.Count == 0 ? "" : string.Join("; ", bad.Select(b => $"{b.Label} is an avoid note ({b.Why})"));
            string tensionsText = good.Length == 0 ? "No extra tensions" : $"Tensions {good}";
            if (bad.Count == 0 && tens.Count > 0) tensionsText += " — no avoid notes";
            return new ScaleItem(s.Name, (s.Mask & ~key.Mask) == 0, tensionsText, avoid) { Scale = s };
        }).ToList();

        // what next
        NextItems = NextChordSuggester.Suggest(key, chord, 4)
            .Select(s => new NextItem(s.Chord, s.Roman, Capitalize(s.Reason))).ToList();

        // what could lead into the following bar
        if (Bars.Count > 0)
        {
            var target = Bars[(SelectedIndex + 1) % Bars.Count].Chord;
            ApproachTarget = target.Symbol;
            Approaches = ApproachChords.Into(target, key).Select(a => new ApproachItem(a, target)).ToList();
        }
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private void ShowVoicing()
    {
        var chord = SelectedBar?.Chord;
        if (Voicings.Count == 0 || chord is null)
        {
            CurrentVoicing = null;
            VoicingPosition = "";
            VoicingDescription = "";
            AllShapes = Array.Empty<AltItem>();
            AllShapesText = "";
            if (!IsFretted) UpdateTonesFromPiano();
            return;
        }
        var v = Voicings[_voicingIndex];
        CurrentVoicing = v;
        VoicingPosition = $"{_voicingIndex + 1} / {Voicings.Count}";
        VoicingDescription = $"{v.Description} · difficulty {v.Difficulty}/5";
        AllShapes = Voicings.Select((x, i) => new AltItem(i, x) { IsSelected = i == _voicingIndex }).ToList();
        AllShapesText = $"All {Voicings.Count}";

        var chordTones = chord;
        ToneRows = v.SoundingPitches.GroupBy(p => p.Midi).Select(g => g.First())
            .Select(p => ToneRowFor(chordTones, p)).ToList();
        ToneSourceText = $"Notes in this shape · 12-TET, A4 = 440.00 Hz";
    }

    private void ShowPianoVoicing()
    {
        var chord = SelectedBar?.Chord;
        if (chord is null || SelectedPianoVoicing is null) return;
        var pv = SelectedPianoVoicing.Voicing;
        var all = pv.All;
        KeyboardMarks = all.Select(p =>
        {
            var lbl = chord.ToneFor(p.Note.PitchClass)?.Label ?? p.Note.Name;
            return new KeyMark(p.Midi, lbl, Palette.DegreeColor(lbl), p.Note.Name);
        }).ToList();
        KeyboardBass = all.Count > 0 ? all[0].Midi : null;
        StaffNotes = all.Select(p => new StaffNote(p, chord.ToneFor(p.Note.PitchClass)?.Label ?? p.Note.Name)).ToList();
        var lh = pv.LeftHand.Select(p => p.Midi).ToHashSet();
        PianoRows = all.Select(p =>
        {
            var row = ToneRowFor(chord, p);
            string hand = pv.LeftHand.Count == 0 || pv.RightHand.Count == 0 ? "" : lh.Contains(p.Midi) ? "left hand" : "right hand";
            return row with { Detail = hand };
        }).ToList();
        PianoDescription = pv.Description;
        if (!IsFretted) UpdateTonesFromPiano();
    }

    private void UpdateTonesFromPiano()
    {
        var chord = SelectedBar?.Chord;
        if (chord is null || SelectedPianoVoicing is null) return;
        ToneRows = SelectedPianoVoicing.Voicing.All.Select(p => ToneRowFor(chord, p)).ToList();
        ToneSourceText = $"Notes in this piano voicing · 12-TET, A4 = 440.00 Hz";
    }

    private static ToneRow ToneRowFor(Chord chord, Pitch p)
    {
        var tone = chord.ToneFor(p.Note.PitchClass);
        string degree = tone?.Label ?? p.Note.Name;
        string detail = tone is { } t ? IntervalName(t.Interval) : "bass note";
        return new ToneRow(degree, p.Name, detail, $"{p.Frequency():0.00} Hz");
    }

    private static string IntervalName(Interval i) => i.Semitones == 0 ? "root" : i.LongName;

    // ───────────────────────── persistence ─────────────────────────

    private void Save() => _store.Save(new SessionData
    {
        Bars = Bars.Select(b => new BarData { Symbol = b.Chord.AsciiSymbol, Beats = b.Beats, Shape = b.ShapeIndex, PianoVoicing = b.PianoVoicingName }).ToList(),
        Instrument = Instrument.ToString(),
        Tuning = _tuning.Name,
        AutoKey = IsAutoKey,
        Tonic = ManualTonic,
        Mode = ManualMode?.Name ?? "Ionian",
        Sound = SaveSoundSettings(),
    });
}
