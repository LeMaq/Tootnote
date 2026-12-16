using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tonnetz.App.Learn;
using Tonnetz.App.Localization;
using Tonnetz.App.Services;
using Tonnetz.App.ViewModels;
using Tonnetz.App.Views;
using Xunit;

namespace Tonnetz.App.Tests;

/// <summary>The learning features at every size: dialogs, cards, the test, the welcome, the tour, the lens, levels and languages.</summary>
[Collection("Language")]
public class LearnLayoutTests
{
    private static readonly string ShotDir = Environment.GetEnvironmentVariable("TONNETZ_SCREENSHOTS")
                                             ?? Path.Combine(AppContext.BaseDirectory, "screenshots");

    public static TheoryData<int, int> Sizes => LayoutTests.Sizes;

    private static (Window, MainViewModel) Open(int w, int h, Action<MainViewModel>? setup = null)
    {
        var vm = new MainViewModel(new ProgressionStore(null));
        setup?.Invoke(vm);
        Window window = w >= 1024
            ? new MainWindow { DataContext = vm, Width = w, Height = h }
            : new Window { DataContext = vm, Width = w, Height = h, Content = new MainView() };
        window.Show();
        Settle(window);
        return (window, vm);
    }

    private static void Settle(Window window)
    {
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        window.UpdateLayout();
    }

    private static List<string>? _collect;

    private static void Clean(Window window, string name)
    {
        if (_collect is not null)
        {
            Directory.CreateDirectory(ShotDir);
            window.CaptureRenderedFrame()?.Save(Path.Combine(ShotDir, name + ".png"));
            _collect.AddRange(LayoutAudit.Run(window).Select(f => $"{name}: {f}"));
            return;
        }
        Directory.CreateDirectory(ShotDir);
        window.CaptureRenderedFrame()?.Save(Path.Combine(ShotDir, name + ".png"));
        var findings = LayoutAudit.Run(window);
        File.WriteAllLines(Path.Combine(ShotDir, name + ".audit.txt"), findings.Select(f => f.ToString()).DefaultIfEmpty("clean"));
        Assert.True(findings.Count == 0, $"{name}: {findings.Count} layout problems\n" + string.Join("\n", findings.Take(30)));
    }

    [AvaloniaTheory]
    [MemberData(nameof(Sizes))]
    public void Dialogs_fit(int w, int h)
    {
        var (window, vm) = Open(w, h);
        vm.OpenModeChangeCommand.Execute(null);
        Settle(window);
        Clean(window, $"mode_parallel_{w}x{h}");
        ((ModeChangeViewModel)vm.Overlay!).Relative = true;
        Settle(window);
        Clean(window, $"mode_relative_{w}x{h}");

        vm.OpenConcept("circle-of-fifths");
        Settle(window);
        Clean(window, $"card_{w}x{h}");
        vm.CloseConcept();

        vm.Overlay = new QuizViewModel(vm, null, seed: 3);
        Settle(window);
        Clean(window, $"quiz_ask_{w}x{h}");
        var quiz = (QuizViewModel)vm.Overlay!;
        quiz.AnswerCommand.Execute(quiz.Options[0]);
        Settle(window);
        Clean(window, $"quiz_answered_{w}x{h}");
        while (!quiz.IsDone) { quiz.AnswerCommand.Execute(quiz.Options[0]); quiz.NextCommand.Execute(null); }
        Settle(window);
        Clean(window, $"quiz_done_{w}x{h}");

        vm.Overlay = new WelcomeViewModel(vm);
        Settle(window);
        Clean(window, $"welcome_{w}x{h}");

        // my progressions: empty, then five saved (one open, one asking "Delete?"), with a long name and a status line
        vm.OpenLibraryCommand.Execute(null);
        Settle(window);
        Clean(window, $"library_empty_{w}x{h}");
        foreach (var n in new[] { "Autumn sketch", "Blues in F", "Giant Steps practice — fast tempo, both hands", "Modal vamp", "Wedding set" })
            vm.SaveToLibrary(n);
        vm.Overlay = new LibraryViewModel(vm);
        var lib = (LibraryViewModel)vm.Overlay!;
        lib.Items[1].DeleteCommand.Execute(null);
        lib.CopyText();
        Settle(window);
        Clean(window, $"library_{w}x{h}");

        // the tuning editor at its fullest: 8 strings and a capo
        vm.OpenTuningEditorCommand.Execute(null);
        var tun = (TuningEditorViewModel)vm.Overlay!;
        tun.AddLowCommand.Execute(null);
        tun.AddHighCommand.Execute(null);
        tun.CapoUpCommand.Execute(null);
        Settle(window);
        Clean(window, $"tuning_{w}x{h}");
        vm.Overlay = null;
        window.Close();
    }

