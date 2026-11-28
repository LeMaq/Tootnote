using Avalonia.Headless.XUnit;
using Tonnetz.App.Learn;
using Tonnetz.App.Localization;
using Tonnetz.App.Services;
using Tonnetz.App.ViewModels;
using Xunit;

namespace Tonnetz.App.Tests;

[Collection("Language")]
public class LearnBehaviourTests
{
    private static MainViewModel Fresh() => new(new ProgressionStore(null));

    [AvaloniaFact]
    public void Mode_change_rebuilds_the_chords_or_moves_home()
    {
        var vm = Fresh();
        vm.OpenModeChangeCommand.Execute(null);
        var m = (ModeChangeViewModel)vm.Overlay!;
        Assert.Equal("F", m.Tonic);                                   // the detected F Lydian
        m.PickModeCommand.Execute(m.Modes.First(x => x.Name == "Ionian"));
        Assert.Equal("Gm/F", m.Rows[1].To);
        m.ApplyCommand.Execute(null);
        Assert.Null(vm.Overlay);
        Assert.Equal("Gm/F", vm.Bars[1].Chord.Symbol);
        Assert.Equal("F Ionian", vm.KeyName);

        vm.OpenModeChangeCommand.Execute(null);
        m = (ModeChangeViewModel)vm.Overlay!;
        m.Relative = true;
        m.PickRelativeCommand.Execute(m.Relatives.First(r => r.Title == "D Aeolian"));
        m.ApplyCommand.Execute(null);
        Assert.Equal("D Aeolian", vm.KeyName);
        Assert.Equal("Gm/F", vm.Bars[1].Chord.Symbol);               // same chords
    }

    [AvaloniaFact]
    public void Home_note_choice_reads_the_same_notes_differently()
    {
        var vm = Fresh();
        vm.OpenModeChangeCommand.Execute(null);
        var m = (ModeChangeViewModel)vm.Overlay!;
        m.Tonic = "C";
        Assert.Equal("C Ionian", m.Home.Name);
    }

    [AvaloniaFact]
    public void Language_switch_translates_bound_and_composed_texts()
    {
        var vm = Fresh();
        try
        {
            Loc.Instance.SetLanguage("pt-PT");
            Assert.Equal("Tocar", vm.PlayText);
            Assert.Equal("Fechar", Loc.Instance.Entry("Close").Value);
            Assert.Equal("O círculo de quintas", Concepts.Title("circle-of-fifths"));
            Assert.Contains("compassos", vm.SelectionText);
            Loc.Instance.SetLanguage("ja");
            Assert.Equal("閉じる", Loc.Instance.Entry("Close").Value);
        }
        finally { Loc.Instance.SetLanguage("en"); }
        Assert.Equal("Play", vm.PlayText);
    }

    [AvaloniaFact]
    public void Every_translation_keeps_its_placeholders_and_every_concept_has_text()
    {
        foreach (var lang in Loc.Languages.Skip(1))
        {
            var table = Loc.LoadTable(lang.Code);
            Assert.True(table.Count > 300, $"{lang.Code}: {table.Count} strings");
            foreach (var (en, tr) in table)
                foreach (System.Text.RegularExpressions.Match p in System.Text.RegularExpressions.Regex.Matches(en, @"\{\d\}"))
                    Assert.True(tr.Contains(p.Value), $"{lang.Code}: \"{tr}\" lost {p.Value}");
        }
    }

    [AvaloniaFact]
    public void Levels_preset_the_view()
    {
        var vm = Fresh();
        vm.ApplyLevel(Level.Beginner);
        Assert.True(vm.LearnLens);
        Assert.False(vm.ShowRoman);
        Assert.False(vm.ShowScalesTab);
        vm.ApplyLevel(Level.Nerd);
        Assert.True(vm.ShowIntoMode);
        Assert.False(vm.LearnLens);
        vm.ShowTheoryPanel = false;                                   // and each toggle still works on its own
        Assert.Equal(Level.Nerd, vm.Level);
    }

    [AvaloniaFact]
    public void Test_adapts_records_mastery_and_suggests_what_next()
    {
        var vm = Fresh();
        var quiz = new QuizViewModel(vm, null, seed: 11);
        while (!quiz.IsDone)
        {
            var right = quiz.Options.First(o => o.Index == AnswerOf(quiz));
            quiz.AnswerCommand.Execute(right);
            Assert.True(quiz.WasRight);
            quiz.NextCommand.Execute(null);
        }
        Assert.Equal(Level.Nerd, quiz.SuggestedLevel);              // all right → climbs to the top
        Assert.Contains(vm.MasteryMap.Values, m => m.Right >= 1);
        Assert.False(string.IsNullOrEmpty(vm.LearnNextText));

        static int AnswerOf(QuizViewModel q)
        {
            // the right option is the one the bank marked; find it through reflection-free means: answer each and undo is not possible,
            // so read the private question
            var f = typeof(QuizViewModel).GetField("_q", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            return ((Question)f.GetValue(q)!).Answer;
        }
    }

    [Fact]
    public void Every_question_has_one_right_answer_among_distinct_options()
    {
        var bank = new QuestionBank(5, ear: true);
        foreach (var c in Concepts.All)
            for (int i = 0; i < 40; i++)
            {
                var q = bank.Make(c.Id);
                Assert.InRange(q.Options.Count, 2, 4);
                Assert.Equal(q.Options.Count, q.Options.Distinct().Count());
                Assert.InRange(q.Answer, 0, q.Options.Count - 1);
                Assert.Equal(c.Id, q.Concept);
            }
    }

    [Fact]
    public void Learn_next_follows_prerequisites()
    {
        var m = new Dictionary<string, Mastery>();
        Assert.Equal("pitch", Concepts.LearnNext(m)!.Id);
        m["pitch"] = new Mastery { Right = 3, Asked = 3 };
        Assert.Equal("interval", Concepts.LearnNext(m)!.Id);
        foreach (var c in Concepts.All) Assert.All(c.Needs, n => Assert.NotNull(Concepts.Find(n)));
    }

    [Fact]
    public void Welcome_shows_only_for_a_real_first_run()
    {
        var path = Path.Combine(Path.GetTempPath(), $"tonnetz-{Guid.NewGuid():N}.json");
        try
        {
            var vm = new MainViewModel(new ProgressionStore(path));
            Assert.IsType<WelcomeViewModel>(vm.Overlay);
            ((WelcomeViewModel)vm.Overlay!).StartCommand.Execute(null);
            Assert.Null(vm.Overlay);
            var again = new MainViewModel(new ProgressionStore(path));
            Assert.Null(again.Overlay);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
