using Tonnetz.Theory;
using Xunit;

namespace Tonnetz.Theory.Tests;

public class ChordLabTests
{
    private static IReadOnlyList<ChordChange> Of(string symbol) => ChordLab.Neighbours(Chord.Parse(symbol));

    [Fact]
    public void Dump()
    {
        foreach (var s in new[] { "C", "Am", "G7", "Cmaj7", "Dm7", "Bm7b5" })
        {
            Console.WriteLine($"== {s}");
            foreach (var c in Of(s)) Console.WriteLine($"  {c.Kind,-5} {c}  [{c.Score}]");
        }
    }

    [Fact]
    public void C_major_has_the_three_neo_riemannian_neighbours()
    {
        var moves = Of("C").Where(c => c.Transform is not null).ToDictionary(c => c.Transform!, c => c.To.Symbol);
        Assert.Equal("Cm", moves["P"]);   // E → E♭
        Assert.Equal("Em", moves["L"]);   // C → B
        Assert.Equal("Am", moves["R"]);   // G → A
    }

    [Fact]
    public void A_minor_P_L_R()
    {
        var moves = Of("Am").Where(c => c.Transform is not null).ToDictionary(c => c.Transform!, c => c.To.Symbol);
        Assert.Equal("A", moves["P"]);
        Assert.Equal("F", moves["L"]);    // E → F
        Assert.Equal("C", moves["R"]);    // A → G
    }

    [Fact]
    public void Seventh_chords_move_and_drop_as_expected()
    {
        var g7 = Of("G7");
        Assert.Contains(g7, c => c.Kind == ChordChangeKind.Move && c.To.Symbol == "Gmaj7" && c.Change == "F → F♯");
        Assert.Contains(g7, c => c.Kind == ChordChangeKind.Move && c.To.Symbol == "G7sus4" && c.Change == "B → C");
        Assert.Contains(g7, c => c.Kind == ChordChangeKind.Move && c.To.Symbol == "G7♭5" && c.Change == "D → D♭");
        Assert.Contains(g7, c => c.Kind == ChordChangeKind.Add && c.To.Symbol == "G9");
        Assert.Contains(g7, c => c.Kind == ChordChangeKind.Drop && c.To.Symbol == "G");
        var cmaj7 = Of("Cmaj7");
        Assert.Contains(cmaj7, c => c.Kind == ChordChangeKind.Move && c.To.Symbol == "C7" && c.Explanation.Contains("lowers the 7th"));
        Assert.Contains(Of("Dm7"), c => c.To.Symbol == "F7" && c.Change == "D → E♭");
    }

    [Fact]
    public void Every_neighbour_differs_by_exactly_one_note()
    {
        foreach (var s in new[] { "C", "Am", "G7", "Cmaj7", "Dm7", "Bm7b5", "Cdim7", "F6", "E7#9" })
        {
            var from = Chord.Parse(s);
            foreach (var c in ChordLab.Neighbours(from))
            {
                int a = from.ChordMask, b = c.To.ChordMask;
                int diff = System.Numerics.BitOperations.PopCount((uint)(a ^ b));
                int expected = c.Kind == ChordChangeKind.Move ? 2 : 1;
                Assert.True(diff == expected, $"{s} {c}: {diff} notes differ");
            }
        }
    }
}
