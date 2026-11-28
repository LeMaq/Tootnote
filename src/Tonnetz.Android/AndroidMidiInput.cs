using Android.Content;
using Android.Media.Midi;
using Android.OS;
using Tonnetz.App.Audio;

namespace Tonnetz.Android;

/// <summary>
/// Android MIDI input (android.media.midi, Android 6+): USB keyboards (class-compliant) and Bluetooth MIDI devices that
/// are paired. Needs no permission; plugging a device in or out is reported by the system.
/// </summary>
public sealed class AndroidMidiInput : IMidiInput
{
    private readonly MidiManager? _manager;
    private readonly Handler _handler = new(Looper.MainLooper!);
    private MidiDeviceInfo[] _infos = Array.Empty<MidiDeviceInfo>();
    private MidiDevice? _device;
    private MidiOutputPort? _port;
    private readonly Receiver _receiver;

    public AndroidMidiInput(Context context)
    {
        _receiver = new Receiver(this);
        _manager = context.PackageManager?.HasSystemFeature("android.software.midi") == true
            ? (MidiManager?)context.GetSystemService(Context.MidiService) : null;
        _manager?.RegisterDeviceCallback(new Callback(this), _handler);
        Scan();
    }

    public IReadOnlyList<string> Devices => _infos.Select(Name).ToList();
    public string? Current { get; private set; }
    public event Action<byte[], int, int>? Received;
    public event Action? DevicesChanged;

    private static string Name(MidiDeviceInfo info)
    {
        var p = info.Properties;
        string? name = p?.GetString(MidiDeviceInfo.PropertyName) ?? p?.GetString(MidiDeviceInfo.PropertyProduct);
        return string.IsNullOrWhiteSpace(name) ? $"MIDI device {info.Id}" : name;
    }

    // "output ports" are the ports a device sends on: that's what a keyboard plays into
#pragma warning disable CA1422 // GetDevices is deprecated on API 33 in favour of GetDevicesForTransport, still works
    private void Scan() => _infos = _manager?.GetDevices()?.Where(d => d.OutputPortCount > 0).ToArray() ?? Array.Empty<MidiDeviceInfo>();
#pragma warning restore CA1422

    public void Refresh() { Scan(); DevicesChanged?.Invoke(); }

    public bool Open(string device)
    {
        Close();
        var info = _infos.FirstOrDefault(i => Name(i) == device);
        if (info is null || _manager is null) return false;
        Current = device;
        _manager.OpenDevice(info, new Opened(this, info), _handler);
        return true;
    }

    private void OnOpened(MidiDevice? device, MidiDeviceInfo info)
    {
        if (device is null || Current is null) { device?.Close(); return; }
        _device = device;
        _port = device.OpenOutputPort(0);
        _port?.Connect(_receiver);
    }

    public void Close()
    {
        try { _port?.Disconnect(_receiver); _port?.Close(); } catch { }
        try { _device?.Close(); } catch { }
        _port = null;
        _device = null;
        Current = null;
    }

    public void Dispose() => Close();

    private sealed class Receiver(AndroidMidiInput owner) : MidiReceiver
    {
        public override void OnSend(byte[]? msg, int offset, int count, long timestamp)
        {
            if (msg is not null) owner.Received?.Invoke(msg, offset, count);
        }
    }

    private sealed class Opened(AndroidMidiInput owner, MidiDeviceInfo info) : Java.Lang.Object, MidiManager.IOnDeviceOpenedListener
    {
        public void OnDeviceOpened(MidiDevice? device) => owner.OnOpened(device, info);
    }

    private sealed class Callback(AndroidMidiInput owner) : MidiManager.DeviceCallback
    {
        public override void OnDeviceAdded(MidiDeviceInfo? device) => owner.Refresh();
        public override void OnDeviceRemoved(MidiDeviceInfo? device)
        {
            if (device is not null && owner.Current == Name(device)) owner.Close();
            owner.Refresh();
        }
    }
}
