using System.Text;
using Tonnetz.Theory;

// Tonnetz command line — a quick way to use the theory engine before the app UI exists.
Console.OutputEncoding = Encoding.UTF8;

if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
{
    Console.WriteLine("""
        tonnetz identify <notes>            name a chord from notes, lowest first    e.g. identify G C E
        tonnetz complete <notes>            what to add to reach other chords        e.g. complete C E Bb
        tonnetz chord <symbol> [tuning]     notes, shapes, piano voicings, scales    e.g. chord Cm9 "Drop D"
        tonnetz scale <tonic> <name>        notes, key signature, chords             e.g. scale F Lydian
        tonnetz analyze <chords>            key/mode of a progression + per chord    e.g. analyze F G Am F
        tonnetz next <tonic> <mode> <chord> what could come next                     e.g. next C Ionian Dm7
        tonnetz tunings                     list tuning presets
        """);
    return;
}

var rest = args.Skip(1).ToArray();
try
{
    switch (args[0].ToLowerInvariant())
    {
        case "identify": Identify(rest); break;
        case "complete": Complete(rest); break;
        case "chord": ChordInfo(rest); break;
        case "scale": ScaleInfo(rest); break;
        case "analyze": Analyze(rest); break;
        case "next": Next(rest); break;
        case "tunings":
            foreach (var t in Tuning.Presets) Console.WriteLine($"  {t.Name,-22} {t.Notation}");
            break;
        default: Console.WriteLine($"Unknown command '{args[0]}'. Try: tonnetz help"); break;
    }
}
catch (FormatException e) { Console.WriteLine(e.Message); }

static IReadOnlyList<Note> NotesFrom(string[] a) => ChordIdentifier.ParseNoteList(string.Join(' ', a));

static void Identify(string[] a)
{
    var notes = NotesFrom(a);
    Console.WriteLine($"Notes: {string.Join(" ", notes.Select(n => n.Name))}  (lowest = bass)\n");
    foreach (var m in ChordIdentifier.Identify(notes).Take(6))
        Console.WriteLine($"  {m.Chord.Symbol,-14} {m.Confidence,5:P0}   {m.Explanation}");
}

static void Complete(string[] a)
{
    foreach (var c in ChordIdentifier.Completions(NotesFrom(a)).Take(15))
        Console.WriteLine($"  {c.Description}");
}

static void ChordInfo(string[] a)
{
    var chord = Chord.Parse(a[0]);
    var tuning = a.Length > 1 ? Tuning.Presets.First(t => t.Name.Equals(a[1], StringComparison.OrdinalIgnoreCase)) : Tuning.GuitarStandard;
    Console.WriteLine($"{chord.Symbol} — {chord.Quality.Name}   ({chord.Inversion})");
    Console.WriteLine($"  Notes:     {string.Join("  ", chord.Tones.Select(t => $"{t.Note.Name}({t.Label})"))}");
    Console.WriteLine($"  Formula:   {chord.Quality.Formula}");
    var scales = ChordScaleAdvisor.ScalesFor(chord, max: 4);
    Console.WriteLine($"  Scales:    {string.Join(", ", scales.Select(s => s.Name))}");
    if (scales.Count > 0)
    {
        var tens = ChordScaleAdvisor.Tensions(chord, scales[0]);
        Console.WriteLine($"  Tensions in {scales[0].Name}: {string.Join(", ", tens.Select(t => t.IsAvoid ? $"({t.Label} avoid)" : t.Label))}");
    }
    Console.WriteLine($"\n  {tuning}:");
    foreach (var v in FrettedVoicer.Voicings(chord, tuning).Take(4))
    {
        Console.WriteLine($"\n  {v.Tab}   {v.Description}   difficulty {v.Difficulty}/5");
        Console.Write(Diagram(v));
    }
    Console.WriteLine("\n  Piano:");
    foreach (var p in PianoVoicer.Voicings(chord).Where(p => !p.Name.StartsWith("Drop 3")))
        Console.WriteLine($"    {p.Name,-26} {string.Join(" ", p.All)}");
}

