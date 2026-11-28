using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tonnetz.App.Learn;
using Tonnetz.App.Localization;

namespace Tonnetz.App.ViewModels;

public sealed record ConceptLink(string Id, string Title);

/// <summary>A concept card: what it is, the math behind it, where it lives in the app, and where to go next.</summary>
public sealed partial class ConceptCardViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public ConceptCardViewModel(MainViewModel main, string id)
    {
        _main = main;
        Concept = Concepts.Find(id) ?? Concepts.All[0];
        var t = Concepts.Text(Concept.Id);
        Title = t.Title; What = t.What; Why = t.Why; How = t.How;
        LevelText = LevelName(Concept.Level);
        Needs = Concept.Needs.Select(n => new ConceptLink(n, Concepts.Title(n))).ToList();
        Leads = Concepts.All.Where(c => c.Needs.Contains(Concept.Id)).Select(c => new ConceptLink(c.Id, Concepts.Title(c.Id))).ToList();
        var m = main.MasteryOf(Concept.Id);
        MasteryText = m.Asked == 0 ? L.T("Not tested yet")
            : m.IsMastered ? L.F("Mastered · {0} of {1} right", m.Right, m.Asked) : L.F("{0} of {1} right so far", m.Right, m.Asked);
    }

    public static string LevelName(Level level) => level switch
    {
        Level.Beginner => L.T("Beginner"), Level.Player => L.T("Player"), _ => L.T("Theory nerd"),
    };

    public Concept Concept { get; }
    public string Title { get; }
    public string What { get; }
    public string Why { get; }
    public string How { get; }
    public string LevelText { get; }
    public string MasteryText { get; }
    public IReadOnlyList<ConceptLink> Needs { get; }
    public IReadOnlyList<ConceptLink> Leads { get; }
    public bool HasNeeds => Needs.Count > 0;
    public bool HasLeads => Leads.Count > 0;
    public bool CanTry => Concept.Try != TryIt.None;

    [RelayCommand] private void Close() => _main.CloseConcept();
    [RelayCommand] private void Open(ConceptLink? link) { if (link is not null) _main.OpenConcept(link.Id); }
    [RelayCommand] private void Try() { _main.CloseConcept(); _main.TryConcept(Concept); }
    [RelayCommand] private void Practice() { _main.CloseConcept(); _main.StartQuiz(Concept.Id); }
}
