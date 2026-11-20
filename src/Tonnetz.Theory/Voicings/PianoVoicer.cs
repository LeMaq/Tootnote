namespace Tonnetz.Theory;

public sealed record PianoVoicing(string Name, string Description, IReadOnlyList<Pitch> LeftHand, IReadOnlyList<Pitch> RightHand)
{
    public IReadOnlyList<Pitch> All => LeftHand.Concat(RightHand).OrderBy(p => p.Midi).ToList();
    public int LowestMidi => All.Min(p => p.Midi);
    public int HighestMidi => All.Max(p => p.Midi);
}

/// <summary>
/// Builds the standard piano voicings from a chord's tones: close position and inversions, drop 2, drop 3,
/// shells, Bill Evans rootless A/B, and an open two-hand spread. All are derived from the formula.
/// </summary>
public static class PianoVoicer
{
    private const int LeftHandBassFloor = 40;   // E2
    private const int RightHandFloor = 55;      // G3
    private const int RootlessFloor = 50;       // D3 — rootless voicings sit around middle C

    public static IReadOnlyList<PianoVoicing> Voicings(Chord chord)
    {
        var list = new List<PianoVoicing>();
        var tones = chord.Tones.OrderBy(t => t.Interval.PitchClassOffset).ToList();
        var bassNote = chord.BassNote;
        var lhBass = new[] { Above(bassNote, LeftHandBassFloor) };

        // Close position (root position), one hand + optional bass
        var closeNotes = tones.Select(t => t.Note).ToList();
        list.Add(new PianoVoicing("Close position", "All chord tones stacked as tightly as possible above the root",
            chord.HasSlashBass ? lhBass : Array.Empty<Pitch>(), Stack(closeNotes, RightHandFloor)));

        // Inversions of the core chord (triad or 7th chord)
        var core = CoreTones(chord);
        if (core.Count is 3 or 4)
        {
            string[] names = { "Root position", "1st inversion", "2nd inversion", "3rd inversion" };
            for (int inv = 1; inv < core.Count; inv++)
            {
                var rotated = core.Skip(inv).Concat(core.Take(inv)).Select(t => t.Note).ToList();
                list.Add(new PianoVoicing(names[inv], $"{core[inv].Label} in the bass", Array.Empty<Pitch>(), Stack(rotated, RightHandFloor)));
            }
        }

        // Drop 2 / drop 3 (four-voice textures)
        var four = FourVoices(chord);
        if (four.Count == 4)
        {
            for (int inv = 0; inv < 4; inv++)
            {
                var close = Stack(four.Skip(inv).Concat(four.Take(inv)).Select(t => t.Note).ToList(), RightHandFloor + 2);
                var drop2 = Drop(close, 2);
                var drop3 = Drop(close, 3);
                var bassLabel = LabelOf(chord, drop2[0]);
                list.Add(new PianoVoicing($"Drop 2 ({bassLabel} in bass)", "2nd voice from the top dropped an octave — the classic guitar/big-band texture",
                    Array.Empty<Pitch>(), drop2));
                list.Add(new PianoVoicing($"Drop 3 ({LabelOf(chord, drop3[0])} in bass)", "3rd voice from the top dropped an octave",
                    Array.Empty<Pitch>(), drop3));
            }
        }

        // Shells (left hand): 1-3-7 and 1-7-3
        if (chord.Quality.Seventh is not null || chord.Quality.Sixth is not null)
        {
            var third = ByStep(tones, 2);
            var seventh = ByStep(tones, 6) ?? ByStep(tones, 5)!.Value;
            if (third is { } th)
            {
                list.Add(new PianoVoicing("Shell 1-3-7", "Left-hand shell: root, 3rd, 7th",
                    Stack(new[] { chord.Root, th.Note, seventh.Note }, LeftHandBassFloor), Array.Empty<Pitch>()));
                list.Add(new PianoVoicing("Shell 1-7-3", "Left-hand shell: root, 7th, 3rd above",
                    Stack(new[] { chord.Root, seventh.Note, th.Note }, LeftHandBassFloor), Array.Empty<Pitch>()));
            }
        }

        // Rootless A / B (Bill Evans): 3-5-7-9 and 7-9-3-5, with 13 replacing 5 when present
        var rootless = RootlessTones(chord);
        if (rootless is { } r)
        {
            var a = Stack(new[] { r.third, r.fifth, r.seventh, r.ninth }, RootlessFloor);
            var b = Stack(new[] { r.seventh, r.ninth, r.third, r.fifth }, RootlessFloor - 4);
            list.Add(new PianoVoicing("Rootless A", "3-5-7-9 shape (Bill Evans). The bassist plays the root", a, Array.Empty<Pitch>()));
            list.Add(new PianoVoicing("Rootless B", "7-9-3-5 shape (Bill Evans). The bassist plays the root", b, Array.Empty<Pitch>()));
        }

        // Open two-hand spread: LH root + 7th (or 5th), RH the rest in close order
        {
            var lhTones = new List<Note> { chord.BassNote };
            var guide = chord.Quality.Seventh is { } sv ? chord.Root.Transpose(sv) : chord.Quality.Fifth is { } fv ? chord.Root.Transpose(fv) : (Note?)null;
            if (guide is { } g) lhTones.Add(g);
            var rhTones = tones.Select(t => t.Note).Where(nt => lhTones.All(l => l.PitchClass != nt.PitchClass) && nt.PitchClass != chord.Root.PitchClass).ToList();
            if (rhTones.Count == 0) rhTones = tones.Select(t => t.Note).ToList();
            var lh = Stack(lhTones, LeftHandBassFloor - 4);
            var rh = Stack(OrderFromThird(chord, rhTones), Math.Max(60, lh[^1].Midi + 1));
            list.Add(new PianoVoicing("Spread (two hands)", "Root and 7th in the left hand, 3rd and colours on top", lh, rh));
        }

        return list;
    }

