using Tonnetz.Theory;
using Xunit;

namespace Tonnetz.Theory.Tests;

public class ModeShiftTests
{
    private static string Shift(string chords, string from, string to) =>
        string.Join(" ", ModeShift.Parallel(chords.Split(' ').Select(Chord.Parse).ToList(), Scale.Parse(from), ScaleCatalog.Get(to)).Select(c => c.To.Symbol));

    [Fact]
    public void Ionian_to_Dorian_and_Aeolian()
    {
        Assert.Equal("Cm Am♭5 F Gm", Shift("C Am F G", "C Ionian", "Dorian").Replace("A°", "Am♭5").Replace("Adim", "Am♭5"));
        Assert.Equal("Cm A♭ Fm Gm", Shift("C Am F G", "C Ionian", "Aeolian"));
        Assert.Equal("Cmaj7 Dm7 G7", Shift("Cmaj7 Dm7 G7", "C Ionian", "Ionian"));
    }

    [Fact]
    public void Lydian_to_Ionian_on_the_default_progression()
    {
        var r = ModeShift.Parallel("Fmaj7 G/F Em7 Am7 Dm7 G7sus4 Fmaj7#11".Split(' ').Select(Chord.Parse).ToList(),
            Scale.Parse("F Lydian"), ScaleCatalog.Get("Ionian"));
        Assert.Equal("Fmaj7", r[0].To.Symbol);
        Assert.Equal("Gm/F", r[1].To.Symbol);
        Assert.Equal("Em7♭5", r[2].To.Symbol);
        Assert.Equal(ShiftNote.Same, r[3].Note);
        Assert.Equal("G7sus4", r[5].To.Symbol);
        Assert.True(r[6].Clash || r[6].Note == ShiftNote.Simplified, r[6].To.Symbol);   // ♯11 → 11 (B♭ over A): flagged or left out
    }

    [Fact]
    public void Secondary_dominant_follows_its_target()
    {
        // A7 = V/ii in C. In C Aeolian ii is D° (D F A♭): its V is still A7.  E7 = V/vi; vi becomes A♭ → its V is E♭7.
        var r = ModeShift.Parallel(new[] { Chord.Parse("E7"), Chord.Parse("Am") }, Scale.Parse("C Ionian"), ScaleCatalog.Get("Aeolian"));
        Assert.Equal("E♭7", r[0].To.Symbol);
        Assert.Equal(ShiftNote.FollowsTarget, r[0].Note);
        Assert.Equal("A♭", r[1].To.Symbol);
    }

    [Fact]
    public void Relative_keeps_the_notes()
    {
        Assert.Equal("A Aeolian", ModeShift.Relative(Scale.Parse("C Ionian"), Note.Parse("A"))!.Name);
        Assert.Equal("F Lydian", ModeShift.Relative(Scale.Parse("C Ionian"), Note.Parse("F"))!.Name);
        Assert.Equal("D Dorian", ModeShift.Relative(Scale.Parse("C Ionian"), Note.Parse("D"))!.Name);
    }
}
