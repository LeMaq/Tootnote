namespace Tonnetz.Theory;

public sealed record ProgressionChord(Chord Chord, double Beats = 4);

/// <summary>One possible key/mode for a passage, with the evidence that supports it.</summary>
public sealed record ModeCandidate(Scale Scale, double Score, double Confidence, IReadOnlyList<string> Reasons)
{
    public KeySignature KeySignature => Scale.KeySignature;
    public override string ToString() => $"{Scale.Name} ({Confidence:P0})";
}

/// <summary>A stretch of chords that stays inside one parent collection (one key).</summary>
public sealed record KeyRegion(int StartIndex, int EndIndex, IReadOnlyList<ModeCandidate> Candidates)
{
    public ModeCandidate Best => Candidates[0];
    /// <summary>True when the top two readings are close: the tonal centre is genuinely ambiguous.</summary>
    public bool IsAmbiguous => Candidates.Count > 1 && Candidates[1].Confidence > 0.6 * Candidates[0].Confidence;
}

public sealed record ChordInContext(
    int Index,
    Chord Chord,
    Scale Key,
    string Roman,
    HarmonicFunction Function,
    string Role,
    IReadOnlyList<Scale> ChordScales);

public sealed record ProgressionAnalysis(
    IReadOnlyList<KeyRegion> Regions,
    IReadOnlyList<ModeCandidate> OverallKeys,
    IReadOnlyList<ChordInContext> Chords);

/// <summary>
/// Finds keys and modes from a chord progression in three steps:
/// 1. Segmentation: dynamic programming over the 48 parent collections (major, melodic minor, harmonic minor,
///    harmonic major × 12 roots). A chord costs 1 per note outside the collection (less if it is an applied dominant
///    resolving into the key); changing collection costs 2.5. This finds where modulations happen.
/// 2. Tonal centre: inside each region, every degree of the collection is a candidate tonic. Evidence: first/last chord,
///    time spent on that root, and cadences into it (V→I, IV→I, ♭VII→I, II→I …). That evidence picks Lydian vs Ionian vs Dorian…
/// 3. Per chord: Roman numeral, function, role (diatonic / secondary dominant / tritone sub / borrowed …) and chord-scales.
/// </summary>
public static class ProgressionAnalyzer
{
    private const double SwitchCost = 2.5;
    private const double AmbiguityWindow = 0.75;

    private sealed record Collection(ScaleType Parent, int TonicPc, int Mask, double Prior);

    private static readonly IReadOnlyList<Collection> Collections = BuildCollections();

    private static List<Collection> BuildCollections()
    {
        var list = new List<Collection>();
        foreach (var p in ScaleCatalog.AnalysisParents)
        {
            // Per-chord bias toward the common collections: one borrowed chord must not turn C major into C harmonic major.
            double prior = p == ScaleCatalog.Major ? 0 : p == ScaleCatalog.HarmonicMinor ? 0.35 : p == ScaleCatalog.MelodicMinor ? 0.45 : 1.7;
            for (int pc = 0; pc < 12; pc++)
                list.Add(new Collection(p, pc, M.RotateMask(p.Mask, pc), prior));
        }
        return list;
    }

    public static ProgressionAnalysis Analyze(IReadOnlyList<Chord> chords) => Analyze(chords.Select(c => new ProgressionChord(c)).ToList());

    public static ProgressionAnalysis Analyze(string symbols)
        => Analyze(symbols.Split(new[] { ' ', ',', '|', '-' }, StringSplitOptions.RemoveEmptyEntries).Select(Chord.Parse).ToList());

