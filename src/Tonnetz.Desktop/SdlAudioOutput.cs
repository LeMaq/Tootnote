using System.Reflection;
using System.Runtime.InteropServices;
using Tonnetz.App.Audio;

namespace Tonnetz.Desktop;

/// <summary>
/// Linux and macOS output through SDL2 (PulseAudio / PipeWire / ALSA on Linux, CoreAudio on macOS): 32-bit float
/// stereo at 48 kHz, fed by a high-priority thread that keeps ~43 ms (2048 frames) queued. The SDL2 library comes
/// with the app (Ultz.Native.SDL).
/// </summary>
public sealed class SdlAudioOutput : IAudioOutput
{
    private const int FramesPerBlock = 256, QueuedFrames = 2048;
    private readonly uint _device;
    private Thread? _thread;
    private volatile bool _running;

    static SdlAudioOutput()
    {
        // the library is called libSDL2-2.0.so(.0) on Linux and libSDL2-2.0.dylib on macOS
        NativeLibrary.SetDllImportResolver(typeof(SdlAudioOutput).Assembly, (name, assembly, path) =>
        {
            if (name != "SDL2") return 0;
            foreach (var candidate in OperatingSystem.IsMacOS()
                         ? new[] { "libSDL2-2.0.dylib", "libSDL2-2.0.0.dylib", "libSDL2.dylib" }
                         : OperatingSystem.IsWindows() ? new[] { "SDL2.dll" } : new[] { "libSDL2-2.0.so", "libSDL2-2.0.so.0", "libSDL2.so" })
                if (NativeLibrary.TryLoad(candidate, assembly, path, out var handle)) return handle;
            return 0;
        });
    }

    public SdlAudioOutput()
    {
        if (SDL_Init(0x10) != 0) throw new InvalidOperationException(Error());       // SDL_INIT_AUDIO
        var want = new AudioSpec { Freq = 48000, Format = 0x8120, Channels = 2, Samples = 512 };   // AUDIO_F32SYS
        _device = SDL_OpenAudioDevice(0, 0, ref want, out var have, 0);              // SDL converts if the device differs
        if (_device == 0) throw new InvalidOperationException(Error());
        SampleRate = want.Freq;
        DeviceRate = have.Freq;
    }

    public int SampleRate { get; }
    private int DeviceRate { get; }
    public double LatencySeconds => (QueuedFrames + FramesPerBlock) / (double)SampleRate;
    public string Description => $"SDL2 {Driver()} · {SampleRate:N0} Hz · {QueuedFrames} frames queued ({QueuedFrames * 1000.0 / SampleRate:0} ms)";

    private static string Driver() => Marshal.PtrToStringUTF8(SDL_GetCurrentAudioDriver()) ?? "audio";
    private static string Error() => "SDL: " + (Marshal.PtrToStringUTF8(SDL_GetError()) ?? "unknown error");

    public void Start(IAudioSource source)
    {
        _running = true;
        SDL_PauseAudioDevice(_device, 0);
        _thread = new Thread(() => Pump(source)) { IsBackground = true, Name = "Tootnote audio", Priority = ThreadPriority.Highest };
        _thread.Start();
    }

    private unsafe void Pump(IAudioSource source)
    {
        var left = new float[FramesPerBlock];
        var right = new float[FramesPerBlock];
        var interleaved = new float[FramesPerBlock * 2];
        const uint target = QueuedFrames * 8;
        while (_running)
        {
            if (SDL_GetQueuedAudioSize(_device) >= target) { Thread.Sleep(2); continue; }
            try { source.Render(left, right); }
            catch { Array.Clear(left); Array.Clear(right); }
            for (int i = 0; i < FramesPerBlock; i++)
            {
                interleaved[2 * i] = left[i];
                interleaved[2 * i + 1] = right[i];
            }
            fixed (float* p = interleaved) SDL_QueueAudio(_device, (nint)p, (uint)(interleaved.Length * 4));
        }
    }

    public void Dispose()
    {
        _running = false;
        _thread?.Join(500);
        SDL_CloseAudioDevice(_device);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AudioSpec
    {
        public int Freq;
        public ushort Format;
        public byte Channels, Silence;
        public ushort Samples, Padding;
        public uint Size;
        public nint Callback, UserData;
    }

    [DllImport("SDL2")] private static extern int SDL_Init(uint flags);
    [DllImport("SDL2")] private static extern uint SDL_OpenAudioDevice(nint device, int isCapture, ref AudioSpec desired, out AudioSpec obtained, int allowedChanges);
    [DllImport("SDL2")] private static extern void SDL_PauseAudioDevice(uint device, int pause);
    [DllImport("SDL2")] private static extern int SDL_QueueAudio(uint device, nint data, uint length);
    [DllImport("SDL2")] private static extern uint SDL_GetQueuedAudioSize(uint device);
    [DllImport("SDL2")] private static extern void SDL_CloseAudioDevice(uint device);
    [DllImport("SDL2")] private static extern nint SDL_GetError();
    [DllImport("SDL2")] private static extern nint SDL_GetCurrentAudioDriver();
}
