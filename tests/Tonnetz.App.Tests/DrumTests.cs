using Avalonia.Headless.XUnit;
using Tonnetz.App.Audio;
using Tonnetz.App.Services;
using Tonnetz.App.ViewModels;
using Xunit;

namespace Tonnetz.App.Tests;

/// <summary>
/// The drums: exact beat positions of the grooves, swing, fills, crashes, the count-in (on the engine's samples),
/// that the kits really sound different, and that the settings are kept.
/// </summary>
public class DrumTests
{
    private const int Rate = 48000;
    private static readonly DrumSettings Plain = new(FillAtEnd: false, Crash: false);

    private static double[] At(IEnumerable<PlannedNote> notes, int key) =>
        notes.Where(n => n.Key == key).Select(n => Math.Round(n.Beat, 4)).ToArray();

    [Fact]
    public void Rock_is_kick_on_1_and_3_snare_on_2_and_4_hats_on_eighths()
    {
        var notes = Drums.Bars(new[] { 4.0 }, Plain);
        Assert.Equal(new[] { 0, 2, 2.5 }, At(notes, GmDrum.Kick));
        Assert.Equal(new[] { 1.0, 3.0 }, At(notes, GmDrum.Snare));
        Assert.Equal(new[] { 0, 0.5, 1, 1.5, 2, 2.5, 3, 3.5 }, At(notes, GmDrum.ClosedHat));
        Assert.All(notes, n => Assert.Equal(Channels.Drums, n.Channel));
        // beats are louder than off-beats
        var hats = notes.Where(n => n.Key == GmDrum.ClosedHat).ToList();
        Assert.True(hats[0].Velocity > hats[1].Velocity + 10);
    }

    [Theory]
    [InlineData(0.5, 0.5)]
    [InlineData(0.66, 0.66)]
    [InlineData(0.75, 0.75)]
    public void Swing_moves_the_off_beat_eighth(double swing, double offBeat)
    {
        var notes = Drums.Bars(new[] { 4.0 }, Plain with { Swing = swing });
        var hats = At(notes, GmDrum.ClosedHat);
        Assert.Equal(new[] { 0, offBeat, 1, 1 + offBeat, 2, 2 + offBeat, 3, 3 + offBeat }.Select(b => Math.Round(b, 4)), hats);
        // sixteenths around it: halfway on each side
        Assert.Equal(swing / 2, Drums.SwungBeat(1, swing), 6);
        Assert.Equal(swing + (1 - swing) / 2, Drums.SwungBeat(3, swing), 6);
    }

    [Fact]
    public void The_last_bar_fills_into_bar_1_and_bar_1_has_a_crash()
    {
        var notes = Drums.Bars(new[] { 4.0, 4, 4, 4 }, new DrumSettings());
        // the fill: one beat of sixteenths around the kit at the end of bar 4 (beats 15 … 16), getting louder
        var fill = notes.Where(n => n.Beat >= 15 && n.Key != GmDrum.Kick).ToList();
        Assert.Equal(new[] { GmDrum.Snare, GmDrum.HighTom, GmDrum.MidTom, GmDrum.FloorTom }, fill.Select(n => n.Key));
        Assert.Equal(new[] { 15, 15.25, 15.5, 15.75 }, fill.Select(n => Math.Round(n.Beat, 4)));
        Assert.True(fill[^1].Velocity > fill[0].Velocity);
        Assert.DoesNotContain(notes, n => n.Beat >= 15 && n.Key == GmDrum.ClosedHat);   // the groove stops for the fill
        // no fill anywhere else
        Assert.DoesNotContain(notes, n => n.Beat < 15 && n.Key is GmDrum.HighTom or GmDrum.MidTom or GmDrum.FloorTom);
        // the crash on bar 1 replaces its first hat
        Assert.Equal(new[] { 0.0 }, At(notes, GmDrum.Crash));
        Assert.DoesNotContain(notes, n => n.Beat == 0 && n.Key == GmDrum.ClosedHat);
    }

    [Fact]
    public void Fills_every_4_bars_are_followed_by_a_crash()
    {
        var notes = Drums.Bars(Enumerable.Repeat(4.0, 8).ToList(), new DrumSettings(FillEvery: 4, FillAtEnd: false));
        var toms = notes.Where(n => n.Key == GmDrum.FloorTom).Select(n => Math.Floor(n.Beat / 4)).Distinct();
        Assert.Equal(new[] { 3.0, 7.0 }, toms);                       // bars 4 and 8
        Assert.Equal(new[] { 0.0, 16.0 }, At(notes, GmDrum.Crash));   // bar 1, and bar 5 after the first fill
    }