    public static ProgressionAnalysis Analyze(IReadOnlyList<ProgressionChord> items)
    {
        if (items.Count == 0) return new ProgressionAnalysis(Array.Empty<KeyRegion>(), Array.Empty<ModeCandidate>(), Array.Empty<ChordInContext>());
        int n = items.Count, s = Collections.Count;

        var emit = new double[n, s];
        for (int i = 0; i < n; i++)
            for (int c = 0; c < s; c++)
                emit[i, c] = Emission(items, i, Collections[c]);

        // Viterbi
        var dp = new double[n, s];
        var back = new int[n, s];
        for (int c = 0; c < s; c++) dp[0, c] = emit[0, c];
        for (int i = 1; i < n; i++)
        {
            int bestPrev = 0;
            for (int c = 1; c < s; c++) if (dp[i - 1, c] < dp[i - 1, bestPrev]) bestPrev = c;
            for (int c = 0; c < s; c++)
            {
                double stay = dp[i - 1, c];
                double sw = dp[i - 1, bestPrev] + SwitchCost;
                if (stay <= sw) { dp[i, c] = stay + emit[i, c]; back[i, c] = c; }
                else { dp[i, c] = sw + emit[i, c]; back[i, c] = bestPrev; }
            }
        }
        var path = new int[n];
        path[n - 1] = Enumerable.Range(0, s).OrderBy(c => dp[n - 1, c]).First();
        for (int i = n - 1; i > 0; i--) path[i - 1] = back[i, path[i]];

        // Segments
        var regions = new List<KeyRegion>();
        int start = 0;
        for (int i = 1; i <= n; i++)
        {
            if (i < n && path[i] == path[start]) continue;
            regions.Add(AnalyzeRegion(items, start, i - 1, emit));
            start = i;
        }

        var chordsInContext = new List<ChordInContext>();
        foreach (var r in regions)
            for (int i = r.StartIndex; i <= r.EndIndex; i++)
                chordsInContext.Add(Describe(items, i, r.Best.Scale));

        return new ProgressionAnalysis(regions, Overall(items, regions), chordsInContext);
    }

    private static double Emission(IReadOnlyList<ProgressionChord> items, int i, Collection col)
    {
        var chord = items[i].Chord;
        int mask = chord.Mask;
        double cost = M.PopCount(mask & ~col.Mask);
        if (cost > 0 && i + 1 < items.Count)
        {
            var next = items[i + 1].Chord;
            bool nextFits = (next.Mask & ~col.Mask) == 0;
            int motion = M.Mod(next.Root.PitchClass - chord.Root.PitchClass, 12);
            if (nextFits && chord.Quality.IsDominant && motion == 5) cost = Math.Min(cost, 0.5);       // secondary dominant
            if (nextFits && chord.Quality.IsDominant && motion == 11) cost = Math.Min(cost, 0.6);      // tritone substitute
            if (nextFits && chord.Quality.Family == ChordFamily.Diminished && motion == 1) cost = Math.Min(cost, 0.6); // passing dim
        }
        double weight = Math.Sqrt(Math.Max(0.25, items[i].Beats) / 4.0);
        return cost * weight + col.Prior * 0.15;
    }

    private static KeyRegion AnalyzeRegion(IReadOnlyList<ProgressionChord> items, int a, int b, double[,] emit)
    {
        var costs = Collections.Select((c, idx) =>
        {
            double sum = 0;
            for (int i = a; i <= b; i++) sum += emit[i, idx];
            return (c, sum);
        }).ToList();
        double bestCost = costs.Min(x => x.sum);
        var plausible = costs.Where(x => x.sum <= bestCost + AmbiguityWindow).ToList();

        double totalBeats = 0;
        for (int i = a; i <= b; i++) totalBeats += items[i].Beats;

        var candidates = new List<(Scale scale, double score, List<string> reasons)>();
        foreach (var (col, cost) in plausible)
        {
            var parentScale = Scale.BestSpelled(col.TonicPc, col.Parent);
            var modes = ScaleCatalog.ModesOf(col.Parent);
            for (int d = 0; d < 7; d++)
            {
                var tonicPc = parentScale.Notes[d].PitchClass;
                var spelled = SpellLike(items, a, b, tonicPc) ?? parentScale.Notes[d];
                var scale = new Scale(spelled, modes[d]);
                if (scale.Notes.Any(x => Math.Abs(x.Accidental) >= 2)) scale = Scale.BestSpelled(tonicPc, modes[d]);
                var reasons = new List<string>();
                double score = ScoreTonic(items, a, b, tonicPc, totalBeats, reasons, col.Mask);
                score += modes[d].Commonness * 0.15;
                score -= (cost - bestCost) * 2;
                if (cost > bestCost + 1e-9) reasons.Add($"fits {cost - bestCost:0.##} worse than the best collection");
                candidates.Add((scale, score, reasons));
            }
        }

        var ranked = candidates
            .GroupBy(c => c.scale.Name)
            .Select(g => g.OrderByDescending(x => x.score).First())
            .OrderByDescending(c => c.score)
            .Take(8)
            .ToList();
        double top = ranked[0].score;
        var w = ranked.Select(r => Math.Exp((r.score - top) / 1.2)).ToList();
        double sumW = w.Sum();
        return new KeyRegion(a, b, ranked.Select((r, i) => new ModeCandidate(r.scale, Math.Round(r.score, 2), w[i] / sumW, r.reasons)).ToList());
    }

