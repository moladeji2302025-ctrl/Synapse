using System.Media;

namespace Synapse.Agent.Act;

public enum ChimeKind { Prompt, Done, Soft, Tap }

/// <summary>
/// Soft chimes, synthesised (no audio files), the same notes as the web and the phone:
/// Prompt (E5 then A5, rising), Done (C6 and E6 together), Soft (A5 then E5, falling, quieter),
/// Tap (one short, quiet A6). Each note: a sine with a 12 ms attack and a long exponential tail,
/// a faint fifth and octave for shimmer. Played as an in-memory WAV; off when the user turns
/// chimes off.
/// </summary>
public static class Chime
{
    private sealed record Note(double Freq, double At, double Dur, double Gain);

    private static readonly Dictionary<ChimeKind, Note[]> Notes = new()
    {
        [ChimeKind.Prompt] = [new(659.25, 0, 0.9, 0.16), new(880.0, 0.12, 1.1, 0.14)],
        [ChimeKind.Done] = [new(1046.5, 0, 1.2, 0.12), new(1318.5, 0.02, 1.2, 0.09)],
        [ChimeKind.Soft] = [new(880.0, 0, 0.7, 0.08), new(659.25, 0.14, 0.9, 0.07)],
        [ChimeKind.Tap] = [new(1760.0, 0, 0.18, 0.035)],
    };

    private const int Rate = 44_100;
    private static readonly Dictionary<ChimeKind, byte[]> Cache = [];

    public static bool Enabled { get; set; } = true;

    /// <summary>16-bit mono PCM samples of one chime (public for tests).</summary>
    public static short[] Pcm(ChimeKind kind)
    {
        var notes = Notes[kind];
        var length = (int)((notes.Max(n => n.At + n.Dur) + 0.05) * Rate);
        var mix = new double[length];
        foreach (var n in notes)
        {
            var start = (int)(n.At * Rate);
            var count = (int)(n.Dur * Rate);
            var decay = Math.Log(0.0001) / count;
            var attack = (int)(0.012 * Rate);
            for (var i = 0; i < count && start + i < length; i++)
            {
                var env = (i < attack ? (double)i / attack : 1.0) * Math.Exp(decay * i);
                var t = (double)i / Rate;
                var s = Math.Sin(2 * Math.PI * n.Freq * t) + 0.12 * Math.Sin(2 * Math.PI * n.Freq * 1.5 * t) + 0.06 * Math.Sin(2 * Math.PI * n.Freq * 2 * t);
                mix[start + i] += n.Gain * env * s;
            }
        }
        return mix.Select(v => (short)(Math.Clamp(v, -1, 1) * short.MaxValue)).ToArray();
    }

    private static byte[] Wav(short[] pcm)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8); w.Write(36 + pcm.Length * 2); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(pcm.Length * 2);
        foreach (var s in pcm) w.Write(s);
        return ms.ToArray();
    }

    public static void Play(ChimeKind kind)
    {
        if (!Enabled) return;
        _ = Task.Run(() =>
        {
            try
            {
                byte[] wav;
                lock (Cache) { if (!Cache.TryGetValue(kind, out wav!)) Cache[kind] = wav = Wav(Pcm(kind)); }
                using var player = new SoundPlayer(new MemoryStream(wav));
                player.PlaySync();
            }
            catch (Exception e) when (e is InvalidOperationException or IOException or TimeoutException) { }
        });
    }
}
