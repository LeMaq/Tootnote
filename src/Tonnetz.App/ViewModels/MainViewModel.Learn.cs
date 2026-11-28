using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tonnetz.App.Controls;
using Tonnetz.App.Learn;
using Tonnetz.App.Localization;
using Tonnetz.App.Services;

namespace Tonnetz.App.ViewModels;

/// <summary>
/// Learning: language, level (Beginner / Player / Theory nerd), the view toggles each level presets, the Learn lens,
/// concept cards, the test and what it found out.
/// </summary>
public partial class MainViewModel
{
    // ───────────────────────── language ─────────────────────────

    public IReadOnlyList<Language> Languages => Loc.Languages;

    public Language Language
    {
        get => Loc.Instance.Current;
        set
        {
            if (value is null || value == Loc.Instance.Current) return;
            Loc.Instance.SetLanguage(value.Code);
            OnPropertyChanged();
        }
    }

    private void OnLanguageChanged()
    {
        // the language can be switched from any thread; everything below touches bound properties: UI thread only
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(OnLanguageChanged);
            return;
        }
        // composed texts: rebuild them all
        UpdateMidiStatus();
        Refresh();
        OnPropertyChanged(string.Empty);
        foreach (var b in Bars) b.RefreshTexts();
        if (Concept is { } c) Concept = new ConceptCardViewModel(this, c.Concept.Id);
        Save();
    }

    // ───────────────────────── level & view ─────────────────────────

    public IReadOnlyList<Level> Levels { get; } = new[] { Level.Beginner, Level.Player, Level.Nerd };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBeginner), nameof(IsPlayer), nameof(IsNerd), nameof(ShowScalesTab), nameof(ShowNextTab),
        nameof(ShowIntoMode), nameof(PickerShowsAll), nameof(ShowTransforms), nameof(LevelText))]
    public partial Level Level { get; set; } = Level.Player;

    public bool IsBeginner { get => Level == Level.Beginner; set { if (value) ApplyLevel(Level.Beginner); } }
    public bool IsPlayer { get => Level == Level.Player; set { if (value) ApplyLevel(Level.Player); } }
    public bool IsNerd { get => Level == Level.Nerd; set { if (value) ApplyLevel(Level.Nerd); } }
    public string LevelText => ConceptCardViewModel.LevelName(Level);

    public bool ShowScalesTab => Level >= Level.Player;
    public bool ShowNextTab => Level >= Level.Player;
    public bool ShowIntoMode => Level == Level.Nerd;
    public bool PickerShowsAll => Level == Level.Nerd;
    public bool ShowTransforms => Level == Level.Nerd;

    /// <summary>The level is a preset: it sets the view toggles, which can then be changed one by one.</summary>
    public void ApplyLevel(Level level)
    {
        Level = level;
        LearnLens = level == Level.Beginner;
        ShowRoman = level != Level.Beginner;
        LabelMode = level == Level.Beginner ? DiagramLabels.Notes : DiagramLabels.Degrees;
        ShowKeyPanel = true;
        ShowTheoryPanel = true;
        if (!ShowScalesTab && TheoryTab is "Scales" or "Next") TheoryTab = "Chord";
        if (!ShowIntoMode) NextInto = false;
        Save();
    }

    [ObservableProperty] public partial bool ShowKeyPanel { get; set; } = true;
    [ObservableProperty] public partial bool ShowTheoryPanel { get; set; } = true;
    [ObservableProperty] public partial bool ShowRoman { get; set; } = true;

    /// <summary>Raised when the panels shown change (the frame re-lays itself out).</summary>
    public event Action? PanelsChanged;

    partial void OnShowKeyPanelChanged(bool value) { PanelsChanged?.Invoke(); if (!_loading) Save(); }
    partial void OnShowTheoryPanelChanged(bool value) { PanelsChanged?.Invoke(); if (!_loading) Save(); }
    partial void OnShowRomanChanged(bool value) { if (!_loading) Save(); }

    [ObservableProperty] public partial bool LearnLens { get; set; }

    partial void OnLearnLensChanged(bool value)
    {
        LearnHub.Instance.LensOn = value;
        if (!_loading) Save();
    }

    // ───────────────────────── theory tabs (so cards and the tour can open one) ─────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TheoryIsChord), nameof(TheoryIsScales), nameof(TheoryIsNext), nameof(TheoryIsCircle))]
    public partial string TheoryTab { get; set; } = "Chord";

    public bool TheoryIsChord { get => TheoryTab == "Chord"; set { if (value) TheoryTab = "Chord"; } }
    public bool TheoryIsScales { get => TheoryTab == "Scales"; set { if (value) TheoryTab = "Scales"; } }
    public bool TheoryIsNext { get => TheoryTab == "Next"; set { if (value) TheoryTab = "Next"; } }
    public bool TheoryIsCircle { get => TheoryTab == "Circle"; set { if (value) TheoryTab = "Circle"; } }

    /// <summary>Ask the view to bring a panel into sight (phones show one at a time).</summary>
    public event Action<string>? RevealRequested;

    // ───────────────────────── concept cards ─────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConceptOpen))]
    public partial ConceptCardViewModel? Concept { get; set; }

    public bool IsConceptOpen => Concept is not null;

    public void OpenConcept(string id) => Concept = new ConceptCardViewModel(this, id);
    public void CloseConcept() => Concept = null;

    [RelayCommand] private void ShowConcept(string? id) { if (id is not null) OpenConcept(id); }

    /// <summary>"Try it": go to the place in the app where the concept lives.</summary>
    public void TryConcept(Concept c)
    {
        Overlay = null;
        switch (c.Try)
        {
            case TryIt.Keyboard: Instrument = Instrument.Piano; RevealRequested?.Invoke("keyboard"); break;
            case TryIt.TheoryChord: TheoryTab = "Chord"; RevealRequested?.Invoke("theory"); break;
            case TryIt.LabAdd: TheoryTab = "Chord"; LabKind = "Add"; RevealRequested?.Invoke("theory"); break;
            case TryIt.LabMove: TheoryTab = "Chord"; LabKind = "Move"; RevealRequested?.Invoke("theory"); break;
            case TryIt.KeyPanel: ShowKeyPanel = true; RevealRequested?.Invoke("key"); break;
            case TryIt.Circle: TheoryTab = "Circle"; CircleOverlay = CircleOverlay.Key; RevealRequested?.Invoke("theory"); break;
            case TryIt.CircleDominants: TheoryTab = "Circle"; CircleOverlay = CircleOverlay.Dominants; RevealRequested?.Invoke("theory"); break;
            case TryIt.CircleBorrowed: TheoryTab = "Circle"; CircleOverlay = CircleOverlay.Borrowed; RevealRequested?.Invoke("theory"); break;
            case TryIt.TheoryNext: if (Level < Level.Player) ApplyLevel(Level.Player); TheoryTab = "Next"; NextInto = false; RevealRequested?.Invoke("theory"); break;
            case TryIt.TheoryInto: if (Level < Level.Nerd) ApplyLevel(Level.Nerd); TheoryTab = "Next"; NextInto = true; RevealRequested?.Invoke("theory"); break;
            case TryIt.TheoryScales: if (Level < Level.Player) ApplyLevel(Level.Player); TheoryTab = "Scales"; RevealRequested?.Invoke("theory"); break;
            case TryIt.Picker: ReplaceChordCommand.Execute(null); break;
            case TryIt.ModeChange: OpenModeChangeCommand.Execute(null); break;
            case TryIt.Shape: if (Instrument == Instrument.Piano) Instrument = Instrument.Guitar; RevealRequested?.Invoke("shape"); break;
            case TryIt.Progression: ShowRoman = true; RevealRequested?.Invoke("progression"); break;
        }
    }

    // ───────────────────────── mastery & the test ─────────────────────────

    private readonly Dictionary<string, Mastery> _mastery = new();

    public IReadOnlyDictionary<string, Mastery> MasteryMap => _mastery;

    public Mastery MasteryOf(string id) => _mastery.TryGetValue(id, out var m) ? m : new Mastery();

    public void RecordAnswer(string id, bool right)
    {
        if (!_mastery.TryGetValue(id, out var m)) _mastery[id] = m = new Mastery();
        m.Asked++;
        if (right) m.Right++;
        UpdateLearnNext();
        Save();
    }

    [ObservableProperty] public partial string LearnNextText { get; set; } = "";
    [ObservableProperty] public partial string? LearnNextId { get; set; }

    private void UpdateLearnNext()
    {
        var next = Concepts.LearnNext(_mastery);
        LearnNextId = next?.Id;
        LearnNextText = next is null ? L.T("You have mastered every concept so far.") : L.F("Learn next: {0}", Concepts.Title(next.Id));
    }

    [RelayCommand] private void OpenLearnNext() { if (LearnNextId is { } id) OpenConcept(id); }

    [RelayCommand] private void StartTest() => StartQuiz(null);

    public void StartQuiz(string? focus)
    {
        Concept = null;
        Overlay = new QuizViewModel(this, focus);
    }

    // ───────────────────────── first run & tour ─────────────────────────

    [ObservableProperty] public partial bool FirstRunDone { get; set; } = true;

    /// <summary>The view starts the tour when this fires.</summary>
    public event Action? TourRequested;

    [RelayCommand] private void StartTour() { Overlay = null; Concept = null; TourRequested?.Invoke(); }
    [RelayCommand] private void ShowWelcome() => Overlay = new WelcomeViewModel(this);

    public void FinishWelcome()
    {
        FirstRunDone = true;
        Save();
    }

    // ───────────────────────── persistence ─────────────────────────

    private void LoadLearnSettings(LearnSettings s, bool persistent)
    {
        Loc.Instance.SetLanguage(s.Language ?? Loc.SystemDefault());
        Loc.Instance.LanguageChanged -= OnLanguageChanged;
        Loc.Instance.LanguageChanged += OnLanguageChanged;
        Level = Enum.TryParse<Level>(s.Level, out var lv) ? lv : Level.Player;
        LearnLens = s.Lens;
        LearnHub.Instance.LensOn = s.Lens;
        ShowKeyPanel = s.KeyPanel;
        ShowTheoryPanel = s.TheoryPanel;
        ShowRoman = s.Roman;
        LabelMode = Enum.TryParse<DiagramLabels>(s.Labels, out var lm) ? lm : DiagramLabels.Degrees;
        _mastery.Clear();
        foreach (var (k, v) in s.Mastery) if (v.Length == 2) _mastery[k] = new Mastery { Right = v[0], Asked = v[1] };
        // only a real, saved session gets the welcome (tests and previews start straight in)
        FirstRunDone = s.FirstRunDone || !persistent;
        LearnHub.Instance.OpenRequested -= OpenConcept;
        LearnHub.Instance.OpenRequested += OpenConcept;
        UpdateLearnNext();
        if (!FirstRunDone) Overlay = new WelcomeViewModel(this);
    }

    private LearnSettings SaveLearnSettings() => new()
    {
        Language = Loc.Instance.Current.Code,
        Level = Level.ToString(),
        FirstRunDone = FirstRunDone,
        Lens = LearnLens,
        KeyPanel = ShowKeyPanel,
        TheoryPanel = ShowTheoryPanel,
        Roman = ShowRoman,
        Labels = LabelMode.ToString(),
        Mastery = _mastery.ToDictionary(kv => kv.Key, kv => new[] { kv.Value.Right, kv.Value.Asked }),
    };
}
