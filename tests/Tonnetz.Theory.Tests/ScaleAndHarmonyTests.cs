using Tonnetz.Theory;
using Xunit;

namespace Tonnetz.Theory.Tests;

public class ScaleTests
{
    private static string Names(IEnumerable<Note> notes) => string.Join(" ", notes.Select(n => n.Name));

    [Theory]
    [InlineData("C Ionian", "C D E F G A B", "2 2 1 2 2 2 1")]
    [InlineData("D Dorian", "D E F G A B C", "2 1 2 2 2 1 2")]
    [InlineData("F Lydian", "F G A B C D E", "2 2 2 1 2 2 1")]
    [InlineData("B Altered", "B C D E♭ F G A", "1 2 1 2 2 2 2")]
    [InlineData("E Phrygian dominant", "E F G♯ A B C D", "1 3 1 2 1 2 2")]
    [InlineData("C Melodic minor", "C D E♭ F G A B", "2 1 2 2 2 2 1")]
    [InlineData("G Lydian dominant", "G A B C♯ D E F", "2 2 2 1 2 1 2")]
    [InlineData("C Whole tone", "C D E F♯ G♯ B♭", "2 2 2 2 2 2")]
    [InlineData("C Diminished (half-whole)", "C D♭ D♯ E F♯ G A B♭", "1 2 1 2 1 2 1 2")]
    [InlineData("A Blues", "A C D E♭ E G", "3 2 1 1 3 2")]
    public void Scales_are_spelled_and_shaped_correctly(string scale, string notes, string steps)
    {
        var s = Scale.Parse(scale);
        Assert.Equal(notes, Names(s.Notes));
        Assert.Equal(steps, string.Join(" ", s.Type.StepPattern));
    }

    [Theory]
    [InlineData("G Ionian", 1, "1 sharp (F♯)")]
    [InlineData("F Lydian", 0, "No sharps or flats")]
    [InlineData("D Dorian", 0, "No sharps or flats")]
    [InlineData("B♭ Ionian", -2, "2 flats (B♭, E♭)")]
    [InlineData("E Aeolian", 1, "1 sharp (F♯)")]
    [InlineData("A♭ Lydian", -3, "3 flats (B♭, E♭, A♭)")]
    [InlineData("C♯ Locrian", 2, "2 sharps (F♯, C♯)")]
    public void Key_signatures(string scale, int fifths, string description)
    {
        var s = Scale.Parse(scale);
        Assert.Equal(fifths, s.KeySignature.Fifths);
        Assert.Equal(description, s.KeySignature.Description);
        Assert.Empty(s.AccidentalsOutsideSignature);
    }

    [Fact]
    public void F_Lydian_is_mode_4_of_C_major()
    {
        var s = Scale.Parse("F Lydian");
        Assert.Equal("C Ionian", s.Parent!.Name);
        Assert.Contains("mode 4 of C Ionian", s.NotationSummary);
    }

    [Fact]
    public void Non_major_scales_list_their_extra_accidentals()
    {
        var s = Scale.Parse("A Harmonic minor");
        Assert.Equal(0, s.KeySignature.Fifths);
        Assert.Equal("G♯", s.AccidentalsOutsideSignature.Single().Name);
    }

    [Fact]
    public void Every_mode_of_the_major_scale_in_every_key_fits_its_parent_signature_exactly()
    {
        foreach (var modeType in ScaleCatalog.ModesOf(ScaleCatalog.Major))
            for (int pc = 0; pc < 12; pc++)
            {
                var s = Scale.BestSpelled(pc, modeType);
                Assert.Empty(s.AccidentalsOutsideSignature);
                Assert.Equal(KeySignature.OfMajor(s.Parent?.Tonic ?? s.Tonic).Fifths, s.KeySignature.Fifths);
                Assert.True(Math.Abs(s.KeySignature.Fifths) <= 6 || s.Notes.All(n => Math.Abs(n.Accidental) <= 1));
            }
    }

    [Fact]
    public void Every_heptatonic_mode_uses_each_letter_once()
    {
        foreach (var t in ScaleCatalog.All.Where(t => t.ModeNumber > 0))
            for (int pc = 0; pc < 12; pc++)
            {
                var s = Scale.BestSpelled(pc, t);
                Assert.Equal(7, s.Notes.Select(n => n.Letter).Distinct().Count());
            }
    }

