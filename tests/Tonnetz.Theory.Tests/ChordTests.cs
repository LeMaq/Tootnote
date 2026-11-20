using Tonnetz.Theory;
using Xunit;

namespace Tonnetz.Theory.Tests;

public class ChordTests
{
    public static IEnumerable<object[]> AllQualities => ChordCatalog.All.Select(q => new object[] { q.Symbol });

    private static string Notes(Chord c) => string.Join(" ", c.Notes.Select(n => n.Name));

    [Theory]
    [InlineData("Cmaj7", "C E G B")]
    [InlineData("CΔ7", "C E G B")]
    [InlineData("CM7", "C E G B")]
    [InlineData("C-7", "C E♭ G B♭")]
    [InlineData("Cmin7", "C E♭ G B♭")]
    [InlineData("Cø", "C E♭ G♭ B♭")]
    [InlineData("Cm7b5", "C E♭ G♭ B♭")]
    [InlineData("C°7", "C E♭ G♭ B𝄫")]
    [InlineData("C+", "C E G♯")]
    [InlineData("C+7", "C E G♯ B♭")]
    [InlineData("C7(b9,#11)", "C E G B♭ D♭ F♯")]
    [InlineData("C7b9#11b13", "C E G B♭ D♭ F♯ A♭")]
    [InlineData("C6/9", "C E G A D")]
    [InlineData("C13sus", "C F G B♭ D A")]
    [InlineData("Gm(maj7)", "G B♭ D F♯")]
    [InlineData("GmM7", "G B♭ D F♯")]
    [InlineData("Ebmaj7#11", "E♭ G B♭ D A")]
    [InlineData("F#7alt", "F♯ A♯ E G A B♯ D")]
    [InlineData("Bbm11", "B♭ D♭ F A♭ C E♭")]
    [InlineData("Cm11omit9", "C E♭ G B♭ F")]
    [InlineData("Csus", "C F G")]
    [InlineData("C5", "C G")]
    [InlineData("Dbadd9", "D♭ F A♭ E♭")]
    [InlineData("C7sus4b9", "C F G B♭ D♭")]
    public void Parses_symbols_into_correctly_spelled_notes(string symbol, string expected)
        => Assert.Equal(expected, Notes(Chord.Parse(symbol)));

    [Fact]
    public void Slash_chords_keep_the_bass()
    {
        var c = Chord.Parse("Am7/G");
        Assert.Equal("G", c.Bass!.Value.Name);
        Assert.Contains("3rd inversion", c.Inversion);
        Assert.Equal("Slash chord — F in the bass is not a chord tone", Chord.Parse("G/F").Inversion);
        Assert.Null(Chord.Parse("C6/9").Bass);
    }

    [Theory]
    [MemberData(nameof(AllQualities))]
    public void Every_quality_round_trips_on_every_root(string symbol)
    {
        var q = ChordCatalog.Find(symbol)!;
        for (int pc = 0; pc < 12; pc++)
        {
            var chord = new Chord(Note.Conventional(pc), q);
            var reparsed = Chord.Parse(chord.AsciiSymbol);
            Assert.Equal(chord.ChordMask, reparsed.ChordMask);
            Assert.Equal(chord.Root, reparsed.Root);
            var pretty = Chord.Parse(chord.Symbol);
            Assert.Equal(chord.ChordMask, pretty.ChordMask);
        }
    }

    [Theory]
    [MemberData(nameof(AllQualities))]
    public void Every_quality_is_identified_from_its_notes_in_root_position(string symbol)
    {
        var q = ChordCatalog.Find(symbol)!;
        for (int pc = 0; pc < 12; pc++)
        {
            var chord = new Chord(Note.Conventional(pc), q);
            var matches = ChordIdentifier.Identify(chord.Notes);
            Assert.NotEmpty(matches);
            // The top answer must at least be the same set of notes with the same bass…
            Assert.Equal(chord.ChordMask, matches[0].Chord.Mask);
            // …and the exact chord must be among the top three names (symmetric chords like dim7 have several valid names).
            Assert.Contains(matches.Take(3), m => m.Chord.Root.PitchClass == pc && m.Chord.Quality.Mask == q.Mask && !m.Chord.HasSlashBass);
        }
    }

