using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tonnetz.App.Audio;
using Tonnetz.App.Localization;
using Tonnetz.App.Services;

namespace Tonnetz.App.ViewModels;

/// <summary>Drums under the progression: style, kit, feel, intensity, fills, count-in, level.</summary>
public partial class MainViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DrumsText))]
    public partial bool DrumsOn { get; set; }

    public IReadOnlyList<DrumStyleOption> DrumStyles => DrumStyleOption.All;
    public IReadOnlyList<DrumKitOption> DrumKits => DrumKitOption.All;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DrumsText), nameof(DrumGrid), nameof(DrumStyleItems), nameof(PatternTitle))]
    public partial DrumStyleOption SelectedDrumStyle { get; set; } = DrumStyleOption.All[0];

    [ObservableProperty] public partial DrumKitOption SelectedDrumKit { get; set; } = DrumKitOption.All[0];

    /// <summary>Where the off-beat eighth falls, in % of the beat: 50 straight … 75 hard swing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SwingText))]
    public partial double Swing { get; set; } = 50;

    /// <summary>0 soft, 1 groove, 2 busy.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IntensityText), nameof(DrumGrid))]
    public partial double DrumIntensity { get; set; } = 1;

    [ObservableProperty] public partial bool FillAtEnd { get; set; } = true;
    [ObservableProperty] public partial bool FillEvery4 { get; set; }
    [ObservableProperty] public partial bool DrumCrash { get; set; } = true;
    [ObservableProperty] public partial bool FillBeforeSections { get; set; } = true;
    [ObservableProperty] public partial bool CountIn { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DrumVolumeText))]
    public partial double DrumVolume { get; set; } = 65;

    /// <summary>The drum hits of one round, for the play-along time line (null with the drums off).</summary>
    [ObservableProperty] public partial IReadOnlyList<DrumHit>? PlayDrums { get; set; }

    /// <summary>Beats of count-in before the music starts (0 = none) — the play-along view counts them.</summary>
    public double LeadInBeats { get; private set; }

    /// <summary>The styles as buttons, the chosen one marked.</summary>
    public IReadOnlyList<DrumStyleItem> DrumStyleItems => DrumStyleOption.All.Select(o => new DrumStyleItem(o, o == SelectedDrumStyle)).ToList();

    public string PatternTitle => L.F("PATTERN · {0}", SelectedDrumStyle.Name.ToUpperInvariant());

    public string DrumsText => DrumsOn ? SelectedDrumStyle.Name : L.T("Drums");
    public string SwingText => Swing < 50.5 ? L.T("straight") : $"{Swing:0} %";
    public string DrumVolumeText => $"{DrumVolume:0} %";
    public string IntensityText => Intensity switch
    {
        Audio.DrumIntensity.Soft => L.T("Soft"),
        Audio.DrumIntensity.Busy => L.T("Busy"),
        _ => L.T("Groove"),
    };

    private DrumIntensity Intensity => (DrumIntensity)Math.Clamp((int)Math.Round(DrumIntensity), 0, 2);

    /// <summary>The groove of one bar, step by step, for the drums panel.</summary>
    public IReadOnlyList<DrumGridRow> DrumGrid => Drums.Grid(SelectedDrumStyle.Style, Intensity)
        .Select(r => r with { Name = L.T(r.Name) }).ToList();

    public DrumSettings CurrentDrums => new(SelectedDrumStyle.Style, Intensity, Swing / 100.0,
        FillEvery4 ? 4 : 0, FillAtEnd, DrumCrash, FillBeforeSections);

    [RelayCommand]
    private void PickDrumStyle(DrumStyleOption? style)
    {
        if (style is null) return;
        SelectedDrumStyle = style;
        DrumsOn = true;
        if (!IsPlaying) HearDrums();
    }

    /// <summary>Two bars of the drums alone (not while the progression plays: those changes are heard at once).</summary>
    [RelayCommand]
    private void HearDrums()
    {
        if (_sound is null || IsPlaying) return;
        _sound.PlayOnce(Drums.Preview(CurrentDrums, Bpm), cut: true);
    }

    partial void OnDrumsOnChanged(bool value) => DrumsChanged(always: true);

    partial void OnSelectedDrumStyleChanged(DrumStyleOption value)
    {
        // each style has the feel it is played with; the slider can still move it after
        if (_soundSettingsLoaded) Swing = value.Swing * 100;
        DrumsChanged();
    }

    partial void OnSwingChanged(double value)
    {
        double clamped = Math.Clamp(value, 50, 75);
        if (clamped != value) { Swing = clamped; return; }
        DrumsChanged();
    }

    partial void OnDrumIntensityChanged(double value) => DrumsChanged();
    partial void OnFillAtEndChanged(bool value) => DrumsChanged();
    partial void OnFillEvery4Changed(bool value) => DrumsChanged();
    partial void OnDrumCrashChanged(bool value) => DrumsChanged();
    partial void OnFillBeforeSectionsChanged(bool value) => DrumsChanged();
    partial void OnCountInChanged(bool value) => SettingsChanged(replan: false);

    partial void OnSelectedDrumKitChanged(DrumKitOption value)
    {
        if (value is null) return;
        _sound?.SetProgram(Channels.Drums, value.Program);
        SettingsChanged(replan: false);
        if (_soundSettingsLoaded && DrumsOn) HearDrums();
    }

    partial void OnDrumVolumeChanged(double value)
    {
        if (_sound is not null) _sound.DrumLevel = Math.Clamp(value, 0, 100) / 100;
        SettingsChanged(replan: false);
    }

    /// <summary>The drums changed: what plays now (and the drum lane) follows, if they are on or were just switched.</summary>
    private void DrumsChanged(bool always = false)
    {
        if (!_soundSettingsLoaded) return;
        Save();
        if (DrumsOn || always) OnPlanChanged();
    }

    private IReadOnlyList<DrumHit>? BuildPlayDrums() =>
        DrumsOn && Bars.Count > 0 ? Drums.Hits(Drums.Bars(Bars.Select(b => b.Beats).ToList(), CurrentDrums, SectionStarts())) : null;

    /// <summary>The count-in for Play: one bar of sticks (up to 4 beats) when the drums are on.</summary>
    private PlaybackPlan? BuildCountIn()
    {
        LeadInBeats = 0;
        if (!DrumsOn || !CountIn || Bars.Count == 0) return null;
        var plan = Drums.CountIn(Bpm, Math.Clamp(Math.Round(Bars[0].Beats), 2, 4));
        LeadInBeats = plan.LengthBeats;
        return plan;
    }

    private void LoadDrumSettings(SoundSettings s)
    {
        SelectedDrumStyle = DrumStyleOption.All.FirstOrDefault(o => o.Style.ToString() == s.DrumStyle) ?? DrumStyleOption.All[0];
        SelectedDrumKit = DrumKitOption.All.FirstOrDefault(k => k.Program == s.DrumKit) ?? DrumKitOption.All[0];
        Swing = Math.Clamp(s.Swing, 50, 75);
        DrumIntensity = Math.Clamp(s.DrumIntensity, 0, 2);
        FillAtEnd = s.FillAtEnd;
        FillEvery4 = s.FillEvery == 4;
        DrumCrash = s.DrumCrash;
        FillBeforeSections = s.FillBeforeSections;
        CountIn = s.CountIn;
        DrumVolume = Math.Clamp(s.DrumVolume, 0, 100);
        DrumsOn = s.Drums;
        if (_sound is not null)
        {
            _sound.SetProgram(Channels.Drums, SelectedDrumKit.Program);
            _sound.DrumLevel = DrumVolume / 100;
        }
    }

    private void SaveDrumSettings(SoundSettings s)
    {
        s.Drums = DrumsOn;
        s.DrumStyle = SelectedDrumStyle.Style.ToString();
        s.DrumKit = SelectedDrumKit.Program;
        s.Swing = Swing;
        s.DrumIntensity = (int)Intensity;
        s.FillAtEnd = FillAtEnd;
        s.FillEvery = FillEvery4 ? 4 : 0;
        s.DrumCrash = DrumCrash;
        s.FillBeforeSections = FillBeforeSections;
        s.CountIn = CountIn;
        s.DrumVolume = DrumVolume;
    }
}

/// <summary>A drum style button.</summary>
public sealed record DrumStyleItem(DrumStyleOption Option, bool IsSelected)
{
    public string Name => Option.Name;
}
