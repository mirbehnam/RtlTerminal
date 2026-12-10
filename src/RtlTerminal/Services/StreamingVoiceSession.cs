using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace RtlTerminal;

// App side of the live dictation worker (Telegram-style streaming).
internal sealed class StreamingVoiceSession : IDisposable
{
    private readonly Process _process;
    private readonly StreamWriter _input;
    private readonly StreamReader _output;

    private StreamingVoiceSession(Process process)
    {
        _process = process;
        _input = process.StandardInput;
        _output = process.StandardOutput;
    }

    internal static async Task<StreamingVoiceSession> StartAsync(VoiceModel model, string? language,
        string? testLocation = null, CancellationToken cancellation = default)
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("RTL Terminal's executable is unavailable.");
        var options = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        options.ArgumentList.Add("--voice-stream-worker");
        options.ArgumentList.Add(model.Id);
        options.ArgumentList.Add(language ?? "auto");
        if (testLocation is not null) options.ArgumentList.Add(testLocation);
        var process = Process.Start(options) ?? throw new InvalidOperationException("The live speech worker could not start.");
        process.BeginErrorReadLine();
        var session = new StreamingVoiceSession(process);
        try
        {
            var line = await session._output.ReadLineAsync(cancellation) ??
                throw new IOException("The live speech worker stopped unexpectedly.");
            if (line.StartsWith("ERR ", StringComparison.Ordinal))
                throw new InvalidOperationException(Encoding.UTF8.GetString(Convert.FromBase64String(line[4..])));
            if (!line.Equals("READY", StringComparison.Ordinal))
                throw new IOException("The live speech worker answered unexpectedly.");
            return session;
        }
        catch { session.Dispose(); throw; }
    }

    internal async Task<VoiceStreamSnapshot> PushAsync(short[] pcm, CancellationToken cancellation = default)
    {
        var bytes = new byte[checked(pcm.Length * 2)];
        Buffer.BlockCopy(pcm, 0, bytes, 0, bytes.Length);
        await _input.WriteLineAsync("PUSH " + Convert.ToBase64String(bytes));
        await _input.FlushAsync(cancellation);
        return await ReadAsync("TEXT", cancellation);
    }

    // Switches the language for audio from now on (manual pick in the toolbar
    // combo): the worker starts a new segment, already-typed text stays as is.
    internal async Task<VoiceStreamSnapshot> SetLanguageAsync(string code, CancellationToken cancellation = default)
    {
        await _input.WriteLineAsync("LANG " + code);
        await _input.FlushAsync(cancellation);
        return await ReadAsync("TEXT", cancellation);
    }

    internal async Task<VoiceStreamSnapshot> FinishAsync(CancellationToken cancellation = default)
    {
        await _input.WriteLineAsync("FINISH");
        await _input.FlushAsync(cancellation);
        try { return await ReadAsync("FINAL", cancellation); }
        finally { Dispose(); }
    }

    private async Task<VoiceStreamSnapshot> ReadAsync(string kind, CancellationToken cancellation)
    {
        var line = await _output.ReadLineAsync(cancellation) ??
            throw new IOException("The live speech worker stopped unexpectedly.");
        if (line.StartsWith("ERR ", StringComparison.Ordinal))
            throw new InvalidOperationException(Encoding.UTF8.GetString(Convert.FromBase64String(line[4..])));
        if (!line.StartsWith(kind + " ", StringComparison.Ordinal))
            throw new IOException("The live speech worker answered unexpectedly.");
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(line[(kind.Length + 1)..]));
        return JsonSerializer.Deserialize<VoiceStreamSnapshot>(json) ??
            throw new IOException("The live speech worker returned no text.");
    }

    public void Dispose()
    {
        try { if (!_process.HasExited) { _input.WriteLine("CANCEL"); _input.Flush(); } }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException) { }
        try { if (!_process.HasExited) _process.Kill(); }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { }
        _process.Dispose();
    }
}

// How stream snapshots may reach a target. Editors replace text programmatically
// (Full). A terminal only receives keystrokes, so replacing a word there sends
// Backspaces to another program: CommittedOnly (the default) never erases and
// inserts only finished words, while Safe allows small, local corrections.
internal enum VoiceReplaceMode { Full, Safe, CommittedOnly }

// Replaces the tail of what was already typed with the current text: the changed
// characters are erased (backspaces) and the new suffix is written. This is what
// lets voice typing show partial words live, like the Voice input window does.
internal static class VoiceStreamText
{
    internal static (int Erase, string Write) Update(string typed, string current)
    {
        if (typed.Length == 0) return (0, current);
        var common = 0;
        var max = Math.Min(typed.Length, current.Length);
        while (common < max && typed[common] == current[common]) common++;
        var erased = typed[common..];
        var count = 0;
        foreach (var _ in erased.EnumerateRunes()) count++;
        return (count, current[common..]);
    }