    private static Note? SpellLike(IReadOnlyList<ProgressionChord> items, int a, int b, int pc)
    {
        for (int i = a; i <= b; i++)
            if (items[i].Chord.Root.PitchClass == pc) return items[i].Chord.Root;
        return null;
    }

    /// <summary>True when the chords repeat a shorter pattern (a vamp/loop), e.g. Dm7 Em7 Dm7 Em7.</summary>
    private static bool IsLoop(IReadOnlyList<ProgressionChord> items, int a, int b)
    {
        int len = b - a + 1;
        for (int p = 1; p <= len / 2; p++)
        {
            bool ok = true;
            for (int i = a + p; i <= b && ok; i++)
                ok = items[i].Chord.AsciiSymbol == items[a + (i - a) % p].Chord.AsciiSymbol;
            if (ok) return true;
        }
        return false;
    }

    private static double ScoreTonic(IReadOnlyList<ProgressionChord> items, int a, int b, int t, double totalBeats, List<string> reasons, int collectionMask)
    {
        double score = 0;
        var first = items[a].Chord;
        var last = items[b].Chord;
        bool loop = IsLoop(items, a, b);
        // In a loop the last chord is not an ending — it leads back to the first, which is the real home.
        double firstW = loop ? 3.0 : 2.5, lastW = loop ? 1.0 : 3.5;
        if (first.Root.PitchClass == t) { score += firstW; reasons.Add(loop ? $"the loop starts on {first.Symbol}" : $"starts on {first.Symbol}"); }
        if (last.Root.PitchClass == t) { score += lastW; reasons.Add($"ends on {last.Symbol}"); }

        // A chord on this root that does not belong to the collection contradicts this mode.
        for (int i = a; i <= b; i++)
        {
            var c = items[i].Chord;
            if (c.Root.PitchClass == t && (c.Mask & ~collectionMask) != 0)
            {
                score -= 1.5;
                reasons.Add($"{c.Symbol} on this root does not fit the mode");
            }
        }

        double onT = 0;
        for (int i = a; i <= b; i++) if (items[i].Chord.Root.PitchClass == t) onT += items[i].Beats;
        double frac = onT / totalBeats;
        score += 4 * frac;
        if (frac > 0) reasons.Add($"{frac:P0} of the time is spent on this root");
        else { score -= 2.5; reasons.Add("no chord is built on this root"); }

        for (int i = a; i < b; i++)
        {
            var from = items[i].Chord;
            var to = items[i + 1].Chord;
            if (to.Root.PitchClass != t) continue;
            int d = M.Mod(from.Root.PitchClass - t, 12);
            string arrow = $"{from.Symbol} → {to.Symbol}";
            bool major = from.Quality.HasMajorThird;
            switch (d)
            {
                case 7 when from.Quality.IsDominant: score += 3; reasons.Add($"V7 → I cadence ({arrow})"); break;
                case 7 when major && from.Quality.Seventh is null: score += 2; reasons.Add($"V → I cadence ({arrow})"); break;
                case 7 when major: score += 0.5; break; // Vmaj7 → I has no tritone: barely a cadence
                case 7: score += 0.8; reasons.Add($"v → i ({arrow})"); break;
                case 11 when !major: score += 1.2; reasons.Add($"leading-tone cadence ({arrow})"); break;
                case 5: score += 1.2; reasons.Add($"plagal IV → I ({arrow})"); break;
                case 10 when major: score += 1.0; reasons.Add($"♭VII → I ({arrow})"); break;
                case 2 when major: score += 0.8; reasons.Add($"II → I, the Lydian cadence ({arrow})"); break;
                case 1 when major: score += 1.0; reasons.Add($"♭II → I, the Phrygian cadence ({arrow})"); break;
            }
        }
        return score;
    }

    private static IReadOnlyList<ModeCandidate> Overall(IReadOnlyList<ProgressionChord> items, IReadOnlyList<KeyRegion> regions)
    {
        double total = items.Sum(x => x.Beats);
        var acc = new Dictionary<string, (ModeCandidate cand, double weight)>();
        foreach (var r in regions)
        {
            double share = 0;
            for (int i = r.StartIndex; i <= r.EndIndex; i++) share += items[i].Beats / total;
            foreach (var c in r.Candidates)
            {
                var key = c.Scale.Name;
                acc[key] = acc.TryGetValue(key, out var e) ? (e.cand, e.weight + c.Confidence * share) : (c, c.Confidence * share);
            }
        }
        return acc.Values.OrderByDescending(v => v.weight)
            .Select(v => v.cand with { Confidence = v.weight })
            .Take(8).ToList();
    }