    [Fact]
    public void Harmonized_major_scale()
    {
        var chords = Scale.Parse("C Ionian").Harmonize();
        Assert.Equal("Cmaj7 Dm7 Em7 Fmaj7 G7 Am7 Bm7♭5", string.Join(" ", chords.Select(c => c.Symbol)));
        Assert.Equal("Imaj7 ii7 iii7 IVmaj7 V7 vi7 viiø7", string.Join(" ", chords.Select(c => RomanNumeral.For(c, Note.C))));
    }

    [Fact]
    public void Harmonized_melodic_minor()
        => Assert.Equal("Cm(maj7) Dm7 E♭maj7♯5 F7 G7 Am7♭5 Bm7♭5",
            string.Join(" ", Scale.Parse("C Melodic minor").Harmonize().Select(c => c.Symbol)));

    [Fact]
    public void Scales_for_a_chord_contain_all_its_tones()
    {
        var chord = Chord.Parse("G7alt");
        var scales = ChordScaleAdvisor.ScalesFor(chord);
        Assert.Equal("G Altered", scales[0].Name);
        foreach (var s in ScaleCatalog.ScalesForChord(chord)) Assert.True(s.ContainsAll(chord.ChordMask));
    }

    [Theory]
    [InlineData("G7", "G Mixolydian", "11")]
    [InlineData("Cmaj7", "C Ionian", "11")]
    [InlineData("Am7", "A Aeolian", "♭13")]
    [InlineData("Bm7b5", "B Locrian", "♭9")]
    public void Avoid_notes_are_a_half_step_above_a_chord_tone(string chord, string scale, string avoid)
    {
        var t = ChordScaleAdvisor.Tensions(Chord.Parse(chord), Scale.Parse(scale));
        Assert.Equal(avoid, t.Single(x => x.IsAvoid).Label);
    }

    [Fact]
    public void Flat_nine_on_a_dominant_is_a_tension_not_an_avoid_note()
    {
        var t = ChordScaleAdvisor.Tensions(Chord.Parse("G7"), Scale.Parse("G Phrygian dominant"));
        Assert.False(t.Single(x => x.Label == "♭9").IsAvoid);
    }

    [Fact]
    public void Scales_spell_the_chord_tones_on_their_own_degrees()
    {
        var fm = ChordScaleAdvisor.ScalesFor(Chord.Parse("Fm"), Scale.Parse("C Ionian")).Select(s => s.Name).ToList();
        Assert.DoesNotContain("F Lydian ♯2", fm);     // has the A♭ only as G♯, plus an A♮
        Assert.Contains(fm, n => n is "F Dorian" or "F Melodic minor" or "F Aeolian");
        Assert.DoesNotContain("F Major blues", fm);   // a major 3rd over a minor chord is a clash, not a blue note
        Assert.Contains("C Blues", ScaleCatalog.ScalesForChord(Chord.Parse("Cm7")).Select(s => s.Name));
        var g7 = ScaleCatalog.ScalesForChord(Chord.Parse("G7")).Select(s => s.Type.Name).ToList();
        Assert.DoesNotContain("Bebop major", g7);     // its ♯5 is passing, but it has no ♭7
        Assert.Contains("Bebop dominant", g7);       // ♭7 and 7 both: passing tone, allowed
        Assert.Contains("Mixolydian", g7);
    }

    [Fact]
    public void Lydian_sharp_eleven_is_available()
        => Assert.DoesNotContain(ChordScaleAdvisor.Tensions(Chord.Parse("Cmaj7"), Scale.Parse("C Lydian")), t => t.IsAvoid);
}

public class ProgressionTests
{
    private static ModeCandidate Top(string progression) => ProgressionAnalyzer.Analyze(progression).Regions[0].Best;

    [Theory]
    [InlineData("F G Am F", "F Lydian")]
    [InlineData("Fmaj7 G/F Em7 Fmaj7", "F Lydian")]
    [InlineData("Dm7 G7 Cmaj7", "C Ionian")]
    [InlineData("C F G C", "C Ionian")]
    [InlineData("Am G F G Am", "A Aeolian")]
    [InlineData("Dm7 Em7 Dm7 Em7", "D Dorian")]
    [InlineData("Dm G Dm G", "D Dorian")]
    [InlineData("G F G F", "G Mixolydian")]
    [InlineData("Em F Em F", "E Phrygian")]
    [InlineData("Am Dm E7 Am", "A Harmonic minor")]
    public void Detects_the_mode(string progression, string expected) => Assert.Equal(expected, Top(progression).Scale.Name);

