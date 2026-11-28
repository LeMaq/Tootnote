using System.Runtime.Versioning;
using Tonnetz.App.Audio;

namespace Tonnetz.Desktop;

/// <summary>
/// Linux MIDI input through ALSA's raw MIDI devices (/dev/snd/midiC&lt;card&gt;D&lt;device&gt;): a USB keyboard appears there
/// as a file that streams MIDI bytes, so no native library is needed. The device name comes from /proc/asound.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class LinuxMidiInput : IMidiInput
{
    private (string Name, string Path)[] _devices = Array.Empty<(string, string)>();
    private FileStream? _stream;
    private Thread? _reader;
    private volatile bool _open;
    private readonly Timer _poll;

    public LinuxMidiInput()
    {
        _devices = Scan();
        _poll = new Timer(_ => Refresh(), null, 2000, 2000);
    }

    public IReadOnlyList<string> Devices => _devices.Select(d => d.Name).ToList();
    public string? Current { get; private set; }
    public event Action<byte[], int, int>? Received;
    public event Action? DevicesChanged;

    private static (string, string)[] Scan()
    {
        try
        {
            return Directory.GetFiles("/dev/snd", "midiC*D*").Order().Select(path =>
            {
                string file = Path.GetFileName(path);                 // midiC1D0
                string card = file[5..file.IndexOf('D')];
                string name = File.Exists($"/proc/asound/card{card}/id") ? File.ReadAllText($"/proc/asound/card{card}/id").Trim() : file;
                return ($"{name} ({file})", path);
            }).ToArray();
        }
        catch { return Array.Empty<(string, string)>(); }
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
        var found = _devices.FirstOrDefault(d => d.Name == device);
        if (found.Path is null) return false;
        try { _stream = new FileStream(found.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1); }
        catch { return false; }        // usually: the user is not in the "audio" group
        _open = true;
        Current = device;
        var stream = _stream;
        _reader = new Thread(() =>
        {
            var buf = new byte[256];
            try
            {
                while (_open)
                {
                    int n = stream.Read(buf, 0, buf.Length);
                    if (n <= 0) break;
                    Received?.Invoke(buf, 0, n);
                }
            }
            catch { }                  // unplugged
        }) { IsBackground = true, Name = "Tootnote MIDI" };
        _reader.Start();
        return true;
    }

    public void Close()
    {
        _open = false;
        try { _stream?.Dispose(); } catch { }
        _stream = null;
        Current = null;
    }

    public void Dispose() { _poll.Dispose(); Close(); }
}
