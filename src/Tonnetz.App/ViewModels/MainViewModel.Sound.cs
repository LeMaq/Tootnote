using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tonnetz.App.Audio;
using Tonnetz.App.Controls;
using Tonnetz.App.Theme;
using Tonnetz.App.Services;
using Tonnetz.Theory;

using Tonnetz.App.Localization;

namespace Tonnetz.App.ViewModels;

/// <summary>Sound: playback of the progression, auditioning chords / notes / scales, sound settings, MIDI export.</summary>
public partial class MainViewModel
{
    private readonly SoundService? _sound;
    private bool _refreshing;
    private bool _soundSettingsLoaded;
    private string? _customSoundFont;

    public bool HasSound => _sound is not null;

    // ───────────────────────── transport ─────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayText), nameof(PlayIcon), nameof(FollowBarIndex), nameof(StageVisible), nameof(CanShowStage))]
    public partial bool IsPlaying { get; set; }

    // ───────────────────────── play-along stage ─────────────────────────

    /// <summary>The bars as cards on a time line (two rounds when looping, so bar 1 is seen coming after the last bar).</summary>
    [ObservableProperty] public partial IReadOnlyList<PlayCard> PlayCards { get; set; } = Array.Empty<PlayCard>();

    /// <summary>Length of one round of the progression, in beats.</summary>
    [ObservableProperty] public partial double PlayLength { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StageVisible), nameof(CanShowStage))]
    public partial bool StageOpen { get; set; }

    /// <summary>The song for the play-along sheet: one round of bars with their words (empty until Play).</summary>
    [ObservableProperty] public partial IReadOnlyList<SheetBar> PlaySheet { get; set; } = Array.Empty<SheetBar>();

    /// <summary>The play-along view shows the sheet (chords over the words) instead of the chord cards.</summary>
    [ObservableProperty] public partial bool StageSheet { get; set; }

    /// <summary>Open the play-along view when Play is pressed (setting).</summary>
    [ObservableProperty] public partial bool OpenStageOnPlay { get; set; } = true;

    public bool StageVisible => IsPlaying && StageOpen;
    public bool CanShowStage => IsPlaying && !StageOpen;

    /// <summary>The beat being heard now (latency-compensated), or null when nothing plays.</summary>
    public double? PlaybackBeat => _sound?.PlaybackBeat;

    [RelayCommand] private void ShowStage() => StageOpen = true;
    [RelayCommand] private void HideStage() => StageOpen = false;

    partial void OnOpenStageOnPlayChanged(bool value) => SettingsChanged(replan: false);

    public void BuildPlayCards()
    {
        var cards = new List<PlayCard>();
        double at = 0;
        for (int i = 0; i < Bars.Count; i++)
        {
            cards.Add(CardFor(Bars[i], i, at));
            at += Bars[i].Beats;
        }
        PlayLength = at;
        // one keyboard range for every card, so the hand's move from one chord to the next is visible
        var keys = cards.Where(c => c.PianoMarks is { Count: > 0 }).SelectMany(c => c.PianoMarks!).Select(k => k.Midi).ToList();
        if (keys.Count > 0)
        {
            int low = keys.Min() - 1, high = keys.Max() + 1;
            while (!IsWhiteKey(low)) low--;
            while (!IsWhiteKey(high)) high++;
            if (high - low < 16) { low -= 5; while (!IsWhiteKey(low)) low--; high = Math.Max(high, low + 16); while (!IsWhiteKey(high)) high++; }
            for (int i = 0; i < cards.Count; i++) cards[i] = cards[i] with { PianoLow = low, PianoHigh = high };
        }
        if (Loop) cards.AddRange(cards.ToList().Select(c => c with { Start = c.Start + at }));
        PlayCards = cards;
        PlayDrums = BuildPlayDrums();
        PlaySheet = Bars.Select((b, i) => new SheetBar(i, cards[i].Start, b.Beats, b.Chord.Symbol, Palette.FunctionColor(b.Function),
            b.Lyric, b.NewLine, b.HasSection ? b.Section : null)).ToList();
    }

    private static bool IsWhiteKey(int midi) => ((midi % 12) + 12) % 12 is 0 or 2 or 4 or 5 or 7 or 9 or 11;

    private PlayCard CardFor(BarViewModel bar, int index, double start)
    {
        var chord = bar.Chord;
        IReadOnlyList<KeyMark>? marks = null;
        int low = 48, high = 71;
        IReadOnlyList<Pitch> pitches;
        FrettedVoicing? shape = null;
        if (IsFretted)
        {
            shape = bar.Voicing ?? ShapeFor(bar);
            pitches = shape?.SoundingPitches ?? (IReadOnlyList<Pitch>)Array.Empty<Pitch>();
        }
        else
        {
            var voicings = PianoVoicer.Voicings(chord);
            var v = voicings.FirstOrDefault(x => x.Name == bar.PianoVoicingName)
                    ?? voicings.FirstOrDefault(x => x.Name.StartsWith("Spread")) ?? voicings[0];
            pitches = v.All;
            marks = pitches.Select(p =>
            {
                var degree = chord.ToneFor(p.Note.PitchClass)?.Label ?? p.Note.Name;
                return new KeyMark(p.Midi, degree, Palette.DegreeColor(degree), p.Note.Name);
            }).ToList();
            if (marks.Count > 0)
            {
                low = marks.Min(k => k.Midi) / 12 * 12;
                high = Math.Max(low + 23, (marks.Max(k => k.Midi) / 12 + 1) * 12);
            }
        }
        string notes = string.Join("  ", pitches.Select(p => p.Note.Name).Distinct());
        return new PlayCard(index, start, bar.Beats, chord.Symbol, bar.Roman, bar.Function, shape, marks, low, high, notes, LabelMode);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FollowBarIndex))]
    public partial int PlayingBarIndex { get; set; } = -1;

    public string PlayText => IsPlaying ? L.T("Stop") : L.T("Play");
    public string PlayIcon => IsPlaying ? "stop" : "play";

    /// <summary>The bar the progression strip keeps on screen: the playing one while playing, else the selected one.</summary>
    public int FollowBarIndex => IsPlaying && PlayingBarIndex >= 0 ? PlayingBarIndex : SelectedBarIndex;

    partial void OnSelectedBarIndexChanged(int value) => OnPropertyChanged(nameof(FollowBarIndex));

    [RelayCommand]
    private void TogglePlay()
    {
        if (_sound is null) return;
        if (IsPlaying)
        {
            _sound.Stop();
            EndPlayback();
            return;
        }
        BuildPlayCards();
        var countIn = BuildCountIn();
        StageSheet = HasLyrics;                     // a song opens on its words; chords alone on the cards
        IsPlaying = true;
        if (OpenStageOnPlay) StageOpen = true;
        _sound.PlaySequence(BuildProgressionPlan(click: Click), Loop, countIn);
    }

    private void EndPlayback()
    {
        IsPlaying = false;
        StageOpen = false;
        PlayingBarIndex = -1;
        foreach (var b in Bars) b.IsPlaying = false;
    }

    private void OnBarStarted(int bar)
    {
        if (!IsPlaying) return;
        PlayingBarIndex = bar;
        for (int i = 0; i < Bars.Count; i++) Bars[i].IsPlaying = i == bar;
    }

    /// <summary>The progression or a setting changed while playing: restart with the new plan.</summary>
    private void OnPlanChanged()
    {
        if (_loading || !IsPlaying || _sound is null) return;
        LeadInBeats = 0;
        BuildPlayCards();
        _sound.PlaySequence(BuildProgressionPlan(click: Click), Loop);
    }

    // ───────────────────────── settings ─────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TempoText))]
    public partial int Bpm { get; set; } = 90;

    public string TempoText => $"{Bpm} BPM";

    [ObservableProperty] public partial bool Loop { get; set; } = true;
    [ObservableProperty] public partial bool Click { get; set; }
    /// <summary>Play chords when they are selected (bars, shapes, voicings).</summary>
    [ObservableProperty] public partial bool Audition { get; set; } = true;

    public IReadOnlyList<RhythmOption> Rhythms => RhythmOption.All;

    /// <summary>How the chords are played back. "Hold" (one chord per bar) by default.</summary>
    [ObservableProperty] public partial RhythmOption SelectedRhythm { get; set; } = RhythmOption.All[0];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StrumText))]
    public partial double StrumMs { get; set; } = 18;

    public string StrumText => StrumMs < 0.5 ? L.T("together") : $"{StrumMs:0} ms";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VolumeText))]
    public partial double Volume { get; set; } = 80;

    public string VolumeText => $"{Volume:0} %";

    [ObservableProperty] public partial IReadOnlyList<SoundPreset> SoundPresets { get; set; } = Array.Empty<SoundPreset>();
    [ObservableProperty] public partial SoundPreset? GuitarSound { get; set; }
    [ObservableProperty] public partial SoundPreset? BassSound { get; set; }
    [ObservableProperty] public partial SoundPreset? PianoSound { get; set; }
    [ObservableProperty] public partial string SoundStatus { get; set; } = "Sound is off in this build";
    [ObservableProperty] public partial string SoundFontName { get; set; } = SoundService.BuiltInName;
    [ObservableProperty] public partial bool HasCustomSoundFont { get; set; }

    partial void OnBpmChanged(int value)
    {
        int clamped = Math.Clamp(value, 30, 300);
        if (clamped != value) { Bpm = clamped; return; }
        SettingsChanged(replan: true);
    }

    partial void OnLoopChanged(bool value)
    {
        _sound?.SetLoop(value);
        if (IsPlaying) BuildPlayCards();
        SettingsChanged(replan: false);
    }

    partial void OnClickChanged(bool value) => SettingsChanged(replan: true);
    partial void OnSelectedRhythmChanged(RhythmOption value) => SettingsChanged(replan: true);
    partial void OnStrumMsChanged(double value) => SettingsChanged(replan: true);
    partial void OnAuditionChanged(bool value) => SettingsChanged(replan: false);

    partial void OnVolumeChanged(double value)
    {
        if (_sound is not null) _sound.Volume = (float)(Math.Clamp(value, 0, 100) / 100);
        SettingsChanged(replan: false);
    }

    partial void OnGuitarSoundChanged(SoundPreset? value) => ProgramChanged(Channels.Guitar, value);
    partial void OnBassSoundChanged(SoundPreset? value) => ProgramChanged(Channels.Bass, value);
    partial void OnPianoSoundChanged(SoundPreset? value) => ProgramChanged(Channels.Piano, value);

    private void ProgramChanged(int channel, SoundPreset? value)
    {
        if (value is null || _sound is null) return;
        if (_sound.ProgramOf(channel) == value.Program) return;
        _sound.SetProgram(channel, value.Program);
        SettingsChanged(replan: false);
        if (channel == ChannelFor(Instrument)) HearSelection();
    }

    private void SettingsChanged(bool replan)
    {
        if (!_soundSettingsLoaded) return;
        Save();
        if (replan) OnPlanChanged();
    }

    [RelayCommand]
    private void ChangeTempo(string? delta)
    {
        if (int.TryParse(delta, out int d)) Bpm += d;
    }

    private void LoadSoundSettings(SoundSettings s)
    {
        Bpm = Math.Clamp(s.Bpm, 30, 300);
        Loop = s.Loop;
        Click = s.Click;
        SelectedRhythm = RhythmOption.All.FirstOrDefault(r => r.Rhythm.ToString() == s.Rhythm) ?? RhythmOption.All[0];
        StrumMs = Math.Clamp(s.StrumMs, 0, 80);
        Volume = Math.Clamp(s.Volume, 0, 100);
        Audition = s.Audition;
        OpenStageOnPlay = s.OpenStageOnPlay;
        _customSoundFont = s.SoundFont;
        LoadDrumSettings(s);
        if (_sound is not null)
        {
            _sound.SetProgram(Channels.Guitar, s.GuitarProgram);
            _sound.SetProgram(Channels.Bass, s.BassProgram);
            _sound.SetProgram(Channels.Piano, s.PianoProgram);
            _sound.Volume = (float)(Volume / 100);
        }
        _soundSettingsLoaded = true;
    }

    private SoundSettings SaveSoundSettings()
    {
        var s = NewSoundSettings();
        SaveDrumSettings(s);
        return s;
    }

    private SoundSettings NewSoundSettings() => new()
    {
        Bpm = Bpm,
        Loop = Loop,
        Click = Click,
        Rhythm = SelectedRhythm.Rhythm.ToString(),
        StrumMs = StrumMs,
        Volume = Volume,
        Audition = Audition,
        OpenStageOnPlay = OpenStageOnPlay,
        GuitarProgram = _sound?.ProgramOf(Channels.Guitar) ?? 25,
        BassProgram = _sound?.ProgramOf(Channels.Bass) ?? 33,
        PianoProgram = _sound?.ProgramOf(Channels.Piano) ?? 0,
        SoundFont = _customSoundFont,
        MidiDevice = _midi?.Preferred,
        MidiMonitor = MidiMonitor,
    };

    private void StartSound(SoundSettings s)
    {
        if (_sound is null) return;
        _sound.Changed += OnSoundServiceChanged;
        _sound.BarStarted += OnBarStarted;
        _sound.SequenceEnded += EndPlayback;
        OnSoundServiceChanged();
        _ = _sound.InitializeAsync(CustomSoundFontPath);
    }

    private string? CustomSoundFontPath =>
        _customSoundFont is null || _store.SoundsFolder is null ? null : Path.Combine(_store.SoundsFolder, _customSoundFont);

    private void OnSoundServiceChanged()
    {
        if (_sound is null) return;
        SoundStatus = _sound.Status;
        SoundFontName = _sound.SoundFontName;
        HasCustomSoundFont = _sound.SoundFontName != SoundService.BuiltInName;
        if (!ReferenceEquals(SoundPresets, _sound.Presets))
        {
            SoundPresets = _sound.Presets;
            GuitarSound = SoundPresets.FirstOrDefault(p => p.Program == _sound.ProgramOf(Channels.Guitar));
            BassSound = SoundPresets.FirstOrDefault(p => p.Program == _sound.ProgramOf(Channels.Bass));
            PianoSound = SoundPresets.FirstOrDefault(p => p.Program == _sound.ProgramOf(Channels.Piano));
        }
    }

    /// <summary>Copies the user's .sf2 into the app's own folder (so it survives, also on Android) and switches to it.</summary>
    public async Task LoadSoundFontAsync(Stream source, string fileName)
    {
        if (_sound is null || _store.SoundsFolder is null) return;
        Directory.CreateDirectory(_store.SoundsFolder);
        string name = Path.GetFileName(fileName);
        if (!name.EndsWith(".sf2", StringComparison.OrdinalIgnoreCase)) name += ".sf2";
        string path = Path.Combine(_store.SoundsFolder, name);
        await using (var target = File.Create(path)) await source.CopyToAsync(target);
        _customSoundFont = name;
        Save();
        await _sound.ReloadAsync(path);
    }

    [RelayCommand]
    private async Task UseBuiltInSoundFont()
    {
        if (_sound is null) return;
        _customSoundFont = null;
        Save();
        await _sound.ReloadAsync(null);
    }

    // ───────────────────────── what to play ─────────────────────────

    private static int ChannelFor(Instrument i) => i switch
    {
        Instrument.Piano => Channels.Piano,
        Instrument.Bass => Channels.Bass,
        _ => Channels.Guitar,
    };

    /// <summary>Strum spacing: guitar uses the setting; bass a little tighter; piano plays the notes together.</summary>
    private double StrumFor(Instrument i) => i switch
    {
        Instrument.Piano => 0,
        Instrument.Bass => StrumMs * 0.6,
        _ => StrumMs,
    };

    /// <summary>The MIDI notes of a bar as it is shown: its guitar / bass shape (string order, low → high) or its piano voicing.</summary>
    public IReadOnlyList<int> KeysFor(BarViewModel bar)
    {
        if (IsFretted)
        {
            var shape = bar.Voicing ?? ShapeFor(bar);
            return shape?.Pitches.Where(p => p is not null).Select(p => p!.Value.Midi).ToList() ?? new List<int>();
        }
        var voicings = PianoVoicer.Voicings(bar.Chord);
        var v = voicings.FirstOrDefault(x => x.Name == bar.PianoVoicingName)
                ?? voicings.FirstOrDefault(x => x.Name.StartsWith("Spread"))
                ?? voicings[0];
        return v.All.Select(p => p.Midi).ToList();
    }

    private FrettedVoicing? ShapeFor(BarViewModel bar)
    {
        if (bar.ShapeIndex <= 0) return FrettedVoicer.Best(bar.Chord, Fretboard);
        var all = FrettedVoicer.Voicings(bar.Chord, Fretboard);
        return bar.ShapeIndex < all.Count ? all[bar.ShapeIndex] : all.FirstOrDefault();
    }

    /// <summary>The selected chord as shown right now (the shape / voicing on screen).</summary>
    private IReadOnlyList<int> SelectedKeys()
    {
        if (IsFretted)
            return CurrentVoicing?.Pitches.Where(p => p is not null).Select(p => p!.Value.Midi).ToList() ?? new List<int>();
        return SelectedPianoVoicing?.Voicing.All.Select(p => p.Midi).ToList() ?? new List<int>();
    }

    public PlaybackPlan BuildProgressionPlan(bool click)
        => Arranger.Progression(Bars.Select(b => new PlayBar(KeysFor(b), b.Beats)).ToList(),
            ChannelFor(Instrument), Bpm, SelectedRhythm.Rhythm, StrumFor(Instrument), click, DrumsOn ? CurrentDrums : null, SectionStarts());

    /// <summary>Indexes of the bars where a section starts (the drums fill into them).</summary>
    private IReadOnlyCollection<int> SectionStarts() =>
        Enumerable.Range(0, Bars.Count).Where(i => i > 0 && Bars[i].HasSection).ToHashSet();

    /// <summary>Plays the selected chord when auditioning is on (not while the progression plays: that would clash).</summary>
    private void HearSelection()
    {
        if (Audition && !IsPlaying && !_loading) PlayChord();
    }

    [RelayCommand]
    private void PlayChord()
    {
        var keys = SelectedKeys();
        if (_sound is null || keys.Count == 0) return;
        _sound.PlayOnce(Arranger.Chord(keys, ChannelFor(Instrument), StrumFor(Instrument)), cut: true);
    }

    [RelayCommand]
    private void PlayNote(int midi)
    {
        if (_sound is null || midi is < 0 or > 127) return;
        _sound.PlayOnce(Arranger.Note(midi, ChannelFor(Instrument)));
    }

    public bool CanHear => _sound is not null;

    /// <summary>Ear questions: play steps of keys (a note, a chord, a scale run) on the piano.</summary>
    public void PlaySteps(IEnumerable<IReadOnlyList<int>> steps, double beatsEach)
    {
        if (_sound is null) return;
        var bars = steps.Select(k => new PlayBar(k, beatsEach)).ToList();
        _sound.PlayOnce(Arranger.Progression(bars, Channels.Piano, 90, Rhythm.WholeBar, 0, click: false), cut: true);
    }

    /// <summary>Hear a list of chords, one bar each (mode change: before / after).</summary>
    public void HearChords(IEnumerable<Chord> chords)
    {
        if (_sound is null) return;
        var bars = chords.Select(c => new PlayBar(KeysForChord(c), 2)).Where(b => b.Keys.Count > 0).ToList();
        if (bars.Count > 0)
            _sound.PlayOnce(Arranger.Progression(bars, ChannelFor(Instrument), Math.Clamp(Bpm, 60, 140), Rhythm.WholeBar, StrumFor(Instrument), click: false), cut: true);
    }

    /// <summary>Hear any chord on the current instrument (the chord picker), if "play chords when I select them" is on.</summary>
    public void HearChord(Chord chord, bool always = false)
    {
        if (_sound is null || (!Audition && !always)) return;
        var keys = KeysForChord(chord);
        if (keys.Count > 0) _sound.PlayOnce(Arranger.Chord(keys, ChannelFor(Instrument), StrumFor(Instrument)), cut: true);
    }

    /// <summary>Keys for any chord on the current instrument (its best shape, or the voicing style in use on the piano).</summary>
    public IReadOnlyList<int> KeysForChord(Chord chord)
    {
        if (IsFretted)
            return FrettedVoicer.Best(chord, Fretboard)?.Pitches.Where(p => p is not null).Select(p => p!.Value.Midi).ToList() ?? new List<int>();
        var voicings = PianoVoicer.Voicings(chord);
        var v = voicings.FirstOrDefault(x => x.Name == SelectedPianoVoicing?.Name) ?? voicings[0];
        return v.All.Select(p => p.Midi).ToList();
    }

    /// <summary>
    /// The selected chord as it sounds now, with exactly one note changed — so only that note moves when you hear it.
    /// </summary>
    public static IReadOnlyList<int> ApplyChange(IReadOnlyList<int> keys, ChordChange change)
    {
        var list = keys.ToList();
        switch (change.Kind)
        {
            case ChordChangeKind.Move:
                list = list.Select(k => ((k % 12) + 12) % 12 == change.FromPc ? k + change.Semitones : k).ToList();
                break;
            case ChordChangeKind.Drop:
                list = list.Where(k => ((k % 12) + 12) % 12 != change.FromPc).ToList();
                break;
            case ChordChangeKind.Add when list.Count > 0:
            {
                int low = list.Min(), high = list.Max();
                // the new note in the octave above the bass, kept clear of the bass register
                int k = low + (((change.ToPc - low) % 12) + 12) % 12;
                if (k <= low) k += 12;
                while (k < 52) k += 12;
                if (k > high + 12) k -= 12;
                if (!list.Contains(k)) list.Add(k);
                break;
            }
        }
        return list.Distinct().OrderBy(k => k).ToList();
    }

    /// <summary>Hear the selected chord, then the same chord with the one note changed.</summary>
    [RelayCommand]
    private void HearCompletion(CompletionItem? item)
    {
        if (_sound is null || item is null) return;
        var before = SelectedKeys();
        if (before.Count == 0) return;
        var after = ApplyChange(before, item.Change);
        if (after.Count == 0) return;
        _sound.PlayOnce(Arranger.Progression(new[] { new PlayBar(before, 2), new PlayBar(after, 3) },
            ChannelFor(Instrument), 100, Rhythm.WholeBar, StrumFor(Instrument), click: false), cut: true);
    }

    /// <summary>Hear this bar → the approach chord(s) → the next bar.</summary>
    [RelayCommand]
    private void HearApproach(ApproachItem? item)
    {
        if (_sound is null || item is null || SelectedBar is null) return;
        var bars = new List<PlayBar> { new(SelectedKeys(), 2) };
        foreach (var c in item.Approach.Chords) bars.Add(new PlayBar(KeysForChord(c), item.Approach.Chords.Count > 1 ? 1 : 2));
        bars.Add(new PlayBar(KeysForChord(item.Target), 3));
        _sound.PlayOnce(Arranger.Progression(bars.Where(b => b.Keys.Count > 0).ToList(),
            ChannelFor(Instrument), Math.Clamp(Bpm, 70, 130), Rhythm.WholeBar, StrumFor(Instrument), click: false), cut: true);
    }

    /// <summary>A single piano note, whatever the instrument (the identify keyboard).</summary>
    /// <summary>One open string, on the instrument's sound (the tuning editor).</summary>
    public void PlayOpenString(int midi)
    {
        if (_sound is not null && midi is >= 0 and <= 127) _sound.PlayOnce(Arranger.Note(midi, ChannelFor(Instrument)), cut: true);
    }

    /// <summary>Notes strummed low to high on the instrument's sound (all open strings in the tuning editor).</summary>
    public void PlayStrum(IReadOnlyList<int> keys)
    {
        if (_sound is not null && keys.Count > 0) _sound.PlayOnce(Arranger.Chord(keys, ChannelFor(Instrument), Math.Max(40, StrumFor(Instrument))), cut: true);
    }

    public void PlayPianoNote(int midi)
    {
        if (_sound is not null && midi is >= 0 and <= 127) _sound.PlayOnce(Arranger.Note(midi, Channels.Piano));
    }

    /// <summary>The scale up and down in eighth notes (at the tempo) over the chord held softly.</summary>
    [RelayCommand]
    private void PlayScale(ScaleItem? item)
    {
        if (_sound is null || item?.Scale is not { } scale) return;
        int pc = scale.Tonic.PitchClass;
        int tonic = 57 + ((pc - 57 % 12) % 12 + 12) % 12;               // the tonic between A3 and G♯4
        var up = scale.Type.Intervals.Select(i => tonic + i.Semitones).Append(tonic + 12).Distinct().OrderBy(k => k).ToList();
        _sound.PlayOnce(Arranger.ScaleOverChord(up, SelectedKeys(), ChannelFor(Instrument), Bpm), cut: true);
    }

    // ───────────────────────── MIDI export ─────────────────────────

    /// <summary>The progression as a Standard MIDI File (same notes and timing as playback, drums included, without the click).</summary>
    public byte[] ExportMidi()
    {
        int ch = ChannelFor(Instrument);
        var programs = new Dictionary<int, int>
        {
            [ch] = _sound?.ProgramOf(ch) ?? (ch == Channels.Piano ? 0 : ch == Channels.Bass ? 33 : 25),
            [Channels.Drums] = SelectedDrumKit.Program,
        };
        string title = string.Join(" ", Bars.Select(b => b.Chord.AsciiSymbol));
        return MidiFileWriter.Write(BuildProgressionPlan(click: false), programs, title.Length > 120 ? title[..120] : title);
    }
}
