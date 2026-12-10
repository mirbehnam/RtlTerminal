using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using RtlTerminal;

internal static partial class Program
{
    private static void CheckVoiceDialog()
    {
        var registry = @"Software\RtlTerminal.Tests\VoiceMode-" + Guid.NewGuid().ToString("N");
        try
        {
            if (AppSettings.LoadVoiceMode(registry)) throw new Exception("Voice mode must be disabled by default.");
            AppSettings.SaveVoiceMode(true, registry);
            if (!AppSettings.LoadVoiceMode(registry)) throw new Exception("Enabling voice mode must persist.");
            AppSettings.SaveVoiceMode(false, registry);
            if (AppSettings.LoadVoiceMode(registry)) throw new Exception("Disabling voice mode must persist.");
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(registry, false); }
        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var theme in new[] { AppThemeKind.Dark, AppThemeKind.Light })
        {
            AppTheme.Apply(theme);
            var window = new MainWindow();
            var microphone = (Button)window.FindName("VoiceInputButton");
            var applyMode = typeof(MainWindow).GetMethod("ApplyVoiceMode",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            applyMode.Invoke(window, [false]);
            if (microphone.Visibility != Visibility.Collapsed)
                throw new Exception("Disabled voice mode must not occupy toolbar space.");
            applyMode.Invoke(window, [true]);
            if (microphone.Visibility != Visibility.Visible)
                throw new Exception("Enabled voice mode must show the microphone immediately.");
            var quick = (Button)window.FindName("QuickInputButton");
            var toolbar = (DockPanel)quick.Parent;
            if (toolbar.Children.IndexOf(microphone) != toolbar.Children.IndexOf(quick) + 1 ||
                microphone.ToolTip is not string tip || !tip.Contains(MainWindow.VoiceTypingShortcut) ||
                AutomationProperties.GetAcceleratorKey(microphone) != MainWindow.VoiceTypingShortcut)
                throw new Exception("The labeled microphone must be next to Quick Input.");
            var indicator = typeof(MainWindow).GetMethod("SetVoiceRecording",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var processing = typeof(MainWindow).GetMethod("SetVoiceProcessing",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var activity = (VoiceActivityIcon)microphone.Content;
            var ring = (FrameworkElement)activity.FindName("ProcessingRing");
            var glyph = (System.Windows.Shapes.Path)activity.FindName("MicrophoneGlyph");
            indicator.Invoke(window, [true]);
            if (glyph.Stroke != window.FindResource("VoiceRecordingBrush") || ring.Visibility != Visibility.Collapsed)
                throw new Exception("Recording alone must turn the microphone red and leave the processing ring hidden.");
            processing.Invoke(window, [true]);
            if (glyph.Stroke != window.FindResource("VoiceRecordingBrush") || ring.Visibility != Visibility.Visible ||
                microphone.ToolTip is not string busyTip || !busyTip.Contains(UiText.Get("Recording and transcribing")))
                throw new Exception("Simultaneous recording and processing must show both indicators.");
            indicator.Invoke(window, [false]);
            if (glyph.Stroke == window.FindResource("VoiceRecordingBrush") || ring.Visibility != Visibility.Visible)
                throw new Exception("Ending capture must turn off red while allowing pending processing to finish.");
            processing.Invoke(window, [false]);
            if (ring.Visibility != Visibility.Collapsed)
                throw new Exception("Completing processing must hide the ring.");
            applyMode.Invoke(window, [false]);
            if (microphone.Visibility != Visibility.Collapsed)
                throw new Exception("Disabling voice mode must hide the microphone immediately.");
            window.Close();
            var dialog = new VoiceInputWindow((_, _, _) => throw new Exception("The dialog transcribed without recording."), null);
            var root = (FrameworkElement)dialog.Content;
            root.Measure(new Size(dialog.MinWidth, double.PositiveInfinity));
            if (root.DesiredSize.Height > dialog.MinHeight - 40)
                throw new Exception($"The voice dialog content ({root.DesiredSize.Height:0.#}) does not fit its minimum height.");
            root.Measure(new Size(dialog.MinWidth, dialog.MinHeight));
            root.Arrange(new Rect(0, 0, dialog.MinWidth, dialog.MinHeight));
            if (dialog.Result is not null || !Descendants(root).OfType<TextBox>().Any())
                throw new Exception("The voice dialog did not render the transcript preview.");
            var controls = Descendants(root).OfType<Button>().ToArray();
            var advanced = controls.Single(button => Equals(button.Content, UiText.Get("Advanced settings")));
            advanced.ApplyTemplate();
            if (advanced.Template.FindName("Frame", advanced) is not Border ||
                Descendants(root).OfType<Label>().Single().Foreground != dialog.FindResource("ChromeForegroundBrush"))
                throw new Exception("Voice input must use the themed button chrome and transcript label.");
            var search = Descendants(root).OfType<TextBox>().Single(box => box.Name == "VoiceLanguageSearch");
            var languageBox = Descendants(root).OfType<ComboBox>().Single(box =>
                AutomationProperties.GetName(box) == UiText.Get("Recognition language"));
            if (languageBox.Parent is not FrameworkElement languagePanel ||
                (languagePanel.Visibility == Visibility.Visible) != ReferenceEquals(dialog.Selected, VoiceModels.TinyAsr) ||
                languageBox.Items.Count != 3 || !Equals(languageBox.Items[0], UiText.Get("Persian")) ||
                !Equals(languageBox.Items[1], UiText.Get("English")) || !Equals(languageBox.Items[2], UiText.Get("Automatic")))
                throw new Exception("The language selector must match the selected model and offer Persian, English and Automatic.");
            dialog.UpdateVoiceActivity(recording: false, processing: true);
            var dialogActivity = Descendants(root).OfType<VoiceActivityIcon>().Single();
            if (((FrameworkElement)dialogActivity.FindName("ProcessingRing")).Visibility != Visibility.Visible)
                throw new Exception("The dialog must show processing even if the toolbar is hidden.");
            dialog.UpdateVoiceActivity(recording: false, processing: false);
            var message = Descendants(root).OfType<TextBlock>().Single(block => block.Name == "VoiceLanguageNoResults");
            var tiny = Descendants(root).OfType<Border>().Single(border => AutomationProperties.GetName(border) == VoiceModels.TinyAsr.Name);
            var phonon = Descendants(root).OfType<Border>().Single(border => AutomationProperties.GetName(border) == VoiceModels.Phonon.Name);
            search.Text = "فارسی";
            if (tiny.Visibility != Visibility.Visible || phonon.Visibility != Visibility.Collapsed ||
                !Descendants(tiny).OfType<TextBlock>().Any(label => label.Text.StartsWith(
                    UiText.Get(VoiceModels.TinyAsr.LanguageLabel), StringComparison.Ordinal)))
                throw new Exception("Persian search must show the Persian-labeled TinyASR model.");
            search.Text = "آلمانی";
            if (tiny.Visibility != Visibility.Collapsed || phonon.Visibility != Visibility.Visible)
                throw new Exception("A Persian query for a supported European language did not show Phonon.");
            search.Text = "English";
            root.UpdateLayout();
            if (search.GetRectFromCharacterIndex(0).X < 24 ||
                !Descendants(root).OfType<TextBlock>().Any(block => block.Text == MainWindow.VoiceTypingShortcut))
                throw new Exception("Search text must clear its icon and show the voice typing shortcut nearby.");
            search.Text = "ar";
            if (message.Visibility != Visibility.Visible || tiny.Visibility != Visibility.Collapsed ||
                phonon.Visibility != Visibility.Collapsed)
                throw new Exception("An unsupported language code must show the no-results state.");
            search.Clear();
            if (message.Visibility != Visibility.Collapsed || tiny.Visibility != Visibility.Visible ||
                phonon.Visibility != Visibility.Visible)
                throw new Exception("Clearing language search must restore all model cards.");
            dialog.Close();
        }
        if (VoiceCaptureSettings.Default != new VoiceCaptureSettings(500, -37))
            throw new Exception("Voice capture must default to 0.5 seconds and −37 dB.");
        var text = new TextBox { Text = "hello x", MaxLength = 20 };
        text.Select(6, 1);
        if (!MainWindow.InsertVoiceText(text, "world") || text.Text != "hello world" || text.CaretIndex != 11)
            throw new Exception("Voice text did not replace only the current selection.");
        text.IsReadOnly = true;
        if (MainWindow.InsertVoiceText(text, "change") || text.Text != "hello world")
            throw new Exception("Voice typing changed a read-only editor.");
        var paragraph = new Paragraph(new Run("draft "));
        var rich = new RichTextBox(new FlowDocument(paragraph)) { CaretPosition = paragraph.ContentEnd };
        if (!MainWindow.InsertVoiceText(rich, "text") ||
            !new TextRange(rich.Document.ContentStart, rich.Document.ContentEnd).Text.StartsWith("draft text", StringComparison.Ordinal))
            throw new Exception("Voice typing did not write to the rich text caret.");
        Console.WriteLine("PASS adjacent microphone, voice dialog preview, and light/dark resources");
    }

    private static void ProbeVoiceInstall(string[] args)
    {
        var model = args[0] switch
        {
            "tinyasr" => VoiceModels.TinyAsr,
            _ => VoiceModels.Phonon
        };
        static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
        var local = Optional(args.ElementAtOrDefault(3));
        VoiceModels.InstallAsync(model, _ => { }, default, args[1],
            localSource: local, runtimePackages: Optional(args.ElementAtOrDefault(4)),
            bundledRuntime: Optional(args.ElementAtOrDefault(5))).GetAwaiter().GetResult();
        if (!VoiceModels.Installed(model, args[1])) throw new Exception("The CPU package was not activated.");
        if (local is not null &&
            (VoiceModels.ModelSource(model, args[1]) != Path.GetFullPath(local) ||
                model.Files.Any(asset => File.Exists(Path.Combine(args[1], asset.Name)))))
            throw new Exception("The import failed to use local model files in place.");
        Console.WriteLine("PASS published hashes, private runtime extraction and ready marker for " + model.Name);
        ProbeVoiceCpu(args[..3]);
    }
    private static void CheckTinyAsrModel()
    {
        var tiny = VoiceModels.TinyAsr;
        if (tiny.Id != "tinyasr-en-fa" || tiny.Name != "TinyASR en-fa" ||
            tiny.Files.Length != 2 || tiny.Files[0].Name != "en-fa.tzf.gz" ||
            tiny.Files[1].Name != "silero_vad.onnx.gz" || tiny.Runtime.Name != "tinyasr.dll" ||
            !tiny.Libraries.SequenceEqual(["tinyasr.dll"]) || !tiny.LanguageCodes.SequenceEqual(["fa", "en"]) ||
            tiny.Files.Any(file => file.Size <= 0 || file.Sha256.Length != 64) ||
            tiny.Runtime.Size <= 0 || tiny.Runtime.Sha256.Length != 64)
            throw new Exception("TinyASR model metadata is incomplete.");
        if (!VoiceModels.MatchesLanguage(tiny, "فارسی") || !VoiceModels.MatchesLanguage(tiny, "Persian") ||
            !VoiceModels.MatchesLanguage(tiny, "English") || VoiceModels.MatchesLanguage(tiny, "آلمانی") ||
            !VoiceModels.IsRightToLeft(tiny) || VoiceModels.IsRightToLeft(VoiceModels.Phonon))
            throw new Exception("TinyASR language matching or text direction is invalid.");
        if (VoiceModels.NormalizeLanguage(tiny, null) != "fa" || VoiceModels.NormalizeLanguage(tiny, "en") != "en" ||
            VoiceModels.NormalizeLanguage(tiny, "auto") != "auto" || VoiceModels.NormalizeLanguage(tiny, "other") != "fa" ||
            !VoiceModels.IsRightToLeft(tiny, "fa") || VoiceModels.IsRightToLeft(tiny, "en") ||
            !VoiceModels.IsRightToLeft(tiny, "auto"))
            throw new Exception("TinyASR language selection or text direction is invalid.");

        var merger = new VoiceTranscript();
        if (merger.Append("one two three four") != "one two three four" ||
            merger.Append("two three four five") != " five" ||
            merger.Append("this is a test") != " this is a test" ||
            merger.Append("this is a test") != "")
            throw new Exception("The transcript merger did not drop a repeated suffix/overlap.");
        var persian = new VoiceTranscript();
        if (persian.Append("سلام دنیا") != "سلام دنیا" || persian.Append("دنیا خوب است") != " خوب است")
            throw new Exception("The transcript merger did not drop a repeated Persian boundary word.");
        var single = new VoiceTranscript();
        if (single.Append("hello") != "hello" || single.Append("hello") != "" ||
            single.Append("Done.") != " Done." || single.Append("Again") != " Again")
            throw new Exception("The transcript merger mishandled a single echoed word or sentence boundary.");

        var words = new StringBuilder();
        TinyAsrRecognizer.AppendWords(words,
            """[{"text":"Hello","start":0,"end":1},{"text":",","start":1,"end":1,"join":true},{"text":"world","start":2,"end":3}]""");
        if (words.ToString() != "Hello, world")
            throw new Exception("TinyASR word joining lost punctuation or spacing.");

        var root = Directory.CreateTempSubdirectory("tinyasr-");
        try
        {
            var data = new byte[2048];
            new Random(3).NextBytes(data);
            var path = Path.Combine(root.FullName, "fixture.gz");
            using (var file = File.Create(path))
            using (var gzip = new GZipStream(file, CompressionLevel.Fastest))
                gzip.Write(data);
            if (!TinyAsrRecognizer.ReadGzip(path, data.Length).SequenceEqual(data))
                throw new Exception("TinyASR gzip decompression changed the model bytes.");
            try
            {
                TinyAsrRecognizer.ReadGzip(path, data.Length - 1);
                throw new Exception("TinyASR accepted a model larger than its bounded size.");
            }
            catch (InvalidDataException) { }
        }
        finally { root.Delete(recursive: true); }
        Console.WriteLine("PASS TinyASR metadata, language modes, transcript merging, word joining and bounded model decompression");
    }

    private static async Task CheckVoiceInput()
    {
        CheckTinyAsrModel();
        using (var worker = new VoiceWorker())
        {
            try
            {
                await worker.TranscribeAsync(VoiceModels.Phonon, [1], new CancellationToken(canceled: true));
                throw new Exception("Voice processing must not start after the dictation target is canceled.");
            }
            catch (OperationCanceledException) { }
        }
        var root = Directory.CreateTempSubdirectory("rtlvoice-");
        try
        {
            var data = new byte[29 * 1024 * 1024];
            new Random(10).NextBytes(data);
            var asset = new VoiceAsset("fixture", new Uri("https://example.test"), data.Length,
                Convert.ToHexString(SHA256.HashData(data)));
            var destination = Path.Combine(root.FullName, asset.Name);
            using var server = new VoiceRangeServer(data);
            using var client = new HttpClient(server);
            try
            {
                await VoiceDownloads.FetchAsync(asset, destination, _ => { }, default, client);
                throw new Exception("The interrupted asset was reported as complete.");
            }
            catch (HttpRequestException) { }
            if (File.Exists(destination)) throw new Exception("An incomplete asset was published.");
            server.Fail = false;
            server.Starts.Clear();
            await VoiceDownloads.FetchAsync(asset, destination, _ => { }, default, client);
            if (server.Starts.Contains(0) || !await VoiceDownloads.MatchesAsync(asset, destination, default))
                throw new Exception("Download resume failed to reuse the completed block.");
            File.Delete(destination);
            server.Starts.Clear();
            server.MaximumConcurrent = 0;
            await VoiceDownloads.FetchAsync(asset, destination, _ => { }, default, client);
            if (server.MaximumConcurrent < 2) throw new Exception("Range downloads must overlap.");
            File.Delete(destination);
            var bad = asset with { Sha256 = new string('0', 64) };
            try
            {
                await VoiceDownloads.FetchAsync(bad, destination, _ => { }, default, client);
                throw new Exception("An invalid SHA-256 was accepted.");
            }
            catch (InvalidDataException) { }
            if (File.Exists(destination)) throw new Exception("A bad asset was published.");
            server.IgnoreRange = true;
            await VoiceDownloads.FetchAsync(asset, destination, _ => { }, default, client);
            await CheckLocalVoiceSources(root.FullName);
            var silence = PhononFeatures.Compute(new float[16000]);
            if (silence.Length != 100 * 128 || silence.Any(value => value != 0))
                throw new Exception("Unexpected Phonon feature shape or normalization.");
            var pcm = new short[96000];
            Array.Fill<short>(pcm, 10000, 16000, 8000);
            Array.Fill<short>(pcm, 10000, 72000, 8000);
            var segments = VoiceSegments.Split(pcm).ToArray();
            var legacySegments = new VoiceSegments(new VoiceCaptureSettings(1500, -37))
                .Take(pcm, pcm.Length, final: true).ToArray();
            if (segments.Length != 2 || segments[0].Length != 24000 || segments[1].Length != 24000 ||
                legacySegments.Length != 2 || legacySegments[0].Length != 40000 || legacySegments[1].Length != 32000 ||
                VoiceSegments.Split(new short[16000]).Any())
                throw new Exception("Unexpected speech segmentation or silence handling.");
            var live = new VoiceSegments(new VoiceCaptureSettings(1500, -37));
            if (live.Take(pcm, 47999, final: false).Any() ||
                !live.Take(pcm, 48000, final: false).Single().SequenceEqual(legacySegments[0]) ||
                live.Take(pcm, pcm.Length, final: false).Any() ||
                !live.Take(pcm, pcm.Length, final: true).Single().SequenceEqual(legacySegments[1]) ||
                live.Take(pcm, pcm.Length, final: true).Any())
                throw new Exception("Live dictation must release a segment after the pause and flush the final segment once.");
            var quiet = new short[16000];
            for (int i = 0; i < quiet.Length; i++) quiet[i] = i % 2 == 0 ? (short)60 : (short)-60;
            if (VoiceSegments.Split(quiet).Single().Max() <= 60 ||
                VoiceSegments.Split(Enumerable.Repeat((short)20, 16000).ToArray()).Any())
                throw new Exception("Quiet microphone audio was discarded or a flat input was treated as speech.");
            var lowLevel = new short[24000];
            quiet.CopyTo(lowLevel, 0);
            var sensitive = new VoiceSegments(new VoiceCaptureSettings(500, -60));
            var lessSensitive = new VoiceSegments(new VoiceCaptureSettings(500, -25));
            if (sensitive.Take(lowLevel, 23999, final: false).Any() ||
                sensitive.Take(lowLevel, 24000, final: false).Single().Length != 24000 ||
                lessSensitive.Take(lowLevel, 24000, final: false).Any())
                throw new Exception("Dictation must honor the saved pause and minimum speech level.");
            Console.WriteLine("PASS voice download resume, parallel ranges, SHA-256, non-range fallback, Phonon features and speech segmentation");
        }
        finally { root.Delete(recursive: true); }
    }

    private static async Task CheckLocalVoiceSources(string root)
    {
        byte[] bytes = [1, 2, 3];
        string hash = Convert.ToHexString(SHA256.HashData(bytes));
        var bin = VoiceModels.TinyAsr.Files[0] with { Size = bytes.Length, Sha256 = hash };
        var single = VoiceModels.TinyAsr with { Files = [bin] };
        var local = Path.Combine(root, "renamed model.bin");
        var saved = Path.Combine(root, "state");
        await File.WriteAllBytesAsync(local, bytes);
        await VoiceModels.RegisterLocalAsync(single, local, saved, default);
        if (VoiceModels.ModelSource(single, saved) != local || File.Exists(Path.Combine(saved, bin.Name)))
            throw new Exception("Single-file registration should select the original file without copying it.");
        var wrong = Path.Combine(root, "wrong.bin");
        await File.WriteAllBytesAsync(wrong, [3, 2, 1]);
        try
        {
            await VoiceModels.RegisterLocalAsync(single, wrong, saved, default);
            throw new Exception("A same-size wrong model was accepted.");
        }
        catch (InvalidDataException) { }
        if (VoiceModels.LocalSource(single, saved) != local) throw new Exception("Failed import replaced a valid selection.");
        File.Delete(local);
        if (VoiceModels.ModelSource(single, saved) is not null) throw new Exception("A removed model stayed available.");
        var phonon = VoiceModels.Phonon with
        {
            Files = VoiceModels.Phonon.Files.Select(file => file with { Size = bytes.Length, Sha256 = hash }).ToArray()
        };
        var folder = Directory.CreateDirectory(Path.Combine(root, "phonon files")).FullName;
        foreach (var file in phonon.Files.SkipLast(1)) await File.WriteAllBytesAsync(Path.Combine(folder, file.Name), bytes);
        try
        {
            await VoiceModels.RegisterLocalAsync(phonon, folder, saved, default);
            throw new Exception("A Phonon folder without a vocabulary was accepted.");
        }
        catch (FileNotFoundException) { }
        await File.WriteAllBytesAsync(Path.Combine(folder, phonon.Files[^1].Name), bytes);
        await VoiceModels.RegisterLocalAsync(phonon, folder, saved, default);
        if (VoiceModels.ModelSource(phonon, saved) != folder) throw new Exception("Phonon did not use the selected folder.");
        Console.WriteLine("PASS local model links, exact hashes, missing companions and no copied weights");
    }

    private sealed class VoiceRangeServer(byte[] bytes) : HttpMessageHandler
    {
        internal readonly ConcurrentBag<long> Starts = [];
        internal volatile bool Fail = true, IgnoreRange;
        internal int MaximumConcurrent;
        private int _active;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var range = request.Headers.Range!.Ranges.Single();
            long start = range.From!.Value, end = range.To!.Value;
            Starts.Add(start);
            var active = Interlocked.Increment(ref _active);
            int previous;
            do { previous = MaximumConcurrent; }
            while (active > previous && Interlocked.CompareExchange(ref MaximumConcurrent, active, previous) != previous);
            try
            {
                await Task.Delay(25, cancellationToken);
                if (Fail && start != 0) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                if (IgnoreRange) return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
                var content = new ByteArrayContent(bytes, (int)start, (int)(end - start + 1));
                content.Headers.ContentRange = new ContentRangeHeaderValue(start, end, bytes.LongLength);
                return new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = content };
            }
            finally { Interlocked.Decrement(ref _active); }
        }
    }

