using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Tonnetz.App.Audio;

namespace Tonnetz.Desktop;

/// <summary>
/// Windows MIDI input through winmm (midiIn*), the API every USB MIDI keyboard driver supports. Windows sends no
/// plug-in event to a plain app, so the device list is polled every 2 s.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsMidiInput : IMidiInput
{
    private nint _handle;
    private string[] _devices;
    private readonly Timer _poll;
    private readonly byte[] _buf = new byte[3];
    private readonly MidiInProc _callback;     // kept in a field: winmm calls it after we return

    public WindowsMidiInput()
    {
        _callback = OnMidi;
        _devices = Scan();
        _poll = new Timer(_ => Refresh(), null, 2000, 2000);
    }

    public IReadOnlyList<string> Devices => _devices;
    public string? Current { get; private set; }
    public event Action<byte[], int, int>? Received;
    public event Action? DevicesChanged;

    private static string[] Scan()
    {
        try
        {
            uint n = midiInGetNumDevs();
            var names = new string[n];
            for (uint i = 0; i < n; i++)
                names[i] = midiInGetDevCapsW((nuint)i, out var caps, (uint)Marshal.SizeOf<MidiInCaps>()) == 0 ? caps.Name : $"MIDI {i + 1}";
            return names;
        }
        catch { return Array.Empty<string>(); }
    }

    public void Refresh()
    {
        var now = Scan();
        if (now.SequenceEqual(_devices)) return;
        _devices = now;
        DevicesChanged?.Invoke();
    }

    public bool Open(string device)
    {
        Close();
        int index = Array.IndexOf(_devices, device);
        if (index < 0) return false;
        const uint CallbackFunction = 0x30000;
        if (midiInOpen(out var h, (uint)index, Marshal.GetFunctionPointerForDelegate(_callback), 0, CallbackFunction) != 0) return false;
        _handle = h;
        midiInStart(_handle);
        Current = device;
        return true;
    }

    private void OnMidi(nint handle, uint msg, nint instance, nint param1, nint param2)
    {
        const uint MimData = 0x3C3;
        if (msg != MimData) return;
        uint raw = (uint)param1;
        lock (_buf)
        {
            _buf[0] = (byte)(raw & 0xFF);
            _buf[1] = (byte)((raw >> 8) & 0x7F);
            _buf[2] = (byte)((raw >> 16) & 0x7F);
            Received?.Invoke(_buf, 0, 3);
        }
    }

    public void Close()
    {
        if (_handle == 0) return;
        midiInStop(_handle);
        midiInReset(_handle);
        midiInClose(_handle);
        _handle = 0;
        Current = null;
    }

    public void Dispose() { _poll.Dispose(); Close(); }

    private delegate void MidiInProc(nint handle, uint msg, nint instance, nint param1, nint param2);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MidiInCaps
    {
        public ushort Mid, Pid;
        public uint DriverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        public uint Support;
    }

    [DllImport("winmm.dll")] private static extern uint midiInGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern uint midiInGetDevCapsW(nuint id, out MidiInCaps caps, uint size);
    [DllImport("winmm.dll")] private static extern uint midiInOpen(out nint handle, uint id, nint callback, nint instance, uint flags);
    [DllImport("winmm.dll")] private static extern uint midiInStart(nint handle);
    [DllImport("winmm.dll")] private static extern uint midiInStop(nint handle);
    [DllImport("winmm.dll")] private static extern uint midiInReset(nint handle);
    [DllImport("winmm.dll")] private static extern uint midiInClose(nint handle);
}
