using System;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Tonnetz.App.Audio;

namespace Tonnetz.Desktop;

/// <summary>
/// Windows output: WASAPI shared mode on the default playback device, 32-bit float stereo at the device's own mix
/// rate (so Windows never resamples), audio thread raised with MMCSS "Pro Audio". It asks for the low-latency
/// IAudioClient3 path (Windows 10+: the engine's smallest period) and otherwise uses a 20 ms buffer. If NAudio's
/// newer player fails on this machine, the classic WasapiOut is used instead.
/// </summary>
public sealed class WasapiAudioOutput : IAudioOutput
{
    public const int LatencyMs = 20;
    private readonly MMDevice _device;
    private WasapiPlayer? _player;
#pragma warning disable CS0618 // the classic player is only the fallback
    private WasapiOut? _fallback;
#pragma warning restore CS0618

    public WasapiAudioOutput()
    {
        using var enumerator = new MMDeviceEnumerator();
        _device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        using var client = _device.CreateAudioClient();
        SampleRate = client.MixFormat.SampleRate;
    }

    public int SampleRate { get; }

    public double LatencySeconds => (_player?.LatencyMilliseconds ?? (_fallback is null ? LatencyMs : 30)) / 1000.0;

    public string Description => _player is { } p
        ? $"WASAPI{(p.LowLatencyActive ? " low-latency" : "")} · {SampleRate:N0} Hz · {p.LatencyMilliseconds} ms · {_device.FriendlyName}"
        : $"WASAPI · {SampleRate:N0} Hz · {LatencyMs} ms · {_device.FriendlyName}";

    public void Start(IAudioSource source)
    {
        var provider = new SourceProvider(source, SampleRate);
        try
        {
            _player = new WasapiPlayerBuilder()
                .WithDevice(_device)
                .WithSharedMode()
                .WithLatency(LatencyMs)
                .WithLowLatency(false)
                .WithMmcssThreadPriority("Pro Audio")
                .Build();
            _player.Init(provider);
            _player.Play();
        }
        catch (Exception)
        {
            _player?.Dispose();
            _player = null;
#pragma warning disable CS0618
            _fallback = new WasapiOut(_device, AudioClientShareMode.Shared, true, 30);
#pragma warning restore CS0618
            _fallback.Init(provider);
            _fallback.Play();
        }
    }

    public void Dispose()
    {
        _player?.Dispose();
        _player = null;
        _fallback?.Stop();
        _fallback?.Dispose();
        _fallback = null;
    }

    /// <summary>Pulls planar float audio from the engine and interleaves it into WASAPI's buffer.</summary>
    private sealed class SourceProvider(IAudioSource source, int rate) : IWaveProvider
    {
        private float[] _left = new float[4096], _right = new float[4096];

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(rate, 2);

        public int Read(Span<byte> buffer)
        {
            var samples = MemoryMarshal.Cast<byte, float>(buffer);
            int frames = samples.Length / 2;
            if (_left.Length < frames) { _left = new float[frames]; _right = new float[frames]; }
            var l = _left.AsSpan(0, frames);
            var r = _right.AsSpan(0, frames);
            try { source.Render(l, r); }
            catch { l.Clear(); r.Clear(); }      // never let an exception kill the audio thread
            for (int i = 0; i < frames; i++)
            {
                samples[2 * i] = l[i];
                samples[2 * i + 1] = r[i];
            }
            return frames * 8;
        }
    }
}