    private static void ProbeVoiceCpu(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var pcm = ReadPcm16Wave(args[2]);
        var model = args[0] switch
        {
            "tinyasr" => VoiceModels.TinyAsr,
            _ => VoiceModels.Phonon
        };
        ProbeVoiceWorker(model, args[1], pcm, args.ElementAtOrDefault(3));
    }

    private static void ProbeVoiceWorker(VoiceModel model, string root, short[] pcm, string? executable)
    {
        var start = new ProcessStartInfo(executable ?? Environment.ProcessPath!)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.ArgumentList.Add(executable is null ? "--voice-worker-fixture" : "--voice-worker");
        start.ArgumentList.Add(model.Id);
        if (executable is null) start.ArgumentList.Add(root);
        using var worker = Process.Start(start)!;
        worker.BeginErrorReadLine();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var clock = Stopwatch.StartNew();
                var audio = pcm;
                if (executable is not null && attempt == 1)
                {
                    int divisor = ReferenceEquals(model, VoiceModels.TinyAsr) ? 2 :
                        Math.Max(1, (pcm.Max(sample => Math.Abs((int)sample)) + 127) / 128);
                    audio = pcm.Select(sample => (short)(sample / divisor)).ToArray();
                }
                var text = VoiceWorker.ExchangeAsync(worker, audio, timeout.Token).GetAwaiter().GetResult();
                if (string.IsNullOrWhiteSpace(text)) throw new Exception("No transcript returned for the spoken fixture.");
                Console.WriteLine($"{pcm.Length / 16000.0:F2} s audio in {clock.Elapsed.TotalSeconds:F2} s: {text}");
            }
        }
        finally
        {
            if (!worker.HasExited) worker.Kill();
            if (!worker.WaitForExit(5000)) throw new Exception("The native speech worker did not shut down.");
        }
    }

    private static short[] ReadPcm16Wave(string path)
    {
        using var stream = new BinaryReader(File.OpenRead(path));
        if (new string(stream.ReadChars(4)) != "RIFF") throw new InvalidDataException("Expected a RIFF wave.");
        _ = stream.ReadUInt32();
        if (new string(stream.ReadChars(4)) != "WAVE") throw new InvalidDataException("Expected a WAVE file.");
        while (stream.BaseStream.Position < stream.BaseStream.Length)
        {
            var id = new string(stream.ReadChars(4));
            int length = stream.ReadInt32();
            var end = stream.BaseStream.Position + length + (length & 1);
            if (id == "fmt ")
            {
                if (stream.ReadUInt16() != 1 || stream.ReadUInt16() != 1 || stream.ReadUInt32() != 16000)
                    throw new InvalidDataException("Expected mono 16 kHz PCM input.");
                _ = stream.ReadInt32();
                _ = stream.ReadInt16();
                if (stream.ReadInt16() != 16) throw new InvalidDataException("Expected 16-bit PCM.");
            }
            if (id == "data")
            {
                var audio = new short[length / 2];
                for (int i = 0; i < audio.Length; i++) audio[i] = stream.ReadInt16();
                return audio;
            }
            stream.BaseStream.Position = end;
        }
        throw new InvalidDataException("WAVE file has no audio.");
    }
}
