using System.Collections.Concurrent;
using MeltySynth;

namespace Tonnetz.App.Audio;

/// <summary>
/// The synthesizer plus a sample-accurate scheduler.
///
/// Threading: the UI thread only enqueues commands; everything that touches the synthesizer runs inside
/// <see cref="Render"/> on the audio thread (MeltySynth is not thread-safe). Rendering is split exactly at event
/// times, so a note planned at beat b starts at sample round(b × 60 / bpm × rate) — no block quantisation.
///
/// There are two kinds of playback: one-shots (auditioning a chord or a note; they overlap freely) and one
/// sequence (the progression; optionally looping, reporting each bar as it starts).
/// </summary>
public sealed class SoundEngine : IAudioSource
{
    public const int BlockSize = 64;

    private readonly Synthesizer _synth;
    private readonly ConcurrentQueue<Action> _commands = new();
    private readonly List<Scheduled> _pending = new(1024);
    private long _now;                       // samples rendered so far
    private PlaybackPlan? _sequence;
    private long _sequenceStart;
    private bool _loop;
    private int _sequenceId;
    private volatile float _gain = 0.8f;

    /// <summary>Raised on the audio thread when a bar of the sequence starts (argument: bar index).</summary>
    public event Action<int>? BarStarted;
    /// <summary>Raised on the audio thread when a non-looping sequence has finished (or was stopped).</summary>
    public event Action? SequenceEnded;

    public int SampleRate { get; }
    public SoundFont SoundFont { get; }
    public long SamplesRendered => Interlocked.Read(ref _now);

    private long _visibleStart = -1;        // sequence start, readable from the UI thread (-1 = no sequence)
    private double _visibleLength, _visibleBpm;
    private volatile bool _visibleLoop, _visibleRestarted;
    private bool _restarted;                 // the sequence has looped at least once

    /// <summary>
    /// Where the running sequence is, in beats, as rendered (subtract the output latency to get what is heard).
    /// Null when no sequence runs. Negative before the first beat: during a count-in, −4 … 0. Safe to call from any thread.
    /// </summary>
    public double? SequenceBeat(double latencySeconds = 0)
    {
        long start = Interlocked.Read(ref _visibleStart);
        if (start < 0) return null;
        double seconds = (SamplesRendered - start) / (double)SampleRate - latencySeconds;
        double beat = seconds * _visibleBpm / 60.0;
        if (beat < 0 && _visibleLoop && _visibleRestarted) beat += _visibleLength;   // just after a loop restart, the end is still sounding
        return beat;
    }

    public SoundEngine(SoundFont soundFont, int sampleRate)
    {
        SampleRate = sampleRate;
        SoundFont = soundFont;
        _synth = new Synthesizer(soundFont, new SynthesizerSettings(sampleRate)
        {
            BlockSize = BlockSize,
            MaximumPolyphony = 96,
            EnableReverbAndChorus = true,
        });
        foreach (int ch in new[] { Channels.Piano, Channels.Guitar, Channels.Bass, Channels.Live })
        {
            _synth.ProcessMidiMessage(ch, 0xB0, 91, 36);   // reverb send
            _synth.ProcessMidiMessage(ch, 0xB0, 93, 0);    // no chorus
        }
        _synth.ProcessMidiMessage(Channels.Drums, 0xB0, 91, 20);   // drums: a little room, less than the chords
        _synth.ProcessMidiMessage(Channels.Drums, 0xB0, 93, 0);
        SetProgramNow(Channels.Piano, 0);       // Acoustic Grand Piano
        SetProgramNow(Channels.Guitar, 25);     // Acoustic Guitar (steel)
        SetProgramNow(Channels.Bass, 33);       // Electric Bass (finger)
        SetProgramNow(Channels.Live, 0);        // the MIDI keyboard: follows the piano sound
    }

    /// <summary>Volume, 0 … 1 (applied after the synth, before the make-up gain and limiter).</summary>
    public float Gain { get => _gain; set => _gain = Math.Clamp(value, 0f, 1f); }

    // ───────────────────────── commands (any thread) ─────────────────────────

