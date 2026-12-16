using Tonnetz.App.Services;
using Xunit;

namespace Tonnetz.App.Tests;

/// <summary>Songs as text: ChordPro and "chords over lyrics", read and written back.</summary>
public class SongTextTests
{
    private static string Bars(SongText.Result r) =>
        string.Join(" | ", r.Bars.Select(b => $"{(b.Section is null ? "" : $"<{b.Section}>")}{(b.NewLine ? "^" : "")}{b.Symbol}:{(b.Lyric ?? "").Replace("\n", "\\n")}"));

    [Fact]
    public void ChordPro_puts_the_words_with_the_chord_they_are_sung_on()
    {
        var r = SongText.Read("""
            {title: Autumn sketch}
            {tempo: 92}
            {c: Verse}
            [Fmaj7]Walking down the [G/F]river
            where the [Em7]morning light be[Am7]gins

            {start_of_chorus}
            [Dm7]Oh, the leaves are [G7sus4]falling
            """);
        Assert.Equal("Autumn sketch", r.Title);
        Assert.Equal(92, r.Bpm);
        Assert.Equal("<Verse>^Fmaj7:Walking down the  | G/F:river\\nwhere the  | Em7:morning light be | Am7:gins | <Chorus>^Dm7:Oh, the leaves are  | G7sus4:falling", Bars(r));
        Assert.Empty(r.Unknown);
    }

    [Fact]
    public void Chords_over_lyrics_split_the_words_at_the_chord_columns()
    {
        var r = SongText.Read(
            "[Verse 1]\n" +
            "C              G\n" +
            "Hello darkness my old friend\n" +
            "          Am           F\n" +
            "I've come to talk with you again\n");
        // "I've come " is sung before the Am: it starts the new line at the end of the G bar
        Assert.Equal("<Verse 1>^C:Hello darkness  | G:my old friend\\nI've come  | Am:to talk with  | F:you again", Bars(r));
    }

    [Fact]
    public void Words_split_mid_word_join_again_and_a_line_without_chords_continues_the_bar()
    {
        var r = SongText.Read("""
            [Am]Beau[F]tiful
            and still the same
            [C]end
            """);
        Assert.Equal("^Am:Beau | F:tiful\\nand still the same | ^C:end", Bars(r));
    }

    [Fact]
    public void A_line_of_chords_alone_is_an_intro_and_bar_marks_are_ignored()
    {
        var r = SongText.Read("""
            Intro:
            | Am  F | C  G (x2)

            Chorus
            Am        F
            Let it be
            """);
        Assert.Equal("<Intro>^Am: | F: | C: | G: | <Chorus>^Am:Let it be | F:", Bars(r));
    }

    [Fact]
    public void Writing_and_reading_back_keeps_everything()
    {
        var bars = new List<BarData>
        {
            new() { Symbol = "Fmaj7", Beats = 4, Section = "Verse", NewLine = true, Lyric = "Walking down the " },
            new() { Symbol = "G/F", Beats = 2, Lyric = "river\nwhere the " },
            new() { Symbol = "Em7", Beats = 2, Lyric = "morning" },
            new() { Symbol = "Dm7", Beats = 4, Section = "Chorus", NewLine = true },
            new() { Symbol = "G7sus4", Beats = 8, NewLine = true, Lyric = "hey" },
        };
        string text = SongText.Write("Autumn", 90, bars);
        Assert.Contains("{c: Verse}", text);
        Assert.Contains("[Fmaj7]Walking down the [G/F]river", text);
        Assert.Contains("where the [Em7]morning", text);
        var back = SongText.Read(text);
        Assert.Equal("Autumn", back.Title);
        Assert.Equal(90, back.Bpm);
        Assert.Equal(bars.Select(b => (b.Symbol, b.Beats, b.Section, b.NewLine, b.Lyric)),
                     back.Bars.Select(b => (b.Symbol, b.Beats, b.Section, b.NewLine, b.Lyric)));
    }

    [Theory]
    [InlineData("[C]Let it [G]be", true)]
    [InlineData("{title: x}\n| C | G |", true)]
    [InlineData("C        G\nLet it be", true)]
    [InlineData("| Dm7 G7 | Cmaj7 |", false)]
    [InlineData("Dm7 G7 Cmaj7", false)]
    [InlineData("just some words", false)]
    public void Songs_are_told_from_bare_chord_charts(string text, bool song) => Assert.Equal(song, SongText.LooksLikeSong(text));

    [Theory]
    [InlineData("[Chorus]", "Chorus")]
    [InlineData("Verse 2:", "Verse 2")]
    [InlineData("Pre-Chorus", "Pre-Chorus")]
    [InlineData("[Am]", null)]
    [InlineData("Am F C G", null)]
    [InlineData("Let it be", null)]
    public void Section_headings(string line, string? name) => Assert.Equal(name, SongText.SectionHeading(line));
}
