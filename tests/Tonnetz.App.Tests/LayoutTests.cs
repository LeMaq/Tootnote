using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tonnetz.App.Controls;
using Tonnetz.App.Services;
using Tonnetz.App.ViewModels;
using Tonnetz.App.Views;
using Tonnetz.Theory;
using Xunit;

namespace Tonnetz.App.Tests;

/// <summary>
/// Renders the real window at several sizes and states and fails on any overlap, element outside its parent,
/// or cut-off text. Screenshots go to $TONNETZ_SCREENSHOTS (or the test output folder) for a human look.
/// </summary>
public class LayoutTests
{
    private static readonly string ShotDir = Environment.GetEnvironmentVariable("TONNETZ_SCREENSHOTS")
                                             ?? Path.Combine(AppContext.BaseDirectory, "screenshots");

    /// <summary>Desktop windows, then tablets and phones (portrait and landscape), the way Android shows the app.</summary>
    public static TheoryData<int, int> Sizes => new()
    {
        { 1920, 1080 }, { 1440, 960 }, { 1366, 768 }, { 1280, 800 }, { 1024, 700 },
        { 800, 1280 }, { 915, 412 }, { 412, 915 }, { 390, 844 }, { 360, 780 }
    };

    private static (Window window, MainViewModel vm) Open(int w, int h, Action<MainViewModel>? setup = null)
    {
        var vm = new MainViewModel(new ProgressionStore(null));
        setup?.Invoke(vm);
        // Below the desktop minimum, host the view in a bare window — the same single view Android shows.
        Window window = w >= 1024
            ? new MainWindow { DataContext = vm, Width = w, Height = h }
            : new Window { DataContext = vm, Width = w, Height = h, Content = new MainView() };
        window.Show();
        Settle(window);
        return (window, vm);
    }

