using Android.Media;
using Tonnetz.App.Audio;

namespace Tonnetz.Android;

/// <summary>
/// Android output: a streaming <see cref="AudioTrack"/> of 32-bit float stereo at the device's native output rate,
/// in low-latency performance mode (Android 8+), fed by a dedicated high-priority thread with blocking writes.
/// </summary>
public sealed class AndroidAudioOutput : IAudioOutput
{
    private const int FramesPerWrite = 256;
    private readonly AudioTrack _track;
    private Thread? _thread;
    private volatile bool _running;

    public AndroidAudioOutput(global::Android.Content.Context context)
    {
        var manager = (AudioManager?)context.GetSystemService(global::Android.Content.Context.AudioService);
        SampleRate = int.TryParse(manager?.GetProperty(AudioManager.PropertyOutputSampleRate), out var rate) && rate > 0 ? rate : 48000;

        int minBytes = AudioTrack.GetMinBufferSize(SampleRate, ChannelOut.Stereo, Encoding.PcmFloat);
        int bufferBytes = Math.Max(minBytes, FramesPerWrite * 2 * 4 * 4);
        var builder = new AudioTrack.Builder()
            .SetAudioAttributes(new AudioAttributes.Builder()
                .SetUsage(AudioUsageKind.Media)!
                .SetContentType(AudioContentType.Music)!
                .Build()!)
            .SetAudioFormat(new AudioFormat.Builder()
                .SetEncoding(Encoding.PcmFloat)!
                .SetSampleRate(SampleRate)!
                .SetChannelMask(ChannelOut.Stereo)!
                .Build()!)
            .SetTransferMode(AudioTrackMode.Stream)
            .SetBufferSizeInBytes(bufferBytes);
        if (OperatingSystem.IsAndroidVersionAtLeast(26)) builder.SetPerformanceMode(AudioTrackPerformanceMode.LowLatency);
        _track = builder.Build();
        BufferFrames = bufferBytes / 8;
    }

    public int SampleRate { get; }
    public int BufferFrames { get; }

    /// <summary>The track's buffer plus one write block; the device adds its own, unknown, part.</summary>
    public double LatencySeconds => (BufferFrames + FramesPerWrite) / (double)SampleRate;

    public string Description =>
        $"AudioTrack{(OperatingSystem.IsAndroidVersionAtLeast(26) ? " low-latency" : "")} · {SampleRate:N0} Hz · {BufferFrames} frames ({BufferFrames * 1000.0 / SampleRate:0.0} ms)";

    public void Start(IAudioSource source)
    {
        _running = true;
        _track.Play();
        _thread = new Thread(() => Pump(source)) { IsBackground = true, Name = "Tootnote audio", Priority = ThreadPriority.Highest };
        _thread.Start();
    }

    private void Pump(IAudioSource source)
    {
        global::Android.OS.Process.SetThreadPriority(global::Android.OS.ThreadPriority.UrgentAudio);
        var left = new float[FramesPerWrite];
        var right = new float[FramesPerWrite];
        var interleaved = new float[FramesPerWrite * 2];
        while (_running)
        {
            try { source.Render(left, right); }
            catch { Array.Clear(left); Array.Clear(right); }
            for (int i = 0; i < FramesPerWrite; i++)
            {
                interleaved[2 * i] = left[i];
                interleaved[2 * i + 1] = right[i];
            }
            _track.Write(interleaved, 0, interleaved.Length, WriteMode.Blocking);
        }
    }

    public void Dispose()
    {
        _running = false;
        _thread?.Join(500);
        try { _track.Stop(); } catch { }
        _track.Release();
    }
}