    private static ChordInContext Describe(IReadOnlyList<ProgressionChord> items, int i, Scale key)
    {
        var chord = items[i].Chord;
        Chord? next = i + 1 < items.Count ? items[i + 1].Chord : null;
        int motion = next is null ? -1 : M.Mod(next.Root.PitchClass - chord.Root.PitchClass, 12);
        bool inKey = (chord.Mask & ~key.Mask) == 0;

        string role;
        Chord? resolvesTo = null;
        if (inKey) role = "Diatonic";
        else if (chord.Quality.IsDominant && motion == 5 && next is not null)
        {
            resolvesTo = next;
            role = M.Mod(next.Root.PitchClass - key.Tonic.PitchClass, 12) == 0
                ? "Dominant (from outside the mode)"
                : $"Secondary dominant (V7/{RomanNumeral.Numeral(next, key.Tonic)})";
        }
        else if (chord.Quality.IsDominant && motion == 11 && next is not null)
        {
            resolvesTo = next;
            role = $"Tritone substitute (subV7/{RomanNumeral.Numeral(next, key.Tonic)})";
        }
        else if (chord.Quality.Family == ChordFamily.Diminished && motion == 1 && next is not null)
            role = $"Passing diminished (vii°7/{RomanNumeral.Numeral(next, key.Tonic)})";
        else role = BorrowedRole(chord, key) ?? "Chromatic";

        IReadOnlyList<Scale> scales;
        if (inKey && key.Type.IsHeptatonic)
        {
            int deg = key.Notes.ToList().FindIndex(x => x.PitchClass == chord.Root.PitchClass);
            var diatonic = deg >= 0 ? key.ModeOnDegree(deg + 1) : null;
            var others = ChordScaleAdvisor.ScalesFor(chord, key, null, 4);
            scales = (diatonic is null ? others : others.Where(o => o.Name != diatonic.Name).Prepend(diatonic)).Take(4).ToList();
        }
        else scales = ChordScaleAdvisor.ScalesFor(chord, key, resolvesTo, 4);

        return new ChordInContext(i, chord, key, RomanNumeral.For(chord, key.Tonic), RomanNumeral.FunctionOf(chord, key.Tonic), role, scales);
    }

    private static string? BorrowedRole(Chord chord, Scale key)
    {
        var parallel = key.Type.Name is "Ionian" or "Lydian" or "Mixolydian"
            ? new[] { "Aeolian", "Dorian", "Phrygian", "Harmonic minor", "Melodic minor" }
            : new[] { "Ionian", "Mixolydian", "Lydian", "Dorian", "Harmonic minor", "Melodic minor" };
        foreach (var name in parallel)
        {
            var s = new Scale(key.Tonic, ScaleCatalog.Get(name));
            if ((chord.Mask & ~s.Mask) == 0)
                return name is "Aeolian" ? "Borrowed from the parallel minor (modal interchange)"
                    : name is "Ionian" ? "Borrowed from the parallel major (modal interchange)"
                    : $"Modal interchange from {s.Name}";
        }
        return null;
    }
}

public sealed record ChordSuggestion(Chord Chord, string Roman, double Score, string Reason);

