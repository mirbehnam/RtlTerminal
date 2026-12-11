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
    private readonly string _modelFile, _vadFile, _languageText;
    private readonly nint _models;
    private readonly byte[] _language;
    private readonly delegate* unmanaged[Cdecl]<nint, void> _free;
    private readonly delegate* unmanaged[Cdecl]<nint, float*, nuint, byte*, uint, nint> _fileNew;
    private readonly delegate* unmanaged[Cdecl]<nint, nint> _fileNext;
    private readonly delegate* unmanaged[Cdecl]<nint, void> _fileFree;
    private readonly delegate* unmanaged[Cdecl]<nint, byte*, byte*, nint, uint, int, nint> _sessionNew;
    private readonly delegate* unmanaged[Cdecl]<nint, float*, nuint, nint> _sessionPush;
    private readonly delegate* unmanaged[Cdecl]<nint, nint> _sessionFinish;
    private readonly delegate* unmanaged[Cdecl]<nint, nint> _sessionLang;
    private readonly delegate* unmanaged[Cdecl]<nint, void> _sessionFree;

    internal TinyAsrRecognizer(string source, string runtime, string? language = null, string? modelFile = null,
        string? vadFile = null)
    {
        _modelFile = modelFile ?? "en-fa.tzf.gz";
        _vadFile = vadFile ?? "silero_vad.onnx.gz";
        _languageText = string.IsNullOrWhiteSpace(language) ? "fa" : language;
        _language = Encoding.ASCII.GetBytes(_languageText + "\0");
        var library = VoiceNative.LoadPinned(Path.Combine(runtime, "tinyasr.dll"));
        var version = (delegate* unmanaged[Cdecl]<uint>)Export("tinyasr_version");
        if (version() != ExpectedVersion)
            throw new NotSupportedException("The bundled speech engine is incompatible with this model.");
        var load = (delegate* unmanaged[Cdecl]<byte*, nuint, byte*, nuint, byte*, nuint, nint>)Export("tinyasr_load");
        var setThreads = (delegate* unmanaged[Cdecl]<nint, uint, void>)Export("tinyasr_set_threads");
        _free = (delegate* unmanaged[Cdecl]<nint, void>)Export("tinyasr_free");
        _fileNew = (delegate* unmanaged[Cdecl]<nint, float*, nuint, byte*, uint, nint>)Export("tinyasr_file_new");
        _fileNext = (delegate* unmanaged[Cdecl]<nint, nint>)Export("tinyasr_file_next");
        _fileFree = (delegate* unmanaged[Cdecl]<nint, void>)Export("tinyasr_file_free");
        _sessionNew = (delegate* unmanaged[Cdecl]<nint, byte*, byte*, nint, uint, int, nint>)Export("tinyasr_session_new");
        _sessionPush = (delegate* unmanaged[Cdecl]<nint, float*, nuint, nint>)Export("tinyasr_session_push");
        _sessionFinish = (delegate* unmanaged[Cdecl]<nint, nint>)Export("tinyasr_session_finish");
        _sessionLang = (delegate* unmanaged[Cdecl]<nint, nint>)Export("tinyasr_session_lang");
        _sessionFree = (delegate* unmanaged[Cdecl]<nint, void>)Export("tinyasr_session_free");

        var asr = ReadGzip(Path.Combine(source, _modelFile), MaximumModelBytes);
        var vad = ReadGzip(Path.Combine(source, _vadFile), MaximumVadBytes);
        nint models;
        fixed (byte* asrBytes = asr)
        fixed (byte* vadBytes = vad)
        {
            var error = stackalloc byte[512];
            models = load(asrBytes, (nuint)asr.Length, vadBytes, (nuint)vad.Length, error, 512);
            if (models == 0)
                throw new InvalidDataException("The speech model could not be loaded. " +
                    (Marshal.PtrToStringUTF8((nint)error) ?? "unknown error"));
        }
        _models = models;
        try { setThreads(_models, (uint)VoiceNative.Threads); }
        catch { Dispose(); throw; }

        nint Export(string name) => NativeLibrary.GetExport(library, name);
    }

    internal string Transcribe(short[] pcm, string? codes = null)
    {
        var audio = VoiceNative.Pad(pcm, 8000);
        var languageBytes = codes is null ? _language : Encoding.ASCII.GetBytes(codes + "\0");
        nint file;
        fixed (float* samples = audio)
        fixed (byte* language = languageBytes)
            file = _fileNew(_models, samples, (nuint)audio.Length, language, 4);
        if (file == 0) throw new InvalidOperationException("The speech model could not transcribe this recording.");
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

    // Live session (TinyASR's streaming API): audio in, events out.
    internal nint CreateSession(string? codes = null)
    {
        var languageText = string.IsNullOrWhiteSpace(codes) ? _languageText : codes;
        var languageBytes = Encoding.ASCII.GetBytes(languageText + "\0");
        var start = Encoding.ASCII.GetBytes(languageText.Split(',')[0].Trim() + "\0");
        fixed (byte* language = languageBytes)
        fixed (byte* startLanguage = start)
            return _sessionNew(_models, language, startLanguage, 0, 4, 0);
    }

    internal string Push(nint session, float[] pcm)
    {
        fixed (float* samples = pcm) return Marshal.PtrToStringUTF8(_sessionPush(session, samples, (nuint)pcm.Length)) ?? "";
    }

    internal string Finish(nint session) => Marshal.PtrToStringUTF8(_sessionFinish(session)) ?? "";

    internal string? SessionLanguage(nint session) => Marshal.PtrToStringUTF8(_sessionLang(session));

    internal void FreeSession(nint session)
    {
        if (session != 0) _sessionFree(session);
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
                throw new InvalidDataException("The speech model is larger than expected.");
            output.Write(buffer, 0, count);
        }
        return output.ToArray();
    }

    public void Dispose()
    {
        if (_models != 0) _free(_models);
    }
}

