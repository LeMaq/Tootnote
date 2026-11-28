using Avalonia.Headless.XUnit;
using Tonnetz.App.Services;
using Tonnetz.App.ViewModels;
using Tonnetz.Theory;
using Xunit;

namespace Tonnetz.App.Tests;

public class TuningEditorTests
{
    [AvaloniaFact]
    public void A_custom_tuning_and_capo_change_the_shapes_and_are_saved()
    {
        var dir = Directory.CreateTempSubdirectory("tonnetz-tun");
        try
        {
            var store = new ProgressionStore(Path.Combine(dir.FullName, "session.json"));
            var vm = new MainViewModel(store);
            vm.Bars[0].Chord = Chord.Parse("D");
            vm.SelectBarCommand.Execute(vm.Bars[0]);

            // open D: tune the low E down to D, and both E strings… just the low one here: "Drop D (mine)"
            vm.OpenTuningEditorCommand.Execute(null);
            var ed = (TuningEditorViewModel)vm.Overlay!;
            ed.Strings[0].DownCommand.Execute(null);
            ed.Strings[0].DownCommand.Execute(null);
            Assert.Equal("D A D G B E", ed.Notation);
            Assert.Equal("D2", ed.Strings[0].Name);
            Assert.Equal("73.42 Hz", ed.Strings[0].Hz);
            ed.Name = "Drop D";                                  // a preset's name: kept apart
            ed.CapoUpCommand.Execute(null);
            ed.CapoUpCommand.Execute(null);
            ed.UseCommand.Execute(null);
            Assert.Null(vm.Overlay);
            Assert.Equal("Drop D (mine)", vm.SelectedTuning!.Name);
            Assert.Contains(vm.SelectedTuning, vm.Tunings);
            Assert.True(vm.IsCustomTuning);
            Assert.Equal(2, vm.Capo);
            Assert.Equal("Capo 2", vm.CapoText);
            Assert.StartsWith("Capo 2 · ", vm.VoicingDescription);
            // every shape is now relative to the capo: fret 0 = the capo, so the sounding notes are 2 semitones up
            Assert.Equal(40, vm.Fretboard.Strings[0].Midi);      // D2 + 2 = E2
            Assert.All(vm.Voicings, v => Assert.All(v.Pitches.Where(p => p is not null), p => Assert.Contains(p!.Value.Midi % 12, new[] { 2, 6, 9 })));

            var again = new MainViewModel(store);
            Assert.Equal("Drop D (mine)", again.SelectedTuning!.Name);
            Assert.Equal(2, again.Capo);

            // a bass gets its own list; adding strings stops at 8, removing at 3
            again.IsBass = true;
            Assert.DoesNotContain(again.Tunings, t => t.Name == "Drop D (mine)");
            again.OpenTuningEditorCommand.Execute(null);
            var bass = (TuningEditorViewModel)again.Overlay!;
            for (int i = 0; i < 6; i++) bass.AddLowCommand.Execute(null);
            Assert.Equal(8, bass.Strings.Count);
            Assert.False(bass.CanAdd);
            while (bass.Strings.Count > 1) { int n = bass.Strings.Count; bass.Strings[0].RemoveCommand.Execute(null); if (bass.Strings.Count == n) break; }
            Assert.Equal(3, bass.Strings.Count);
            Assert.Equal(new[] { 3, 2, 1 }, bass.Strings.Select(s => s.Number));
        }
        finally { dir.Delete(true); }
    }
}
