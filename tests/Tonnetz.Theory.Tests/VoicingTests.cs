using Tonnetz.Theory;
using Xunit;
using Xunit.Abstractions;

namespace Tonnetz.Theory.Tests;

public class VoicingTests
{
    private readonly ITestOutputHelper _out;
    public VoicingTests(ITestOutputHelper output) => _out = output;

    public static IEnumerable<object[]> AllTunings => Tuning.Presets.Select(t => new object[] { t.Name });

    private static Tuning TuningNamed(string name) => Tuning.Presets.Single(t => t.Name == name);

    /// <summary>
    /// The test the old app would have failed: every chord type, on every root, on every tuning, has a playable shape,
    /// and every shape is valid (only chord tones, right bass, ≤ 4 fingers, fits the stretch limit).
    /// </summary>
    [Theory]
    [MemberData(nameof(AllTunings))]
    public void Every_chord_on_every_root_has_a_valid_shape(string tuningName)
    {
        var tuning = TuningNamed(tuningName);
        var opt = new VoicerOptions();
        var levels = new Dictionary<VoicingLevel, int>();
        foreach (var q in ChordCatalog.All)
            for (int pc = 0; pc < 12; pc++)
            {
                var chord = new Chord(Note.Conventional(pc), q);
                var shapes = FrettedVoicer.Voicings(chord, tuning, opt);
                Assert.True(shapes.Count > 0, $"{chord.Symbol} has no shape on {tuning}");
                levels[shapes[0].Level] = levels.GetValueOrDefault(shapes[0].Level) + 1;

                foreach (var v in shapes)
                {
                    var sounding = v.SoundingPitches;
                    int mask = sounding.Aggregate(0, (m, p) => m | 1 << (p.Midi % 12));
                    Assert.Equal(0, mask & ~chord.Mask);                                         // only chord tones
                    int req = RequiredMaskAtLevel(chord, v.Level);
                    Assert.Equal(req, mask & req);                                                // contains what its level promises
                    if (v.Level != VoicingLevel.Rootless) Assert.Equal(chord.Root.PitchClass, sounding[0].Midi % 12); // root in the bass
                    Assert.True(v.Fingers.Where(f => f is > 0).Distinct().Count() <= 4);
                    Assert.True(v.MaxFret - v.MinFret <= opt.MaxSpan || v.MinFret == 0);
                }
            }
        _out.WriteLine($"{tuning}: best level " + string.Join(", ", levels.OrderBy(k => k.Key).Select(k => $"{k.Key}={k.Value}")));
    }