/// <summary>Ranks what could come next, by root motion, shared notes and functional flow (T → PD → D → T).</summary>
public static class NextChordSuggester
{
    public static IReadOnlyList<ChordSuggestion> Suggest(Scale key, Chord? current, int max = 12, bool sevenths = true)
    {
        var candidates = new List<(Chord chord, string tag)>();
        var diatonic = key.Harmonize(sevenths);
        candidates.AddRange(diatonic.Select(c => (c, "diatonic")));

        // Secondary dominants of every diatonic major/minor chord (not of diminished ones)
        var dom7 = ChordCatalog.Find("7")!;
        foreach (var target in diatonic.Skip(1))
        {
            if (target.Quality.Family is ChordFamily.Diminished or ChordFamily.HalfDiminished) continue;
            candidates.Add((new Chord(target.Root.Transpose(Interval.P5), dom7), $"V7/{RomanNumeral.Numeral(target, key.Tonic)}"));
        }
        // Tritone sub of V7
        candidates.Add((new Chord(key.Tonic.Transpose(Interval.m2), dom7), "subV7"));

        // Borrowed from the parallel minor / major
        var parallelName = key.Type.HasMajorThird() ? "Aeolian" : "Ionian";
        foreach (var c in new Scale(key.Tonic, ScaleCatalog.Get(parallelName)).Harmonize(sevenths))
            if ((c.Mask & ~key.Mask) != 0) candidates.Add((c, "borrowed"));

        var results = new List<ChordSuggestion>();
        foreach (var (chord, tag) in candidates)
        {
            if (current is not null && chord.ChordMask == current.ChordMask && chord.Root.PitchClass == current.Root.PitchClass) continue;
            var reasons = new List<string>();
            double score = 0;
            // Applied dominants act as dominants (of their target), whatever degree they sit on.
            var fn = tag.StartsWith("V7/") || tag == "subV7" ? HarmonicFunction.Dominant : RomanNumeral.FunctionOf(chord, key.Tonic);

            if (current is null)
            {
                score += fn == HarmonicFunction.Tonic ? 2 : fn == HarmonicFunction.Predominant ? 1 : 0.5;
            }
            else
            {
                int motion = M.Mod(chord.Root.PitchClass - current.Root.PitchClass, 12);
                switch (motion)
                {
                    case 5: score += 3; reasons.Add("root falls a 5th (strongest motion)"); break;
                    case 7: score += 1; reasons.Add("root rises a 5th"); break;
                    case 2: score += 1.2; reasons.Add("root steps up"); break;
                    case 10: score += 1.0; reasons.Add("root steps down"); break;
                    case 3 or 4 or 8 or 9:
                        score += 1.3;
                        int shared = M.PopCount(chord.ChordMask & current.ChordMask);
                        reasons.Add($"third relation (shares {shared} note{(shared == 1 ? "" : "s")})");
                        break;
                    case 1 or 11: score += 0.8; reasons.Add("half-step root motion"); break;
                    case 6: score += 0.3; break;
                }
                int common = M.PopCount(chord.ChordMask & current.ChordMask);
                score += 0.3 * common;

                var curFn = RomanNumeral.FunctionOf(current, key.Tonic);
                double flow = (curFn, fn) switch
                {
                    (HarmonicFunction.Tonic, HarmonicFunction.Predominant) => 1.5,
                    (HarmonicFunction.Predominant, HarmonicFunction.Dominant) => 2.0,
                    (HarmonicFunction.Dominant, HarmonicFunction.Tonic) => 2.5,
                    (HarmonicFunction.Predominant, HarmonicFunction.Tonic) => 0.8,
                    (HarmonicFunction.Tonic, HarmonicFunction.Tonic) => 0.3,
                    (HarmonicFunction.Predominant, HarmonicFunction.Predominant) => 0.5,
                    (HarmonicFunction.Dominant, HarmonicFunction.Predominant) => -1.0,
                    _ => 0
                };
                // A minor v (no leading tone) only weakly does the dominant's job
                if (fn == HarmonicFunction.Dominant && !chord.Quality.HasMajorThird
                    && chord.Quality.Family is not (ChordFamily.Diminished or ChordFamily.HalfDiminished)) flow *= 0.4;
                if (flow != 0) score += flow;
                if (flow >= 1.5) reasons.Add($"{Short(curFn)} → {Short(fn)} flow");

                if (current.Quality.IsDominant && motion == 5) { score += 3; reasons.Add($"resolves {current.Symbol}"); }
                if (current.Quality.IsDominant && motion == 11) { score += 2; reasons.Add("tritone-sub style resolution (down a half step)"); }
                if (tag == "subV7" && curFn == HarmonicFunction.Predominant) { score += 1; reasons.Add("tritone substitute for V7"); }
            }

            if (tag.StartsWith("V7/")) { score += 0.5; reasons.Add($"secondary dominant ({tag})"); }
            if (tag == "diatonic") score += 0.5; // staying in the mode keeps its colour
            if (tag == "borrowed") { score -= 2.0; reasons.Add("borrowed from the parallel " + (parallelName == "Aeolian" ? "minor" : "major")); }

            results.Add(new ChordSuggestion(chord, RomanNumeral.For(chord, key.Tonic), Math.Round(score, 2), reasons.Join("; ")));
        }

        return results.GroupBy(r => r.Chord.AsciiSymbol).Select(g => g.OrderByDescending(x => x.Score).First())
            .OrderByDescending(r => r.Score).Take(max).ToList();
    }

    private static string Short(HarmonicFunction f) => f switch
    {
        HarmonicFunction.Tonic => "T", HarmonicFunction.Predominant => "PD", HarmonicFunction.Dominant => "D", _ => "X"
    };

    private static bool HasMajorThird(this ScaleType t) => t.Intervals.Any(i => i.Steps == 2 && i.Semitones == 4);
}
