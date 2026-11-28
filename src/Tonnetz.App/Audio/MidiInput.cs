using Avalonia.Threading;
using Tonnetz.Theory;

namespace Tonnetz.App.Audio;

/// <summary>A platform's MIDI input ports (Windows: winmm via NAudio; Android: android.media.midi).</summary>
public interface IMidiInput : IDisposable
{
    /// <summary>Names of the input devices that are plugged in now.</summary>
    IReadOnlyList<string> Devices { get; }
    /// <summary>The open device, or null.</summary>
    string? Current { get; }
    /// <summary>Looks for devices again (raises <see cref="DevicesChanged"/> if the list changed).</summary>
    void Refresh();
    bool Open(string device);
    void Close();
    /// <summary>Raw MIDI bytes as they arrive (any thread). May hold several messages, or use running status.</summary>
    event Action<byte[], int, int>? Received;
    /// <summary>A device was plugged in or out (any thread).</summary>
    event Action? DevicesChanged;
}

public static class MidiPlatform
{
    /// <summary>Set by the platform host before the app starts; null where there is no MIDI support.</summary>
    public static Func<IMidiInput>? Create { get; set; }
}

/// <summary>
/// Turns a MIDI byte stream into note on / off and sustain events: handles running status, several messages per packet,
/// note-on with velocity 0 (= note off), and skips system-exclusive and real-time bytes (clock, active sensing).
/// </summary>
public sealed class MidiParser
{
    private int _status, _first = -1;

    public event Action<int, int>? NoteOn;       // key, velocity 1–127
    public event Action<int>? NoteOff;           // key
    public event Action<bool>? Sustain;          // CC 64 ≥ 64 = down
    public event Action? AllNotesOff;            // CC 120 / 123

    public void Feed(ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes)
        {
            if (b >= 0xF8) continue;                       // real-time: may appear anywhere, never breaks running status
            if (b >= 0x80)
            {
                _status = b < 0xF0 ? b : 0;                // system common / sysex cancel running status
                _first = -1;
                continue;
            }
            if (_status == 0) continue;                    // data of sysex or of a message we don't track
            int kind = _status & 0xF0;
            if (kind is 0xC0 or 0xD0) continue;            // one-byte messages we ignore (program, channel pressure)
            if (_first < 0) { _first = b; continue; }
            Dispatch(kind, _first, b);
            _first = -1;                                   // running status: the next data byte starts a new message
        }
    }

    private void Dispatch(int kind, int d1, int d2)
    {
        switch (kind)
        {
            case 0x90 when d2 > 0: NoteOn?.Invoke(d1, d2); break;
            case 0x90:
            case 0x80: NoteOff?.Invoke(d1); break;
            case 0xB0 when d1 == 64: Sustain?.Invoke(d2 >= 64); break;
            case 0xB0 when d1 is 120 or 123: AllNotesOff?.Invoke(); break;
        }
    }
}

/// <summary>
/// The MIDI keyboard: which keys are down, what they sound like (played live through the synth on its own channel,
/// with the piano sound), and the last chord played — the keys pressed since the moment no key was down, so a chord
/// stays named after you let go. Events arrive on the UI thread.
/// </summary>
public sealed class MidiKeyboard : IDisposable
{
    public static MidiKeyboard Shared { get; } = new(MidiPlatform.Create, SoundService.Shared);

    private readonly IMidiInput? _input;
    private readonly SoundService? _sound;
    private readonly MidiParser _parser = new();
    private readonly object _gate = new();
    private readonly SortedSet<int> _down = new();
    private readonly SortedSet<int> _chord = new();
    private bool _chordDone;
    private Func<IMidiInput>? _factory;

    public MidiKeyboard(Func<IMidiInput>? factory, SoundService? sound)
    {
        _factory = factory;
        _sound = sound;
        _parser.NoteOn += OnNoteOn;
        _parser.NoteOff += OnNoteOff;
        _parser.Sustain += down => { if (Monitor) _sound?.Engine?.LiveSustain(down); };
        _parser.AllNotesOff += () => { lock (_gate) _down.Clear(); _sound?.Engine?.LiveAllOff(); Raise(); };
    }

