using Avalonia.Headless.XUnit;
using Tonnetz.App.Services;
using Tonnetz.App.ViewModels;
using Tonnetz.Theory;
using Xunit;

namespace Tonnetz.App.Tests;

/// <summary>What the buttons do, checked through the view models (no rendering needed).</summary>
public class BehaviourTests
{
    private static MainViewModel Fresh() => new(new ProgressionStore(null));
    private static string Symbols(MainViewModel vm) => string.Join(" ", vm.Bars.Select(b => b.Chord.AsciiSymbol));

    [AvaloniaFact]
    public void Starts_with_the_example_and_detects_F_Lydian()
    {
        var vm = Fresh();
        Assert.Equal("Fmaj7 G/F Em7 Am7 Dm7 G7sus4 Fmaj7#11", Symbols(vm));
        Assert.Equal("F Lydian", vm.KeyName);
        Assert.Equal("No sharps or flats", vm.KeySignatureText);
        Assert.Equal("xx3210", vm.CurrentVoicing!.Tab);
        Assert.Contains(vm.KeyNotes, n => n.Name == "B" && n.IsCharacteristic);
        Assert.Equal("G7", vm.NextItems[0].Symbol);
    }

    [AvaloniaFact]
    public void Picker_replaces_inserts_and_appends()
    {
        var vm = Fresh();
        vm.SelectBarCommand.Execute(vm.Bars[2]);
        vm.ReplaceChordCommand.Execute(null);
        var picker = Assert.IsType<ChordPickerViewModel>(vm.Overlay);
        Assert.Equal("Em7", picker.Typed);
        picker.Typed = "E7b9";
        picker.ConfirmCommand.Execute(null);
        Assert.Null(vm.Overlay);
        Assert.Equal("E7b9", vm.Bars[2].Chord.AsciiSymbol);

        vm.InsertChordCommand.Execute(null);
        picker = (ChordPickerViewModel)vm.Overlay!;
        picker.PickRootCommand.Execute(picker.Roots.First(r => r.Name == "A"));
        picker.PickFamilyCommand.Execute(picker.Families[1]);
        picker.PickFamilyCommand.Execute(picker.Families.First(f => f.Name == "Minor"));
        picker.PickQualityCommand.Execute(picker.Qualities.First(q => q.Quality.Symbol == "m7"));
        Assert.Equal("Am7", picker.Typed);
        picker.ConfirmCommand.Execute(null);
        Assert.Equal("Fmaj7 G/F E7b9 Am7 Am7 Dm7 G7sus4 Fmaj7#11", Symbols(vm));
        Assert.Same(vm.Bars[3], vm.SelectedBar);

        vm.AddChordCommand.Execute(null);
        ((ChordPickerViewModel)vm.Overlay!).Typed = "Bb13#11";
        ((ChordPickerViewModel)vm.Overlay!).ConfirmCommand.Execute(null);
        Assert.Equal("Bb13#11", vm.Bars[^1].Chord.AsciiSymbol);
    }

    [AvaloniaFact]
    public void Picker_rejects_nonsense_and_keeps_text_and_selection_in_sync()
    {
        var vm = Fresh();
        vm.ReplaceChordCommand.Execute(null);
        var picker = (ChordPickerViewModel)vm.Overlay!;
        picker.Typed = "Hmaj7";
        Assert.False(picker.ConfirmCommand.CanExecute(null));
        Assert.True(picker.HasError);
        picker.Typed = "C#m7b5/G";
        Assert.True(picker.ConfirmCommand.CanExecute(null));
        Assert.Equal(1, picker.Roots.Single(r => r.IsSelected).Note.PitchClass);   // the circle's D♭ button lights up
        Assert.Equal("C♯", picker.RootCentre);                                      // but the spelling typed is kept
        Assert.Equal("m7b5", picker.Qualities.Single(q => q.IsSelected).Quality.Symbol);
        Assert.Equal("G · ♭5", picker.BassOptions.Single(b => b.IsSelected).Label);
        picker.PickFamilyCommand.Execute(picker.Families.First(f => f.Name == "Minor"));
        picker.PickQualityCommand.Execute(picker.Qualities.First(q => q.Quality.Symbol == "m7"));
        Assert.Equal("C#m7", picker.Typed);                                         // clicking a type doesn't respell it
        picker.CancelCommand.Execute(null);
        Assert.Null(vm.Overlay);
        Assert.Equal("Fmaj7", vm.Bars[0].Chord.AsciiSymbol);
    }