    private static int RequiredMaskAtLevel(Chord chord, VoicingLevel level)
    {
        var method = typeof(FrettedVoicer).GetMethod("RequiredMask", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        return (int)method.Invoke(null, new object[] { chord, level })!;
    }

    [Fact]
    public void Six_string_guitar_plays_every_chord_with_at_least_its_essential_tones()
    {
        foreach (var q in ChordCatalog.All)
            for (int pc = 0; pc < 12; pc++)
            {
                var chord = new Chord(Note.Conventional(pc), q);
                var best = FrettedVoicer.Voicings(chord, Tuning.GuitarStandard).Min(v => v.Level);
                Assert.True(best <= VoicingLevel.Essential, $"{chord.Symbol} best level is {best}");
            }
    }

    [Theory]
    [InlineData("C", "x32010")]
    [InlineData("G", "320003")]
    [InlineData("D", "xx0232")]
    [InlineData("A", "x02220")]
    [InlineData("E", "022100")]
    [InlineData("Am", "x02210")]
    [InlineData("Em", "022000")]
    [InlineData("Dm", "xx0231")]
    [InlineData("F", "133211")]
    [InlineData("G7", "320001")]
    [InlineData("Cmaj7", "x32000")]
    [InlineData("Dm7", "xx0211")]
    [InlineData("Bm7b5", "x2323x")]
    [InlineData("E7#9", "x7678x")]
    [InlineData("A7", "x02020")]
    [InlineData("C7", "x32310")]
    public void Finds_the_standard_shapes(string symbol, string tab)
    {
        var tabs = FrettedVoicer.Voicings(Chord.Parse(symbol), Tuning.GuitarStandard).Select(v => v.Tab).ToList();
        Assert.Contains(tab, tabs);
    }

    [Theory]
    [InlineData("C", "x32010")]
    [InlineData("F", "133211")]
    [InlineData("G7", "320001")]
    [InlineData("Dm7", "xx0211")]
    [InlineData("Cmaj7", "x32000")]
    public void Ranks_the_familiar_shape_first(string symbol, string tab)
        => Assert.Equal(tab, FrettedVoicer.Best(Chord.Parse(symbol), Tuning.GuitarStandard)!.Tab);

    [Fact]
    public void Barre_chords_get_a_barre_and_four_fingers_at_most()
    {
        var f = FrettedVoicer.Best(Chord.Parse("F"), Tuning.GuitarStandard)!;
        Assert.Equal(new Barre(1, 0, 5), f.Barre);
        Assert.Equal(new int?[] { 1, 3, 4, 2, 1, 1 }, f.Fingers);
        Assert.Equal(new[] { "1", "5", "1", "3", "5", "1" }, f.Labels);
    }

    [Fact]
    public void Slash_chords_put_the_bass_note_lowest()
    {
        var shapes = FrettedVoicer.Voicings(Chord.Parse("C/E"), Tuning.GuitarStandard);
        Assert.All(shapes, v => Assert.Equal(4, v.SoundingPitches[0].Midi % 12));
        Assert.Contains("032010", shapes.Select(v => v.Tab));
    }

    [Fact]
    public void Custom_tunings_work()
    {
        var nashvilleLike = Tuning.Custom("Weird", InstrumentKind.Guitar, "C2 G2 D3 A3 E4 G4");
        var shapes = FrettedVoicer.Voicings(Chord.Parse("Am9"), nashvilleLike);
        Assert.NotEmpty(shapes);
    }

    [Fact]
    public void Reentrant_ukulele_bass_is_the_actual_lowest_note()
    {
        var c = FrettedVoicer.Voicings(Chord.Parse("C"), Tuning.UkuleleStandard);
        Assert.Contains("0003", c.Select(v => v.Tab));
        Assert.All(c.Where(v => v.Level != VoicingLevel.Rootless), v => Assert.Equal(0, v.SoundingPitches[0].Midi % 12));
    }

    [Fact]
    public void Piano_voicings()
    {
        var v = PianoVoicer.Voicings(Chord.Parse("Dm9")).ToDictionary(x => x.Name);
        Assert.Equal("F3 A3 C4 E4", string.Join(" ", v["Rootless A"].All));
        Assert.Equal("C3 E3 F3 A3", string.Join(" ", v["Rootless B"].All));
        Assert.Equal("D3 F3 C4", string.Join(" ", v["Shell 1-3-7"].All));

        var cmaj7 = PianoVoicer.Voicings(Chord.Parse("Cmaj7"));
        var drop2 = cmaj7.First(x => x.Name.StartsWith("Drop 2 (1 "));
        Assert.Equal(new[] { "C", "G", "B", "E" }, drop2.All.Select(p => p.Note.Name));
        foreach (var pv in cmaj7)
            Assert.All(pv.All, p => Assert.True((Chord.Parse("Cmaj7").Mask & 1 << p.Note.PitchClass) != 0));
    }

    [Fact]
    public void Fretboard_map_marks_every_chord_tone()
    {
        var map = FretboardMap.ForChord(Chord.Parse("G7"), Tuning.Bass4, 12);
        Assert.Contains(map, p => p.StringIndex == 0 && p.Fret == 3 && p.IsRoot);
        Assert.All(map, p => Assert.Contains(p.Label, new[] { "1", "3", "5", "♭7" }));
        var scale = FretboardMap.ForScale(Scale.Parse("A Minor pentatonic"), Tuning.GuitarStandard, 12);
        Assert.Equal(5, scale.Select(p => p.Pitch.Note.PitchClass).Distinct().Count());
    }
}

public class CapoTests
{
    [Fact]
    public void Capo_2_turns_a_D_chord_into_the_C_shape()
    {
        var capo2 = Tuning.GuitarStandard.WithCapo(2);
        Assert.Equal("F#2 B2 E3 A3 C#4 F#4".Replace("F#", "Gb").Replace("C#", "Db"), capo2.PitchList);
        Assert.Equal(20, capo2.Frets);
        var shapes = FrettedVoicer.Voicings(Chord.Parse("D"), capo2);
        var c = Assert.Single(shapes, v => v.Tab == "x32010");
        // the shape sounds D major: D F# A, with D in the bass
        Assert.Equal(new[] { 2, 6, 9 }, c.Pitches.Where(p => p is not null).Select(p => p!.Value.Midi % 12).Distinct().Order());
        Assert.Equal(50, c.Pitches.First(p => p is not null)!.Value.Midi);   // D3
    }

    [Fact]
    public void Capo_0_is_the_tuning_itself_and_pitch_lists_round_trip()
    {
        Assert.Same(Tuning.GuitarDropD, Tuning.GuitarDropD.WithCapo(0));
        foreach (var t in Tuning.Presets)
            Assert.Equal(t.Strings, Tuning.Custom("x", t.Instrument, t.PitchList).Strings);
    }
}
