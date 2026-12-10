using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace RtlTerminal;

// Keep native inference and its CPU thread pools out of the desktop process.
internal sealed class VoiceWorker : IDisposable
{
    private Process? _process;
    private VoiceModel? _model;
    private string? _source;
    private string? _language;

    internal async Task<string> TranscribeAsync(VoiceModel model, short[] pcm, CancellationToken cancellation = default,
        string? language = null)
    {
        if (pcm.Length == 0 || pcm.Length > VoiceRecording.SampleRate * VoiceRecording.MaxSeconds)
            throw new ArgumentOutOfRangeException(nameof(pcm));
        try
        {
            cancellation.ThrowIfCancellationRequested();
            var source = VoiceModels.ModelSource(model, VoiceModels.Location(model));
            var selectedLanguage = model.TinyAsr
                ? VoiceModels.NormalizeLanguage(model, language) : null;
            if (_process?.HasExited != false || !ReferenceEquals(_model, model) || _source != source ||
                _language != selectedLanguage)
            {
                Dispose();
                var executable = Environment.ProcessPath ?? throw new InvalidOperationException("RTL Terminal's executable is unavailable.");
                var options = new ProcessStartInfo(executable)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                options.ArgumentList.Add("--voice-worker");
                options.ArgumentList.Add(model.Id);
                if (selectedLanguage is not null) options.ArgumentList.Add(selectedLanguage);
                _process = Process.Start(options) ?? throw new InvalidOperationException("The CPU speech worker could not start.");
                _process.BeginErrorReadLine();
                _model = model;
                _source = source;
                _language = selectedLanguage;
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromMinutes(3));
            return await ExchangeAsync(_process, pcm, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Dispose();
            throw;
        }
        catch (OperationCanceledException)
        {
            Dispose();
            throw new TimeoutException("The CPU speech worker took too long. Try a shorter recording.");
        }
        catch { Dispose(); throw; }
    }

    internal static async Task<string> ExchangeAsync(Process process, short[] pcm, CancellationToken token)
    {
        var frame = new byte[checked(sizeof(int) + pcm.Length * sizeof(short))];
        BinaryPrimitives.WriteInt32LittleEndian(frame, pcm.Length);
        Buffer.BlockCopy(pcm, 0, frame, sizeof(int), pcm.Length * sizeof(short));
        var input = process.StandardInput.BaseStream;
        await input.WriteAsync(frame, token).ConfigureAwait(false);
        await input.FlushAsync(token).ConfigureAwait(false);
        var line = await process.StandardOutput.ReadLineAsync(token).ConfigureAwait(false);
        if (string.IsNullOrEmpty(line)) throw new IOException("The CPU speech worker stopped unexpectedly.");
        var payload = Encoding.UTF8.GetString(Convert.FromBase64String(line[1..]));
        if (line[0] != '+') throw new InvalidOperationException(payload);
        return payload;
    }

    internal static int Run(string modelId, string? testLocation = null, string? language = null)
    {
        if (!VoiceNative.IsSupported || VoiceModels.All.FirstOrDefault(m => m.Id == modelId) is not { } model)
            return 1;
        var root = testLocation ?? VoiceModels.Location(model);
        using var reader = new BinaryReader(Console.OpenStandardInput());
        using var writer = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        TinyAsrRecognizer? tinyAsr = null;
        PhononRecognizer? phonon = null;
        TinyLidRecognizer? lid = null;
        string? stickyBase = null;
        var lidConfirmed = false;
        var lidAudio = new List<short>();
        var allCodes = model.TinyAsr ? VoiceModels.RecognitionCodes(model, language) : "";
        var autoCodes = allCodes.Contains(',');
        try
        {
            if (!VoiceModels.Installed(model, root)) throw new IOException("Download the selected model before recording.");
            var source = VoiceModels.ModelSource(model, root) ?? throw new IOException("The selected model files are unavailable.");
            if (source == VoiceModels.LocalSource(model, root))
                VoiceModels.VerifyLocalAsync(model, source, default).GetAwaiter().GetResult();
            string UpdateStickyBase()
            {
                // Automatic segmented dictation uses the same sticky TinyLID logic
                // as streaming: judge the accumulated speech, switch only on a sure
                // verdict (80% to leave a confirmed language), then decode this
                // segment in the sticky language instead of re-picking per segment.
                // Unlike streaming there is no replay here (text is inserted per
                // segment), so the sticky language starts at the model's primary
                // language and a very sure first verdict (<1 s of speech) may
                // still correct it before the first segment is decoded.
                var speech = TinyLidRecognizer.SpeechOnly(lidAudio);
                var speechMs = Math.Min(speech.Length * 1000 / VoiceRecording.SampleRate, 30_000);
                if (speechMs < 500 || lid is null) return stickyBase!;
                var probs = lid.Restrict(lid.Predict(speech), string.Join(',', model.LanguageCodes));
                var minP = speechMs < 1000 ? 0.85f : TinyLidRecognizer.MinConfidence(speechMs);
                var verdict = TinyLidRecognizer.Verdict(lid.Languages, probs, minP);
                if (verdict?.Sure != true) return stickyBase!;
                var grouped = VoiceLanguages.BaseCode(verdict.Language);
                if (!model.LanguageCodes.Contains(grouped)) return stickyBase!;
                AppSettings.SaveTinyLidLanguage(grouped);
                if (grouped == stickyBase) lidConfirmed = true;
                else if (!lidConfirmed || verdict.Probability >= TinyLidRecognizer.SwitchConfirmed)
                {
                    stickyBase = grouped;
                    lidConfirmed = true;
                }
                return stickyBase!;
            }
            while (true)
            {
                int sampleCount;
                try { sampleCount = reader.ReadInt32(); }
                catch (EndOfStreamException) { return 0; }
                if (sampleCount <= 0 || sampleCount > VoiceRecording.SampleRate * VoiceRecording.MaxSeconds)
                    throw new InvalidDataException("Invalid recording length.");
                var bytes = reader.ReadBytes(sampleCount * sizeof(short));
                if (bytes.Length != sampleCount * sizeof(short)) return 1;
                var pcm = new short[sampleCount];
                Buffer.BlockCopy(bytes, 0, pcm, 0, bytes.Length);
                var segment = VoiceSegments.PrepareForRecognition(pcm);
                var text = "";
                if (segment.Length > 0)
                {
                    if (model.TinyAsr)
                    {
                        if (tinyAsr is null)
                        {
                            var initialCodes = allCodes;
                            if (autoCodes)
                            {
                                lid = VoiceStreamWorker.TryLoadTinyLid(root);
                                if (lid is not null)
                                {
                                    stickyBase = model.LanguageCodes[0];
                                    initialCodes = VoiceStreamWorker.CodesForBase(model, stickyBase);
                                }
                            }
                            tinyAsr = new TinyAsrRecognizer(source, root, initialCodes,
                                model.Files[0].Name, model.Files[1].Name);
                        }
                        var codes = allCodes;
                        if (autoCodes && lid is not null && stickyBase is not null)
                        {
                            lidAudio.AddRange(segment);
                            codes = VoiceStreamWorker.CodesForBase(model, UpdateStickyBase());
                        }
                        text = tinyAsr.Transcribe(segment, codes);
                    }
                    else
                    {
                        phonon ??= new PhononRecognizer(source, root);
                        text = phonon.Transcribe(segment);
                    }
                }
                writer.WriteLine("+" + Convert.ToBase64String(Encoding.UTF8.GetBytes(text)));
            }
        }
        catch (Exception ex)
        {
            writer.WriteLine("-" + Convert.ToBase64String(Encoding.UTF8.GetBytes(ex.Message)));
            return 2;
        }
        finally
        {
            lid?.Dispose();
            tinyAsr?.Dispose();
            phonon?.Dispose();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _process, null) is not { } process) return;
        _model = null;
        _source = null;
        _language = null;
        try { if (!process.HasExited) process.Kill(); }
        catch (InvalidOperationException) { } // The worker exited between the check and the kill.
        finally { process.Dispose(); }
    }
}