    /// <summary>The same modal progressions transposed to all 12 keys must give the same mode on the new tonic.</summary>
    [Theory]
    [InlineData("F G Am F", "Lydian")]
    [InlineData("Dm G Dm G", "Dorian")]
    [InlineData("G F G F", "Mixolydian")]
    [InlineData("Em F Em F", "Phrygian")]
    [InlineData("Am G F G Am", "Aeolian")]
    [InlineData("C F G C", "Ionian")]
    [InlineData("Dm7 G7 Cmaj7", "Ionian")]
    public void Mode_detection_is_transposition_invariant(string progression, string mode)
    {
        var chords = progression.Split(' ').Select(Chord.Parse).ToList();
        int baseTonic = ProgressionAnalyzer.Analyze(chords).Regions[0].Best.Scale.Tonic.PitchClass;
        for (int t = 0; t < 12; t++)
        {
            var moved = chords.Select(c => c.TransposeSemitones(t)).ToList();
            var best = ProgressionAnalyzer.Analyze(moved).Regions[0].Best.Scale;
            Assert.Equal(mode, best.Type.Name);
            Assert.Equal((baseTonic + t) % 12, best.Tonic.PitchClass);
            Assert.DoesNotContain(best.Notes, n => Math.Abs(n.Accidental) >= 2); // readable spelling in every key
        }
    }

    [Fact]
    public void Lydian_result_shows_its_signature_and_reasons()
    {
        var best = Top("F G Am F");
        Assert.Equal("No sharps or flats", best.KeySignature.Description);
        Assert.Contains(best.Reasons, r => r.Contains("starts on F"));
        Assert.Equal("F G A B C D E", string.Join(" ", best.Scale.Notes.Select(n => n.Name)));
    }

    [Fact]
    public void G_major_shows_one_sharp()
        => Assert.Equal("1 sharp (F♯)", Top("G C D G").KeySignature.Description);

    [Fact]
    public void Secondary_dominants_and_their_scales()
    {
        var a = ProgressionAnalyzer.Analyze("Cmaj7 A7 Dm7 G7 Cmaj7");
        Assert.Single(a.Regions);
        var a7 = a.Chords[1];
        Assert.Equal("Secondary dominant (V7/ii)", a7.Role);
        Assert.Equal("A Phrygian dominant", a7.ChordScales[0].Name);
        Assert.Equal("D Dorian", a.Chords[2].ChordScales[0].Name);
        Assert.Equal(new[] { "Imaj7", "VI7", "ii7", "V7", "Imaj7" }, a.Chords.Select(c => c.Roman));
    }

    [Fact]
    public void Tritone_substitution_is_recognised()
    {
        var a = ProgressionAnalyzer.Analyze("Cmaj7 Dm7 Db7 Cmaj7");
        Assert.StartsWith("Tritone substitute", a.Chords[2].Role);
        Assert.Equal("C Ionian", a.Regions[0].Best.Scale.Name);
    }

    [Fact]
    public void Borrowed_chords_are_tagged()
    {
        var a = ProgressionAnalyzer.Analyze("C Fm C G C");
        Assert.Equal("C Ionian", a.Regions[0].Best.Scale.Name);
        Assert.Contains("parallel minor", a.Chords[1].Role);
    }

    [Fact]
    public void Modulation_splits_into_regions()
    {
        var a = ProgressionAnalyzer.Analyze("C F G7 C C F G7 C Eb Ab Bb7 Eb Eb Ab Bb7 Eb");
        Assert.Equal(2, a.Regions.Count);
        Assert.Equal("C Ionian", a.Regions[0].Best.Scale.Name);
        Assert.Equal("E♭ Ionian", a.Regions[1].Best.Scale.Name);
        Assert.Equal(8, a.Regions[1].StartIndex);
    }

    [Fact]
    public void Next_chord_after_a_dominant_is_its_resolution()
    {
        var s = NextChordSuggester.Suggest(Scale.Parse("C Ionian"), Chord.Parse("G7"));
        Assert.Equal("Cmaj7", s[0].Chord.Symbol);
        var afterTwo = NextChordSuggester.Suggest(Scale.Parse("C Ionian"), Chord.Parse("Dm7"));
        Assert.Equal("G7", afterTwo[0].Chord.Symbol);
    }
}
