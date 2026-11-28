using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Tonnetz.App.Audio;
using Tonnetz.App.Services;
using Tonnetz.App.ViewModels;
using Xunit;

namespace Tonnetz.App.Tests;

public sealed class FakeMidiInput : IMidiInput
{
    public List<string> Names { get; } = new() { "Arturia MiniLab mkII", "Roland GO:KEYS" };
    public IReadOnlyList<string> Devices => Names;
    public string? Current { get; private set; }
    public void Refresh() => DevicesChanged?.Invoke();
    public bool Open(string device) { if (!Names.Contains(device)) return false; Current = device; return true; }
    public void Close() => Current = null;
    public event Action<byte[], int, int>? Received;
    public event Action? DevicesChanged;
    public void Send(params byte[] b) => Received?.Invoke(b, 0, b.Length);
    public void Dispose() { }
}

public class MidiTests
{
    private static (List<string> Log, MidiParser P) Parser()
    {
        var log = new List<string>();
        var p = new MidiParser();
        p.NoteOn += (k, v) => log.Add($"on {k} {v}");
        p.NoteOff += k => log.Add($"off {k}");
        p.Sustain += d => log.Add($"sus {d}");
        return (log, p);
    }

    [Fact]
    public void Parses_running_status_velocity_zero_and_skips_realtime_and_sysex()
    {
        var (log, p) = Parser();
        // note on C4 (running status: E4, G4 follow without a status byte), clock bytes in the middle,
        // a sysex message, then note-on velocity 0 = off, an explicit note off, and the sustain pedal
        p.Feed(new byte[] { 0x90, 60, 100, 64, 90, 0xF8, 67, 80, 0xF0, 0x7E, 0x01, 0xF7, 0x90, 60, 0, 0x80, 64, 40, 0xB0, 64, 127 });
        Assert.Equal(new[] { "on 60 100", "on 64 90", "on 67 80", "off 60", "off 64", "sus True" }, log);
    }

    [Fact]
    public void A_message_split_across_packets_is_joined()
    {
        var (log, p) = Parser();
        p.Feed(new byte[] { 0x91, 48 });
        p.Feed(new byte[] { 70 });
        Assert.Equal(new[] { "on 48 70" }, log);
    }

    [AvaloniaFact]
    public void The_last_chord_stays_after_letting_go_and_a_new_one_replaces_it()
    {
        var fake = new FakeMidiInput();
        var kb = new MidiKeyboard(() => fake, null);
        kb.AutoConnect();
        Assert.Equal("Arturia MiniLab mkII", kb.Current);
        fake.Send(0x90, 60, 90, 0x90, 64, 90, 0x90, 67, 90);
        fake.Send(0x80, 60, 0, 0x80, 64, 0, 0x80, 67, 0);
        Assert.Empty(kb.Down);
        Assert.Equal(new[] { 60, 64, 67 }, kb.LastChord);
        fake.Send(0x90, 57, 90);
        Assert.Equal(new[] { 57 }, kb.LastChord);
        Assert.Equal("C4 E4 G4  →  C", MidiKeyboard.Describe(new[] { 60, 64, 67 }));
    }

    [AvaloniaFact]
    public void Identify_names_what_is_played_on_the_keyboard()
    {
        var fake = new FakeMidiInput();
        var kb = new MidiKeyboard(() => fake, null);
        var vm = new MainViewModel(new ProgressionStore(null), null, kb);
        Assert.Equal("Arturia MiniLab mkII", vm.MidiDevice);
        Assert.Contains("Arturia", vm.MidiStatus);
        vm.OpenIdentifyCommand.Execute(null);
        var id = Assert.IsType<IdentifyViewModel>(vm.Overlay);
        // A2 C4 E4 G4 (low bass on a big keyboard) → moved up by octaves into the dialog's C3–B5
        fake.Send(0x90, 45, 80, 0x90, 60, 80, 0x90, 64, 80, 0x90, 67, 80);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Am7", id.TopSymbol);
        Assert.Equal(57, id.BassMidi);
        Assert.Contains("Am7", vm.MidiHeld);
        // switching device and the monitor setting are saved with the sound settings
        vm.MidiDevice = "Roland GO:KEYS";
        Assert.Equal("Roland GO:KEYS", kb.Current);
        vm.MidiMonitor = false;
        Assert.False(kb.Monitor);
    }

    [AvaloniaFact]
    public void Without_midi_support_the_tab_says_so()
    {
        var vm = new MainViewModel(new ProgressionStore(null), null, new MidiKeyboard(null, null));
        Assert.False(vm.MidiSupported);
        Assert.Contains("MIDI", vm.MidiStatus);
    }
}
