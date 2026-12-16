using Avalonia.Platform;
using Avalonia.Threading;
using MeltySynth;

namespace Tonnetz.App.Audio;

/// <summary>A General MIDI instrument from the SoundFont.</summary>
public sealed record SoundPreset(int Program, string Name)
{
    public string Display => $"{Program + 1,3}  {Name}";
    public override string ToString() => Display;
}

/// <summary>
/// Owns the SoundFont, the <see cref="SoundEngine"/> and the platform output. Loading (≈ 32 MB) happens on a
/// background thread at startup; until it is done, play requests are ignored. Events are raised on the UI thread.
/// </summary>
public sealed class SoundService : IDisposable
{
    public const string BuiltInName = "GeneralUser GS 2.0.3";
    private const string BuiltInUri = "avares://Tonnetz.App/Assets/Sounds/GeneralUser-GS.sf2";

    public static SoundService Shared { get; } = new();

    private SoundEngine? _engine;
    private IAudioOutput? _output;
    private Task? _loading;
    private readonly object _gate = new();
    private float _gain = 0.8f;
    private readonly Dictionary<int, int> _programs = new() { [Channels.Piano] = 0, [Channels.Guitar] = 25, [Channels.Bass] = 33, [Channels.Drums] = 0 };
    private int _drumLevel = 100;

    /// <summary>The bar that just started (UI thread).</summary>
    public event Action<int>? BarStarted;
    /// <summary>The progression finished or was stopped (UI thread).</summary>
    public event Action? SequenceEnded;
    /// <summary><see cref="Status"/>, <see cref="Presets"/> or <see cref="SoundFontName"/> changed (UI thread).</summary>
    public event Action? Changed;

    public bool IsReady => _engine is not null;
    public string Status { get; private set; } = "Sound not started";
    public string SoundFontName { get; private set; } = BuiltInName;
    public IReadOnlyList<SoundPreset> Presets { get; private set; } = Array.Empty<SoundPreset>();
    public SoundEngine? Engine => _engine;

    /// <summary>Loads the built-in SoundFont (or <paramref name="customPath"/>) and opens the output. Safe to call more than once.</summary>
    public Task InitializeAsync(string? customPath = null)
    {
        lock (_gate)
            return _loading ??= Task.Run(() => Load(customPath));
    }

    /// <summary>Switches to another SoundFont (a user .sf2, or null for the built-in one).</summary>
    public Task ReloadAsync(string? customPath)
    {
        lock (_gate)
            return _loading = Task.Run(() => Load(customPath));
    }

    private void Load(string? customPath)
    {
        SetStatus("Loading sounds…");
        SoundFont font;
        string name;
        try
        {
            if (customPath is not null && File.Exists(customPath))
            {
                using var fs = File.OpenRead(customPath);
                font = new SoundFont(fs);
                name = Path.GetFileNameWithoutExtension(customPath);
            }
            else
            {
                using var s = AssetLoader.Open(new Uri(BuiltInUri));
                font = new SoundFont(s);
                name = BuiltInName;
            }
        }
        catch (Exception ex)
        {
            if (customPath is not null) { Load(null); SetStatus($"Could not read that SoundFont ({ex.Message}); using {BuiltInName}"); return; }
            SetStatus($"Could not load the sounds: {ex.Message}");
            return;
        }

        IAudioOutput? output = null;
        string outputText;
        try
        {
            output = AudioPlatform.CreateOutput?.Invoke();
            outputText = output?.Description ?? "no audio output on this platform";
        }
        catch (Exception ex)
        {
            output = null;
            outputText = $"no audio device ({ex.Message})";
        }

        var engine = new SoundEngine(font, output?.SampleRate ?? 48000) { Gain = _gain };
        foreach (var (ch, program) in _programs) engine.SetProgram(ch, program);
        engine.SetProgram(Channels.Live, _programs[Channels.Piano]);
        engine.SetChannelVolume(Channels.Drums, _drumLevel);
        engine.BarStarted += bar => Dispatcher.UIThread.Post(() => BarStarted?.Invoke(bar));
        engine.SequenceEnded += () => Dispatcher.UIThread.Post(() => SequenceEnded?.Invoke());

        var presets = font.Presets.Where(p => p.BankNumber == 0 && p.PatchNumber < 128)
            .GroupBy(p => p.PatchNumber).Select(g => g.First())
            .OrderBy(p => p.PatchNumber).Select(p => new SoundPreset(p.PatchNumber, p.Name.Trim())).ToList();

        var old = _output;
        lock (_gate)
        {
            _engine = engine;
            _output = output;
        }
        old?.Dispose();
        try { output?.Start(engine); }
        catch (Exception ex) { outputText = $"no audio device ({ex.Message})"; }

        Presets = presets;
        SoundFontName = name;
        SetStatus($"{name} · {outputText}");
    }

    private void SetStatus(string text)
    {
        Status = text;
        Dispatcher.UIThread.Post(() => Changed?.Invoke());
    }

    // ───────────────────────── playing ─────────────────────────

    /// <summary>The beat of the running progression that is being heard right now (latency-compensated), or null.</summary>
    public double? PlaybackBeat => _engine?.SequenceBeat(_output?.LatencySeconds ?? 0);

    public void PlayOnce(PlaybackPlan plan, bool cut = false) => _engine?.PlayOnce(plan, cut);
    public void PlaySequence(PlaybackPlan plan, bool loop, PlaybackPlan? leadIn = null) => _engine?.PlaySequence(plan, loop, leadIn);
    public void SetLoop(bool loop) => _engine?.SetLoop(loop);
    public void Stop() => _engine?.StopAll();

    public void SetProgram(int channel, int program)
    {
        _programs[channel] = program;
        _engine?.SetProgram(channel, program);
        if (channel == Channels.Piano) _engine?.SetProgram(Channels.Live, program);   // the MIDI keyboard sounds like the piano
    }

    public int ProgramOf(int channel) => _programs.TryGetValue(channel, out var p) ? p : 0;

    /// <summary>Level of the drums (and the click), 0 … 1, as the drum channel's volume.</summary>
    public double DrumLevel
    {
        get => _drumLevel / 127.0;
        set
        {
            _drumLevel = (int)Math.Round(Math.Clamp(value, 0, 1) * 127);
            _engine?.SetChannelVolume(Channels.Drums, _drumLevel);
        }
    }

    /// <summary>0 … 1.</summary>
    public float Volume
    {
        get => _gain;
        set { _gain = Math.Clamp(value, 0, 1); if (_engine is not null) _engine.Gain = _gain; }
    }

    /// <summary>
    /// The app went to the background (Android): stop playing and close the output, so the audio thread does not keep
    /// the CPU awake streaming silence. <see cref="Resume"/> reopens it.
    /// </summary>
    public void Suspend()
    {
        if (_engine is null || _output is null) return;
        _engine.StopAll();
        Dispatcher.UIThread.Post(() => SequenceEnded?.Invoke());
        IAudioOutput? old;
        lock (_gate) { old = _output; _output = null; }
        old?.Dispose();
    }

    public void Resume()
    {
        if (_engine is null || _output is not null || AudioPlatform.CreateOutput is null) return;
        try
        {
            var output = AudioPlatform.CreateOutput();
            if (output.SampleRate != _engine.SampleRate) { output.Dispose(); _ = ReloadAsync(null); return; }
            lock (_gate) _output = output;
            output.Start(_engine);
        }
        catch (Exception ex) { SetStatus($"{SoundFontName} · no audio device ({ex.Message})"); }
    }

    public void Dispose()
    {
        _output?.Dispose();
        _output = null;
    }
}
