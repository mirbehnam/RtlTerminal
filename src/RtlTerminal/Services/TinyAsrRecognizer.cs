using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace RtlTerminal;

internal sealed unsafe class TinyAsrRecognizer : IDisposable
{
    private const uint ExpectedVersion = 9;
    private const long MaximumModelBytes = 96L * 1024 * 1024;
    private const long MaximumVadBytes = 8L * 1024 * 1024;
    private const string ModelFile = "en-fa.tzf.gz";
    private const string VadFile = "silero_vad.onnx.gz";
    private readonly nint _models;
    private readonly byte[] _language;
    private readonly delegate* unmanaged[Cdecl]<nint, void> _free;
    private readonly delegate* unmanaged[Cdecl]<nint, float*, nuint, byte*, uint, nint> _fileNew;
    private readonly delegate* unmanaged[Cdecl]<nint, nint> _fileNext;
    private readonly delegate* unmanaged[Cdecl]<nint, void> _fileFree;

    internal TinyAsrRecognizer(string source, string runtime, string? language = null)
    {
        _language = Encoding.ASCII.GetBytes(language switch { "en" => "en\0", "auto" => "fa,en\0", _ => "fa\0" });
        var library = VoiceNative.LoadPinned(Path.Combine(runtime, "tinyasr.dll"));
        var version = (delegate* unmanaged[Cdecl]<uint>)Export("tinyasr_version");
        if (version() != ExpectedVersion)
            throw new NotSupportedException("The bundled TinyASR engine is incompatible with this model.");
        var load = (delegate* unmanaged[Cdecl]<byte*, nuint, byte*, nuint, byte*, nuint, nint>)Export("tinyasr_load");
        var setThreads = (delegate* unmanaged[Cdecl]<nint, uint, void>)Export("tinyasr_set_threads");
        _free = (delegate* unmanaged[Cdecl]<nint, void>)Export("tinyasr_free");
        _fileNew = (delegate* unmanaged[Cdecl]<nint, float*, nuint, byte*, uint, nint>)Export("tinyasr_file_new");
        _fileNext = (delegate* unmanaged[Cdecl]<nint, nint>)Export("tinyasr_file_next");
        _fileFree = (delegate* unmanaged[Cdecl]<nint, void>)Export("tinyasr_file_free");

        var asr = ReadGzip(Path.Combine(source, ModelFile), MaximumModelBytes);
        var vad = ReadGzip(Path.Combine(source, VadFile), MaximumVadBytes);
        nint models;
        fixed (byte* asrBytes = asr)
        fixed (byte* vadBytes = vad)
        {
            var error = stackalloc byte[512];
            models = load(asrBytes, (nuint)asr.Length, vadBytes, (nuint)vad.Length, error, 512);
            if (models == 0)
                throw new InvalidDataException("TinyASR could not load its model. " +
                    (Marshal.PtrToStringUTF8((nint)error) ?? "unknown error"));
        }
        _models = models;
        try { setThreads(_models, (uint)VoiceNative.Threads); }
        catch { Dispose(); throw; }

        nint Export(string name) => NativeLibrary.GetExport(library, name);
    }

    internal string Transcribe(short[] pcm)
    {
        var audio = VoiceNative.Pad(pcm, 8000);
        nint file;
        fixed (float* samples = audio)
        fixed (byte* language = _language)
            file = _fileNew(_models, samples, (nuint)audio.Length, language, 4);
        if (file == 0) throw new InvalidOperationException("TinyASR could not transcribe this recording.");
        try
        {
            var text = new StringBuilder();
            while (true)
            {
                var piece = _fileNext(file);
                if (piece == 0) break;
                if (Marshal.PtrToStringUTF8(piece) is { Length: > 0 } json) AppendWords(text, json);
            }
            return text.ToString().Trim();
        }
        finally { _fileFree(file); }
    }

    internal static void AppendWords(StringBuilder text, string json)
    {
        using var document = JsonDocument.Parse(json);
        foreach (var word in document.RootElement.EnumerateArray())
        {
            var value = word.TryGetProperty("text", out var textProperty) ? textProperty.GetString() : null;
            if (string.IsNullOrEmpty(value)) continue;
            bool join = word.TryGetProperty("join", out var joinProperty) && joinProperty.ValueKind == JsonValueKind.True;
            if (text.Length > 0 && !join && !char.IsWhiteSpace(text[^1])) text.Append(' ');
            text.Append(value);
        }
    }

    internal static byte[] ReadGzip(string path, long limit)
    {
        using var file = File.OpenRead(path);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var output = new MemoryStream();
        var buffer = new byte[128 * 1024];
        int count;
        while ((count = gzip.Read(buffer, 0, buffer.Length)) != 0)
        {
            if (output.Length + count > limit)
                throw new InvalidDataException("The TinyASR model is larger than expected.");
            output.Write(buffer, 0, count);
        }
        return output.ToArray();
    }

    public void Dispose()
    {
        if (_models != 0) _free(_models);
    }
}
