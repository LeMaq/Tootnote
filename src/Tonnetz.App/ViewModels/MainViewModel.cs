using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tonnetz.App.Controls;
using Tonnetz.App.Services;
using Tonnetz.App.Theme;
using Tonnetz.Theory;

using Tonnetz.App.Localization;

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

    public MainViewModel() : this(ProgressionStore.Default(), Audio.SoundService.Shared, Audio.MidiKeyboard.Shared) { }

    public MainViewModel(ProgressionStore store, Audio.SoundService? sound = null, Audio.MidiKeyboard? midi = null)
    {
        _store = store;
        _sound = sound;
        _midi = midi;
        ManualMode = ScaleCatalog.Get("Lydian");
        _loading = true;
        var data = store.Load();
        Instrument = Enum.TryParse<Instrument>(data.Instrument, out var ins) ? ins : Instrument.Guitar;
        foreach (var ct in data.CustomTunings)
            try { CustomTunings.Add(Tuning.Custom(ct.Name, Enum.TryParse<InstrumentKind>(ct.Kind, out var k) ? k : InstrumentKind.Guitar, ct.Strings, ct.Frets)); }
            catch (FormatException) { }          // a damaged entry is dropped
        SetTuning(Tunings.FirstOrDefault(t => t.Name == data.Tuning) ?? Tunings[0], refresh: false);
        _capo = Math.Clamp(data.Capo, 0, 12);
        IsAutoKey = data.AutoKey;
        ManualTonic = Tonics.Contains(data.Tonic) ? data.Tonic : "C";
        ManualMode = ScaleCatalog.Find(data.Mode) ?? ScaleCatalog.Major;
        foreach (var b in data.Bars)
            if (BarViewModel.FromData(b) is { } bar) Bars.Add(bar);
        if (Bars.Count == 0) Bars.Add(new BarViewModel(Chord.Parse("Cmaj7"), 4));
        LoadSoundSettings(data.Sound);
        LoadLearnSettings(data.Learn, store.Path is not null);
        CurrentName = data.CurrentName;
        if (CurrentName is not null && Library.Get(CurrentName) is { } saved)
            _savedSnapshot = SnapshotOf(saved.Bars.Select(BarViewModel.FromData).OfType<BarViewModel>().Select(b => b.ToData()),
                saved.AutoKey, saved.Tonic, saved.Mode);
        else CurrentName = null;
        _loading = false;
        SelectBar(Bars[0], audition: false);
        StartSound(data.Sound);
        StartMidi(data.Sound);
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
    public string InstrumentTitle => Instrument == Instrument.Bass ? L.T("BASS VOICING") : L.T("GUITAR VOICING");

    private static readonly IReadOnlyList<Tuning> BassTunings = Tuning.Presets.Where(t => t.Instrument == InstrumentKind.Bass).ToList();
    private static readonly IReadOnlyList<Tuning> GuitarTunings = Tuning.Presets.Where(t => t.Instrument != InstrumentKind.Bass).ToList();

    /// <summary>The presets for this instrument, then the user's own tunings.</summary>
    public IReadOnlyList<Tuning> Tunings => Instrument == Instrument.Bass
        ? BassTunings.Concat(CustomTunings.Where(t => t.Instrument == InstrumentKind.Bass)).ToList()
        : GuitarTunings.Concat(CustomTunings.Where(t => t.Instrument != InstrumentKind.Bass)).ToList();

    /// <summary>Tunings made in the tuning editor (saved with the session).</summary>
    public List<Tuning> CustomTunings { get; } = new();

    public bool IsCustomTuning => CustomTunings.Contains(_tuning);

    /// <summary>
    /// The fretboard as the hand sees it: the tuning with the capo applied (fret 0 = the capo). Shapes, the neck
    /// and what is played all use this, so a capo on 2 shows a D chord as the C shape.
    /// </summary>
    public Tuning Fretboard => _fretboard ??= _tuning.WithCapo(Capo);
    private Tuning? _fretboard;

    private int _capo;
    public int Capo
    {
        get => _capo;
        set
        {
            value = Math.Clamp(value, 0, 12);
            if (_capo == value) return;
            _capo = value;
            _fretboard = null;
            OnPropertyChanged(nameof(Capo));
            OnPropertyChanged(nameof(Fretboard));
            OnPropertyChanged(nameof(CapoText));
            OnPropertyChanged(nameof(HasCapo));
            _voicingIndex = 0;
            Refresh();
        }
    }

    public bool HasCapo => Capo > 0;
    public string CapoText => Capo > 0 ? L.F("Capo {0}", Capo) : "";

    /// <summary>Adds (or replaces, by name) a tuning from the editor and switches to it.</summary>
    public void UseCustomTuning(Tuning tuning)
    {
        CustomTunings.RemoveAll(t => t.Name == tuning.Name);
        CustomTunings.Add(tuning);
        OnPropertyChanged(nameof(Tunings));
        SetTuning(tuning, refresh: true);
    }

    public void DeleteCustomTuning(Tuning tuning)
    {
        if (!CustomTunings.Remove(tuning)) return;
        OnPropertyChanged(nameof(Tunings));
        if (ReferenceEquals(_tuning, tuning)) SetTuning(Tunings[0], refresh: true);
        else Save();
    }

    [RelayCommand] private void OpenTuningEditor() => Overlay = new TuningEditorViewModel(this);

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
        _fretboard = null;
        OnPropertyChanged(nameof(SelectedTuning));
        OnPropertyChanged(nameof(Fretboard));
        OnPropertyChanged(nameof(IsCustomTuning));
        if (refresh) Refresh();
    }

    // ───────────────────────── key ─────────────────────────

    public IReadOnlyList<string> Tonics { get; } = new[] { "C", "C♯", "D♭", "D", "E♭", "E", "F", "F♯", "G♭", "G", "A♭", "A", "B♭", "B" };
    public IReadOnlyList<ScaleType> Modes { get; } = ScaleCatalog.All.Where(t => t.ModeNumber > 0).ToList();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsManualKey), nameof(KeySourceText))]
    public partial bool IsAutoKey { get; set; } = true;

    public bool IsManualKey => !IsAutoKey;
    public string KeySourceText => IsAutoKey ? L.T("KEY · DETECTED FROM THE PROGRESSION") : L.T("KEY · SET BY YOU");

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
        "Add" => L.T("No single added note makes another named chord."),
        "Drop" => L.T("Dropping a note does not leave a named chord."),
        _ => L.T("No one-step move makes a named chord.")
    };

    partial void OnLabKindChanged(string value) => FilterLab();

    private void FilterLab()
    {
        Completions = _labAll.Where(c => c.Change.Kind.ToString() == LabKind)
            .OrderByDescending(c => c.InKey).ThenByDescending(c => c.Change.Score).Take(12).ToList();
    }

    // ── leading into the next bar ──
    [ObservableProperty] public partial IReadOnlyList<ApproachItem> Approaches { get; set; } = Array.Empty<ApproachItem>();
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ApproachTabText))]
    public partial string ApproachTarget { get; set; } = "";

    public string ApproachTabText => L.F("Into {0}", ApproachTarget);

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
    [RelayCommand] private void OpenModeChange() => Overlay = new ModeChangeViewModel(this, KeyForIndex(SelectedIndex));

    /// <summary>Mode change: new chords (or null to keep them) and the key to use from now on.</summary>
    public void ApplyModeChange(IReadOnlyList<Chord>? chords, Scale key)
    {
        if (chords is not null)
            for (int i = 0; i < Math.Min(chords.Count, Bars.Count); i++) Bars[i].Chord = chords[i];
        ManualTonic = Tonics.Contains(key.Tonic.Name) ? key.Tonic.Name : Note.Conventional(key.Tonic.PitchClass).Name;
        ManualMode = key.Type;
        IsAutoKey = false;
        _voicingIndex = 0;
        Refresh();
    }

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

    /// <summary>The words editor edits the bars in place: however it is closed, what was written is kept.</summary>
    partial void OnOverlayChanged(ObservableObject? oldValue, ObservableObject? newValue)
    {
        if (oldValue is SongEditorViewModel && newValue is not SongEditorViewModel) SongChanged();
    }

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
                bar.Role = (bar.Chord.Mask & ~key.Mask) == 0 ? L.T("Diatonic") : L.T("Outside the key");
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
        SelectionText = L.F("{0} bars · {1} beats · bar {2}: {3}", Bars.Count, beats, SelectedIndex + 1, SelectedBar.BeatsText);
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
            ? L.F("Mode {0} of {1}", key.Type.ModeNumber, p.Type == ScaleCatalog.Major ? L.F("{0} major", p.Tonic.Name) : p.Name)
            : key.Type == ScaleCatalog.Major ? L.T("The major scale") : L.F("{0} family", key.Type.Family);

        var characteristic = CharacteristicDegrees(key.Type);
        KeyNotes = key.Type.Intervals.Zip(key.Notes)
            .Select(x => new NoteChip(x.Second.Name, x.First.Degree, characteristic.Contains(x.First.Degree))).ToList();
        if (characteristic.Count > 0)
            KeyParentText += characteristic.Count == 1
                ? " — " + L.F("the {0} is what makes it {1}", characteristic[0], key.Type.Name)
                : " — " + L.F("the {0} and {1} are what make it {2}", string.Join(", ", characteristic.Take(characteristic.Count - 1)), characteristic[^1], key.Type.Name);

        if (IsAutoKey && _analysis is not null)
        {
            var region = _analysis.Regions.FirstOrDefault(r => SelectedIndex >= r.StartIndex && SelectedIndex <= r.EndIndex) ?? _analysis.Regions[0];
            KeyConfidence = region.Best.Confidence;
            KeyConfidenceText = $"{region.Best.Confidence * 100:0} %";
            KeyWhy = L.T("Why:") + " " + string.Join(" · ", region.Best.Reasons.Take(3));
            var alts = region.Candidates.Skip(1).Take(2).Where(c => c.Confidence >= 0.005).ToList();
            KeyAlso = alts.Count == 0 ? (region.IsAmbiguous ? L.T("Ambiguous") : L.T("No close alternative"))
                : (region.IsAmbiguous ? L.T("Ambiguous — also:") + " " : L.T("Also possible:") + " ") + string.Join(" · ", alts.Select(a => $"{a.Scale.Name} {a.Confidence * 100:0} %"));
            HasKeyRegions = _analysis.Regions.Count > 1;
            KeyRegionsText = HasKeyRegions
                ? L.T("The key changes:") + " " + string.Join(" → ", _analysis.Regions.Select(r => $"{r.Best.Scale.Name} ({L.F("bars {0}–{1}", r.StartIndex + 1, r.EndIndex + 1)})"))
                : "";
        }
        else
        {
            KeyConfidence = 1;
            KeyConfidenceText = "";
            KeyWhy = L.T("Roman numerals and suggestions use this key.");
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
        ChordName = $"{chord.Quality.Name} · " + L.F("formula {0}", chord.Quality.Formula);
        ChordRoman = bar.Roman;
        FunctionText = L.T(Palette.FunctionName(bar.Function));
        FunctionBrush = bar.FunctionBrush;
        RoleText = bar.Role;
        InversionText = chord.Inversion;

        // fretted shapes
        if (IsFretted)
        {
            Voicings = FrettedVoicer.Voicings(chord, Fretboard);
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
            var board = Fretboard;
            for (int s = 0; s < board.StringCount; s++)
                for (int f = 0; f <= 12; f++)
                {
                    int pc = (board.Strings[s].Midi + f) % 12;
                    if (chord.ToneFor(pc) is { } tone) marks.Add(new NeckMark(s, f, tone.Label, NeckMarkKind.ChordTone));
                    else if (tension.TryGetValue(pc, out var t))
                        marks.Add(new NeckMark(s, f, t.Label, characteristicPcs.Contains(pc) ? NeckMarkKind.Characteristic : NeckMarkKind.ScaleTone));
                }
        }
        NeckMarks = marks;
        NeckTitle = $"{key.Name.ToUpperInvariant()} ON THE NECK";
        NeckLegendChord = L.F("chord tones of {0}", chord.Symbol);
        var ch = CharacteristicDegrees(key.Type);
        HasCharacteristic = ch.Count > 0 && characteristicPcs.Any(pc => chord.ToneFor(pc) is null);
        NeckLegendCharacteristic = ch.Count > 0 ? L.F("the {0} note ({1} of the key)", key.Type.Name, string.Join(", ", ch)) : "";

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
            string avoid = bad.Count == 0 ? "" : string.Join("; ", bad.Select(b => L.F("{0} is an avoid note ({1})", b.Label, b.Why)));
            string tensionsText = good.Length == 0 ? L.T("No extra tensions") : L.F("Tensions {0}", good);
            if (bad.Count == 0 && tens.Count > 0) tensionsText += " — " + L.T("no avoid notes");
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
        VoicingDescription = (Capo > 0 ? CapoText + " · " : "") + $"{v.Description} · " + L.F("difficulty {0}/5", v.Difficulty);
        AllShapes = Voicings.Select((x, i) => new AltItem(i, x) { IsSelected = i == _voicingIndex }).ToList();
        AllShapesText = L.F("All {0}", Voicings.Count);

        var chordTones = chord;
        ToneRows = v.SoundingPitches.GroupBy(p => p.Midi).Select(g => g.First())
            .Select(p => ToneRowFor(chordTones, p)).ToList();
        ToneSourceText = L.T("Notes in this shape") + " · 12-TET, A4 = 440.00 Hz";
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
            string hand = pv.LeftHand.Count == 0 || pv.RightHand.Count == 0 ? "" : lh.Contains(p.Midi) ? L.T("left hand") : L.T("right hand");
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
        ToneSourceText = L.T("Notes in this piano voicing") + " · 12-TET, A4 = 440.00 Hz";
    }

    private static ToneRow ToneRowFor(Chord chord, Pitch p)
    {
        var tone = chord.ToneFor(p.Note.PitchClass);
        string degree = tone?.Label ?? p.Note.Name;
        string detail = tone is { } t ? IntervalName(t.Interval) : L.T("bass note");
        return new ToneRow(degree, p.Name, detail, $"{p.Frequency():0.00} Hz");
    }

    private static string IntervalName(Interval i) => i.Semitones == 0 ? L.T("root") : i.LongName;

    // ───────────────────────── persistence ─────────────────────────

    private void Save()
    {
        UpdateProgressionTitle();
        if (_loading) return;
        _store.Save(SessionNow());
    }

    private SessionData SessionNow() => new()
    {
        CurrentName = CurrentName,
        Bars = Bars.Select(b => b.ToData()).ToList(),
        Instrument = Instrument.ToString(),
        Tuning = _tuning.Name,
        Capo = Capo,
        CustomTunings = CustomTunings.Select(t => new CustomTuningData { Name = t.Name, Kind = t.Instrument.ToString(), Strings = t.PitchList, Frets = t.Frets }).ToList(),
        AutoKey = IsAutoKey,
        Tonic = ManualTonic,
        Mode = ManualMode?.Name ?? "Ionian",
        Sound = SaveSoundSettings(),
        Learn = SaveLearnSettings(),
    };
}
