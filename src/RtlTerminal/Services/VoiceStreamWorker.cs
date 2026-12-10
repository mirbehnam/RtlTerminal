using System.IO;
using System.Text;
using System.Text.Json;

namespace RtlTerminal;

// Live dictation worker: one TinyASR streaming session fed chunk by chunk.
// Protocol (UTF-8 lines): READY | PUSH <base64 int16 pcm> | FINISH | CANCEL.
// Replies: TEXT <base64 json>, FINAL <base64 json>, ERR <base64 message>.
internal static class VoiceStreamWorker
{
    internal static int Run(string modelId, string? language, string? testLocation = null)
    {
        if (!VoiceNative.IsSupported || VoiceModels.All.FirstOrDefault(model => model.Id == modelId) is not { } model)
            return 1;
        using var reader = new StreamReader(Console.OpenStandardInput());
        using var writer = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        TinyAsrRecognizer? recognizer = null;
        TinyAsrStreamSession? session = null;
        try
        {
            if (!model.TinyAsr) throw new NotSupportedException("Live dictation requires a TinyASR model.");
            var root = testLocation ?? VoiceModels.Location(model);
            if (!VoiceModels.Installed(model, root)) throw new IOException("Download the selected model before recording.");
            var source = VoiceModels.ModelSource(model, root) ?? throw new IOException("The selected model files are unavailable.");
            if (source == VoiceModels.LocalSource(model, root))
                VoiceModels.VerifyLocalAsync(model, source, default).GetAwaiter().GetResult();
            recognizer = new TinyAsrRecognizer(source, root, VoiceModels.RecognitionCodes(model, language),
                model.Files[0].Name, model.Files[1].Name);
            session = new TinyAsrStreamSession(recognizer);
            writer.WriteLine("READY");
            while (reader.ReadLine() is { } line)
            {
                if (line.Length == 0) continue;
                var space = line.IndexOf(' ');
                var command = space < 0 ? line : line[..space];
                var payload = space < 0 ? "" : line[(space + 1)..];
                switch (command)
                {
                    case "PUSH":
                        writer.WriteLine("TEXT " + Encode(session.Push(Decode(payload))));
                        break;
                    case "FINISH":
                        writer.WriteLine("FINAL " + Encode(session.Finish()));
                        return 0;
                    case "CANCEL":
                        return 0;
                    default:
                        throw new InvalidDataException("Unknown command.");
                }
            }
            return 0;
        }
        catch (Exception ex)
        {
            writer.WriteLine("ERR " + Convert.ToBase64String(Encoding.UTF8.GetBytes(ex.Message)));
            return 2;
        }
        finally
        {
            session?.Dispose();
            recognizer?.Dispose();
        }
    }

    private static string Encode(VoiceStreamSnapshot snapshot) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(snapshot)));

    private static short[] Decode(string payload)
    {
        var bytes = Convert.FromBase64String(payload);
        var pcm = new short[bytes.Length / 2];
        Buffer.BlockCopy(bytes, 0, pcm, 0, pcm.Length * 2);
        return pcm;
    }
}
