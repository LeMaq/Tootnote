using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Tonnetz.App.Controls;
using Tonnetz.App.Theme;
using Tonnetz.Theory;

using Tonnetz.App.Localization;

namespace Tonnetz.App.ViewModels;

public enum Instrument { Guitar, Bass, Piano }

/// <summary>One bar of the progression.</summary>
public partial class BarViewModel : ObservableObject
{
    public BarViewModel(Chord chord, double beats)
    {
        Chord = chord;
        Beats = beats;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Symbol), nameof(AccessibleName))]
    public partial Chord Chord { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BeatsText))]
    public partial double Beats { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    public partial string Roman { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FunctionShort), nameof(FunctionBrush))]
    public partial HarmonicFunction Function { get; set; }

    [ObservableProperty] public partial string Role { get; set; } = "";
    [ObservableProperty] public partial bool IsSelected { get; set; }
    /// <summary>This bar is sounding right now (progression playback).</summary>
    [ObservableProperty] public partial bool IsPlaying { get; set; }
    [ObservableProperty] public partial FrettedVoicing? Voicing { get; set; }
    /// <summary>The guitar / bass shape chosen for this bar (index into the shape list; 0 = the best one).</summary>
    public int ShapeIndex { get; set; }
    /// <summary>The piano voicing chosen for this bar (null = the default one).</summary>
    public string? PianoVoicingName { get; set; }

    partial void OnChordChanged(Chord value) => ShapeIndex = 0;   // a new chord starts from its best shape
    [ObservableProperty] public partial IReadOnlyList<KeyMark>? PianoMarks { get; set; }
    /// <summary>The notes of the small keyboard on the tile, low to high ("F A C E").</summary>
    [ObservableProperty] public partial string PianoNotes { get; set; } = "";
    [ObservableProperty] public partial bool ShowPiano { get; set; }
    [ObservableProperty] public partial int PianoLow { get; set; } = 48;
    [ObservableProperty] public partial int PianoHigh { get; set; } = 71;

    public string Symbol => Chord.Symbol;
    public string FunctionShort => Palette.FunctionShort(Function);
    public IBrush FunctionBrush => Palette.Brush(Palette.FunctionColor(Function));
    /// <summary>After a language change.</summary>
    public void RefreshTexts() { OnPropertyChanged(nameof(BeatsText)); OnPropertyChanged(nameof(Role)); }

    public string BeatsText => Beats == 1 ? L.T("1 beat") : L.F("{0} beats", Beats.ToString("0.#"));
    public string AccessibleName => string.IsNullOrEmpty(Lyric) ? $"{Symbol}, {Roman}" : $"{Symbol}, {Roman}: {Lyric}";

    // ── the song: a section starts at this bar, the words sung over it, and whether a lyric line starts here ──

    /// <summary>Name of the section that starts at this bar ("Verse", "Chorus" …), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSection), nameof(SectionLabel), nameof(ShowFunction))]
    public partial string? Section { get; set; }

    /// <summary>The words sung over this bar, as written (spaces kept, so words split across bars join again; "\n" = a new lyric line inside the bar).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLyric), nameof(LyricPreview), nameof(AccessibleName))]
    public partial string Lyric { get; set; } = "";

    /// <summary>A lyric line starts at this bar.</summary>
    [ObservableProperty] public partial bool NewLine { get; set; }

    public bool HasSection => !string.IsNullOrWhiteSpace(Section);
    public bool ShowFunction => !HasSection;
    public string SectionLabel => Section?.Trim().ToUpperInvariant() ?? "";
    public bool HasLyric => !string.IsNullOrWhiteSpace(Lyric);
    public string LyricPreview => Lyric.Replace('\n', ' ').Trim();

    public Services.BarData ToData() => new()
    {
        Symbol = Chord.AsciiSymbol, Beats = Beats, Shape = ShapeIndex, PianoVoicing = PianoVoicingName,
        Section = HasSection ? Section!.Trim() : null,
        Lyric = string.IsNullOrEmpty(Lyric) ? null : Lyric,
        NewLine = NewLine,
    };

    /// <summary>A bar from saved data, or null when its chord can't be read.</summary>
    public static BarViewModel? FromData(Services.BarData b) =>
        Chord.TryParse(b.Symbol, out var c) && c is not null
            ? new BarViewModel(c, b.Beats)
            {
                ShapeIndex = Math.Max(0, b.Shape), PianoVoicingName = b.PianoVoicing,
                Section = string.IsNullOrWhiteSpace(b.Section) ? null : b.Section, Lyric = b.Lyric ?? "", NewLine = b.NewLine,
            }
            : null;
}

public sealed record NoteChip(string Name, string Degree, bool IsCharacteristic);

public sealed record ToneRow(string Degree, string Note, string Detail, string Hz)
{
    public IBrush DegreeBrush => Palette.DegreeBrush(Degree);
}

