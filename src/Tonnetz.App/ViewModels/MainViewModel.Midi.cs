using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tonnetz.App.Audio;
using Tonnetz.App.Localization;
using Tonnetz.App.Services;

namespace Tonnetz.App.ViewModels;

/// <summary>The MIDI keyboard: which device, whether the app plays it, and what is being held (named live).</summary>
public partial class MainViewModel
{
    private readonly MidiKeyboard? _midi;
    private bool _midiSyncing;

    public bool MidiSupported => _midi?.IsSupported == true;
    [ObservableProperty] public partial IReadOnlyList<string> MidiDevices { get; set; } = Array.Empty<string>();
    [ObservableProperty] public partial string? MidiDevice { get; set; }
    [ObservableProperty] public partial bool MidiMonitor { get; set; } = true;
    [ObservableProperty] public partial string MidiStatus { get; set; } = "";
    [ObservableProperty] public partial string MidiHeld { get; set; } = "";
    public bool HasMidiDevices => MidiDevices.Count > 0;

    private void StartMidi(SoundSettings s)
    {
        MidiMonitor = s.MidiMonitor;
        if (_midi is null) { UpdateMidiStatus(); return; }
        _midi.Preferred = s.MidiDevice;
        _midi.Monitor = MidiMonitor;
        _midi.DevicesChanged += OnMidiDevicesChanged;
        _midi.Changed += OnMidiChanged;
        _midi.AutoConnect();
        OnMidiDevicesChanged();
    }

    private void OnMidiDevicesChanged()
    {
        if (_midi is null) return;
        _midiSyncing = true;
        MidiDevices = _midi.Devices;
        MidiDevice = _midi.Current;
        _midiSyncing = false;
        OnPropertyChanged(nameof(HasMidiDevices));
        UpdateMidiStatus();
    }

    internal void UpdateMidiStatus()
    {
        MidiStatus = !MidiSupported ? L.T("This device can’t use MIDI keyboards.")
            : _midi!.Current is { } cur ? L.F("Connected: {0}", cur)
            : MidiDevices.Count == 0 ? L.T("No MIDI keyboard found. Plug one in (USB) and it connects by itself.")
            : L.T("Pick a keyboard.");
    }

    partial void OnMidiDeviceChanged(string? value)
    {
        if (_midiSyncing || _midi is null) return;
        _midi.Connect(value);
        Save();
    }

    partial void OnMidiMonitorChanged(bool value)
    {
        if (_midi is not null) _midi.Monitor = value;
        SettingsChanged(replan: false);
    }

    [RelayCommand] private void RefreshMidi() => _midi?.Refresh();

    /// <summary>The chord just played on the keyboard (the keys pressed since none was down).</summary>
    public IReadOnlyList<int> MidiChord => _midi?.LastChord ?? Array.Empty<int>();

    /// <summary>Raised on the UI thread whenever keys go down or up on the MIDI keyboard.</summary>
    public event Action? MidiChanged;

    private void OnMidiChanged()
    {
        if (_midi is null) return;
        var down = _midi.Down;
        MidiHeld = MidiKeyboard.Describe(down.Count > 0 ? down : _midi.LastChord);
        MidiChanged?.Invoke();
    }
}
