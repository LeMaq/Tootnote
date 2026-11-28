using Avalonia.Headless.XUnit;
using Tonnetz.App.Services;
using Tonnetz.App.ViewModels;
using Tonnetz.Theory;
using Xunit;

namespace Tonnetz.App.Tests;

public class LibraryTests
{
    private static string Symbols(MainViewModel vm) => string.Join(" ", vm.Bars.Select(b => $"{b.Chord.AsciiSymbol}:{b.Beats}"));

    [AvaloniaFact]
    public void Save_open_new_and_delete_keep_each_progression_with_its_key_and_tempo()
    {
        var dir = Directory.CreateTempSubdirectory("tonnetz-lib");
        try
        {
            var store = new ProgressionStore(Path.Combine(dir.FullName, "session.json"));
            var vm = new MainViewModel(store);
            string first = Symbols(vm);
            vm.Bpm = 120;
            vm.SaveToLibrary("Autumn: sketch / v2");       // characters that can't be in a file name
            Assert.Equal("AUTUMN: SKETCH / V2", vm.ProgressionTitle);
            Assert.Single(Directory.GetFiles(Path.Combine(dir.FullName, "progressions")));

            vm.NewProgression();
            Assert.Equal("C:4", Symbols(vm));
            Assert.Null(vm.CurrentName);
            Assert.Equal("PROGRESSION", vm.ProgressionTitle);
            Assert.True(vm.ImportChart("| Dm7 G7 | Cmaj7:8 |", out _));
            vm.Bpm = 70;
            vm.SaveToLibrary("Two-five");

            Assert.True(vm.OpenFromLibrary("Autumn: sketch / v2"));
            Assert.Equal(first, Symbols(vm));
            Assert.Equal(120, vm.Bpm);
            vm.TransposeCommand.Execute("1");
            Assert.EndsWith("•", vm.ProgressionTitle);          // changed since saving

            // a new view model on the same folder: the open name and both progressions come back
            var again = new MainViewModel(store);
            Assert.Equal("Autumn: sketch / v2", again.CurrentName);
            Assert.Equal(2, again.Library.All().Count);
            Assert.True(again.OpenFromLibrary("Two-five"));
            Assert.Equal("Dm7:2 G7:2 Cmaj7:8", Symbols(again));
            Assert.Equal(70, again.Bpm);

            again.DeleteFromLibrary("Two-five");
            Assert.Null(again.CurrentName);
            Assert.Single(again.Library.All());
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void A_damaged_file_is_skipped()
    {
        var dir = Directory.CreateTempSubdirectory("tonnetz-lib");
        try
        {
            var lib = new ProgressionLibrary(dir.FullName);
            lib.Save(new ProgressionFile { Name = "Good", Bars = { new BarData { Symbol = "C" } } });
            File.WriteAllText(Path.Combine(dir.FullName, "broken.json"), "{ not json");
            Assert.Equal(new[] { "Good" }, lib.All().Select(f => f.Name));
            Assert.Equal("con_ prn", ProgressionLibrary.FileStem("con/ prn"));
            Assert.Equal("___", ProgressionLibrary.FileStem("../"));
            Assert.Equal("progression", ProgressionLibrary.FileStem("  "));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void Chord_charts_round_trip()
    {
        var bars = new (Chord, double)[]
        {
            (Chord.Parse("Fmaj7"), 4), (Chord.Parse("G/F"), 4), (Chord.Parse("Dm7"), 2), (Chord.Parse("G7"), 2),
            (Chord.Parse("C7b9#11"), 8), (Chord.Parse("Am"), 1), (Chord.Parse("G"), 1), (Chord.Parse("F"), 1), (Chord.Parse("E"), 1), (Chord.Parse("Bbm6"), 3),
        };
        string text = ChordChart.Write("Sketch", "F Lydian", 96, bars);
        Assert.StartsWith("Sketch\nKey: F Lydian · 96 BPM\n| Fmaj7 | G/F | Dm7 G7 |", text.Replace("\r", ""));
        var back = ChordChart.Read(text);
        Assert.Equal("Sketch", back.Title);
        Assert.Empty(back.Unknown);
        Assert.Equal(bars.Select(b => $"{b.Item1.AsciiSymbol}:{b.Item2}"), back.Bars.Select(b => $"{b.Chord.AsciiSymbol}:{b.Beats}"));
    }

    [Fact]
    public void Plain_lists_and_messy_text_are_read()
    {
        var r = ChordChart.Read("my song\nC Am F G\n");
        Assert.Equal("my song", r.Title);
        Assert.Equal(new[] { "C", "Am", "F", "G" }, r.Bars.Select(b => b.Chord.AsciiSymbol));
        Assert.All(r.Bars, b => Assert.Equal(4, b.Beats));
        var bad = ChordChart.Read("| C | Hmaj | F |");
        Assert.Equal(new[] { "Hmaj" }, bad.Unknown);
        Assert.Equal(2, bad.Bars.Count);
    }

    [AvaloniaFact]
    public void Paste_replaces_the_progression_or_says_what_is_wrong()
    {
        var vm = new MainViewModel(new ProgressionStore(null));
        var lib = new LibraryViewModel(vm);
        vm.Overlay = lib;
        lib.PasteText("hello there");
        Assert.NotEmpty(lib.Status);
        Assert.Same(lib, vm.Overlay);                    // nothing changed, dialog stays
        lib.PasteText("| Em7 | A7 | Dmaj7 |");
        Assert.Null(vm.Overlay);
        Assert.Equal("Em7 A7 Dmaj7", string.Join(" ", vm.Bars.Select(b => b.Chord.AsciiSymbol)));
        Assert.Contains("Dmaj7", vm.ChartText());
    }
}