internal sealed record VoiceStreamSnapshot(string Text, string Committed, string? Language, int Segment = 0);

// Live session text assembly (Telegram-style): committed words stay, the open
// sentence's partial words are replaced on every update.
internal sealed class TinyAsrStreamSession : IDisposable
{
    private readonly TinyAsrRecognizer _recognizer;
    private readonly nint _session;
    private readonly StringBuilder _committed = new();
    private string _partial = "";
    private string? _language;
    internal int Segment { get; set; }

    internal TinyAsrStreamSession(TinyAsrRecognizer recognizer, string? codes = null)
    {
        _recognizer = recognizer;
        _session = recognizer.CreateSession(codes);
        if (_session == 0) throw new InvalidOperationException("The speech model could not start a live session.");
    }

    internal VoiceStreamSnapshot Push(short[] pcm)
    {
        var audio = new float[pcm.Length];
        for (int i = 0; i < pcm.Length; i++) audio[i] = pcm[i] / 32768f;
        Apply(_recognizer.Push(_session, audio));
        return Snapshot();
    }

    internal VoiceStreamSnapshot Finish()
    {
        Apply(_recognizer.Finish(_session));
        _partial = "";
        return Snapshot();
    }

    private void Apply(string json)
    {
        if (string.IsNullOrEmpty(json)) return;
        using var document = JsonDocument.Parse(json);
        foreach (var item in document.RootElement.EnumerateArray())
        {
            var type = item.TryGetProperty("type", out var typeProperty) ? typeProperty.GetString() : null;
            switch (type)
            {
                case "commit":
                    if (item.TryGetProperty("words", out var committed))
                        TinyAsrRecognizer.AppendWords(_committed, committed.GetRawText());
                    _partial = "";
                    break;
                case "partial":
                    var open = new StringBuilder();
                    if (item.TryGetProperty("open", out var openWords)) TinyAsrRecognizer.AppendWords(open, openWords.GetRawText());
                    if (item.TryGetProperty("tail", out var tailWords)) TinyAsrRecognizer.AppendWords(open, tailWords.GetRawText());
                    _partial = open.ToString();
                    break;
                case "replace":
                    _committed.Clear();
                    if (item.TryGetProperty("words", out var replacement))
                        TinyAsrRecognizer.AppendWords(_committed, replacement.GetRawText());
                    _partial = "";
                    break;
                case "language":
                    if (item.TryGetProperty("lang", out var language)) _language = language.GetString();
                    break;
            }
        }
    }

    private VoiceStreamSnapshot Snapshot()
    {
        var committed = _committed.ToString();
        var text = _partial.Length == 0 ? committed :
            committed.Length == 0 ? _partial : committed + " " + _partial;
        return new VoiceStreamSnapshot(text, committed, _language ?? _recognizer.SessionLanguage(_session), Segment);
    }

    public void Dispose() => _recognizer.FreeSession(_session);
}