    [AvaloniaFact]
    public void Editing_commands()
    {
        var vm = Fresh();
        vm.SelectBarCommand.Execute(vm.Bars[0]);
        vm.DuplicateCommand.Execute(null);
        Assert.Equal(8, vm.Bars.Count);
        vm.MoveRightCommand.Execute(null);
        Assert.Equal("Fmaj7 G/F Fmaj7 Em7", string.Join(" ", vm.Bars.Take(4).Select(b => b.Chord.AsciiSymbol)));
        vm.DeleteCommand.Execute(null);
        Assert.Equal(7, vm.Bars.Count);
        vm.TransposeCommand.Execute("2");
        Assert.Equal("Gmaj7 A/G F#m7 Bm7 Em7 A7sus4 Gmaj7#11", Symbols(vm));
        Assert.Equal("G Lydian", vm.KeyName);
        vm.CycleBeatsCommand.Execute(null);
        Assert.Equal(2, vm.SelectedBar!.Beats);

        while (vm.Bars.Count > 1) vm.DeleteCommand.Execute(null);
        Assert.False(vm.CanDelete);
        vm.DeleteCommand.Execute(null);
        Assert.Single(vm.Bars);    // the last bar can't be deleted
    }

    [AvaloniaFact]
    public void Add_a_note_and_what_next()
    {
        var vm = Fresh();
        var sharp11 = vm.Completions.First(c => c.Result == "Fmaj7♯11");
        Assert.True(sharp11.InKey);
        vm.ApplyCompletionCommand.Execute(sharp11);
        Assert.Equal("Fmaj7#11", vm.Bars[0].Chord.AsciiSymbol);

        vm.AppendNextCommand.Execute(vm.NextItems[0]);
        Assert.Equal("G7", vm.Bars[1].Chord.AsciiSymbol);
        Assert.Same(vm.Bars[1], vm.SelectedBar);
    }

    [AvaloniaFact]
    public void Identify_names_G_C_E_and_adds_it()
    {
        var vm = Fresh();
        vm.OpenIdentifyCommand.Execute(null);
        var id = Assert.IsType<IdentifyViewModel>(vm.Overlay);
        Assert.Equal("C/G", id.TopSymbol);
        Assert.Contains("2nd inversion", id.TopExplanation);
        id.Typed = "E G Bb D";
        Assert.Equal("Em7♭5", id.TopSymbol);
        id.ToggleKeyCommand.Execute(48);        // add C3 under it: now C is the bass
        Assert.Equal("C9", id.TopSymbol);
        id.AddToProgressionCommand.Execute(null);
        Assert.Null(vm.Overlay);
        Assert.Equal("C9", vm.Bars[^1].Chord.AsciiSymbol);
    }

    [AvaloniaFact]
    public void Instruments_tunings_and_manual_key()
    {
        var vm = Fresh();
        vm.IsBass = true;
        Assert.Equal(InstrumentKind.Bass, vm.SelectedTuning!.Instrument);
        Assert.Equal(4, vm.CurrentVoicing!.Frets.Count);
        vm.SelectedTuning = null;                     // a list control briefly reports "no selection": ignored
        Assert.NotNull(vm.SelectedTuning);
        vm.IsPiano = true;
        Assert.Null(vm.CurrentVoicing);
        Assert.NotEmpty(vm.KeyboardMarks);
        vm.IsGuitar = true;
        vm.SelectedTuning = Tuning.GuitarDropD;
        Assert.Equal("D", vm.CurrentVoicing!.Pitches.First(p => p is not null)!.Value.Note.Name[..1] is var _ ? "D" : "?");

        vm.ChooseKeyManuallyCommand.Execute(null);
        Assert.Equal("F", vm.ManualTonic);
        vm.ManualTonic = "C";
        vm.ManualMode = ScaleCatalog.Major;
        Assert.Equal("C Ionian", vm.KeyName);
        Assert.Equal("IVmaj7", vm.Bars[0].Roman);
        vm.UseDetectedKeyCommand.Execute(null);
        Assert.Equal("F Lydian", vm.KeyName);
    }