    // A MIDI keyboard plays straight into its own channel (not scheduled, not owned by any plan), so a sequence's
    // note-offs never cut a key you are holding, and Stop doesn't fight your hands.
    public void LiveNoteOn(int key, int velocity) => _commands.Enqueue(() => _synth.NoteOn(Channels.Live, key, Math.Clamp(velocity, 1, 127)));
    public void LiveNoteOff(int key) => _commands.Enqueue(() => _synth.NoteOff(Channels.Live, key));
    public void LiveSustain(bool down) => _commands.Enqueue(() => _synth.ProcessMidiMessage(Channels.Live, 0xB0, 64, down ? 127 : 0));
    public void LiveAllOff() => _commands.Enqueue(() => _synth.NoteOffAll(Channels.Live, false));

    /// <summary>General MIDI program (0–127) for a channel. On the drum channel this picks the kit.</summary>
    public void SetProgram(int channel, int program) => _commands.Enqueue(() => SetProgramNow(channel, program));

    /// <summary>Channel volume (MIDI CC 7, 0–127): the level of the drums against the chords.</summary>
    public void SetChannelVolume(int channel, int value) =>
        _commands.Enqueue(() => _synth.ProcessMidiMessage(channel, 0xB0, 7, Math.Clamp(value, 0, 127)));

    /// <summary>
    /// Retunes everything so that A4 sounds at <paramref name="hz"/> (12-TET), with pitch bend: ±2 semitones over
    /// 14 bits = 200 / 8192 ≈ 0.0244 cents per step.
    /// </summary>
    public void SetReferencePitch(double hz) => _commands.Enqueue(() =>
    {
        int value = PitchBendFor(hz);
        foreach (int ch in new[] { Channels.Piano, Channels.Guitar, Channels.Bass, Channels.Live })
            _synth.ProcessMidiMessage(ch, 0xE0, value & 0x7F, value >> 7);
    });

    public static int PitchBendFor(double referenceHz)
    {
        double cents = 1200 * Math.Log2(referenceHz / 440.0);
        return Math.Clamp(8192 + (int)Math.Round(cents / 200 * 8192), 0, 16383);
    }

    /// <summary>
    /// Plays a short plan once, on top of whatever is playing. With <paramref name="cut"/> the previous one-shots are
    /// released first (a new strum replaces the old one instead of piling up on it); the sequence is not touched.
    /// </summary>
    public void PlayOnce(PlaybackPlan plan, bool cut = false) => _commands.Enqueue(() =>
    {
        if (cut) ReleaseOneShots();
        Schedule(plan, _now, isSequence: false);
    });

    private void ReleaseOneShots()
    {
        var offs = _pending.Where(p => p.SequenceId == 0 && p.Kind == Kind.Off).ToList();
        _pending.RemoveAll(p => p.SequenceId == 0 && p.Kind is Kind.On or Kind.Off);
        foreach (var off in offs) Release(off);
    }

    /// <summary>
    /// Starts the sequence (replacing any running one). Looping restarts it seamlessly at its end. A
    /// <paramref name="leadIn"/> (a count-in) plays first, once: the sequence starts when it ends, and loops never repeat it.
    /// </summary>
    public void PlaySequence(PlaybackPlan plan, bool loop, PlaybackPlan? leadIn = null) => _commands.Enqueue(() =>
    {
        StopSequenceNow(notify: false);
        _sequence = plan;
        _sequenceId++;
        if (leadIn is not null) Schedule(leadIn with { Markers = Array.Empty<PlannedMarker>() }, _now, isSequence: true);
        _sequenceStart = _now + (leadIn is null ? 0 : ToSamples(leadIn.LengthBeats, plan.Bpm));
        _loop = loop;
        _restarted = false;
        Publish();
        Schedule(plan, _sequenceStart, isSequence: true);
    });

    /// <summary>Changes looping of the running sequence without restarting it.</summary>
    public void SetLoop(bool loop) => _commands.Enqueue(() => { _loop = loop; _visibleLoop = loop; });

    public void StopSequence() => _commands.Enqueue(() => StopSequenceNow(notify: true));

    /// <summary>Stops everything: sequence and one-shots (notes fade with their release).</summary>
    public void StopAll() => _commands.Enqueue(() =>
    {
        StopSequenceNow(notify: true);
        _pending.RemoveAll(p => p.Kind != Kind.Off);
        _synth.NoteOffAll(false);
        ForgetSounding(null);
    });

    // ───────────────────────── audio thread ─────────────────────────

