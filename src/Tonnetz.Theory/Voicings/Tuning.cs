namespace Tonnetz.Theory;

public enum InstrumentKind { Guitar, Bass, Ukulele, Other }

/// <summary>A fretted instrument tuning. Strings are listed from the lowest-numbered string physically on top
/// (the thick string on guitar/bass) to the thinnest, i.e. index 0 = guitar's 6th string.</summary>
public sealed record Tuning(string Name, InstrumentKind Instrument, IReadOnlyList<Pitch> Strings, int Frets = 22)
{
    public int StringCount => Strings.Count;

    /// <summary>Conventional string number (thinnest = 1) for a string index.</summary>
    public int StringNumber(int index) => StringCount - index;

    public Pitch PitchAt(int stringIndex, int fret)
    {
        var open = Strings[stringIndex];
        return Pitch.FromMidi(open.Midi + fret);
    }

    public string Notation => Strings.Select(s => s.Note.Name).Join(" ");

    /// <summary>Scientific names of the open strings ("E2 A2 D3 G3 B3 E4"), for saving and for <see cref="Custom"/>.</summary>
    public string PitchList => Strings.Select(s => s.Note.AsciiName + s.Octave).Join(" ");

    /// <summary>
    /// The instrument with a capo on fret <paramref name="capo"/>: every open string sounds <paramref name="capo"/>
    /// semitones higher and fret numbers count from the capo (fret 0 = the capo), so shapes come out as the hand plays
    /// them. Capo 0 is the tuning itself.
    /// </summary>
    public Tuning WithCapo(int capo)
    {
        if (capo <= 0) return this;
        capo = Math.Min(capo, Frets - 5);
        return this with
        {
            Name = $"{Name} · capo {capo}",
            Strings = Strings.Select(p => Pitch.FromMidi(p.Midi + capo, SpellingPreference.Flats)).ToList(),
            Frets = Frets - capo,
        };
    }
    public override string ToString() => $"{Name} ({Notation})";

    public static Tuning Custom(string name, InstrumentKind kind, string pitches, int frets = 22)
        => new(name, kind, pitches.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Pitch.Parse).ToList(), frets);

    public static readonly Tuning GuitarStandard = Custom("Standard", InstrumentKind.Guitar, "E2 A2 D3 G3 B3 E4");
    public static readonly Tuning GuitarDropD = Custom("Drop D", InstrumentKind.Guitar, "D2 A2 D3 G3 B3 E4");
    public static readonly Tuning GuitarDropC = Custom("Drop C", InstrumentKind.Guitar, "C2 G2 C3 F3 A3 D4");
    public static readonly Tuning GuitarHalfStepDown = Custom("Half-step down", InstrumentKind.Guitar, "Eb2 Ab2 Db3 Gb3 Bb3 Eb4");
    public static readonly Tuning GuitarDadgad = Custom("DADGAD", InstrumentKind.Guitar, "D2 A2 D3 G3 A3 D4");
    public static readonly Tuning GuitarOpenG = Custom("Open G", InstrumentKind.Guitar, "D2 G2 D3 G3 B3 D4");
    public static readonly Tuning GuitarOpenD = Custom("Open D", InstrumentKind.Guitar, "D2 A2 D3 F#3 A3 D4");
    public static readonly Tuning GuitarOpenE = Custom("Open E", InstrumentKind.Guitar, "E2 B2 E3 G#3 B3 E4");
    public static readonly Tuning GuitarOpenC = Custom("Open C", InstrumentKind.Guitar, "C2 G2 C3 G3 C4 E4");
    public static readonly Tuning Guitar7String = Custom("7-string standard", InstrumentKind.Guitar, "B1 E2 A2 D3 G3 B3 E4", 24);
    public static readonly Tuning Bass4 = Custom("Bass 4-string", InstrumentKind.Bass, "E1 A1 D2 G2", 24);
    public static readonly Tuning Bass5 = Custom("Bass 5-string", InstrumentKind.Bass, "B0 E1 A1 D2 G2", 24);
    public static readonly Tuning Bass6 = Custom("Bass 6-string", InstrumentKind.Bass, "B0 E1 A1 D2 G2 C3", 24);
    public static readonly Tuning BassDropD = Custom("Bass drop D", InstrumentKind.Bass, "D1 A1 D2 G2", 24);
    public static readonly Tuning UkuleleStandard = Custom("Ukulele (re-entrant)", InstrumentKind.Ukulele, "G4 C4 E4 A4", 15);

    public static IReadOnlyList<Tuning> Presets { get; } = new[]
    {
        GuitarStandard, GuitarDropD, GuitarDropC, GuitarHalfStepDown, GuitarDadgad, GuitarOpenG, GuitarOpenD, GuitarOpenE,
        GuitarOpenC, Guitar7String, Bass4, Bass5, Bass6, BassDropD, UkuleleStandard
    };
}
