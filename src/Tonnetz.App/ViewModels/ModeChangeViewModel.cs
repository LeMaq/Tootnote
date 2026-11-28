using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tonnetz.App.Localization;
using Tonnetz.Theory;

namespace Tonnetz.App.ViewModels;

/// <summary>A mode to move to, with what sets it apart from the major scale (Lydian: ♯4).</summary>
public sealed partial class ModeOption : ObservableObject
{
    public ModeOption(ScaleType type, string tonicName)
    {
        Type = type;
        Name = type.Name;
        var major = ScaleCatalog.Major.Intervals;
        var diff = type.Intervals.Zip(major).Where(x => x.First.Semitones != x.Second.Semitones).Select(x => x.First.Degree).ToList();
        Difference = diff.Count == 0 ? L.T("the major scale") : string.Join(" ", diff);
        Title = $"{tonicName} {type.Name}";
    }
    public ScaleType Type { get; }
    public string Name { get; }
    public string Title { get; }
    public string Difference { get; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
}

/// <summary>A new home note with the same seven notes (relative): "D Dorian".</summary>
public sealed partial class RelativeOption : ObservableObject
{
    public RelativeOption(Scale scale) { Scale = scale; Title = scale.Name; }
    public Scale Scale { get; }
    public string Title { get; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
}

public sealed record ShiftRow(int Bar, ShiftedChord Shift)
{
    public string Number => Bar.ToString();
    public string From => Shift.From.Symbol;
    public string To => Shift.To.Symbol;
    public bool Changed => Shift.Differs;
    public string Flag => Shift.Clash ? "⚠ " + L.T("clash: an extension a semitone above a chord tone")
        : Shift.Note switch
        {
            ShiftNote.Simplified => L.T("simplified: an extension had no chord in this mode"),
            ShiftNote.FollowsTarget => L.T("secondary dominant: follows its target"),
            ShiftNote.Kept => L.T("outside the key: kept"),
            ShiftNote.Same => L.T("unchanged"),
            _ => Shift.Explanation,
        };
    public Avalonia.Media.IBrush ToBrush => Shift.Clash ? Theme.Palette.Brush(Theme.Palette.DominantColor)
        : Changed ? Theme.Palette.AccentBrush : Theme.Palette.TextBrush;
}

/// <summary>
/// Theory › change the mode of the whole progression. "Same home note" rebuilds every chord on its degree with the new
/// mode's notes (C Ionian → C Dorian). "Same notes" keeps the chords and changes only which note is home
/// (C Ionian → A Aeolian). The home note is asked first: F Lydian and C Ionian are the same seven notes.
/// </summary>
public sealed partial class ModeChangeViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly Scale _detected;

    public ModeChangeViewModel(MainViewModel main, Scale key)
    {
        _main = main;
        _detected = key;
        Tonics = key.Notes.Select(n => n.Name).ToList();
        _tonic = key.Tonic.Name;
        Parallel = true;
        Rebuild();
    }

    public IReadOnlyList<string> Tonics { get; }

    private string _tonic;
    /// <summary>The home note the progression is heard in (one of the key's notes).</summary>
    public string Tonic
    {
        get => _tonic;
        set { if (value is null || value == _tonic) return; _tonic = value; OnPropertyChanged(); Rebuild(); }
    }