static string Diagram(FrettedVoicing v)
{
    var sb = new StringBuilder();
    int n = v.Frets.Count;
    int start = v.BaseFret;
    int rows = Math.Max(4, v.MaxFret - start + 1);
    sb.Append("    ");
    for (int s = 0; s < n; s++) sb.Append(v.Frets[s] is null ? " x " : v.Frets[s] == 0 ? " o " : "   ");
    sb.AppendLine();
    sb.Append("    ").Append(start == 1 ? new string('═', n * 3) : new string('─', n * 3)).AppendLine();
    for (int r = 0; r < rows; r++)
    {
        int fret = start + r;
        sb.Append("    ");
        for (int s = 0; s < n; s++)
        {
            bool here = v.Frets[s] == fret;
            bool barre = v.Barre is { } b && b.Fret == fret && s >= b.FromStringIndex && s <= b.ToStringIndex;
            sb.Append(here ? $" {v.Fingers[s]} " : barre ? "━━━" : " │ ");
        }
        sb.AppendLine(r == 0 && start > 1 ? $"  {start}fr" : "");
    }
    sb.Append("    ");
    for (int s = 0; s < n; s++) sb.Append($"{v.Labels[s] ?? "",3}");
    sb.AppendLine();
    return sb.ToString();
}

static void ScaleInfo(string[] a)
{
    var scale = Scale.Parse(string.Join(' ', a));
    Console.WriteLine(scale.NotationSummary);
    Console.WriteLine($"  Notes:   {string.Join(" ", scale.Notes.Select(n => n.Name))}");
    Console.WriteLine($"  Degrees: {scale.Type.Formula}");
    Console.WriteLine($"  Steps:   {string.Join(" ", scale.Type.StepPattern)}");
    var chords = scale.Harmonize();
    if (chords.Count > 0)
        Console.WriteLine($"  Chords:  {string.Join("  ", chords.Select(c => $"{c.Symbol} ({RomanNumeral.For(c, scale.Tonic)})"))}");
    Console.WriteLine($"  Pitches: {string.Join(" ", scale.PitchesFrom(4).Select(p => $"{p.Name}={p.Frequency():F2}Hz"))}");
}

static void Analyze(string[] a)
{
    var analysis = ProgressionAnalyzer.Analyze(string.Join(' ', a));
    foreach (var r in analysis.Regions)
    {
        Console.WriteLine($"Chords {r.StartIndex + 1}–{r.EndIndex + 1}{(r.IsAmbiguous ? "  (ambiguous tonal centre)" : "")}");
        foreach (var c in r.Candidates.Take(4))
            Console.WriteLine($"  {c.Scale.Name,-26} {c.Confidence,5:P0}   {c.KeySignature.Description}");
        Console.WriteLine($"  Why {r.Best.Scale.Name}: {string.Join("; ", r.Best.Reasons)}");
        Console.WriteLine($"  Notes: {string.Join(" ", r.Best.Scale.Notes.Select(n => n.Name))}   ({r.Best.Scale.NotationSummary})\n");
    }
    foreach (var c in analysis.Chords)
        Console.WriteLine($"  {c.Chord.Symbol,-10} {c.Roman,-10} {c.Function,-12} {c.Role,-40} play: {string.Join(" / ", c.ChordScales.Take(2).Select(s => s.Name))}");
}

static void Next(string[] a)
{
    var key = Scale.Parse($"{a[0]} {a[1]}");
    var current = a.Length > 2 ? Chord.Parse(a[2]) : null;
    foreach (var s in NextChordSuggester.Suggest(key, current, 10))
        Console.WriteLine($"  {s.Chord.Symbol,-10} {s.Roman,-10} {s.Reason}");
}
