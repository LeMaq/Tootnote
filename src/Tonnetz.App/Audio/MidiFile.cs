namespace Tonnetz.App.Audio;

/// <summary>
/// Writes a <see cref="PlaybackPlan"/> as a Standard MIDI File (format 1, 480 ticks per quarter note):
/// track 1 holds the tempo and a 4/4 time signature, track 2 the notes with their program change.
/// Beats map to ticks exactly (beat × 480), so the file plays in time with what the app plays.
/// </summary>
public static class MidiFileWriter
{
    public const int TicksPerQuarter = 480;

    public static byte[] Write(PlaybackPlan plan, IReadOnlyDictionary<int, int> programs, string title)
    {
        using var ms = new MemoryStream();
        WriteChunk(ms, "MThd", w =>
        {
            Be16(w, 1);                   // format 1
            Be16(w, 2);                   // two tracks
            Be16(w, TicksPerQuarter);
        });

        // track 1: name, tempo, time signature
        WriteChunk(ms, "MTrk", w =>
        {
            Meta(w, 0, 0x03, System.Text.Encoding.UTF8.GetBytes(title));
            int usPerQuarter = (int)Math.Round(60_000_000 / plan.Bpm);
            Meta(w, 0, 0x51, new[] { (byte)(usPerQuarter >> 16), (byte)(usPerQuarter >> 8), (byte)usPerQuarter });
            Meta(w, 0, 0x58, new byte[] { 4, 2, 24, 8 });      // 4/4, 24 clocks per click, 8 thirty-seconds per quarter
            Meta(w, 0, 0x2F, Array.Empty<byte>());
        });

        // track 2: the notes (metronome clicks are left out)
        var notes = plan.Notes.Where(n => n.Channel != Channels.Click).ToList();
        var events = new List<(long Tick, int Order, byte[] Bytes)>();
        foreach (int ch in notes.Select(n => n.Channel).Distinct())
            events.Add((0, 0, new[] { (byte)(0xC0 | ch), (byte)(programs.TryGetValue(ch, out var p) ? p : 0) }));
        foreach (var n in notes)
        {
            long on = Ticks(n.Beat), off = Math.Max(on + 1, Ticks(n.Beat + n.Length));
            events.Add((on, 2, new[] { (byte)(0x90 | n.Channel), (byte)n.Key, (byte)n.Velocity }));
            events.Add((off, 1, new[] { (byte)(0x80 | n.Channel), (byte)n.Key, (byte)0 }));
        }
        events.Sort((a, b) => a.Tick != b.Tick ? a.Tick.CompareTo(b.Tick) : a.Order.CompareTo(b.Order));

        WriteChunk(ms, "MTrk", w =>
        {
            Meta(w, 0, 0x03, System.Text.Encoding.UTF8.GetBytes("Chords"));
            long last = 0;
            foreach (var (tick, _, bytes) in events)
            {
                VarLen(w, tick - last);
                w.Write(bytes);
                last = tick;
            }
            long end = Math.Max(last, Ticks(plan.LengthBeats));
            Meta(w, end - last, 0x2F, Array.Empty<byte>());
        });
        return ms.ToArray();
    }

    public static long Ticks(double beats) => (long)Math.Round(beats * TicksPerQuarter);

    private static void WriteChunk(Stream s, string id, Action<Stream> body)
    {
        using var data = new MemoryStream();
        body(data);
        s.Write(System.Text.Encoding.ASCII.GetBytes(id));
        int len = (int)data.Length;
        s.Write(new[] { (byte)(len >> 24), (byte)(len >> 16), (byte)(len >> 8), (byte)len });
        data.Position = 0;
        data.CopyTo(s);
    }

    private static void Be16(Stream s, int v) => s.Write(new[] { (byte)(v >> 8), (byte)v });

    private static void Meta(Stream s, long delta, byte type, byte[] data)
    {
        VarLen(s, delta);
        s.WriteByte(0xFF);
        s.WriteByte(type);
        VarLen(s, data.Length);
        s.Write(data);
    }

    /// <summary>MIDI variable-length quantity: 7 bits per byte, high bit set on all but the last.</summary>
    public static void VarLen(Stream s, long value)
    {
        Span<byte> buf = stackalloc byte[5];
        int i = 4;
        buf[i] = (byte)(value & 0x7F);
        while ((value >>= 7) > 0) buf[--i] = (byte)((value & 0x7F) | 0x80);
        s.Write(buf[i..]);
    }
}