    [Fact]
    public void Busy_fills_take_two_beats_soft_fills_play_eighths()
    {
        var busy = Drums.Bars(new[] { 4.0, 4 }, new DrumSettings(Intensity: DrumIntensity.Busy));
        Assert.Equal(8, busy.Count(n => n.Beat >= 6 && n.Key is GmDrum.Snare or GmDrum.HighTom or GmDrum.MidTom or GmDrum.FloorTom));
        var soft = Drums.Bars(new[] { 4.0, 4 }, new DrumSettings(Intensity: DrumIntensity.Soft));
        Assert.Equal(new[] { 7, 7.5 }, soft.Where(n => n.Beat >= 7 && n.Key != GmDrum.Kick).Select(n => Math.Round(n.Beat, 4)));
    }

    [Fact]
    public void Soft_uses_the_side_stick_and_eighth_hats_busy_plays_sixteenths_and_an_open_hat()
    {
        var soft = Drums.Bars(new[] { 4.0 }, Plain with { Intensity = DrumIntensity.Soft, Style = DrumStyle.Pop });
        Assert.Empty(At(soft, GmDrum.Snare));
        Assert.Equal(new[] { 1.0, 3.0 }, At(soft, GmDrum.SideStick));
        Assert.Equal(new[] { 0, 0.5, 1, 1.5, 2, 2.5, 3, 3.5 }, At(soft, GmDrum.ClosedHat));
        Assert.True(soft.Max(n => n.Velocity) < 100);

        var busy = Drums.Bars(new[] { 4.0 }, Plain with { Intensity = DrumIntensity.Busy });
        Assert.Equal(15, At(busy, GmDrum.ClosedHat).Length);           // sixteenths, but …
        Assert.Equal(new[] { 3.5 }, At(busy, GmDrum.OpenHat));         // … the "and" of 4 opens
    }

    [Fact]
    public void Every_style_stays_in_its_bars()
    {
        var bars = new[] { 4.0, 3, 2, 4 };
        foreach (var style in Enum.GetValues<DrumStyle>())
            foreach (var intensity in Enum.GetValues<DrumIntensity>())
            {
                var notes = Drums.Bars(bars, new DrumSettings(style, intensity, DrumStyleOption.Of(style).Swing, FillEvery: 2));
                Assert.NotEmpty(notes);
                Assert.All(notes, n => Assert.InRange(n.Beat, 0, bars.Sum() - 0.1));   // the last sixteenth, swung, is at most 7/8 of a beat in
                Assert.All(notes, n => Assert.InRange(n.Velocity, 1, 127));
                Assert.Equal(notes.OrderBy(n => n.Beat).Select(n => n.Beat), notes.Select(n => n.Beat));
            }
    }

    [Fact]
    public void A_waltz_is_kick_on_1_and_hats_on_every_beat()
    {
        var notes = Drums.Bars(new[] { 3.0, 3 }, Plain with { Style = DrumStyle.Waltz });
        Assert.Equal(new[] { 0.0, 3.0 }, At(notes, GmDrum.Kick));
        Assert.Equal(new[] { 0.0, 1, 2, 3, 4, 5 }, At(notes, GmDrum.ClosedHat));
    }

    [Fact]
    public void The_grid_shows_one_bar_of_the_groove()
    {
        var grid = Drums.Grid(DrumStyle.Rock, DrumIntensity.Groove);
        Assert.Equal(3, grid.Count);
        Assert.All(grid, r => Assert.Equal(16, r.Steps.Count));
        var kick = grid.Single(r => r.Row == DrumRow.Kick).Steps;
        Assert.Equal(new[] { 0, 8, 10 }, Enumerable.Range(0, 16).Where(i => kick[i] > 0));
        Assert.Equal(12, Drums.Grid(DrumStyle.Waltz, DrumIntensity.Groove)[0].Steps.Count);
    }

    [Fact]
    public void Drums_play_under_the_chords_without_changing_the_bars()
    {
        var bars = new[] { new PlayBar(new[] { 48, 52, 55 }, 4), new PlayBar(new[] { 53, 57, 60 }, 4) };
        var without = Arranger.Progression(bars, Channels.Guitar, 100, Rhythm.Strum, 18, click: false);
        var with = Arranger.Progression(bars, Channels.Guitar, 100, Rhythm.Strum, 18, click: false, new DrumSettings());
        Assert.Equal(without.LengthBeats, with.LengthBeats);
        Assert.Equal(without.Markers, with.Markers);
        Assert.Equal(without.Notes, with.Notes.Where(n => n.Channel != Channels.Drums));
        Assert.Contains(with.Notes, n => n.Channel == Channels.Drums && n.Key == GmDrum.Kick);
    }

    // ───────────────────────── on the engine ─────────────────────────

    private static SoundEngine NewEngine() => new(AudioTests.Font.Value, Rate) { Gain = 1 };

