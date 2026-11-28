using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tonnetz.App.Controls;
using Tonnetz.App.Learn;
using Tonnetz.App.Localization;

namespace Tonnetz.App.ViewModels;

public sealed partial class QuizOption : ObservableObject
{
    public QuizOption(string text, int index) { Text = text; Index = index; }
    public string Text { get; }
    public int Index { get; }
    [ObservableProperty] public partial bool IsRight { get; set; }
    [ObservableProperty] public partial bool IsWrong { get; set; }
}

public sealed record QuizResult(string Concept, string Title, int Right, int Asked)
{
    public string Score => $"{Right} / {Asked}";
    public double Ratio => Asked == 0 ? 0 : Right / (double)Asked;
    public double BarWidth => 6 + 114 * Ratio;
}

/// <summary>
/// The optional knowledge test. Placement (12 questions) adapts: it starts at the Player level, goes up after a right
/// answer and down after a wrong one, so the questions find your level. With a concept given (Practise on a card) it
/// asks six questions about that one. Every answer updates the mastery kept on this device and "learn next".
/// </summary>
public sealed partial class QuizViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly string? _focus;
    private readonly QuestionBank _bank;
    private readonly Dictionary<string, (int right, int asked)> _session = new();
    private readonly Random _r = new();
    private double _ability = 2.0;
    private Question? _q;

    public QuizViewModel(MainViewModel main, string? focus, int? seed = null)
    {
        _main = main;
        _focus = focus;
        _bank = new QuestionBank(seed ?? Environment.TickCount, main.CanHear);
        Total = focus is null ? 12 : 6;
        Title = focus is null ? L.T("What do you know?") : L.F("Practise: {0}", Concepts.Title(focus));
        Next();
    }

    public string Title { get; }
    public int Total { get; }

    [ObservableProperty] public partial int Number { get; set; }
    public string Progress => L.F("Question {0} of {1}", Number, Total);
    [ObservableProperty] public partial string Prompt { get; set; } = "";
    [ObservableProperty] public partial string ConceptTitle { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<QuizOption> Options { get; set; } = Array.Empty<QuizOption>();
    [ObservableProperty] public partial bool IsAnswered { get; set; }
    [ObservableProperty] public partial bool WasRight { get; set; }
    [ObservableProperty] public partial string Feedback { get; set; } = "";
    [ObservableProperty] public partial string Explanation { get; set; } = "";
    [ObservableProperty] public partial bool IsEar { get; set; }
    [ObservableProperty] public partial TootMood Mood { get; set; } = TootMood.Point;
    [ObservableProperty] public partial bool IsDone { get; set; }
    [ObservableProperty] public partial IReadOnlyList<QuizResult> Results { get; set; } = Array.Empty<QuizResult>();
    [ObservableProperty] public partial string Verdict { get; set; } = "";
    [ObservableProperty] public partial string LearnNextText { get; set; } = "";
    public Level SuggestedLevel { get; private set; }
    public bool IsAsking => !IsDone;

    partial void OnIsDoneChanged(bool value) => OnPropertyChanged(nameof(IsAsking));
    partial void OnNumberChanged(int value) => OnPropertyChanged(nameof(Progress));

    private string ChooseConcept()
    {
        if (_focus is not null) return _focus;
        var level = (Level)Math.Clamp((int)Math.Round(_ability), 1, 3);
        var pool = Concepts.All.Where(c => c.Level == level).ToList();
        int least = pool.Min(c => _session.TryGetValue(c.Id, out var s) ? s.asked : 0);
        var candidates = pool.Where(c => (_session.TryGetValue(c.Id, out var s) ? s.asked : 0) == least).ToList();
        return candidates[_r.Next(candidates.Count)].Id;
    }

    [RelayCommand]
    private void Next()
    {
        if (Number >= Total) { Finish(); return; }
        Number++;
        _q = _bank.Make(ChooseConcept());
        Prompt = _q.Prompt;
        ConceptTitle = Concepts.Title(_q.Concept);
        Options = _q.Options.Select((t, i) => new QuizOption(t, i)).ToList();
        IsAnswered = false;
        IsEar = _q.IsEar;
        Mood = _q.IsEar ? TootMood.Listen : TootMood.Point;
        Feedback = Explanation = "";
        if (_q.IsEar) Replay();
    }

    [RelayCommand]
    private void Replay()
    {
        if (_q?.Sound is { } steps) _main.PlaySteps(steps, _q.StepBeats);
    }

    [RelayCommand]
    private void Answer(QuizOption? option)
    {
        if (option is null || _q is null || IsAnswered) return;
        bool right = option.Index == _q.Answer;
        IsAnswered = true;
        WasRight = right;
        foreach (var o in Options) { o.IsRight = o.Index == _q.Answer; o.IsWrong = !right && o == option; }
        Feedback = right ? L.T("Right!") : L.F("Not quite — it is {0}.", _q.Options[_q.Answer]);
        Explanation = _q.Explanation;
        Mood = right ? TootMood.Cheer : TootMood.Puzzled;
        var s = _session.TryGetValue(_q.Concept, out var v) ? v : (right: 0, asked: 0);
        _session[_q.Concept] = (s.right + (right ? 1 : 0), s.asked + 1);
        _main.RecordAnswer(_q.Concept, right);
        _ability = Math.Clamp(_ability + (right ? 0.35 : -0.45), 1, 3);
    }

    [RelayCommand] private void LearnAbout() { if (_q is not null) _main.OpenConcept(_q.Concept); }

    private void Finish()
    {
        IsDone = true;
        Mood = TootMood.Cheer;
        Results = _session.Select(kv => new QuizResult(kv.Key, Concepts.Title(kv.Key), kv.Value.right, kv.Value.asked))
            .OrderBy(r => Concepts.All.ToList().FindIndex(c => c.Id == r.Concept)).ToList();
        int right = _session.Values.Sum(v => v.right), asked = _session.Values.Sum(v => v.asked);
        SuggestedLevel = (Level)Math.Clamp((int)Math.Round(_ability), 1, 3);
        Verdict = L.F("{0} of {1} right.", right, asked) + " " +
                  (_focus is null ? L.F("Suggested level: {0}.", ConceptCardViewModel.LevelName(SuggestedLevel)) : "");
        LearnNextText = _main.LearnNextText;
        OnPropertyChanged(nameof(CanApplyLevel));
    }

    public bool CanApplyLevel => IsDone && _focus is null;

    [RelayCommand]
    private void UseLevel()
    {
        _main.ApplyLevel(SuggestedLevel);
        Close();
    }

    [RelayCommand] private void OpenLearnNext() { Close(); _main.OpenLearnNextCommand.Execute(null); }
    [RelayCommand] private void Close() => _main.CloseOverlayCommand.Execute(null);
}
