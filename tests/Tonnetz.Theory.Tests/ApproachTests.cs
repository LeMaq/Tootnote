using Tonnetz.Theory;
using Xunit;

namespace Tonnetz.Theory.Tests;

public class ApproachTests
{
    [Fact]
    public void Into_C_major()
    {
        var a = ApproachChords.Into(Chord.Parse("C"), Scale.Parse("C major")).ToDictionary(x => x.Name);
        Assert.Equal("G7", a["Its own dominant"].Symbols);
        Assert.Contains("B rises a semitone to C", a["Its own dominant"].Explanation);
        Assert.Contains("F falls to E", a["Its own dominant"].Explanation);
        Assert.Equal("Dm7  G7", a["ii – V"].Symbols);
        Assert.Equal("Bdim7", a["Diminished from below"].Symbols.Replace("°7", "dim7"));
        Assert.Equal("D♭7", a["Tritone sub"].Symbols);
        Assert.Equal("B♭7", a["Backdoor dominant"].Symbols);
        Assert.Equal("Fm", a["Minor plagal"].Symbols);
        Assert.Contains("A♭ sinks a semitone to G", a["Minor plagal"].Explanation);
        Assert.Equal("D♭", a["Chromatic slide"].Symbols);
        Assert.StartsWith("V7", a["Its own dominant"].Label);   // diatonic in C: shows its numeral
    }

    [Fact]
    public void Into_a_minor_chord()
    {
        var a = ApproachChords.Into(Chord.Parse("Am7")).ToDictionary(x => x.Name);
        Assert.Equal("E7", a["Its own dominant"].Symbols);
        Assert.Equal("Bm7♭5  E7", a["ii – V"].Symbols.Replace("ø7", "m7♭5"));
        Assert.Contains("E7♭9", a["Minor dominant"].Symbols);
        Assert.DoesNotContain("Backdoor dominant", a.Keys);
    }
}