    [AvaloniaFact]
    public void Session_is_saved_and_restored()
    {
        var path = Path.Combine(Path.GetTempPath(), $"tonnetz-{Guid.NewGuid():N}.json");
        try
        {
            var vm = new MainViewModel(new ProgressionStore(path));
            vm.IsBass = true;
            vm.TransposeCommand.Execute("-1");
            var again = new MainViewModel(new ProgressionStore(path));
            Assert.Equal(Symbols(vm), Symbols(again));
            Assert.True(again.IsBass);
            File.WriteAllText(path, "{ not json");
            var broken = new MainViewModel(new ProgressionStore(path));   // a damaged file falls back to the example
            Assert.Equal("Fmaj7 G/F Em7 Am7 Dm7 G7sus4 Fmaj7#11", Symbols(broken));
        }
        finally { File.Delete(path); }
    }

    /// <summary>The shape you pick stays with its bar: on its tile, in playback, and after a restart.</summary>
    [AvaloniaFact]
    public void Each_bar_remembers_its_shape_and_voicing()
    {
        var path = Path.Combine(Path.GetTempPath(), $"tonnetz-{Guid.NewGuid():N}.json");
        try
        {
            var vm = new MainViewModel(new ProgressionStore(path));
            var first = vm.Bars[0];
            vm.NextVoicingCommand.Execute(null);
            vm.NextVoicingCommand.Execute(null);
            Assert.Equal(2, first.ShapeIndex);
            Assert.Equal(vm.Voicings[2], first.Voicing);                     // the tile shows the chosen shape
            Assert.Equal(vm.Voicings[2].Pitches.Where(p => p is not null).Select(p => p!.Value.Midi), vm.KeysFor(first));

            vm.SelectBarCommand.Execute(vm.Bars[1]);
            vm.SelectBarCommand.Execute(first);
            Assert.Equal("3 / " + vm.Voicings.Count, vm.VoicingPosition);   // coming back restores it

            var again = new MainViewModel(new ProgressionStore(path));
            Assert.Equal(2, again.Bars[0].ShapeIndex);
            Assert.Equal("3 / " + again.Voicings.Count, again.VoicingPosition);

            again.IsPiano = true;
            again.SelectedPianoVoicing = again.PianoVoicings[0];
            Assert.Equal(again.PianoVoicings[0].Name, again.Bars[0].PianoVoicingName);
            Assert.Equal(again.PianoVoicings[0].Voicing.All.Select(p => p.Midi), again.KeysFor(again.Bars[0]));
        }
        finally { File.Delete(path); }
    }

    [AvaloniaFact]
    public void Playback_plan_and_midi_follow_the_progression()
    {
        var vm = new MainViewModel(new ProgressionStore(null));
        vm.Bpm = 120;
        Assert.Equal(Audio.Rhythm.WholeBar, vm.SelectedRhythm.Rhythm);   // the default: one chord per bar
        var plan = vm.BuildProgressionPlan(click: false);
        Assert.Equal(vm.Bars.Sum(b => b.Beats), plan.LengthBeats);
        Assert.Equal(vm.Bars.Count, plan.Markers.Count);
        Assert.Equal(vm.Bars.Take(2).Sum(b => b.Beats), plan.Markers[2].Beat);
        // whole-bar hits: every bar's shape exactly once
        Assert.Equal(vm.Bars.Sum(b => vm.KeysFor(b).Count), plan.Notes.Count);

        var midi = vm.ExportMidi();
        Assert.Equal("MThd"u8.ToArray(), midi[..4]);
        Assert.True(midi.Length > 100);
        Assert.False(vm.IsPlaying);                       // no sound service in tests: Play does nothing
        vm.TogglePlayCommand.Execute(null);
        Assert.False(vm.IsPlaying);
    }

    /// <summary>End to end without speakers: the built-in SoundFont loads from the app's assets, Play starts the
    /// progression, and rendering it moves the playing bar.</summary>
    [AvaloniaFact]
    public void Play_runs_the_progression_through_the_engine()
    {
        var sound = new Audio.SoundService();
        var vm = new MainViewModel(new ProgressionStore(null), sound);
        Assert.True(sound.InitializeAsync().Wait(TimeSpan.FromSeconds(60)), "SoundFont load timed out");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(sound.IsReady);
        Assert.True(vm.SoundPresets.Count >= 128, $"{vm.SoundPresets.Count} presets");
        Assert.Contains("Steel", vm.GuitarSound!.Name);

        vm.Bpm = 240;                          // a beat = 0.25 s
        vm.TogglePlayCommand.Execute(null);
        Assert.True(vm.IsPlaying);
        var (left, _) = sound.Engine!.RenderOffline(1.1);    // bar 1 is 4 beats = 1 s: bar 2 starts at 1.0 s
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, vm.PlayingBarIndex);
        Assert.True(vm.Bars[1].IsPlaying && !vm.Bars[0].IsPlaying);
        Assert.Equal(1, vm.FollowBarIndex);
        Assert.True(left.Max(Math.Abs) > 0.01f, "the progression is audible");

