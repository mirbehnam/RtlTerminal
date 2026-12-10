using System.IO;
using System.Text;
using System.Text.Json;

namespace RtlTerminal;

// Streaming-mode worker: one TinyASR session fed chunk by chunk.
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
        LidSession? controller = null;
        try
        {
            if (!model.TinyAsr) throw new NotSupportedException("Streaming mode requires a TinyASR model.");
            var root = testLocation ?? VoiceModels.Location(model);
            if (!VoiceModels.Installed(model, root)) throw new IOException("Download the selected model before recording.");
            var source = VoiceModels.ModelSource(model, root) ?? throw new IOException("The selected model files are unavailable.");
            if (source == VoiceModels.LocalSource(model, root))
                VoiceModels.VerifyLocalAsync(model, source, default).GetAwaiter().GetResult();
            var codes = VoiceModels.RecognitionCodes(model, language);
            var auto = codes.Contains(',');
            var lid = auto ? TryLoadTinyLid(root) : null;
            string currentBase;
            string sessionCodes;
            if (auto && lid is not null)
            {
                var last = AppSettings.LoadTinyLidLanguage();
                currentBase = last is not null && model.LanguageCodes.Contains(last) ? last : model.LanguageCodes[0];
                sessionCodes = CodesForBase(model, currentBase);
            }
            else
            {
                currentBase = VoiceLanguages.BaseCode(codes.Split(',')[0]);
                sessionCodes = codes;
            }
            recognizer = new TinyAsrRecognizer(source, root, sessionCodes,
                model.Files[0].Name, model.Files[1].Name);
            controller = new LidSession(recognizer, model, lid, auto, currentBase, sessionCodes);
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
                        writer.WriteLine("TEXT " + Encode(controller.Push(Decode(payload))));
                        break;
                    case "LANG":
                        writer.WriteLine("TEXT " + Encode(controller.SetLanguage(payload.Trim())));
                        break;
                    case "FINISH":
                        writer.WriteLine("FINAL " + Encode(controller.Finish()));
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
            controller?.Dispose();
            recognizer?.Dispose();
        }
    }

    internal static TinyLidRecognizer? TryLoadTinyLid(string runtime)
    {
        try
        {
            if (!File.Exists(VoiceModels.TinyLidPath)) return null;
            return new TinyLidRecognizer(VoiceModels.TinyLidPath, runtime);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static string CodesForBase(VoiceModel model, string baseCode) =>
        string.Join(',', model.RecognitionCodes.Where(code => VoiceLanguages.BaseCode(code) == baseCode));

    internal static string CodesForBases(VoiceModel model, IEnumerable<string> bases)
    {
        var set = bases.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return string.Join(',', model.RecognitionCodes.Where(code => set.Contains(VoiceLanguages.BaseCode(code))));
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

    // Automatic language handling, following Telegram's dictation: the session
    // starts in one sticky language; TinyLID verdicts at growing speech steps
    // (and after pauses) may switch it, replaying the buffered audio in the new
    // language. A confirmed language needs 80% to move away from.
    private sealed class LidSession : IDisposable
    {
        private readonly TinyAsrRecognizer _recognizer;
        private readonly VoiceModel _model;
        private readonly TinyLidRecognizer? _lid;
        private bool _auto;
        private readonly List<short> _audio = new();
        private TinyAsrStreamSession _session;
        private string _currentBase;
        private int _segmentId;
        private bool _confirmed;
        private int _stepIndex;
        private int _answeredMs, _prevSpeechMs, _lastRawMs;
        private long _lastSpeechAt;

        internal LidSession(TinyAsrRecognizer recognizer, VoiceModel model, TinyLidRecognizer? lid,
            bool auto, string currentBase, string sessionCodes)
        {
            _recognizer = recognizer;
            _model = model;
            _lid = lid;
            _auto = auto && lid is not null;
            _currentBase = currentBase;
            _session = new TinyAsrStreamSession(recognizer, sessionCodes);
        }

        internal VoiceStreamSnapshot Push(short[] pcm)
        {
            _audio.AddRange(pcm);
            var snapshot = _session.Push(pcm);
            return MaybeSwitch(snapshot);
        }

        internal VoiceStreamSnapshot Finish()
        {
            if (_auto && !_confirmed) FinalSwitch();
            return _session.Finish();
        }

        // Manual pick from the toolbar combo: the new language applies to audio
        // from now on (already-typed text stays), as a new segment.
        internal VoiceStreamSnapshot SetLanguage(string code)
        {
            _session.Dispose();
            _segmentId++;
            _audio.Clear();
            _stepIndex = 0; _answeredMs = 0; _prevSpeechMs = 0; _lastRawMs = 0; _lastSpeechAt = 0;
            string codes;
            if (code == "auto")
            {
                _auto = _lid is not null;
                _confirmed = false;
                _currentBase = _model.LanguageCodes[0];
                codes = string.Join(',', _model.RecognitionCodes);
            }
            else
            {
                _auto = false;
                _confirmed = true;
                _currentBase = VoiceLanguages.BaseCode(code);
                AppSettings.SaveTinyLidLanguage(_currentBase);
                codes = CodesForBase(_model, _currentBase);
                if (codes.Length == 0) codes = code;
            }
            _session = new TinyAsrStreamSession(_recognizer, codes) { Segment = _segmentId };
            return new VoiceStreamSnapshot("", "", code == "auto" ? null : _currentBase, _segmentId);
        }

        private VoiceStreamSnapshot MaybeSwitch(VoiceStreamSnapshot snapshot)
        {
            if (!_auto || _lid is null) return snapshot;
            var rawMs = _audio.Count * 1000 / VoiceRecording.SampleRate;
            if (rawMs - _lastRawMs < 500) return snapshot;
            _lastRawMs = rawMs;
            var speech = TinyLidRecognizer.SpeechOnly(_audio);
            var speechMs = Math.Min(speech.Length * 1000 / VoiceRecording.SampleRate, 30_000);
            var now = Environment.TickCount64;
            if (speechMs > 0 && (_lastSpeechAt == 0 || speechMs - _prevSpeechMs >= 100)) _lastSpeechAt = now;
            var step = _stepIndex < TinyLidRecognizer.Steps.Length && speechMs >= TinyLidRecognizer.Steps[_stepIndex];
            var pause = speechMs >= 1000 && speechMs - _prevSpeechMs < 100 && speechMs - _answeredMs >= 100;
            _prevSpeechMs = speechMs;
            if ((!step && !pause) || speechMs < 1000) return snapshot;
            var probs = Restrict(_lid.Predict(speech));
            _answeredMs = speechMs;
            _stepIndex = TinyLidRecognizer.NextStep(speechMs);
            var verdict = TinyLidRecognizer.Verdict(_lid.Languages, probs, TinyLidRecognizer.MinConfidence(speechMs));
            if (verdict is null || !verdict.Sure) return snapshot;
            var mapped = MapBase(verdict.Language);
            if (mapped is null) return snapshot;
            AppSettings.SaveTinyLidLanguage(mapped);
            if (mapped == _currentBase) { _confirmed = true; return snapshot; }
            if (_confirmed && verdict.Probability < TinyLidRecognizer.SwitchConfirmed) return snapshot;
            _confirmed = true;
            return Replay(CodesForBase(_model, mapped), mapped);
        }

        private void FinalSwitch()
        {
            if (_lid is null) return;
            var speech = TinyLidRecognizer.SpeechOnly(_audio);
            var speechMs = Math.Min(speech.Length * 1000 / VoiceRecording.SampleRate, 30_000);
            if (speechMs < 1000) return;
            var probs = Restrict(_lid.Predict(speech));
            var minP = Math.Min(0.6f, TinyLidRecognizer.MinConfidence(speechMs));
            var verdict = TinyLidRecognizer.Verdict(_lid.Languages, probs, minP);
            if (verdict?.Sure == true)
            {
                var mapped = MapBase(verdict.Language);
                if (mapped is null) return;
                AppSettings.SaveTinyLidLanguage(mapped);
                _confirmed = true;
                if (mapped != _currentBase) Replay(CodesForBase(_model, mapped), mapped);
                return;
            }
            if (verdict is null || (verdict.Language == "other" && verdict.Probability >= 0.6f)) return;
            var likely = _model.LanguageCodes.Where(code => ProbabilityOf(probs, code) >= 0.10).ToArray();
            if (likely.Length == 1 && likely[0] != _currentBase) Replay(CodesForBase(_model, likely[0]), likely[0]);
            else if (likely.Length > 1) Replay(CodesForBases(_model, likely), _currentBase);
        }

        private float[] Restrict(float[] probs) =>
            _lid!.Restrict(probs, string.Join(',', _model.LanguageCodes));

        private float ProbabilityOf(float[] probs, string baseCode)
        {
            var index = Array.IndexOf(_lid!.Languages, baseCode);
            return index >= 0 ? probs[index] : 0;
        }

        private string? MapBase(string language)
        {
            var grouped = VoiceLanguages.BaseCode(language);
            return _model.LanguageCodes.Contains(grouped) ? grouped : null;
        }

        private VoiceStreamSnapshot Replay(string codes, string baseCode)
        {
            _session.Dispose();
            _currentBase = baseCode;
            _session = new TinyAsrStreamSession(_recognizer, codes) { Segment = _segmentId };
            var snapshot = new VoiceStreamSnapshot("", "", baseCode);
            for (var offset = 0; offset < _audio.Count; offset += 3200)
            {
                var count = Math.Min(3200, _audio.Count - offset);
                snapshot = _session.Push(_audio.GetRange(offset, count).ToArray());
            }
            return snapshot;
        }

        public void Dispose()
        {
            _session.Dispose();
            _lid?.Dispose();
        }
    }
}
