using System.Text.Json;

namespace Tonnetz.App.Services;

public sealed class SessionData
{
    public int Version { get; set; } = 1;
    public List<BarData> Bars { get; set; } = new();
    public string Instrument { get; set; } = "Guitar";
    public string Tuning { get; set; } = "Standard";
    /// <summary>Capo fret (0 = none).</summary>
    public int Capo { get; set; }
    /// <summary>Tunings made in the tuning editor.</summary>
    public List<CustomTuningData> CustomTunings { get; set; } = new();
    public bool AutoKey { get; set; } = true;
    public string Tonic { get; set; } = "F";
    public string Mode { get; set; } = "Lydian";
    public SoundSettings Sound { get; set; } = new();
    public LearnSettings Learn { get; set; } = new();
    /// <summary>Name of the saved progression that is open (null = not saved under a name).</summary>
    public string? CurrentName { get; set; }
}

public sealed class CustomTuningData
{
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "Guitar";
    /// <summary>Open strings, lowest first: "D2 A2 D3 G3 B3 E4".</summary>
    public string Strings { get; set; } = "";
    public int Frets { get; set; } = 22;
}

/// <summary>Language, level, what is shown, and what the test found out (kept on this device only).</summary>
public sealed class LearnSettings
{
    public string? Language { get; set; }
    public string Level { get; set; } = "Player";
    public bool FirstRunDone { get; set; }
    public bool Lens { get; set; }
    public bool KeyPanel { get; set; } = true;
    public bool TheoryPanel { get; set; } = true;
    public bool Roman { get; set; } = true;
    public string Labels { get; set; } = "Degrees";
    public Dictionary<string, int[]> Mastery { get; set; } = new();
}

public sealed class SoundSettings
{
    public int Bpm { get; set; } = 90;
    public bool Loop { get; set; } = true;
    public bool Click { get; set; }
    /// <summary>Name of the <c>Rhythm</c> (Hold by default). Replaces the old "EveryBeat" switch, which is ignored.</summary>
    public string Rhythm { get; set; } = "WholeBar";
    public double StrumMs { get; set; } = 18;
    public double Volume { get; set; } = 80;
    public bool Audition { get; set; } = true;
    public bool OpenStageOnPlay { get; set; } = true;
    public int GuitarProgram { get; set; } = 25;
    public int BassProgram { get; set; } = 33;
    public int PianoProgram { get; set; }
    /// <summary>File name of the user's own SoundFont in the app-data "sounds" folder (null = built-in).</summary>
    public string? SoundFont { get; set; }
    /// <summary>The MIDI keyboard to reconnect to (null = the first one found).</summary>
    public string? MidiDevice { get; set; }
    /// <summary>Play the MIDI keyboard through the app's synth.</summary>
    public bool MidiMonitor { get; set; } = true;

    // drums
    public bool Drums { get; set; }
    /// <summary>Name of the <c>DrumStyle</c>.</summary>
    public string DrumStyle { get; set; } = "Rock";
    /// <summary>Program of the kit on the drum channel (0 Standard, 8 Room, 16 Power …).</summary>
    public int DrumKit { get; set; }
    /// <summary>Off-beat eighth position in % of the beat (50 straight … 75).</summary>
    public double Swing { get; set; } = 50;
    /// <summary>0 soft, 1 groove, 2 busy.</summary>
    public int DrumIntensity { get; set; } = 1;
    public bool FillAtEnd { get; set; } = true;
    /// <summary>A fill every this many bars (0 = only at the end).</summary>
    public int FillEvery { get; set; }
    public bool DrumCrash { get; set; } = true;
    public bool FillBeforeSections { get; set; } = true;
    public bool CountIn { get; set; } = true;
    /// <summary>65 % (CC 7 = 83) puts the drums 0–2 dB under the chords (measured RMS, built-in SoundFont).</summary>
    public double DrumVolume { get; set; } = 65;
}

public sealed class BarData
{
    public string Symbol { get; set; } = "C";
    public double Beats { get; set; } = 4;
    public int Shape { get; set; }
    public string? PianoVoicing { get; set; }
    /// <summary>A section ("Verse", "Chorus" …) starts at this bar.</summary>
    public string? Section { get; set; }
    /// <summary>The words sung over this bar.</summary>
    public string? Lyric { get; set; }
    /// <summary>A lyric line starts at this bar.</summary>
    public bool NewLine { get; set; }
}

/// <summary>Saves the working session as JSON in the user's app-data folder (nothing is written when Path is null).</summary>
public sealed class ProgressionStore
{
    public string? Path { get; }

    public ProgressionStore(string? path) => Path = path;

    /// <summary>Folder for the user's own SoundFonts (next to the session file), or null when nothing is stored.</summary>
    public string? SoundsFolder => Path is null ? null : System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path)!, "sounds");

    /// <summary>Folder of saved progressions (null = kept in memory).</summary>
    public string? LibraryFolder => Path is null ? null : System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path)!, "progressions");

    public static ProgressionStore Default()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var dir = System.IO.Path.Combine(appData, "Tootnote");
        // the app was called Tonnetz up to 0.6: bring its session, saved progressions and SoundFonts along once
        var old = System.IO.Path.Combine(appData, "Tonnetz");
        try { if (!Directory.Exists(dir) && Directory.Exists(old)) Directory.Move(old, dir); }
        catch (Exception) { /* in use or read-only: start fresh, the old folder stays untouched */ }
        return new ProgressionStore(System.IO.Path.Combine(dir, "session.json"));
    }

    public static SessionData Example() => new()
    {
        Bars = "Fmaj7 G/F Em7 Am7 Dm7 G7sus4 Fmaj7#11".Split(' ').Select(s => new BarData { Symbol = s, Beats = 4 }).ToList()
    };

    public SessionData Load()
    {
        try
        {
            if (Path is not null && File.Exists(Path))
            {
                var data = JsonSerializer.Deserialize<SessionData>(File.ReadAllText(Path));
                if (data is { Bars.Count: > 0 }) return data;
            }
        }
        catch (Exception)
        {
            // a damaged file must never stop the app from opening: fall back to the example
        }
        return Example();
    }

    public void Save(SessionData data)
    {
        if (Path is null) return;
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            File.WriteAllText(Path, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception)
        {
            // saving is best-effort (read-only folder, disk full …)
        }
    }
}
