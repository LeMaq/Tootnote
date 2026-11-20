using Tonnetz.Theory;
using Xunit;

namespace Tonnetz.Theory.Tests;

public class CoreTests
{
    [Theory]
    [InlineData("C", "m3", "E♭")]
    [InlineData("E", "M3", "G♯")]
    [InlineData("C", "A4", "F♯")]
    [InlineData("C", "d5", "G♭")]
    [InlineData("F♯", "M3", "A♯")]
    [InlineData("B♭", "P5", "F")]
    [InlineData("C", "d7", "B𝄫")]
    [InlineData("G♯", "M3", "B♯")]
    public void Transpose_keeps_correct_spelling(string from, string interval, string expected)
    {
        var iv = interval switch
        {
            "m3" => Interval.m3, "M3" => Interval.M3, "A4" => Interval.A4, "d5" => Interval.d5,
            "P5" => Interval.P5, "d7" => Interval.d7, _ => throw new ArgumentException(interval)
        };
        Assert.Equal(expected, Note.Parse(from).Transpose(iv).Name);
    }

    [Theory]
    [InlineData("C", "F#", "A4")]
    [InlineData("C", "Gb", "d5")]
    [InlineData("D", "C", "m7")]
    [InlineData("E", "D#", "M7")]
    [InlineData("C", "B#", "A7")]
    public void Interval_between_notes_is_named_by_spelling(string a, string b, string expected)
        => Assert.Equal(expected, Note.Parse(a).IntervalTo(Note.Parse(b)).ShortName);

    [Theory]
    [InlineData("C4", 60)]
    [InlineData("A4", 69)]
    [InlineData("B#3", 60)]
    [InlineData("Cb4", 59)]
    [InlineData("E2", 40)]
    [InlineData("B0", 23)]
    public void Midi_numbers(string pitch, int midi) => Assert.Equal(midi, Pitch.Parse(pitch).Midi);

    [Theory]
    [InlineData("A4", 440.0)]
    [InlineData("A3", 220.0)]
    [InlineData("C4", 261.6256)]
    [InlineData("E2", 82.4069)]
    [InlineData("B0", 30.8677)]
    public void Frequencies_are_12tet_from_A440(string pitch, double hz)
        => Assert.Equal(hz, Pitch.Parse(pitch).Frequency(), 3);

    [Fact]
    public void Reference_pitch_is_adjustable()
        => Assert.Equal(432.0, Pitch.Parse("A4").Frequency(432), 6);

    [Theory]
    [InlineData("c#", "C♯")]
    [InlineData("Bb", "B♭")]
    [InlineData("E♭", "E♭")]
    [InlineData("Fx", "F𝄪")]
    [InlineData("Gbb", "G𝄫")]
    public void Note_parsing(string text, string name) => Assert.Equal(name, Note.Parse(text).Name);

    [Theory]
    [InlineData(1, "D♭")]
    [InlineData(6, "F♯")]
    [InlineData(10, "B♭")]
    public void Conventional_spelling(int pc, string name) => Assert.Equal(name, Note.Conventional(pc).Name);

    [Theory]
    [InlineData("1 3 5 b7 #9", "1 3 5 ♭7 ♯9")]
    [InlineData("1 b3 b5 bb7", "1 ♭3 ♭5 𝄫7")]
    public void Degree_formulas_round_trip(string formula, string display)
        => Assert.Equal(display, string.Join(" ", Interval.FromFormula(formula).Select(i => i.Degree)));
}