/// <summary>A chord one note away from the selected one (chord lab: add / drop / move a note).</summary>
public sealed record CompletionItem(ChordChange Change, bool InKey)
{
    public Chord Chord => Change.To;
    public string Result => Change.To.Symbol;
    public string Note => Change.Change;
    public string Degree => Change.Degree;
    public string Explanation => Change.Explanation;
    public string Icon => Change.Kind switch { ChordChangeKind.Add => "plus", ChordChangeKind.Drop => "minus", _ => "replace" };
    public IBrush DegreeBrush => Palette.DegreeBrush(Degree);
    public string KeyText => Change.Transform is { } t ? (InKey ? $"{t} · " + L.T("in key") : t) : InKey ? L.T("in key") : L.T("outside");
    public IBrush KeyBrush => InKey ? Palette.Brush(Palette.TonicColor) : Change.Transform is not null ? Palette.AccentBrush : Palette.FaintBrush;
}

/// <summary>A way to lead into the next bar's chord (one or two chords to insert).</summary>
public sealed record ApproachItem(Approach Approach, Chord Target)
{
    public string Name => Approach.Name;
    public string Label => Approach.Label;
    public string Symbols => Approach.Symbols;
    public string Explanation => Approach.Explanation;
}

public sealed record ScaleItem(string Name, bool InKey, string Tensions, string Avoid)
{
    /// <summary>The scale itself (to play it).</summary>
    public Scale? Scale { get; init; }
    public bool HasAvoid => Avoid.Length > 0;
}

public sealed record NextItem(Chord Chord, string Roman, string Reason)
{
    public string Symbol => Chord.Symbol;
}

public sealed record AltItem(int Index, FrettedVoicing Voicing)
{
    public bool IsSelected { get; init; }
    public string Tab => Voicing.Tab;
    /// <summary>Short caption for a mini diagram: the tab when it is short, otherwise just the position.</summary>
    public string Caption => Voicing.MaxFret <= 9 ? Voicing.Tab : L.F("fret {0}", Voicing.MinFret);
}

public partial class PianoVoicingItem : ObservableObject
{
    public PianoVoicingItem(string name, PianoVoicing voicing)
    {
        Name = name;
        Voicing = voicing;
        string left = string.Join(" ", voicing.LeftHand.Select(p => p.Name));
        string right = string.Join(" ", voicing.RightHand.Select(p => p.Name));
        Hands = left.Length == 0 ? right : right.Length == 0 ? left : $"L {left} · R {right}";
    }

    /// <summary>The keys, by hand: "L F2 C3 · R E4 A4".</summary>
    public string Hands { get; }

    public string Name { get; }
    public PianoVoicing Voicing { get; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
}

/// <summary>A root button on the chord picker's circle of fifths, positioned by angle.</summary>
public partial class RootItem : ObservableObject
{
    public RootItem(Note note, double x, double y, bool inKey)
    {
        Note = note;
        X = x;
        Y = y;
        InKey = inKey;
    }

    public Note Note { get; }
    public string Name => Note.Name;
    public double X { get; }
    public double Y { get; }
    public bool InKey { get; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
}

public partial class FamilyTab : ObservableObject
{
    public FamilyTab(string name, ChordFamily[] families)
    {
        Name = name;
        Families = families;
        Count = ChordCatalog.All.Count(q => families.Contains(q.Family));
    }

    public string Name { get; }
    public ChordFamily[] Families { get; }
    public int Count { get; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
}

public partial class QualityItem : ObservableObject
{
    public QualityItem(ChordQuality quality, Note root, bool inKey)
    {
        Quality = quality;
        Display = root.Name + quality.DisplaySymbol;
        InKey = inKey;
    }

    public ChordQuality Quality { get; }
    public string Display { get; }
    public string Formula => Quality.Formula;
    public bool InKey { get; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
}

public partial class BassItem : ObservableObject
{
    public BassItem(string label, Note? note)
    {
        Label = label;
        Note = note;
    }

    public string Label { get; }
    public Note? Note { get; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
}

public sealed record MatchItem(ChordMatch Match)
{
    public string Symbol => Match.Chord.Symbol;
    public string Confidence => Match.Confidence >= 0.995 ? "≈100 %" : Match.Confidence < 0.001 ? "< 0.1 %" : $"{Match.Confidence * 100:0.#} %";
    public string Explanation => Match.Explanation;
}

public sealed record AddNoteItem(ChordCompletion Completion)
{
    public string Added => "+ " + string.Join(" ", Completion.Added.Select(a => a.Note.Name));
    public string Result => Completion.Chord.Symbol;
}

/// <summary>One bar on the play-along lane: where it sits in time and everything needed to draw it big.</summary>
public sealed record PlayCard(
    int Bar,
    double Start,
    double Beats,
    string Symbol,
    string Roman,
    HarmonicFunction Function,
    FrettedVoicing? Voicing,
    IReadOnlyList<KeyMark>? PianoMarks,
    int PianoLow,
    int PianoHigh,
    string Notes,
    DiagramLabels Labels = DiagramLabels.Degrees)
{
    public bool ShowPiano => Voicing is null;
    public IBrush FunctionBrush => Palette.Brush(Palette.FunctionColor(Function));
    public string FunctionShort => Palette.FunctionShort(Function);
    public string BeatsText => Beats == 1 ? L.T("1 beat") : L.F("{0} beats", Beats.ToString("0.#"));
    public double End => Start + Beats;
}