    public void Render(Span<float> left, Span<float> right)
    {
        while (_commands.TryDequeue(out var command)) command();

        int done = 0, n = left.Length;
        while (done < n)
        {
            FireDue();
            long next = _pending.Count > 0 ? _pending[0].Time : long.MaxValue;
            if (_sequence is not null) next = Math.Min(next, SequenceEnd);
            int chunk = (int)Math.Clamp(next - _now, 1, n - done);
            _synth.Render(left.Slice(done, chunk), right.Slice(done, chunk));
            done += chunk;
            Interlocked.Add(ref _now, chunk);
        }

        Master(left, right);
    }

    // ───────────────────────── output stage ─────────────────────────
    // MeltySynth renders GeneralUser GS with a lot of headroom: a 4-note piano chord peaks at −17.9 dBFS and a single
    // note at −25.9 dBFS at full volume, ~20 dB below normal music (peaks near −1 dBFS). That is too quiet on phone
    // speakers. So the output gets +18 dB of make-up gain and a peak limiter (ceiling −1 dBFS, instant attack, 120 ms
    // release, stereo-linked) that keeps dense strums and loud sequences from clipping.

    /// <summary>Make-up gain applied before the limiter: +18 dB.</summary>
    public const float MakeUp = 7.943282f;
    /// <summary>Limiter ceiling: −1 dBFS.</summary>
    public const float Ceiling = 0.891251f;
    private float _limit = 1f;               // current limiter gain (1 = not limiting)
    private float _release = float.NaN;

    /// <summary>The limiter's current gain reduction in dB (0 when idle); for tests and meters.</summary>
    public double LimiterReductionDb => 20 * Math.Log10(_limit);

    private void Master(Span<float> left, Span<float> right)
    {
        if (float.IsNaN(_release)) _release = 1f - MathF.Exp(-1f / (0.12f * SampleRate));
        float g = _gain * MakeUp, lim = _limit, rel = _release;
        for (int i = 0; i < left.Length; i++)
        {
            float l = left[i] * g, r = right[i] * g;
            float peak = MathF.Max(MathF.Abs(l), MathF.Abs(r));
            float target = peak > Ceiling ? Ceiling / peak : 1f;
            if (target < lim) lim = target;              // attack: at once, so no sample goes over the ceiling
            else lim += (target - lim) * rel;            // release: back to unity over ~120 ms
            left[i] = Math.Clamp(l * lim, -1f, 1f);
            right[i] = Math.Clamp(r * lim, -1f, 1f);
        }
        _limit = lim;
    }

    /// <summary>Renders <paramref name="seconds"/> of audio into new buffers (tests, and anything offline).</summary>
    public (float[] Left, float[] Right) RenderOffline(double seconds)
    {
        int frames = (int)Math.Round(seconds * SampleRate);
        var l = new float[frames];
        var r = new float[frames];
        for (int at = 0; at < frames; at += 256)
        {
            int len = Math.Min(256, frames - at);
            Render(l.AsSpan(at, len), r.AsSpan(at, len));
        }
        return (l, r);
    }

    private long SequenceEnd => _sequence is null ? long.MaxValue : _sequenceStart + ToSamples(_sequence.LengthBeats, _sequence.Bpm);

    private long ToSamples(double beats, double bpm) => (long)Math.Round(beats * 60.0 / bpm * SampleRate);

    private void FireDue()
    {
        // the end of the sequence: loop it or finish it
        if (_sequence is not null && _now >= SequenceEnd)
        {
            if (_loop)
            {
                _restarted = true;
                _sequenceStart = SequenceEnd;
                Schedule(_sequence, _sequenceStart, isSequence: true);
                Publish();
            }
            else
            {
                _sequence = null;
                Publish();
                SequenceEnded?.Invoke();
            }
        }

        while (_pending.Count > 0 && _pending[0].Time <= _now)
        {
            var e = _pending[0];
            _pending.RemoveAt(0);
            switch (e.Kind)
            {
                case Kind.On:
                    _sounding.Add(e.Note);
                    _held[e.Channel * 128 + e.Key]++;
                    _synth.ProcessMidiMessage(e.Channel, 0x90, e.Key, e.Velocity);
                    break;
                case Kind.Off: Release(e); break;
                case Kind.Bar: if (e.SequenceId == _sequenceId && _sequence is not null) BarStarted?.Invoke(e.Key); break;
            }
        }
    }