    /// <summary>The current key, read from the chosen home note.</summary>
    public Scale Home => ModeShift.Relative(_detected, Note.Parse(Tonic)) ?? _detected;
    public string HomeText => L.F("Now: {0}", Home.Name);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Relative))]
    public partial bool Parallel { get; set; }

    public bool Relative { get => !Parallel; set => Parallel = !value; }

    partial void OnParallelChanged(bool value) => Rebuild();

    [ObservableProperty] public partial IReadOnlyList<ModeOption> Modes { get; set; } = Array.Empty<ModeOption>();
    [ObservableProperty] public partial IReadOnlyList<RelativeOption> Relatives { get; set; } = Array.Empty<RelativeOption>();
    [ObservableProperty] public partial IReadOnlyList<ShiftRow> Rows { get; set; } = Array.Empty<ShiftRow>();
    [ObservableProperty] public partial string SummaryKeys { get; set; } = "";
    [ObservableProperty] public partial string SummaryDetail { get; set; } = "";
    public string Summary => $"{SummaryKeys} · {SummaryDetail}";
    partial void OnSummaryDetailChanged(string value) => OnPropertyChanged(nameof(Summary));

    private ScaleType? _targetType;
    private Scale? _targetRelative;

    private void Rebuild()
    {
        var home = Home;
        OnPropertyChanged(nameof(HomeText));
        Modes = ModeShift.Modes.Select(n => new ModeOption(ScaleCatalog.Get(n), home.Tonic.Name)).ToList();
        Relatives = home.Notes.Select(n => ModeShift.Relative(home, n)).OfType<Scale>().Select(s => new RelativeOption(s)).ToList();
        _targetType ??= Modes.Select(m => m.Type).FirstOrDefault(t => t != home.Type);
        _targetRelative ??= Relatives.Skip(5).FirstOrDefault()?.Scale;     // the relative minor of a major key
        foreach (var m in Modes) m.IsSelected = m.Type == _targetType;
        foreach (var r in Relatives) r.IsSelected = r.Scale.Name == _targetRelative?.Name;
        Preview();
    }

    [RelayCommand]
    private void PickMode(ModeOption? option)
    {
        if (option is null) return;
        _targetType = option.Type;
        foreach (var m in Modes) m.IsSelected = m == option;
        Preview();
    }

    [RelayCommand]
    private void PickRelative(RelativeOption? option)
    {
        if (option is null) return;
        _targetRelative = option.Scale;
        foreach (var r in Relatives) r.IsSelected = r == option;
        Preview();
    }

    private IReadOnlyList<Chord> Chords => _main.Bars.Select(b => b.Chord).ToList();

    private void Preview()
    {
        var home = Home;
        if (Parallel && _targetType is { } type)
        {
            var shifted = ModeShift.Parallel(Chords, home, type);
            Rows = shifted.Select((s, i) => new ShiftRow(i + 1, s)).ToList();
            var target = new Scale(home.Tonic, type);
            var moves = home.Notes.Zip(target.Notes).Where(x => x.First.PitchClass != x.Second.PitchClass)
                .Select(x => $"{x.First.Name} → {x.Second.Name}").ToList();
            int changed = shifted.Count(s => s.Differs);
            SummaryKeys = $"{home.Name} → {target.Name}";
            SummaryDetail = (moves.Count == 0 ? L.T("the same notes") : moves.Count == 1 ? L.F("1 note changes: {0}", moves[0]) : L.F("{0} notes change: {1}", moves.Count, string.Join(", ", moves))) +
                      " · " + L.F("{0} of {1} chords change", changed, shifted.Count);
        }
        else if (!Parallel && _targetRelative is { } rel)
        {
            Rows = Chords.Select((c, i) => new ShiftRow(i + 1, new ShiftedChord(c, c, ShiftNote.Same, "", false))).ToList();
            SummaryKeys = $"{home.Name} → {rel.Name}";
            SummaryDetail = L.T("the same notes and chords; a new home note, so every chord gets a new role");
        }
        HasClash = Rows.Any(r => r.Shift.Clash);
    }

    [ObservableProperty] public partial bool HasClash { get; set; }

    [RelayCommand] private void HearBefore() => _main.HearChords(Rows.Select(r => r.Shift.From));
    [RelayCommand] private void HearAfter() => _main.HearChords(Rows.Select(r => r.Shift.To));

    [RelayCommand]
    private void Apply()
    {
        if (Parallel && _targetType is { } type)
            _main.ApplyModeChange(Rows.Select(r => r.Shift.To).ToList(), new Scale(Home.Tonic, type));
        else if (_targetRelative is { } rel)
            _main.ApplyModeChange(null, rel);
        _main.CloseOverlayCommand.Execute(null);
    }

    [RelayCommand] private void Cancel() => _main.CloseOverlayCommand.Execute(null);
}