    [Fact]
    public void The_count_in_plays_once_before_bar_1_and_loops_skip_it()
    {
        var engine = NewEngine();
        var bars = new List<long>();
        engine.BarStarted += b => { if (b == 0) bars.Add(engine.SamplesRendered); };
        // 120 BPM: a beat is 24 000 samples; 4 beats of count-in, then a 2-beat progression, looping
        var plan = Arranger.Progression(new[] { new PlayBar(new[] { 60 }, 2) }, Channels.Piano, 120, Rhythm.WholeBar, 0, false);
        engine.PlaySequence(plan, loop: true, Drums.CountIn(120, 4));
        engine.RenderOffline(0.01);
        Assert.InRange(engine.SequenceBeat()!.Value, -4.0, -3.9);               // counting in
        var (left, _) = engine.RenderOffline(2.0);
        int stick = Array.FindIndex(left, v => Math.Abs(v) > 1e-3f);
        Assert.InRange(stick, 0, Rate / 50);                                      // the sticks sound right away
        engine.RenderOffline(2.1);
        Assert.Equal(new[] { 96000L, 144000L }, bars.Take(2));                   // bar 1 after 4 beats, then every 2 beats
        Assert.InRange(engine.SequenceBeat()!.Value, 0, 2);
    }

    private static float[] Hit(int kit, int key)
    {
        var engine = NewEngine();
        engine.SetProgram(Channels.Drums, kit);
        engine.PlayOnce(new PlaybackPlan(new[] { new PlannedNote(0, 0.25, Channels.Drums, key, 110) }, Array.Empty<PlannedMarker>(), 1, 60));
        return engine.RenderOffline(0.4).Left;
    }

    private static double Rms(float[] x) => Math.Sqrt(x.Average(v => (double)v * v));

    [Fact]
    public void Every_kit_sounds_and_the_kits_sound_different()
    {
        var standard = Hit(0, GmDrum.Kick);
        foreach (var kit in DrumKitOption.All)
        {
            var kick = Hit(kit.Program, GmDrum.Kick);
            Assert.True(Rms(kick) > 1e-3, $"{kit.Name}: the kick sounds");
            if (kit.Program != 0)
            {
                double diff = Math.Sqrt(kick.Zip(standard).Average(p => Math.Pow(p.First - p.Second, 2)));
                Assert.True(diff > Rms(standard) * 0.1, $"{kit.Name} sounds different from Standard");
            }
        }
        Assert.True(Rms(Hit(0, GmDrum.Sticks)) > 1e-4, "the count-in sticks sound");
    }

    [Fact]
    public void Midi_export_includes_the_drums_on_channel_10()
    {
        var bars = new[] { new PlayBar(new[] { 48, 52, 55 }, 4) };
        var plan = Arranger.Progression(bars, Channels.Piano, 100, Rhythm.WholeBar, 0, click: false, new DrumSettings());
        var bytes = MidiFileWriter.Write(plan, new Dictionary<int, int> { [Channels.Piano] = 0, [Channels.Drums] = 8 }, "Drums");
        bool HasPair(byte a, byte b) => Enumerable.Range(0, bytes.Length - 1).Any(i => bytes[i] == a && bytes[i + 1] == b);
        Assert.True(HasPair(0xC9, 8), "the kit is a program change on channel 10");
        Assert.True(HasPair(0x99, (byte)GmDrum.Kick), "a kick note-on on channel 10");
    }

    // ───────────────────────── the view model ─────────────────────────

    [AvaloniaFact]
    public void Drum_settings_are_kept_and_the_plan_follows_them()
    {
        string dir = Path.Combine(Path.GetTempPath(), "tootnote-drums-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "session.json");
            var vm = new MainViewModel(new ProgressionStore(path));
            Assert.DoesNotContain(vm.BuildProgressionPlan(click: false).Notes, n => n.Channel == Channels.Drums);

            vm.PickDrumStyleCommand.Execute(DrumStyleOption.Of(DrumStyle.Shuffle));
            Assert.True(vm.DrumsOn);
            Assert.Equal(66, vm.Swing, 1);                                     // the style brings its feel
            vm.Swing = 60;
            vm.DrumIntensity = 2;
            vm.SelectedDrumKit = DrumKitOption.All.First(k => k.Name == "Jazz");
            vm.FillEvery4 = true;
            vm.CountIn = false;
            vm.DrumVolume = 55;
            Assert.Contains(vm.BuildProgressionPlan(click: false).Notes, n => n.Channel == Channels.Drums);
            Assert.Equal("Shuffle", vm.DrumsText);

            var again = new MainViewModel(new ProgressionStore(path));
            Assert.True(again.DrumsOn);
            Assert.Equal(DrumStyle.Shuffle, again.SelectedDrumStyle.Style);
            Assert.Equal(60, again.Swing, 1);
            Assert.Equal(2, again.DrumIntensity);
            Assert.Equal(32, again.SelectedDrumKit.Program);
            Assert.True(again.FillEvery4);
            Assert.False(again.CountIn);
            Assert.Equal(55, again.DrumVolume, 1);
            Assert.Equal(new DrumSettings(DrumStyle.Shuffle, DrumIntensity.Busy, 0.6, 4, true, true), again.CurrentDrums);
        }
        finally { Directory.Delete(dir, true); }
    }
}
