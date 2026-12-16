using Avalonia.Headless.XUnit;
using Tonnetz.App.Audio;
using Tonnetz.App.Controls;
using Tonnetz.App.Services;
using Tonnetz.App.ViewModels;
using Xunit;

namespace Tonnetz.App.Tests;

/// <summary>Songs in the app: words and sections are kept, imported, drawn on the sheet, and the drums follow the sections.</summary>
public class SongTests
{
    internal const string Song = """
        {title: Autumn sketch}
        {tempo: 84}
        {c: Verse}
        [Fmaj7]Walking down the [G/F]river
        where the [Em7]morning light be[Am7]gins
        {c: Chorus}
        [Dm7]Oh, the leaves are [G7sus4]falling
        and I still know your [Fmaj7]name
        """;

    [AvaloniaFact]
    public void A_pasted_song_brings_its_words_sections_and_tempo_and_is_kept()
    {
        string dir = Path.Combine(Path.GetTempPath(), "tootnote-song-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "session.json");
            var vm = new MainViewModel(new ProgressionStore(path));
            Assert.False(vm.HasLyrics);
            Assert.True(vm.ImportChart(Song, out var note));
            Assert.Null(note);
            Assert.Equal(7, vm.Bars.Count);
            Assert.Equal(84, vm.Bpm);
            Assert.True(vm.HasLyrics);
            Assert.Equal("Verse", vm.Bars[0].Section);
            Assert.Equal("Chorus", vm.Bars[4].Section);
            Assert.Equal("Walking down the ", vm.Bars[0].Lyric);
            Assert.Equal("Walking down the", vm.Bars[0].LyricPreview);
            Assert.True(vm.Bars[0].HasSection && !vm.Bars[0].ShowFunction);

            vm.SaveToLibrary("Autumn");
            Assert.DoesNotContain("•", vm.ProgressionTitle);
            vm.Bars[1].Lyric = "river, oh river";               // editing the words is a change to save
            vm.SongChanged();
            Assert.Contains("•", vm.ProgressionTitle);

            var again = new MainViewModel(new ProgressionStore(path));
            Assert.Equal("river, oh river", again.Bars[1].Lyric);
            Assert.Equal("Chorus", again.Bars[4].Section);
            Assert.True(again.OpenFromLibrary("Autumn"));
            Assert.Equal("river\nwhere the ", again.Bars[1].Lyric);  // the saved version
            Assert.Contains("[Fmaj7]Walking down the [G/F]river", again.SongTextNow());
        }
        finally { Directory.Delete(dir, true); }
    }

    [AvaloniaFact]
    public void A_bare_chord_chart_still_imports_as_chords()
    {
        var vm = new MainViewModel(new ProgressionStore(null));
        Assert.True(vm.ImportChart("| Dm7 G7 | Cmaj7 |", out _));
        Assert.Equal(new[] { "Dm7", "G7", "Cmaj7" }, vm.Bars.Select(b => b.Symbol));
        Assert.False(vm.HasLyrics);
    }

    [AvaloniaFact]
    public void The_editor_edits_the_bars_and_closing_it_keeps_the_words()
    {
        var vm = new MainViewModel(new ProgressionStore(null));
        vm.OpenSongEditorCommand.Execute(null);
        var editor = Assert.IsType<SongEditorViewModel>(vm.Overlay);
        Assert.Equal(vm.Bars.Count, editor.Rows.Count);
        editor.Rows[0].Bar.Lyric = "Hello";
        editor.Rows[0].Bar.Section = "Intro";
        vm.CloseOverlayCommand.Execute(null);
        Assert.True(vm.HasLyrics);
        Assert.Contains("{c: Intro}", vm.SongTextNow());
        editor = new SongEditorViewModel(vm);
        editor.PasteText(Song);
        Assert.Equal(7, editor.Rows.Count);
        Assert.Contains("7", editor.Status);
    }