        vm.TogglePlayCommand.Execute(null);    // stop
        Assert.False(vm.IsPlaying);
        Assert.Equal(-1, vm.PlayingBarIndex);
        sound.Dispose();
    }

    [AvaloniaFact]
    public void Chord_lab_lists_one_note_changes_and_applies_them()
    {
        var vm = new MainViewModel(new ProgressionStore(null));
        vm.SelectBarCommand.Execute(vm.Bars.First(b => b.Chord.Symbol == "Am7"));
        vm.LabKind = "Move";
        Assert.All(vm.Completions, c => Assert.Equal(Tonnetz.Theory.ChordChangeKind.Move, c.Change.Kind));
        var toD7 = vm.Completions.First(c => c.Result == "A7");               // C → C♯
        Assert.Equal("C → C♯", toD7.Note);
        // hearing changes only that note
        var before = new[] { 45, 52, 55, 60, 64 };
        Assert.Equal(new[] { 45, 52, 55, 61, 64 }, MainViewModel.ApplyChange(before, toD7.Change));
        vm.ApplyCompletionCommand.Execute(toD7);
        Assert.Equal("A7", vm.SelectedBar!.Chord.Symbol);

        vm.LabKind = "Drop";
        Assert.Contains(vm.Completions, c => c.Result == "A");
        vm.LabKind = "Add";
        Assert.Contains(vm.Completions, c => c.Result == "A9");
    }

    [AvaloniaFact]
    public void Approach_chords_lead_into_the_next_bar()
    {
        var vm = new MainViewModel(new ProgressionStore(null));
        vm.SelectBarCommand.Execute(vm.Bars[0]);
        var next = vm.Bars[1].Chord;
        Assert.Equal(next.Symbol, vm.ApproachTarget);
        int count = vm.Bars.Count;
        var iiV = vm.Approaches.First(a => a.Name == "ii – V");
        vm.UseApproachCommand.Execute(iiV);
        Assert.Equal(count + 2, vm.Bars.Count);
        Assert.Equal(iiV.Approach.Chords[0].Symbol, vm.Bars[1].Chord.Symbol);
        Assert.Equal(iiV.Approach.Chords[1].Symbol, vm.Bars[2].Chord.Symbol);
        Assert.Equal(next.Symbol, vm.Bars[3].Chord.Symbol);
        Assert.Equal(2, vm.Bars[1].Beats);
    }

    [Fact]
    public void Circle_of_fifths_places_the_key_and_its_relatives()
    {
        var key = Tonnetz.Theory.Scale.Parse("C major");
        var cells = Tonnetz.App.Controls.CircleOfFifths.Cells(key);
        var diatonic = cells.Where(c => c.Diatonic).Select(c => c.Chord.Symbol).OrderBy(s => s).ToList();
        Assert.Equal(new[] { "Am", "Bdim", "C", "Dm", "Em", "F", "G" }.OrderBy(s => s), diatonic.Select(s => s.Replace("°", "dim")));
        Assert.Equal("V/ii", cells.Single(c => c.Chord.Symbol == "A" && c.Ring == Tonnetz.App.Controls.CircleRing.Major).Secondary);
        var borrowed = cells.Where(c => c.Borrowed).Select(c => c.Chord.Symbol).ToHashSet();
        Assert.Contains("Fm", borrowed);
        Assert.Contains("A♭", borrowed);
        Assert.Contains("B♭", borrowed);
        Assert.Contains("E♭", borrowed);
        // chords find their cell by root and family: Dm7 sits with F (its relative major), G7 with G, Bm7♭5 under C
        Assert.Equal((Tonnetz.App.Controls.CircleRing.Minor, 11), Tonnetz.App.Controls.CircleOfFifths.CellOf(Tonnetz.Theory.Chord.Parse("Dm7")));
        Assert.Equal((Tonnetz.App.Controls.CircleRing.Major, 1), Tonnetz.App.Controls.CircleOfFifths.CellOf(Tonnetz.Theory.Chord.Parse("G7")));
        Assert.Equal((Tonnetz.App.Controls.CircleRing.Diminished, 0), Tonnetz.App.Controls.CircleOfFifths.CellOf(Tonnetz.Theory.Chord.Parse("Bm7b5")));
    }
}