    [AvaloniaTheory]
    [MemberData(nameof(Sizes))]
    public void Lens_levels_panels_and_tour_fit(int w, int h)
    {
        var (window, vm) = Open(w, h, v => v.ApplyLevel(Level.Beginner));
        Settle(window);
        Clean(window, $"beginner_lens_{w}x{h}");
        var view = window.GetVisualDescendants().OfType<MainView>().Single();
        foreach (var tab in new[] { "Chord", "Circle" })
        {
            vm.TheoryTab = tab;
            view.Reveal("theory");
            Settle(window);
            Clean(window, $"beginner_{tab}_{w}x{h}");
        }
        vm.ApplyLevel(Level.Nerd);
        vm.LearnLens = true;
        foreach (var tab in new[] { "Scales", "Next" })
        {
            vm.TheoryTab = tab;
            vm.NextInto = tab == "Next";
            view.Reveal("theory");
            Settle(window);
            Clean(window, $"nerd_lens_{tab}_{w}x{h}");
        }
        vm.ShowKeyPanel = false;
        vm.ShowTheoryPanel = false;
        Settle(window);
        Clean(window, $"panels_hidden_{w}x{h}");
        vm.ShowKeyPanel = vm.ShowTheoryPanel = true;
        Settle(window);

        view.StartTour();
        var tour = window.GetVisualDescendants().OfType<Tonnetz.App.Controls.TourLayer>().Single();
        for (int i = 0; i < 6 && tour.IsVisible; i++)
        {
            Settle(window);
            Clean(window, $"tour{i + 1}_{w}x{h}");
            var next = tour.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("primary"));
            next.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        }
        Assert.False(tour.IsVisible);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(1366, 768)]
    [InlineData(915, 412)]
    [InlineData(360, 780)]
    public void Every_language_fits(int w, int h)
    {
        _collect = new List<string>();
        try
        {
            foreach (var lang in Loc.Languages)
            {
                var (window, vm) = Open(w, h, v => { v.ApplyLevel(Level.Nerd); Loc.Instance.SetLanguage(lang.Code); });
                vm.LearnLens = true;
                Settle(window);
                Clean(window, $"lang_{lang.Code}_{w}x{h}");
                vm.OpenModeChangeCommand.Execute(null);
                Settle(window);
                Clean(window, $"lang_{lang.Code}_mode_{w}x{h}");
                vm.Overlay = null;
                vm.OpenConcept("mode");
                Settle(window);
                Clean(window, $"lang_{lang.Code}_card_{w}x{h}");
                window.Close();
            }
        }
        finally { Loc.Instance.SetLanguage("en"); }
        var found = _collect; _collect = null;
        File.WriteAllLines(Path.Combine(ShotDir, $"languages_{w}x{h}.txt"), found.DefaultIfEmpty("clean"));
        Assert.True(found.Count == 0, $"{found.Count} problems\n" + string.Join("\n", found.Take(60)));
    }

    [AvaloniaFact]
    public void View_menu_fits_a_phone()
    {
        var vm = new MainViewModel(new ProgressionStore(null));
        var view = new ViewSettingsView();
        var window = new Window { DataContext = vm, Width = 344, Height = 520, Content = view };
        window.Show();
        Settle(window);
        Clean(window, "view_menu");
        view.FindControl<RadioButton>("TabLearn")!.IsChecked = true;
        Settle(window);
        Clean(window, "view_menu_learn");
        Assert.True(view.Bounds.Height <= 520);
        foreach (var lang in Loc.Languages)
        {
            Loc.Instance.SetLanguage(lang.Code);
            view.FindControl<RadioButton>("TabAbout")!.IsChecked = true;
            Settle(window);
            Clean(window, $"view_menu_about_{lang.Code}");
            Assert.True(view.Bounds.Height <= 520);
        }
        Loc.Instance.SetLanguage("en");
    }

    /// <summary>The drums panel fits a phone (≤ 700 px tall, no scrolling) in every language, with the busiest pattern.</summary>
    [AvaloniaFact]
    public void Drums_panel_fits_in_every_language()
    {
        try
        {
            foreach (var lang in Loc.Languages)
            {
                var vm = new MainViewModel(new ProgressionStore(null)) { DrumsOn = true, DrumIntensity = 2 };
                Loc.Instance.SetLanguage(lang.Code);                 // after the view model, which applies the saved language
                vm.SelectedDrumStyle = Tonnetz.App.Audio.DrumStyleOption.Of(Tonnetz.App.Audio.DrumStyle.Funk);
                var view = new DrumsView { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
                var window = new Window { DataContext = vm, Width = 364, Height = 760, Content = new Border { Padding = new Thickness(12), Child = view } };
                window.Show();
                Settle(window);
                Clean(window, $"drums_panel_{lang.Code}");
                Assert.True(view.Bounds.Height <= 700, $"{lang.Code}: the drums panel is {view.Bounds.Height:0} px tall");
                window.Close();
            }
        }
        finally { Loc.Instance.SetLanguage("en"); }
    }

    /// <summary>The words editor and the play-along sheet header in every language, on a phone and a laptop.</summary>
    [AvaloniaFact]
    public void Song_editor_and_sheet_fit_in_every_language()
    {
        try
        {
            foreach (var (w, h) in new[] { (390, 844), (1366, 768) })
                foreach (var lang in Loc.Languages)
                {
                    var (window, vm) = Open(w, h, v => { Loc.Instance.SetLanguage(lang.Code); v.ImportChart(SongTests.Song, out _); });
                    vm.OpenSongEditorCommand.Execute(null);
                    Settle(window);
                    Clean(window, $"song_editor_{lang.Code}_{w}x{h}");
                    vm.CloseOverlayCommand.Execute(null);
                    vm.BuildPlayCards();
                    vm.StageSheet = true;
                    vm.IsPlaying = true;
                    vm.StageOpen = true;
                    Settle(window);
                    Clean(window, $"stage_sheet_{lang.Code}_{w}x{h}");
                    window.Close();
                }
        }
        finally { Loc.Instance.SetLanguage("en"); }
    }
}