    [Fact]
    public void The_drums_fill_into_each_section_and_crash_on_it()
    {
        var beats = Enumerable.Repeat(4.0, 8).ToList();
        var notes = Drums.Bars(beats, new DrumSettings(FillAtEnd: false), new HashSet<int> { 4 });
        var fillBars = notes.Where(n => n.Key == GmDrum.FloorTom).Select(n => (int)(n.Beat / 4)).Distinct();
        Assert.Equal(new[] { 3 }, fillBars);                                   // the bar before the chorus
        Assert.Equal(new[] { 0.0, 16.0 }, notes.Where(n => n.Key == GmDrum.Crash).Select(n => n.Beat));
        var off = Drums.Bars(beats, new DrumSettings(FillAtEnd: false, FillBeforeSections: false), new HashSet<int> { 4 });
        Assert.DoesNotContain(off, n => n.Key == GmDrum.FloorTom);
    }

    private static List<SheetBar> SheetOf(string song)
    {
        var r = SongText.Read(song);
        double at = 0;
        return r.Bars.Select((b, i) =>
        {
            var s = new SheetBar(i, at, b.Beats, b.Symbol, Avalonia.Media.Colors.White, b.Lyric ?? "", b.NewLine, b.Section);
            at += b.Beats;
            return s;
        }).ToList();
    }

    [AvaloniaFact]
    public void The_sheet_puts_each_chord_over_its_word_and_wraps_long_lines()
    {
        var sheet = new LyricSheet { Bars = SheetOf(Song) };
        var rows = sheet.RowsText(1200);
        Assert.Equal(new[]
        {
            "<VERSE>",
            "[Fmaj7]Walking down the [G/F]river",
            "where the [Em7]morning light be[Am7]gins",
            "<CHORUS>",
            "[Dm7]Oh, the leaves are [G7sus4]falling",
            "and I still know your [Fmaj7]name",
        }, rows);
        var narrow = sheet.RowsText(160);
        Assert.True(narrow.Count > rows.Count, "long lines wrap when the sheet is narrow");
        Assert.Equal(string.Concat(rows.Where(r => !r.StartsWith('<'))).Replace(" ", ""),
                     string.Concat(narrow.Where(r => !r.StartsWith('<'))).Replace(" ", ""));   // nothing lost or reordered
    }

    [AvaloniaFact]
    public void Chords_on_the_sheet_never_touch_even_over_short_words()
    {
        // one short word per bar under long chords: the chords would overlap if they followed the words
        var sheet = new LyricSheet { Bars = SheetOf("[Cmaj7]I [Am7b5]a [D7sus4]o [G13]u [Fmaj7#11]y") };
        foreach (double width in new[] { 1600.0, 700, 360 })
            foreach (var row in sheet.ChordSpans(width))
                for (int i = 1; i < row.Count; i++)
                    Assert.True(row[i].Left >= row[i - 1].Right + 4, $"at {width}px chord {i} starts {row[i].Left - row[i - 1].Right:0.0}px after the one before");
    }

    [Theory]
    [InlineData("love", "love ")]
    [InlineData("love ", "love ")]
    [InlineData("beau-", "beau-")]
    [InlineData("", "")]
    [InlineData("  ", "  ")]
    [InlineData("first line\nsecond", "first line\nsecond ")]
    public void Words_typed_into_a_bar_end_with_a_space(string typed, string kept) =>
        Assert.Equal(kept, SongText.EndBarWords(typed));

    [Fact]
    public void The_sheet_knows_which_bar_is_playing()
    {
        var bars = SheetOf(Song);
        Assert.Equal(0, LyricSheet.BarAt(bars, -2));
        Assert.Equal(0, LyricSheet.BarAt(bars, 3.9));
        Assert.Equal(1, LyricSheet.BarAt(bars, 4));
        Assert.Equal(6, LyricSheet.BarAt(bars, 99));
    }
}
