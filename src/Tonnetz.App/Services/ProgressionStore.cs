using System.Text.Json;

namespace Tonnetz.App.Services;

public sealed class SessionData
{
    public int Version { get; set; } = 1;
    public List<BarData> Bars { get; set; } = new();
    public string Instrument { get; set; } = "Guitar";
    public string Tuning { get; set; } = "Standard";
    public bool AutoKey { get; set; } = true;
    public string Tonic { get; set; } = "F";
    public string Mode { get; set; } = "Lydian";
    public SoundSettings Sound { get; set; } = new();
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
}

public sealed class BarData
{
    public string Symbol { get; set; } = "C";
    public double Beats { get; set; } = 4;
    public int Shape { get; set; }
    public string? PianoVoicing { get; set; }
}

/// <summary>Saves the working session as JSON in the user's app-data folder (nothing is written when Path is null).</summary>
public sealed class ProgressionStore
{
    public string? Path { get; }

    public ProgressionStore(string? path) => Path = path;

    /// <summary>Folder for the user's own SoundFonts (next to the session file), or null when nothing is stored.</summary>
    public string? SoundsFolder => Path is null ? null : System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path)!, "sounds");

    public static ProgressionStore Default()
    {
        var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tonnetz");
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