    // ── note ownership ──
    // MIDI note-off is per key, not per note: without this, the end of an earlier C would silence a C struck since
    // (two chords sharing a note, or one shape with the same pitch on two strings). Each note has an id; a key is only
    // released when the last note holding it ends.
    private long _noteSerial;
    private readonly HashSet<long> _sounding = new();
    private readonly int[] _held = new int[16 * 128];

    private void Release(Scheduled off)
    {
        if (!_sounding.Remove(off.Note)) return;                 // never started, or already cut off
        int slot = off.Channel * 128 + off.Key;
        if (_held[slot] > 0 && --_held[slot] > 0) return;        // someone else still holds this key
        _synth.ProcessMidiMessage(off.Channel, 0x80, off.Key, 0);
    }

    /// <summary>After an all-notes-off: nothing is held any more (on one channel, or all with null).</summary>
    private void ForgetSounding(int? channel)
    {
        if (channel is { } ch)
        {
            Array.Clear(_held, ch * 128, 128);
            var gone = _pending.Where(p => p.Kind == Kind.Off && p.Channel == ch && _sounding.Contains(p.Note)).Select(p => p.Note).ToList();
            foreach (var n in gone) _sounding.Remove(n);
        }
        else
        {
            Array.Clear(_held);
            _sounding.Clear();
        }
    }

    /// <summary>How many notes currently hold a key (tests).</summary>
    public int HeldCount(int channel, int key) => _held[channel * 128 + key];

    private void Schedule(PlaybackPlan plan, long start, bool isSequence)
    {
        int id = isSequence ? _sequenceId : 0;
        foreach (var n in plan.Notes)
        {
            long on = start + ToSamples(n.Beat, plan.Bpm);
            long off = on + Math.Max(1, ToSamples(n.Length, plan.Bpm));
            long note = ++_noteSerial;
            Insert(new Scheduled(on, Kind.On, n.Channel, n.Key, n.Velocity, id, note));
            Insert(new Scheduled(off, Kind.Off, n.Channel, n.Key, 0, id, note));
        }
        if (isSequence)
            foreach (var m in plan.Markers)
                Insert(new Scheduled(start + ToSamples(m.Beat, plan.Bpm), Kind.Bar, 0, m.Bar, 0, id));
    }

    private void StopSequenceNow(bool notify)
    {
        if (_sequence is null) return;
        int id = _sequenceId;
        // drop what hasn't started; keep the note-offs so sounding notes still end
        _pending.RemoveAll(p => p.SequenceId == id && p.Kind != Kind.Off);
        foreach (int ch in new[] { Channels.Piano, Channels.Guitar, Channels.Bass, Channels.Click })
        {
            _synth.NoteOffAll(ch, false);
            ForgetSounding(ch);
        }
        _sequence = null;
        Publish();
        if (notify) SequenceEnded?.Invoke();
    }

    private void Publish()
    {
        if (_sequence is null) { Interlocked.Exchange(ref _visibleStart, -1); return; }
        _visibleLength = _sequence.LengthBeats;
        _visibleBpm = _sequence.Bpm;
        _visibleLoop = _loop;
        _visibleRestarted = _restarted;
        Interlocked.Exchange(ref _visibleStart, _sequenceStart);
    }

    private void SetProgramNow(int channel, int program)
    {
        _synth.ProcessMidiMessage(channel, 0xB0, 0, 0);          // bank 0
        _synth.ProcessMidiMessage(channel, 0xC0, Math.Clamp(program, 0, 127), 0);
    }

    /// <summary>Keeps <see cref="_pending"/> sorted by time (stable: equal times keep insertion order, so an Off scheduled
    /// at the same sample as the next On fires first).</summary>
    private void Insert(Scheduled e)
    {
        int lo = 0, hi = _pending.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (Compare(_pending[mid], e) <= 0) lo = mid + 1; else hi = mid;
        }
        _pending.Insert(lo, e);
    }

    private static int Compare(Scheduled a, Scheduled b)
    {
        int c = a.Time.CompareTo(b.Time);
        if (c != 0) return c;
        return ((int)a.Kind).CompareTo((int)b.Kind);   // Off (0) before Bar (1) before On (2) at the same sample
    }

    private enum Kind { Off = 0, Bar = 1, On = 2 }

    private readonly record struct Scheduled(long Time, Kind Kind, int Channel, int Key, int Velocity, int SequenceId, long Note = 0);
}