    // The not-yet-inserted words, capped at the last ten for the preview by the mic.
    internal static string Preview(string text, string committed)
    {
        var partial = committed.Length > 0 && text.StartsWith(committed, StringComparison.Ordinal)
            ? text[committed.Length..] : text;
        return LastWords(partial.Trim());
    }

    // Words past what was already delivered to the target, capped at ten.
    internal static string PreviewPending(string typed, string text, string committed)
    {
        var pending = text.StartsWith(typed, StringComparison.Ordinal) ? text[typed.Length..] :
            committed.Length <= text.Length && text.StartsWith(committed, StringComparison.Ordinal)
                ? text[committed.Length..] : text;
        return LastWords(pending.Trim());
    }

    private static string LastWords(string pending)
    {
        if (pending.Length == 0) return "";
        var words = pending.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words.Length <= 10 ? words : words[^10..]);
    }

    // A replacement is safe for a terminal only when it is small and local: at
    // most two words, no sentence end crossed, starting at a word boundary or
    // staying within the current word.
    internal static bool IsSafeReplace(string typed, string current)
    {
        if (typed == current) return true;
        var common = 0;
        var max = Math.Min(typed.Length, current.Length);
        while (common < max && typed[common] == current[common]) common++;
        var tail = typed[common..];
        if (tail.Length == 0) return true;
        if (tail.EnumerateRunes().Count() > 32) return false;
        if (tail.IndexOfAny(['\r', '\n', '.', '?', '!', '؟', '…']) >= 0) return false;
        if (tail.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length > 2) return false;
        var atBoundary = common == 0 || char.IsWhiteSpace(typed[common - 1]);
        var withinWord = !tail.Any(char.IsWhiteSpace);
        return atBoundary || withinWord;
    }

    internal static (int Erase, string Write) Next(string typed, string text, string committed,
        string previousCommitted, VoiceReplaceMode mode, long lastReplaceAt, long now, bool isFinish,
        out string newTyped)
    {
        newTyped = typed;
        if (mode == VoiceReplaceMode.CommittedOnly)
        {
            // Release only committed text that a later snapshot confirms unchanged
            // (or everything at finish): the terminal never receives an edit.
            var release = isFinish ? committed :
                committed == previousCommitted ? committed : previousCommitted;
            if (release.Length == typed.Length || !release.StartsWith(typed, StringComparison.Ordinal))
                return (0, "");
            newTyped = release;
            return (0, release[typed.Length..]);
        }
        var update = Update(typed, text);
        if (update.Erase == 0) { newTyped = text; return update; }
        if (mode == VoiceReplaceMode.Full) { newTyped = text; return update; }
        if (!isFinish && now - lastReplaceAt < 180) return (0, "");
        if (!IsSafeReplace(typed, text)) return (0, "");
        newTyped = text;
        return update;
    }
}

// Turns stream snapshots into the text that still has to be typed, plus the
// not-yet-inserted preview words shown next to the microphone.
internal sealed class StreamingVoiceTracker(StreamingVoiceSession session, VoiceReplaceMode mode = VoiceReplaceMode.Full)
{
    private string _typed = "";
    private string _lastCommitted = "";
    private long _lastReplaceAt;
    private int _segment;

    internal async Task<(int Erase, string Write, string Preview, string? Language)> RecognizeAsync(
        short[] pcm, CancellationToken cancellation)
    {
        var snapshot = pcm.Length == 0
            ? await session.FinishAsync(cancellation)
            : await session.PushAsync(pcm, cancellation);
        if (snapshot.Segment != _segment)
        {
            // Manual language switch: text from the new segment appends after
            // what was already typed; it does not replace it.
            _segment = snapshot.Segment;
            _typed = "";
            _lastCommitted = "";
            _lastReplaceAt = 0;
        }
        var now = Environment.TickCount64;
        var (erase, write) = VoiceStreamText.Next(_typed, snapshot.Text, snapshot.Committed, _lastCommitted, mode,
            _lastReplaceAt, now, pcm.Length == 0, out var newTyped);
        if (erase > 0 || write.Length > 0)
        {
            _typed = newTyped;
            if (erase > 0) _lastReplaceAt = now;
        }
        var preview = VoiceStreamText.PreviewPending(_typed, snapshot.Text, snapshot.Committed);
        _lastCommitted = snapshot.Committed;
        return (erase, write, preview, snapshot.Language);
    }
}