    [Theory]
    [InlineData("G C E", "C/G", "2nd inversion")]
    [InlineData("E G C", "C/E", "1st inversion")]
    [InlineData("C E G A", "C6", null)]
    [InlineData("E G Bb D", "Em7♭5", null)]
    [InlineData("C E Bb D A", "C13", null)]
    [InlineData("G B D F Ab", "G7♭9", null)]
    [InlineData("F A C E B", "Fmaj7♯11", null)]
    [InlineData("B D F A", "Bm7♭5", null)]
    [InlineData("F G C", "Fsus2", null)]
    [InlineData("A C E G B D", "Am11", null)]
    [InlineData("Bb D F A C E", "B♭maj9♯11", null)]
    public void Identifies_chords_from_notes_including_inversions(string notes, string expected, string? inversion)
    {
        var top = ChordIdentifier.Identify(notes)[0];
        Assert.Equal(expected, top.Chord.Symbol);
        if (inversion is not null) Assert.Contains(inversion, top.Chord.Inversion);
    }

    [Fact]
    public void Ambiguous_sets_list_the_alternative_reading()
    {
        var matches = ChordIdentifier.Identify("C E G A");
        Assert.Contains(matches, m => m.Chord.Symbol == "Am7/C");
    }

    [Theory]
    [InlineData("Cmaj7", 1)]
    [InlineData("Dm7", 2)]
    [InlineData("G7", 3)]
    public void Every_inversion_of_seventh_chords_is_identified(string symbol, int _)
    {
        var chord = Chord.Parse(symbol);
        var notes = chord.Notes.ToList();
        for (int inv = 0; inv < notes.Count; inv++)
        {
            var rotated = notes.Skip(inv).Concat(notes.Take(inv)).ToList();
            var matches = ChordIdentifier.Identify(rotated);
            Assert.Equal(chord.ChordMask, matches[0].Chord.ChordMask | (matches[0].Chord.Bass is { } b ? 1 << b.PitchClass : 0));
            // Dm7/F is also F6: both names must be offered, the exact one within the top two.
            Assert.Contains(matches.Take(2), m => m.Chord.Root == chord.Root && m.Chord.Quality.Symbol == chord.Quality.Symbol);
        }
    }

    [Fact]
    public void Rootless_voicings_are_recognised()
    {
        // E G B D over a C bass player = Cmaj9 rootless; on its own the top answer is Em7, but Cmaj9 must be listed.
        var matches = ChordIdentifier.Identify("E G B D");
        Assert.Equal("Em7", matches[0].Chord.Symbol);
        Assert.Contains(matches, m => m.IsRootless && m.Chord.Root.Name == "C" && m.Chord.Quality.Symbol == "maj9");
    }

    [Fact]
    public void Completions_list_what_to_add()
    {
        var c = ChordIdentifier.Completions("C E Bb");
        Assert.Contains(c, x => x.Chord.Symbol == "C9" && x.Added.Single().Note.Name == "D");
        Assert.Contains(c, x => x.Chord.Symbol == "C13" && x.Added.Single().Note.Name == "A");
        Assert.Contains(c, x => x.Chord.Symbol == "C7♭9" && x.Added.Single().Note.Name == "D♭");
        Assert.DoesNotContain(c, x => x.Chord.Symbol == "C7"); // already complete (the 5th is optional)
    }

    [Fact]
    public void Omittable_tones_follow_jazz_practice()
    {
        Assert.Equal(new[] { "5", "9", "11" }, ChordCatalog.Find("m13")!.Omittable.Select(i => i.Degree));
        Assert.Equal(new[] { "5", "9" }, ChordCatalog.Find("13")!.Omittable.Select(i => i.Degree));
        Assert.Equal(new[] { "5" }, ChordCatalog.Find("maj9#11")!.Omittable.Select(i => i.Degree));
        Assert.Empty(ChordCatalog.Find("")!.Omittable);
        Assert.Empty(ChordCatalog.Find("7b5")!.Omittable); // an altered 5th is never optional
    }

    [Fact]
    public void Families_are_derived_from_intervals()
    {
        Assert.Equal(ChordFamily.Dominant, ChordCatalog.Find("13sus4")!.Family);
        Assert.Equal(ChordFamily.HalfDiminished, ChordCatalog.Find("m11b5")!.Family);
        Assert.Equal(ChordFamily.Diminished, ChordCatalog.Find("dim7")!.Family);
        Assert.Equal(ChordFamily.Minor, ChordCatalog.Find("m(maj7)")!.Family);
        Assert.Equal(ChordFamily.Augmented, ChordCatalog.Find("aug")!.Family);
        Assert.True(ChordCatalog.Find("7alt")!.IsDominant);
    }

    [Fact]
    public void Chromatic_transposition_uses_conventional_roots()
    {
        Assert.Equal("D♭maj7", Chord.Parse("Cmaj7").TransposeSemitones(1).Symbol);
        Assert.Equal("F♯m7/E", Chord.Parse("Fm7/Eb").TransposeSemitones(1).Symbol);
    }
}
