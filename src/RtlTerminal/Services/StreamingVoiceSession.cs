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
}

// Turns stream snapshots into the text that still has to be typed.
internal sealed class StreamingVoiceTracker(StreamingVoiceSession session)
{
    private string _typed = "";

    internal async Task<(int Erase, string Write)> RecognizeAsync(short[] pcm, CancellationToken cancellation)
    {
        var snapshot = pcm.Length == 0
            ? await session.FinishAsync(cancellation)
            : await session.PushAsync(pcm, cancellation);
        var update = VoiceStreamText.Update(_typed, snapshot.Text);
        _typed = snapshot.Text;
        return update;
    }
}