    private IMidiInput? Input
    {
        get
        {
            if (_inputCreated || _factory is null) return _inputInstance;
            _inputCreated = true;
            try
            {
                _inputInstance = _factory();
                _inputInstance.Received += (b, o, c) => { lock (_parser) _parser.Feed(b.AsSpan(o, c)); };
                _inputInstance.DevicesChanged += () => Dispatcher.UIThread.Post(OnDevicesChanged);
            }
            catch { _inputInstance = null; }
            return _inputInstance;
        }
    }
    private IMidiInput? _inputInstance;
    private bool _inputCreated;

    /// <summary>For tests: feed bytes as if they came from a device.</summary>
    public void Feed(params byte[] bytes) { lock (_parser) _parser.Feed(bytes); }

    public bool IsSupported => Input is not null;
    public IReadOnlyList<string> Devices => Input?.Devices ?? Array.Empty<string>();
    public string? Current => Input?.Current;
    /// <summary>Play what comes in through the app's synth (off when the keyboard has its own speakers).</summary>
    public bool Monitor { get; set; } = true;
    /// <summary>The device to reconnect to (saved with the session); null = the first one found.</summary>
    public string? Preferred { get; set; }

    /// <summary>Keys down or the last chord changed (UI thread).</summary>
    public event Action? Changed;
    /// <summary>The device list or the connection changed (UI thread).</summary>
    public event Action? DevicesChanged;

    public IReadOnlyList<int> Down { get { lock (_gate) return _down.ToList(); } }
    public IReadOnlyList<int> LastChord { get { lock (_gate) return _chord.ToList(); } }

    /// <summary>Opens the preferred device, or the first one, if nothing is open.</summary>
    public void AutoConnect()
    {
        var input = Input;
        if (input is null || input.Current is not null) return;
        var devices = input.Devices;
        var pick = devices.FirstOrDefault(d => d == Preferred) ?? devices.FirstOrDefault();
        if (pick is not null) input.Open(pick);
        DevicesChanged?.Invoke();
    }

    public void Connect(string? device)
    {
        var input = Input;
        if (input is null) return;
        if (device is null) { input.Close(); Preferred = null; }
        else if (input.Open(device)) Preferred = device;
        DevicesChanged?.Invoke();
    }

    public void Refresh() { Input?.Refresh(); AutoConnect(); DevicesChanged?.Invoke(); }

    private void OnDevicesChanged()
    {
        if (Input is { Current: { } cur } i && !i.Devices.Contains(cur)) i.Close();
        AutoConnect();
        DevicesChanged?.Invoke();
    }

    private void OnNoteOn(int key, int velocity)
    {
        lock (_gate)
        {
            if (_down.Count == 0 && _chordDone) { _chord.Clear(); _chordDone = false; }
            _down.Add(key);
            _chord.Add(key);
        }
        if (Monitor) _sound?.Engine?.LiveNoteOn(key, velocity);
        Raise();
    }

    private void OnNoteOff(int key)
    {
        lock (_gate)
        {
            _down.Remove(key);
            if (_down.Count == 0) _chordDone = true;
        }
        _sound?.Engine?.LiveNoteOff(key);
        Raise();
    }

    private void Raise()
    {
        if (Dispatcher.UIThread.CheckAccess()) Changed?.Invoke();
        else Dispatcher.UIThread.Post(() => Changed?.Invoke());
    }

    /// <summary>"C4 E4 G4 — C" for the keys down (or the last chord).</summary>
    public static string Describe(IReadOnlyList<int> keys)
    {
        if (keys.Count == 0) return "";
        var pitches = keys.Select(k => Pitch.FromMidi(k, SpellingPreference.Flats)).ToList();
        string notes = string.Join(" ", pitches.Select(p => p.Name));
        var match = pitches.Count >= 2 ? ChordIdentifier.Identify(pitches, max: 1) : Array.Empty<ChordMatch>();
        return match.Count > 0 ? $"{notes}  →  {match[0].Chord.Symbol}" : notes;
    }

    public void Dispose() => _inputInstance?.Dispose();
}
