using MeltySynth;
using Tonnetz.App.Audio;
using Xunit;

namespace Tonnetz.App.Tests;

/// <summary>
/// The sound engine, measured: it renders offline with the bundled SoundFont, and the tests check the pitch
/// that comes out (autocorrelation, ±0.5 %), when notes start (in samples) and when bars are reported.
/// </summary>
public class AudioTests
{
    private const int Rate = 48000;
    internal static readonly Lazy<SoundFont> Font = new(() =>
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Tonnetz.slnx"))) dir = dir.Parent;
        return new SoundFont(Path.Combine(dir!.FullName, "src", "Tonnetz.App", "Assets", "Sounds", "GeneralUser-GS.sf2"));
    });

    private static SoundEngine NewEngine() => new(Font.Value, Rate) { Gain = 1 };

    /// <summary>Fundamental frequency by normalised autocorrelation with parabolic interpolation.</summary>
    private static double Pitch(float[] x, int from, int length, double minHz = 50, double maxHz = 1200)
    {
        int minLag = (int)(Rate / maxHz), maxLag = (int)(Rate / minHz);
        var r = new double[maxLag + 2];
        for (int lag = minLag; lag <= maxLag + 1; lag++)
        {
            double s = 0, e1 = 0, e2 = 0;
            for (int i = 0; i < length; i++)
            {
                double a = x[from + i], b = x[from + i + lag];
                s += a * b; e1 += a * a; e2 += b * b;
            }
            r[lag] = s / Math.Sqrt(e1 * e2 + 1e-20);
        }
        double best = r.Skip(minLag).Max();
        // the first peak that comes close to the best one (avoids picking an octave below)
        for (int lag = minLag + 1; lag <= maxLag; lag++)
            if (r[lag] >= 0.9 * best && r[lag] >= r[lag - 1] && r[lag] >= r[lag + 1])
            {
                double a = r[lag - 1], b = r[lag], c = r[lag + 1];
                double shift = 0.5 * (a - c) / (a - 2 * b + c);
                return Rate / (lag + shift);
            }
        return double.NaN;
    }

    private static double Measure(SoundEngine engine, int channel, int key)
    {
        engine.PlayOnce(Arranger.Note(key, channel, seconds: 1.2));
        var (left, right) = engine.RenderOffline(1.0);
        var mono = left.Zip(right, (a, b) => a + b).ToArray();
        return Pitch(mono, Rate / 4, Rate / 4);          // 0.25 … 0.5 s: past the attack
    }

    [Theory]
    [InlineData(Channels.Piano, 69, 440.00)]
    [InlineData(Channels.Piano, 60, 261.63)]
    [InlineData(Channels.Guitar, 57, 220.00)]
    [InlineData(Channels.Bass, 45, 110.00)]
    public void Notes_sound_at_their_12_TET_frequency(int channel, int key, double hz)
    {
        double measured = Measure(NewEngine(), channel, key);
        Assert.InRange(measured, hz * 0.995, hz * 1.005);
    }

    [Fact]
    public void Reference_pitch_retunes_by_pitch_bend()
    {
        Assert.Equal(8192, SoundEngine.PitchBendFor(440));
        Assert.Equal(8514, SoundEngine.PitchBendFor(442));      // +7.85 cents = 321.6 steps of 0.0244 cents
        var engine = NewEngine();
        engine.SetReferencePitch(442);
        double measured = Measure(engine, Channels.Piano, 69);
        Assert.InRange(measured, 442 * 0.995, 442 * 1.005);
    }

    [Fact]
    public void A_note_starts_on_its_sample()
    {
        var engine = NewEngine();
        var plan = new PlaybackPlan(new[] { new PlannedNote(0.5, 0.5, Channels.Piano, 69, 110) }, Array.Empty<PlannedMarker>(), 1, 60);
        engine.PlayOnce(plan);
        var (left, _) = engine.RenderOffline(1.0);
        int first = Array.FindIndex(left, v => Math.Abs(v) > 1e-4f);
        // 0.5 beat at 60 BPM = 0.5 s = 24 000 samples; allow 2 ms for the sample's own attack
        Assert.InRange(first, 24000, 24000 + Rate / 500);
    }

    [Fact]
    public void A_note_off_the_synth_grid_sounds_within_one_synth_block()
    {
        // The engine fires each event on its exact sample, but MeltySynth starts a voice at its next 64-sample
        // block: off the grid, a note sounds up to 63 samples (1.3 ms at 48 kHz) late, never early.
        foreach (int target in new[] { 24010, 24033, 24063 })
        {
            var engine = NewEngine();
            var plan = new PlaybackPlan(new[] { new PlannedNote(target / (double)Rate, 0.5, Channels.Piano, 69, 110) }, Array.Empty<PlannedMarker>(), 1, 60);
            engine.PlayOnce(plan);
            var (left, _) = engine.RenderOffline(1.0);
            int first = Array.FindIndex(left, v => Math.Abs(v) > 1e-6f);
            Assert.InRange(first, target, target + SoundEngine.BlockSize + 1);
        }
    }

    [Fact]
    public void Bars_are_reported_on_their_exact_samples()
    {
        var engine = NewEngine();
        var hits = new List<(int Bar, long Sample)>();
        engine.BarStarted += bar => hits.Add((bar, engine.SamplesRendered));
        var bars = new[] { new PlayBar(new[] { 48, 52, 55 }, 4), new PlayBar(new[] { 53, 57, 60 }, 2), new PlayBar(new[] { 55, 59, 62 }, 1) };
        engine.PlaySequence(Arranger.Progression(bars, Channels.Piano, 120, Rhythm.EveryBeat, 0, click: true), loop: false);
        bool ended = false;
        engine.SequenceEnded += () => ended = true;
        engine.RenderOffline(4.0);
        // 120 BPM: a beat is 0.5 s = 24 000 samples → bars at 0, 4 and 6 beats
        Assert.Equal(new[] { (0, 0L), (1, 96000L), (2, 144000L) }, hits);
        Assert.True(ended, "a non-looping progression ends (3.5 s long, 4 s rendered)");
    }

    [Fact]
    public void A_loop_restarts_seamlessly()
    {
        var engine = NewEngine();
        var hits = new List<long>();
        engine.BarStarted += _ => hits.Add(engine.SamplesRendered);
        engine.PlaySequence(Arranger.Progression(new[] { new PlayBar(new[] { 60 }, 1) }, Channels.Piano, 60, Rhythm.WholeBar, 0, false), loop: true);
        engine.RenderOffline(2.1);
        Assert.Equal(new[] { 0L, 48000L, 96000L }, hits);
    }

    [Fact]
    public void Stop_silences_the_progression()
    {
        var engine = NewEngine();
        engine.PlaySequence(Arranger.Progression(new[] { new PlayBar(new[] { 48, 55, 64 }, 8) }, Channels.Piano, 60, Rhythm.WholeBar, 0, false), loop: true);
        engine.RenderOffline(0.5);
        engine.StopAll();
        var (left, _) = engine.RenderOffline(3.0);
        // after the release, nothing: the last half second is (near) silent
        Assert.True(left.Skip(left.Length - Rate / 2).Max(Math.Abs) < 1e-3f);
    }

    [Fact]
    public void Strums_are_spaced_in_milliseconds()
    {
        var plan = Arranger.Chord(new[] { 40, 45, 50, 55, 59, 64 }, Channels.Guitar, strumMs: 20);
        var starts = plan.Notes.Select(n => (long)Math.Round(n.Beat * 60 / plan.Bpm * Rate)).ToList();
        Assert.Equal(new[] { 0L, 960, 1920, 2880, 3840, 4800 }, starts);        // 20 ms = 960 samples at 48 kHz

        var prog = Arranger.Progression(new[] { new PlayBar(new[] { 40, 47, 52 }, 2) }, Channels.Guitar, 90, Rhythm.EveryBeat, 20, false);
        Assert.Equal(6, prog.Notes.Count);                                       // 2 beats × 3 strings
        Assert.Equal(Arranger.MsToBeats(20, 90), prog.Notes[1].Beat, 9);         // 20 ms at 90 BPM = 0.03 beat
        Assert.Equal(1.0, prog.Notes[3].Beat, 9);                                // beat 2's strum starts on beat 2
    }

    [Fact]
    public void Midi_files_are_standard()
    {
        var plan = Arranger.Progression(new[] { new PlayBar(new[] { 48, 52, 55 }, 4), new PlayBar(new[] { 53, 57, 60 }, 4) },
            Channels.Piano, 90, Rhythm.WholeBar, 0, click: true);
        var bytes = MidiFileWriter.Write(plan, new Dictionary<int, int> { [Channels.Piano] = 0 }, "Test");

        Assert.Equal("MThd"u8.ToArray(), bytes[..4]);
        Assert.Equal(new byte[] { 0, 0, 0, 6, 0, 1, 0, 2, 1, 0xE0 }, bytes[4..14]);   // length 6, format 1, 2 tracks, 480 ticks/quarter
        // tempo: 60 000 000 / 90 = 666 667 µs per quarter = 0x0A2C2B
        Assert.Contains(Convert.ToHexString(new byte[] { 0xFF, 0x51, 0x03, 0x0A, 0x2C, 0x2B }), Convert.ToHexString(bytes));
        int noteOns = 0;
        for (int i = 0; i + 2 < bytes.Length; i++) if (bytes[i] == 0x90 && bytes[i + 2] > 0 && bytes[i + 1] is 48 or 52 or 55 or 53 or 57 or 60) noteOns++;
        Assert.Equal(6, noteOns);                   // the clicks (channel 10) are not exported

        using var ms = new MemoryStream();
        MidiFileWriter.VarLen(ms, 0x0FFFFFFF);
        MidiFileWriter.VarLen(ms, 128);
        MidiFileWriter.VarLen(ms, 0);
        Assert.Equal(new byte[] { 0xFF, 0xFF, 0xFF, 0x7F, 0x81, 0x00, 0x00 }, ms.ToArray());
    }

    [Theory]
    [InlineData(Rhythm.WholeBar)]
    [InlineData(Rhythm.EveryBeat)]
    [InlineData(Rhythm.Strum)]
    [InlineData(Rhythm.ArpeggioUp)]
    [InlineData(Rhythm.ArpeggioUpDown)]
    [InlineData(Rhythm.BassChord)]
    public void Every_rhythm_stays_in_its_bar_and_never_cuts_itself(Rhythm rhythm)
    {
        var bars = new[] { new PlayBar(new[] { 40, 47, 52, 56, 59, 64 }, 4), new PlayBar(new[] { 45, 52, 57, 60 }, 3), new PlayBar(new[] { 43, 50 }, 2) };
        var plan = Arranger.Progression(bars, Channels.Guitar, 100, rhythm, 18, click: false);
        double[] starts = { 0, 4, 7 }, ends = { 4, 7, 9 };
        for (int b = 0; b < bars.Length; b++)
        {
            var mine = plan.Notes.Where(n => n.Beat >= starts[b] - 1e-9 && n.Beat < ends[b] - 1e-9).ToList();
            Assert.NotEmpty(mine);
            Assert.All(mine, n => Assert.Contains(n.Key, bars[b].Keys));
            Assert.All(mine, n => Assert.True(n.Beat + n.Length <= ends[b] + 1e-6, $"{rhythm}: note {n.Key} at {n.Beat} runs past bar end {ends[b]}"));
            Assert.Contains(mine, n => Math.Abs(n.Beat - starts[b]) < 1e-9);          // something on the downbeat
            // the same key never sounds twice at once (its note-off would cut the newer note)
            foreach (var g in mine.GroupBy(n => n.Key))
            {
                var list = g.OrderBy(n => n.Beat).ToList();
                for (int i = 1; i < list.Count; i++)
                    Assert.True(list[i - 1].Beat + list[i - 1].Length <= list[i].Beat + 1e-6, $"{rhythm}: key {g.Key} overlaps itself");
            }
        }
        int hitsInBar1 = plan.Notes.Count(n => n.Beat < 4 && n.Key == 64);
        int expected = rhythm switch
        {
            Rhythm.WholeBar => 1, Rhythm.EveryBeat => 4, Rhythm.Strum => 6,
            Rhythm.ArpeggioUp => 1, Rhythm.ArpeggioUpDown => 1, _ => 2
        };
        Assert.Equal(expected, hitsInBar1);
    }

    [Fact]
    public void Playback_position_follows_the_sound_and_wraps_with_the_loop()
    {
        var engine = NewEngine();
        Assert.Null(engine.SequenceBeat());
        engine.PlaySequence(Arranger.Progression(new[] { new PlayBar(new[] { 60 }, 4) }, Channels.Piano, 120, Rhythm.WholeBar, 0, false), loop: true);
        engine.RenderOffline(1.25);                                   // 120 BPM: 2.5 beats
        Assert.Equal(2.5, engine.SequenceBeat()!.Value, 1);
        Assert.Equal(2.0, engine.SequenceBeat(0.25)!.Value, 1);       // what is heard 250 ms later
        engine.RenderOffline(1.0);                                    // 4.5 beats → looped to 0.5
        Assert.Equal(0.5, engine.SequenceBeat()!.Value, 1);
        Assert.Equal(3.5, engine.SequenceBeat(0.5)!.Value, 1);        // still hearing the end of round 1
        engine.StopSequence();
        engine.RenderOffline(0.05);
        Assert.Null(engine.SequenceBeat());
    }

    [Fact]
    public void A_note_struck_again_is_not_cut_by_the_end_of_the_earlier_one()
    {
        // chord 1 holds C4 for 2.4 s; one second later chord 2 strikes C4 again. When chord 1's C ends,
        // the newer C must keep sounding (MIDI note-off is per key: this used to silence it).
        var engine = NewEngine();
        engine.PlayOnce(Arranger.Chord(new[] { 57, 60, 64 }, Channels.Piano, 0));
        engine.RenderOffline(1.0);
        engine.PlayOnce(Arranger.Chord(new[] { 60, 64, 67 }, Channels.Piano, 0));
        engine.RenderOffline(0.01);
        Assert.Equal(2, engine.HeldCount(Channels.Piano, 60));
        engine.RenderOffline(1.6);                                     // past the end of chord 1
        Assert.Equal(1, engine.HeldCount(Channels.Piano, 60));
        Assert.Equal(0, engine.HeldCount(Channels.Piano, 57));
        engine.RenderOffline(2.0);                                     // past the end of chord 2
        Assert.Equal(0, engine.HeldCount(Channels.Piano, 60));
    }

    [Fact]
    public void A_new_strum_with_cut_releases_the_previous_one()
    {
        var engine = NewEngine();
        engine.PlayOnce(Arranger.Chord(new[] { 57, 60, 64 }, Channels.Guitar, 0));
        engine.RenderOffline(0.5);
        engine.PlayOnce(Arranger.Chord(new[] { 55, 59, 62 }, Channels.Guitar, 0), cut: true);
        engine.RenderOffline(0.01);
        Assert.Equal(0, engine.HeldCount(Channels.Guitar, 57));
        Assert.Equal(1, engine.HeldCount(Channels.Guitar, 55));
        engine.StopAll();
        engine.RenderOffline(0.01);
        Assert.Equal(0, engine.HeldCount(Channels.Guitar, 55));
    }
}

