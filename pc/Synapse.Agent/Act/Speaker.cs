using System.Diagnostics;
using System.Media;
using System.Speech.Synthesis;
using System.Text;

namespace Synapse.Agent.Act;

/// <summary>
/// The agent's voice. Uses Piper (an offline neural voice) when it is installed next to the app, in
/// <c>voice\piper\piper.exe</c> with <c>voice\en_US-ljspeech-medium.onnx</c> (put there by
/// <c>pc\tools\get-voice.ps1</c>), and the Windows voice otherwise or if Piper fails. Nothing leaves
/// the PC: the text goes to a local process on its standard input (never on a command line), the
/// speech is made into a temporary WAV that is played and deleted, and nothing is kept. One
/// utterance at a time; if it is already speaking, a new line is dropped rather than queued.
/// </summary>
public static class Speaker
{
    private const int MaxChars = 300;
    /// <summary>Where the voice is installed; next to the app unless a check points it elsewhere.</summary>
    public static string Folder { get; set; } = Path.Combine(AppContext.BaseDirectory, "voice");
    private static string PiperExe => Path.Combine(Folder, "piper", "piper.exe");
    private static string Model => Path.Combine(Folder, "en_US-ljspeech-medium.onnx");
    private static readonly SemaphoreSlim Busy = new(1, 1);
    private static readonly Lazy<SpeechSynthesizer> Windows = new(() => new SpeechSynthesizer());

    /// <summary>True when Piper and the voice are installed.</summary>
    public static bool HasPiper => File.Exists(PiperExe) && File.Exists(Model);

    /// <summary>Says <paramref name="text"/> aloud without blocking the caller.</summary>
    public static void Say(string text)
    {
        var line = Clean(text);
        if (line.Length == 0) return;
        _ = Task.Run(async () =>
        {
            if (!await Busy.WaitAsync(0)) return;   // already speaking
            try
            {
                if (!(HasPiper && await PiperSay(line))) WindowsSay(line);
            }
            finally { Busy.Release(); }
        });
    }

    /// <summary>Speaks with Piper only and says whether it worked (for tests and checks); false when Piper is not installed.</summary>
    public static Task<bool> SayWithPiper(string text) =>
        HasPiper && Clean(text) is { Length: > 0 } line ? PiperSay(line) : Task.FromResult(false);

    /// <summary>One line of plain text: no control characters, not too long.</summary>
    public static string Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var sb = new StringBuilder(Math.Min(text.Length, MaxChars));
        foreach (var c in text)
        {
            if (sb.Length >= MaxChars) break;
            sb.Append(char.IsControl(c) ? ' ' : c);
        }
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static async Task<bool> PiperSay(string line)
    {
        var wav = Path.Combine(Path.GetTempPath(), $"synapse-voice-{Guid.NewGuid():N}.wav");
        try
        {
            var info = new ProcessStartInfo(PiperExe)
            {
                WorkingDirectory = Path.GetDirectoryName(PiperExe)!,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                UseShellExecute = false, CreateNoWindow = true,
                StandardInputEncoding = new UTF8Encoding(false),
            };
            info.ArgumentList.Add("--model"); info.ArgumentList.Add(Model);
            info.ArgumentList.Add("--output_file"); info.ArgumentList.Add(wav);
            using var p = Process.Start(info);
            if (p is null) return false;
            // The pipes are drained so a chatty process cannot block on a full buffer.
            _ = p.StandardOutput.ReadToEndAsync();
            _ = p.StandardError.ReadToEndAsync();
            await p.StandardInput.WriteLineAsync(line);
            p.StandardInput.Close();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            try { await p.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { try { p.Kill(true); } catch (InvalidOperationException) { } return false; }
            if (p.ExitCode != 0 || !File.Exists(wav) || new FileInfo(wav).Length < 1000) return false;
            using var player = new SoundPlayer(wav);
            player.PlaySync();
            return true;
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            try { File.Delete(wav); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static void WindowsSay(string line)
    {
        try { Windows.Value.Speak(line); }
        catch (Exception e) when (e is InvalidOperationException or PlatformNotSupportedException) { }
    }
}