    private static List<Note> OrderFromThird(Chord chord, List<Note> notes)
        => notes.OrderBy(n => M.Mod(n.PitchClass - chord.Root.PitchClass - 3, 12)).ToList();

    private static string LabelOf(Chord chord, Pitch p)
    {
        return chord.ToneFor(p.Note.PitchClass)?.Label ?? p.Note.Name;
    }

    /// <summary>Lowest pitch of a note at or above a MIDI floor.</summary>
    private static Pitch Above(Note note, int floor)
    {
        int midi = floor + M.Mod(note.PitchClass - floor, 12);
        return Pitch.FromMidi(midi, note);
    }

    /// <summary>Stacks notes upward, each strictly above the previous one.</summary>
    private static List<Pitch> Stack(IEnumerable<Note> notes, int floor)
    {
        var result = new List<Pitch>();
        int last = floor - 1;
        foreach (var n in notes)
        {
            var p = Above(n, last + 1);
            result.Add(p);
            last = p.Midi;
        }
        return result;
    }

    private static List<Pitch> Drop(List<Pitch> close, int voiceFromTop)
    {
        var sorted = close.OrderBy(p => p.Midi).ToList();
        int idx = sorted.Count - voiceFromTop;
        var dropped = Pitch.FromMidi(sorted[idx].Midi - 12, sorted[idx].Note);
        sorted.RemoveAt(idx);
        sorted.Add(dropped);
        return sorted.OrderBy(p => p.Midi).ToList();
    }

    /// <summary>Root + 3rd/sus + 5th + 7th/6th, i.e. the chord without tensions.</summary>
    private static List<ChordTone> CoreTones(Chord chord)
        => chord.Tones.Where(t => t.Interval.Steps < 7).OrderBy(t => t.Interval.Steps).ThenBy(t => t.Interval.Semitones).ToList();

    /// <summary>Four voices for drop voicings: root/3rd/7th + the most characteristic remaining tone.</summary>
    private static List<ChordTone> FourVoices(Chord chord)
    {
        var tones = chord.Tones.ToList();
        if (tones.Count == 4) return tones.OrderBy(t => t.Interval.PitchClassOffset).ToList();
        if (tones.Count < 4 || chord.Quality.Seventh is null) return new List<ChordTone>();

        var guide = chord.Quality.GuideTones.ToHashSet();
        var keep = tones.Where(t => guide.Contains(t.Interval)).ToList();
        var extras = tones.Where(t => !guide.Contains(t.Interval))
            .OrderByDescending(t => t.Interval.Alteration != 0)
            .ThenByDescending(t => t.Interval.Steps)
            .ToList();
        // With a tension available, drop the root (the tension replaces it — standard jazz practice)
        if (keep.Count >= 4) keep = keep.Where(t => t.Interval.Semitones != 0).ToList();
        foreach (var e in extras)
        {
            if (keep.Count >= 4) break;
            keep.Add(e);
        }
        if (keep.Count < 4) return new List<ChordTone>();
        return keep.Take(4).OrderBy(t => t.Interval.PitchClassOffset).ToList();
    }

    private static ChordTone? ByStep(IEnumerable<ChordTone> tones, int steps)
    {
        foreach (var t in tones) if (t.Interval.Steps == steps) return t;
        return null;
    }

    private static (Note third, Note fifth, Note seventh, Note ninth)? RootlessTones(Chord chord)
    {
        var t = chord.Tones;
        var third = ByStep(t, 2) ?? ByStep(t, 3);
        var seventh = ByStep(t, 6) ?? ByStep(t, 5);
        var ninth = ByStep(t, 8);
        var fifth = ByStep(t, 12) ?? ByStep(t, 4) ?? ByStep(t, 10);
        if (third is null || seventh is null || ninth is null || fifth is null) return null;
        return (third.Value.Note, fifth.Value.Note, seventh.Value.Note, ninth.Value.Note);
    }
}