public class OutputLevelTests
{
    private static (double Peak, double Rms) Level(int channel, int[] keys, float volume, double strumMs = 0)
    {
        var e = new SoundEngine(AudioTests.Font.Value, 48000) { Gain = volume };
        e.PlayOnce(Arranger.Chord(keys, channel, strumMs));
        var (l, r) = e.RenderOffline(2.0);
        double peak = 0, sum = 0;
        for (int i = 0; i < l.Length; i++) { peak = Math.Max(peak, Math.Max(Math.Abs(l[i]), Math.Abs(r[i]))); sum += l[i] * l[i] + r[i] * r[i]; }
        return (20 * Math.Log10(peak), 20 * Math.Log10(Math.Sqrt(sum / (2 * l.Length))));
    }

    [Fact]
    public void Default_volume_is_loud_enough_for_a_phone()
    {
        // default volume (80 %): a piano triad peaks between −6 and −1 dBFS; before the make-up gain it was −19.8
        var (peak, _) = Level(0, new[] { 48, 60, 64, 67 }, 0.8f);
        Assert.InRange(peak, -6, -0.99);
        // a single note is well above the old −27.8 dBFS
        Assert.True(Level(0, new[] { 60 }, 0.8f).Peak > -12);
    }

    [Fact]
    public void Nothing_ever_goes_over_the_ceiling()
    {
        // 12 notes at full volume, struck at once on three channels: the limiter holds −1 dBFS
        var e = new SoundEngine(AudioTests.Font.Value, 48000) { Gain = 1f };
        e.PlayOnce(Arranger.Chord(new[] { 36, 43, 48, 52, 55, 60, 64, 67, 72, 76, 79, 84 }, 0, 0, velocity: 127));
        e.PlayOnce(Arranger.Chord(new[] { 40, 47, 52, 56, 59, 64 }, 1, 0, velocity: 127));
        e.PlayOnce(Arranger.Chord(new[] { 28, 36 }, 2, 0, velocity: 127));
        var (l, r) = e.RenderOffline(1.5);
        float max = 0;
        for (int i = 0; i < l.Length; i++) max = Math.Max(max, Math.Max(Math.Abs(l[i]), Math.Abs(r[i])));
        Assert.True(max <= SoundEngine.Ceiling + 1e-6f, $"peak {20 * Math.Log10(max):0.00} dBFS");
        Assert.True(e.LimiterReductionDb < 0);   // it really was limiting
    }
}