    private static void Settle(Window window)
    {
        for (int i = 0; i < 4; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        window.UpdateLayout();
    }

    /// <summary>Audits the whole window, including content scrolled out of view (the ScrollViewer content is laid out fully).</summary>
    private static void AssertClean(Window window, string name)
    {
        Directory.CreateDirectory(ShotDir);
        var frame = window.CaptureRenderedFrame();
        frame?.Save(Path.Combine(ShotDir, name + ".png"));

        var findings = LayoutAudit.Run(window);
        var trimmed = LayoutAudit.TrimmedTexts(window);
        File.WriteAllLines(Path.Combine(ShotDir, name + ".audit.txt"),
            findings.Select(f => f.ToString()).Concat(trimmed.Select(t => t.ToString())).DefaultIfEmpty("clean"));
        Assert.True(findings.Count == 0, $"{name}: {findings.Count} layout problems\n" + string.Join("\n", findings.Take(40)));
    }

    private static MainView ViewOf(Window window) => window.GetVisualDescendants().OfType<MainView>().Single();

    /// <summary>
    /// Audits every widget the layout can show at this size: each page of the shared place (tabs / navigation bar),
    /// each theory tab and the "all shapes" grid.
    /// </summary>
    private static void AssertAllPagesClean(Window window, string name)
    {
        var view = ViewOf(window);
        var pages = view.DeckPages.ToList();
        if (pages.Count == 0) AssertClean(window, name);
        foreach (var page in pages)
        {
            view.ShowPage(page);
            Settle(window);
            AssertClean(window, $"{name}_{page}");
        }
        if (pages.Contains(DeckPage.Theory)) view.ShowPage(DeckPage.Theory);
        Settle(window);
        var vm = (MainViewModel)window.DataContext!;
        vm.LabKind = "Move";
        Settle(window);
        AssertClean(window, $"{name}_labmove");
        vm.LabKind = "Add";
        foreach (var tab in new[] { "TheoryTabScales", "TheoryTabNext", "TheoryTabCircle" })
        {
            view.FindControl<RadioButton>(tab)!.IsChecked = true;
            Settle(window);
            AssertClean(window, $"{name}_{tab}");
        }
        view.FindControl<RadioButton>("TheoryTabNext")!.IsChecked = true;
        vm.NextInto = true;
        Settle(window);
        AssertClean(window, $"{name}_into");
        vm.NextInto = false;
        view.FindControl<RadioButton>("TheoryTabCircle")!.IsChecked = true;
        vm.CircleOverlay = Tonnetz.App.Controls.CircleOverlay.Dominants;
        vm.CirclePick = Tonnetz.App.Controls.CircleOfFifths.Cells(vm.CircleKey).First(c => c.Secondary is not null);
        Settle(window);
        AssertClean(window, $"{name}_circlepick");
        vm.CirclePick = null;
        vm.CircleOverlay = Tonnetz.App.Controls.CircleOverlay.Key;
        view.FindControl<RadioButton>("TheoryTabNotes")!.IsChecked = true;
        if (pages.Contains(DeckPage.Shape)) view.ShowPage(DeckPage.Shape);
        var all = view.FindControl<RadioButton>("ShapeTabAll")!;
        if (all.IsEffectivelyVisible)
        {
            all.IsChecked = true;
            Settle(window);
            AssertClean(window, $"{name}_allshapes");
            view.FindControl<RadioButton>("ShapeTabOne")!.IsChecked = true;
        }
        if (pages.Contains(DeckPage.Keyboard)) view.ShowPage(DeckPage.Keyboard);
        var hands = view.FindControl<RadioButton>("KbTabHands")!;
        if (hands.IsEffectivelyVisible)
        {
            hands.IsChecked = true;
            Settle(window);
            AssertClean(window, $"{name}_hands");
            view.FindControl<RadioButton>("KbTabScore")!.IsChecked = true;
        }
        Settle(window);
    }

    [AvaloniaTheory]
    [MemberData(nameof(Sizes))]
    public void Guitar_workspace_has_no_overlaps(int w, int h)
    {
        var (window, _) = Open(w, h);
        AssertAllPagesClean(window, $"guitar_{w}x{h}");
        window.Close();
    }

    [AvaloniaTheory]
    [MemberData(nameof(Sizes))]
    public void Bass_and_piano_workspaces_have_no_overlaps(int w, int h)
    {
        var (window, vm) = Open(w, h, v => v.IsBass = true);
        AssertAllPagesClean(window, $"bass_{w}x{h}");
        vm.IsPiano = true;
        Settle(window);
        AssertAllPagesClean(window, $"piano_{w}x{h}");
        window.Close();
    }

    /// <summary>The frame fills the window exactly: no widget is cut off at the bottom or right edge.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Sizes))]
    public void The_frame_fits_the_window(int w, int h)
    {
        var (window, _) = Open(w, h);
        var view = ViewOf(window);
        var body = view.FindControl<Grid>("Body")!;
        foreach (var c in body.Children.Where(c => c.IsVisible))
        {
            var r = c.Bounds;
            Assert.True(r.X >= -0.5 && r.Y >= -0.5 && r.Right <= body.Bounds.Width + 0.5 && r.Bottom <= body.Bounds.Height + 0.5,
                $"{c.Name} {r} sticks out of the {body.Bounds.Size} frame at {w}x{h} ({view.Mode})");
            Assert.True(r.Height >= c.DesiredSize.Height - 0.5,
                $"{c.Name} needs {c.DesiredSize.Height:0} px but got {r.Height:0} at {w}x{h} ({view.Mode})");
        }
        window.Close();
    }

    [AvaloniaTheory]
    [MemberData(nameof(Sizes))]
    public void Chord_picker_has_no_overlaps(int w, int h)
    {
        var (window, vm) = Open(w, h);
        vm.ReplaceChordCommand.Execute(null);
        Settle(window);
        AssertClean(window, $"picker_major_{w}x{h}");
        var picker = (ChordPickerViewModel)vm.Overlay!;
        picker.PickFamilyCommand.Execute(picker.Families[2]);     // Dominant: the longest list (31 types)
        picker.PickQualityCommand.Execute(picker.Qualities.Last());
        Settle(window);
        AssertClean(window, $"picker_dominant_{w}x{h}");
        picker.Typed = "nonsense";
        Settle(window);
        AssertClean(window, $"picker_error_{w}x{h}");
        window.Close();
    }

    [AvaloniaTheory]
    [MemberData(nameof(Sizes))]
    public void Identify_has_no_overlaps(int w, int h)
    {
        var (window, vm) = Open(w, h);
        vm.OpenIdentifyCommand.Execute(null);
        Settle(window);
        AssertClean(window, $"identify_{w}x{h}");
        ((IdentifyViewModel)vm.Overlay!).Typed = "E G B D F# A C#";   // a 7-note stack: long names, many readings
        Settle(window);
        AssertClean(window, $"identify_big_{w}x{h}");
        window.Close();
    }

    /// <summary>Worst-case content: long symbols, slash chords, modulation, many bars, manual key.</summary>
    [AvaloniaTheory]
    [InlineData(1024, 700)]
    [InlineData(1440, 960)]
    [InlineData(390, 844)]
    public void Long_names_and_many_bars_have_no_overlaps(int w, int h)
    {
        var (window, vm) = Open(w, h, v =>
        {
            v.Bars.Clear();
            foreach (var s in "C7b9#11b13 Bbmaj13#11/F F#m(maj9) Ebm11b5 Abmaj7#5/C Db13sus4 G7alt Cmaj9 C F G7 C Eb Ab Bb7 Eb Gb Cb Db7 Gb".Split(' '))
                v.Bars.Add(new BarViewModel(Chord.Parse(s), 4));
        });
        vm.SelectBarCommand.Execute(vm.Bars[0]);
        Settle(window);
        AssertAllPagesClean(window, $"stress_{w}x{h}");
        vm.ChooseKeyManuallyCommand.Execute(null);
        vm.ManualMode = ScaleCatalog.Get("Locrian 𝄫7");
        vm.SelectBarCommand.Execute(vm.Bars[1]);
        vm.LabelMode = Controls.DiagramLabels.Notes;
        Settle(window);
        AssertAllPagesClean(window, $"stress_manual_{w}x{h}");
        window.Close();
    }

    [AvaloniaFact]
    public void Layout_modes_follow_the_window_size()
    {
        Assert.Equal(LayoutMode.Workstation, MainView.ModeFor(1440, 960));
        Assert.Equal(LayoutMode.Workstation, MainView.ModeFor(1280, 720));
        Assert.Equal(LayoutMode.Stacked, MainView.ModeFor(1024, 700));
        Assert.Equal(LayoutMode.Stacked, MainView.ModeFor(800, 1280));
        Assert.Equal(LayoutMode.Side, MainView.ModeFor(915, 412));
        Assert.Equal(LayoutMode.Phone, MainView.ModeFor(390, 844));
    }

    /// <summary>The progression pages instead of scrolling, and always shows the page with the selected bar.</summary>
    [AvaloniaFact]
    public void The_progression_pages_to_the_selected_bar()
    {
        var (window, vm) = Open(1440, 960, v =>
        {
            v.Bars.Clear();
            foreach (var s in "C Am F G Em Am Dm G C Am F G Em Am Dm G7".Split(' ')) v.Bars.Add(new BarViewModel(Chord.Parse(s), 4));
        });
        var list = ViewOf(window).FindControl<Tonnetz.App.Controls.PagedItems>("BarList")!;
        vm.SelectBarCommand.Execute(vm.Bars[0]);
        Settle(window);
        Assert.True(list.PageCount > 1, "16 bars should not fit on one page at 1440 px");
        Assert.Equal(0, list.Page);
        vm.SelectBarCommand.Execute(vm.Bars[^1]);
        Settle(window);
        Assert.Equal(list.PageCount - 1, list.Page);
        list.PreviousPage();
        Settle(window);
        Assert.Equal(list.PageCount - 2, list.Page);
        window.Close();
    }

    /// <summary>On a phone the navigation bar swaps the widget in the shared place; nothing else moves.</summary>
    [AvaloniaFact]
    public void The_navigation_bar_swaps_widgets_in_place()
    {
        var (window, _) = Open(390, 844);
        var view = ViewOf(window);
        Assert.Equal(LayoutMode.Phone, view.Mode);
        Assert.Equal(new[] { DeckPage.Key, DeckPage.Shape, DeckPage.Keyboard, DeckPage.Neck, DeckPage.Theory }, view.DeckPages);
        var progression = view.FindControl<Control>("ProgressionWidget")!;
        var before = progression.Bounds;
        Rect? place = null;
        foreach (var page in view.DeckPages)
        {
            view.ShowPage(page);
            Settle(window);
            var shown = new[] { "KeyWidget", "ShapeWidget", "KeyboardWidget", "NeckWidget", "TheoryWidget" }
                .Select(n => view.FindControl<Control>(n)!).Where(c => c.IsVisible).ToList();
            Assert.Single(shown);
            place ??= shown[0].Bounds;
            Assert.Equal(place, shown[0].Bounds);           // every page in the same place
            Assert.Equal(before, progression.Bounds);       // the progression does not move
        }
        window.Close();
    }

    /// <summary>The sound settings flyout fits a phone without scrolling, on both of its tabs.</summary>
    [AvaloniaFact]
    public void Sound_settings_fit_a_phone()
    {
        var vm = new MainViewModel(new ProgressionStore(null));
        var view = new SoundSettingsView();
        var window = new Window { DataContext = vm, Width = 344, Height = 520, Content = view };
        window.Show();
        Settle(window);
        AssertClean(window, "sound_playback");
        Assert.True(view.Bounds.Height <= 520, $"playback tab is {view.Bounds.Height:0} px tall");
        view.FindControl<RadioButton>("TabSounds")!.IsChecked = true;
        Settle(window);
        AssertClean(window, "sound_sounds");
        Assert.True(view.Bounds.Height <= 520, $"sounds tab is {view.Bounds.Height:0} px tall");
        window.Close();

        // the keyboard tab, with two keyboards plugged in and a chord being held
        var fake = new FakeMidiInput();
        var kb = new Tonnetz.App.Audio.MidiKeyboard(() => fake, null);
        vm = new MainViewModel(new ProgressionStore(null), null, kb);
        view = new SoundSettingsView();
        window = new Window { DataContext = vm, Width = 344, Height = 520, Content = view };
        window.Show();
        view.FindControl<RadioButton>("TabMidi")!.IsChecked = true;
        fake.Send(0x90, 48, 80, 0x90, 55, 80, 0x90, 64, 80, 0x90, 71, 80, 0x90, 74, 80);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Settle(window);
        AssertClean(window, "sound_midi");
        Assert.True(view.Bounds.Height <= 520, $"keyboard tab is {view.Bounds.Height:0} px tall");
        window.Close();
    }

    /// <summary>A song (words + sections on the bar tiles), then its words editor, at every size.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Sizes))]
    public void Song_and_its_editor_fit(int w, int h)
    {
        var (window, vm) = Open(w, h, v => v.ImportChart(SongTests.Song, out _));
        AssertClean(window, $"song_workspace_{w}x{h}");
        vm.OpenSongEditorCommand.Execute(null);
        Settle(window);
        AssertClean(window, $"song_editor_{w}x{h}");
        window.Close();
    }

    /// <summary>The play-along sheet (chords over the words, shapes beside them on wide screens), at every size.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Sizes))]
    public void Play_along_sheet_fits(int w, int h)
    {
        var (window, vm) = Open(w, h, v => { v.ImportChart(SongTests.Song, out _); v.DrumsOn = true; });
        vm.BuildPlayCards();
        vm.StageSheet = true;
        vm.IsPlaying = true;
        vm.StageOpen = true;
        Settle(window);
        var sheet = window.GetVisualDescendants().OfType<LyricSheet>().Single();
        foreach (var beat in new[] { 1.0, 18.5 })
        {
            sheet.Beat = beat;
            Settle(window);
            AssertClean(window, $"stage_sheet_{w}x{h}_b{beat:0.0}");
        }
        window.Close();
    }

    /// <summary>The play-along view at rest (NOW + NEXT fully shown) and in the middle of a change, at every size.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Sizes))]
    public void Play_along_fits(int w, int h)
    {
        foreach (var instrument in new[] { "guitar", "piano" })
        {
            var (window, vm) = Open(w, h, v =>
            {
                if (instrument == "piano") { v.IsPiano = true; v.DrumsOn = true; }   // the drum lane under the time line
            });
            vm.BuildPlayCards();
            vm.IsPlaying = true;
            vm.StageOpen = true;
            Settle(window);
            var lane = window.GetVisualDescendants().OfType<PlayLane>().Single();
            foreach (var beat in new[] { 0.5, 3.5 })
            {
                lane.Beat = beat;
                Settle(window);
                AssertClean(window, $"stage_{instrument}_{w}x{h}_b{beat:0.0}");
            }
            window.Close();
        }
    }
}
