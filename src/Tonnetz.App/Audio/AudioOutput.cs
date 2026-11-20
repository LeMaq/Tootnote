namespace Tonnetz.App.Audio;

/// <summary>Something that fills audio buffers: called on the audio thread, must not block or allocate.</summary>
public interface IAudioSource
{
    /// <summary>Writes <paramref name="left"/>.Length frames of stereo audio (both spans have the same length).</summary>
    void Render(Span<float> left, Span<float> right);
}

/// <summary>A platform's way to the speakers (WASAPI on Windows, AudioTrack on Android).</summary>
public interface IAudioOutput : IDisposable
{
    /// <summary>The device's sample rate. Known before <see cref="Start"/> so the synth can render at the device rate (no resampling).</summary>
    int SampleRate { get; }

    /// <summary>Starts pulling audio from <paramref name="source"/> on a dedicated audio thread.</summary>
    void Start(IAudioSource source);

    /// <summary>Human-readable details: API, sample rate, buffer / latency.</summary>
    string Description { get; }

    /// <summary>How long after rendering a sample it is heard (buffering). Used to keep visuals in time with the sound.</summary>
    double LatencySeconds { get; }
}

/// <summary>
/// Set by the platform host at startup (Windows: WASAPI, Android: AudioTrack). When it is null — tests, or a platform
/// without an output — the app still runs and the sound engine can render offline, it just isn't heard.
/// </summary>
public static class AudioPlatform
{
    public static Func<IAudioOutput>? CreateOutput { get; set; }
}
