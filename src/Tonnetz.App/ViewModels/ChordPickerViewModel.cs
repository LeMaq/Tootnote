using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tonnetz.Theory;

using Tonnetz.App.Localization;

namespace Tonnetz.App.ViewModels;

public enum PickerMode { Replace, InsertAfter, Append }

/// <summary>
/// Chord picker: root on a circle of fifths, chord type by family, optional slash bass, or a typed symbol.
/// The selection and the text box stay in sync both ways.
/// </summary>
public partial class ChordPickerViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly Scale _key;
    private bool _syncing;

    public const double CircleSize = 340, ButtonSize = 48;

    public ChordPickerViewModel(MainViewModel main, PickerMode mode, Chord? current, Scale key, int barNumber)
    {
        _main = main;
        _key = key;
        Mode = mode;
        Title = mode switch
        {
            PickerMode.Replace => L.F("Replace bar {0}", barNumber),
            PickerMode.InsertAfter => L.F("Insert after bar {0}", barNumber),
            _ => L.T("Add a chord")
        };
        Subtitle = current is null ? L.F("Key: {0}", key.Name) : L.F("Currently {0} · key {1}", current.Symbol, key.Name);
        ConfirmText = mode switch { PickerMode.Replace => "Replace", PickerMode.InsertAfter => "Insert", _ => "Add" };
        ShowInsertAfter = mode == PickerMode.Replace;
        OnlyInKeyText = L.F("Only chords in {0}", key.Name);

        // circle of fifths: C at the top, clockwise
        string[] names = { "C", "G", "D", "A", "E", "B", "F♯", "D♭", "A♭", "E♭", "B♭", "F" };
        double r = CircleSize / 2 - ButtonSize / 2 - 4, c = CircleSize / 2;
        for (int i = 0; i < 12; i++)
        {
            double th = i * Math.PI / 6;
            var note = Note.Parse(names[i]);
            Roots.Add(new RootItem(note, c + r * Math.Sin(th) - ButtonSize / 2, c - r * Math.Cos(th) - ButtonSize / 2, key.Contains(note)));
        }

        Families = new[]
        {
            new FamilyTab(L.T("Major"), new[] { ChordFamily.Major }),
            new FamilyTab(L.T("Minor"), new[] { ChordFamily.Minor }),
            new FamilyTab(L.T("Dominant"), new[] { ChordFamily.Dominant }),
            new FamilyTab(L.T("Diminished"), new[] { ChordFamily.Diminished, ChordFamily.HalfDiminished }),
            new FamilyTab(L.T("Sus · aug · power"), new[] { ChordFamily.Suspended, ChordFamily.Augmented, ChordFamily.Power }),
        };

        var start = current ?? key.Harmonize()[0];
        _syncing = true;
        SelectRoot(start.Root);
        SelectFamilyFor(start.Quality);
        RebuildQualities(start.Quality);
        RebuildBass(start.Bass);
        _syncing = false;
        Typed = start.AsciiSymbol;
    }

    public PickerMode Mode { get; }
    public string Title { get; }
    public string Subtitle { get; }
    public string ConfirmText { get; }
    public bool ShowInsertAfter { get; }
    public string OnlyInKeyText { get; }

    public ObservableCollection<RootItem> Roots { get; } = new();
    public IReadOnlyList<FamilyTab> Families { get; }
    public ObservableCollection<QualityItem> Qualities { get; } = new();
    public ObservableCollection<BassItem> BassOptions { get; } = new();

    /// <summary>The selected bass note, for the compact layout's drop-down (the pills use <see cref="PickBassCommand"/>).</summary>
    public BassItem? SelectedBassOption
    {
        get => BassOptions.FirstOrDefault(b => b.IsSelected);
        set { if (value is not null && !value.IsSelected) PickBass(value); }
    }

    [ObservableProperty] public partial bool OnlyInKey { get; set; }
    [ObservableProperty] public partial string Typed { get; set; } = "";
    [ObservableProperty] public partial Chord? Preview { get; set; }
    [ObservableProperty] public partial FrettedVoicing? PreviewVoicing { get; set; }
    [ObservableProperty] public partial string PreviewSymbol { get; set; } = "";
    [ObservableProperty] public partial string PreviewNotes { get; set; } = "";
    [ObservableProperty] public partial string PreviewInfo { get; set; } = "";
    [ObservableProperty] public partial bool HasError { get; set; }
    [ObservableProperty] public partial string RootCentre { get; set; } = "";

    public bool CanConfirm => Preview is not null;

    /// <summary>The root as the user spelled it (typing C♯ keeps C♯ even though the circle's button says D♭).</summary>
    private Note _root = Note.C;
    private Note RootNote => _root;

    partial void OnOnlyInKeyChanged(bool value) => RebuildQualities(Qualities.FirstOrDefault(q => q.IsSelected)?.Quality);

    partial void OnTypedChanged(string value)
    {
        if (Chord.TryParse(value, out var chord) && chord is not null)
        {
            Preview = chord;
            HasError = false;
            PreviewSymbol = chord.Symbol;
            PreviewNotes = $"{string.Join(" ", chord.Notes.Select(n => n.Name))} · {chord.Quality.Name.ToLowerInvariant()}";
            PreviewVoicing = FrettedVoicer.Best(chord, Tuning.GuitarStandard);
            int shapes = FrettedVoicer.Voicings(chord, Tuning.GuitarStandard).Count;
            bool inKey = (chord.Mask & ~_key.Mask) == 0;
            PreviewInfo = $"{chord.Quality.Formula} · " + L.F("{0} guitar shapes", shapes) + " · " + (inKey ? L.F("in {0}", _key.Name) : L.F("outside {0}", _key.Name));
            if (!_syncing)
            {
                _syncing = true;
                SelectRoot(chord.Root);
                SelectFamilyFor(chord.Quality);
                RebuildQualities(chord.Quality);
                RebuildBass(chord.Bass);
                _syncing = false;
            }
        }
        else
        {
            Preview = null;
            HasError = !string.IsNullOrWhiteSpace(value);
            PreviewSymbol = "—";
            PreviewNotes = HasError ? L.F("Can’t read “{0}” as a chord", value) : L.T("Type a chord symbol");
            PreviewInfo = L.T("Examples:") + " Cmaj7, F♯m7♭5, B♭13♯11, Am7/G, C7(b9,#11)";
            PreviewVoicing = null;
        }
        OnPropertyChanged(nameof(CanConfirm));
        ConfirmCommand.NotifyCanExecuteChanged();
        InsertAfterCommand.NotifyCanExecuteChanged();
    }

    private void SelectRoot(Note note)
    {
        _root = note;
        foreach (var r in Roots) r.IsSelected = r.Note.PitchClass == note.PitchClass;
        RootCentre = note.Name;
    }

    private void SelectFamilyFor(ChordQuality q)
    {
        foreach (var f in Families) f.IsSelected = f.Families.Contains(q.Family);
        if (!Families.Any(f => f.IsSelected)) Families[0].IsSelected = true;
    }

    private void RebuildQualities(ChordQuality? selected)
    {
        var fam = Families.First(f => f.IsSelected);
        var root = RootNote;
        Qualities.Clear();
        foreach (var q in ChordCatalog.All.Where(q => fam.Families.Contains(q.Family)))
        {
            bool inKey = (new Chord(root, q).Mask & ~_key.Mask) == 0;
            if (OnlyInKey && !inKey && q != selected) continue;
            Qualities.Add(new QualityItem(q, root, inKey) { IsSelected = q == selected });
        }
    }

    private void RebuildBass(Note? bass)
    {
        var root = RootNote;
        var q = Qualities.FirstOrDefault(x => x.IsSelected)?.Quality ?? ChordCatalog.Major;
        BassOptions.Clear();
        BassOptions.Add(new BassItem(L.F("Root ({0})", root.Name), null) { IsSelected = bass is null });
        foreach (var t in new Chord(root, q).Tones.Skip(1).Take(6))
            BassOptions.Add(new BassItem($"{t.Note.Name} · {t.Label}", t.Note) { IsSelected = bass is { } b && b.PitchClass == t.Note.PitchClass });
        OnPropertyChanged(nameof(SelectedBassOption));
    }

    private void Compose()
    {
        var q = Qualities.FirstOrDefault(x => x.IsSelected)?.Quality;
        if (q is null) return;
        var bass = BassOptions.FirstOrDefault(b => b.IsSelected)?.Note;
        var chord = new Chord(RootNote, q, bass);
        _syncing = true;
        Typed = chord.AsciiSymbol;
        _syncing = false;
    }

    [RelayCommand]
    private void PickRoot(RootItem? root)
    {
        if (root is null) return;
        var q = Qualities.FirstOrDefault(x => x.IsSelected)?.Quality;
        SelectRoot(root.Note);
        RebuildQualities(q);
        RebuildBass(null);
        Compose();
        Hear();
    }

    [RelayCommand]
    private void PickFamily(FamilyTab? tab)
    {
        if (tab is null) return;
        foreach (var f in Families) f.IsSelected = f == tab;
        RebuildQualities(null);
    }

    [RelayCommand]
    private void PickQuality(QualityItem? item)
    {
        if (item is null) return;
        foreach (var q in Qualities) q.IsSelected = q == item;
        RebuildBass(null);
        Compose();
        Hear();
    }

    [RelayCommand]
    private void PickBass(BassItem? item)
    {
        if (item is null) return;
        foreach (var b in BassOptions) b.IsSelected = b == item;
        OnPropertyChanged(nameof(SelectedBassOption));
        Compose();
        Hear();
    }

    /// <summary>Picking a root, a chord type or a bass plays the result (if "play chords when I select them" is on).</summary>
    private void Hear()
    {
        if (Preview is { } c) _main.HearChord(c);
    }

    /// <summary>▶ next to the preview: always plays, whatever the setting.</summary>
    [RelayCommand]
    private void PlayPreview()
    {
        if (Preview is { } c) _main.HearChord(c, always: true);
    }

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private void Confirm() { if (Preview is { } c) _main.ApplyPicked(Mode, c); }

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private void InsertAfter() { if (Preview is { } c) _main.ApplyPicked(PickerMode.InsertAfter, c); }

    [RelayCommand]
    private void Cancel() => _main.CloseOverlayCommand.Execute(null);
}
