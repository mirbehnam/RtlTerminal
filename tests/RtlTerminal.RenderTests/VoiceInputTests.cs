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
            if (!AppSettings.LoadVoiceMode(registry)) throw new Exception("Voice mode must be enabled by default.");
            AppSettings.SaveVoiceMode(false, registry);
            if (AppSettings.LoadVoiceMode(registry)) throw new Exception("Disabling voice mode must persist.");
            AppSettings.SaveVoiceMode(true, registry);
            if (!AppSettings.LoadVoiceMode(registry)) throw new Exception("Enabling voice mode must persist.");
            if (AppSettings.LoadVoiceInputOpened(registry)) throw new Exception("Voice input must start unopened by default.");
            AppSettings.SaveVoiceInputOpened(true, registry);
            if (!AppSettings.LoadVoiceInputOpened(registry)) throw new Exception("The voice input opened flag must persist.");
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
            var languageCombo = (ComboBox)window.FindName("VoiceLanguageComboBox");
            if (languageCombo.Visibility != Visibility.Collapsed ||
                toolbar.Children.IndexOf(languageCombo) != toolbar.Children.IndexOf(microphone) + 1)
                throw new Exception("The language combo must sit hidden immediately left of the microphone.");
            if (!Descendants(window).OfType<MenuItem>().Any(item => Equals(item.Header, UiText.Get("Voice input"))))
                throw new Exception("Tools menu is missing the Voice input item.");
            typeof(MainWindow).GetField("_activeVoiceModel",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .SetValue(window, VoiceModels.Persian);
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
            var comboTags = languageCombo.Items.OfType<ComboBoxItem>().Select(item => item.Tag as string).ToArray();
            var comboSelected = (languageCombo.SelectedItem as ComboBoxItem)?.Tag as string;
            if (languageCombo.Style is null ||
                languageCombo.Items.OfType<ComboBoxItem>().Any(item => item.Style is null))
                throw new Exception("The toolbar language combo is not using the themed combo styles.");
            if (languageCombo.Visibility != Visibility.Visible ||
                !comboTags.SequenceEqual(["fa", "en", "auto"]) ||
                comboSelected != VoiceModels.NormalizeLanguage(VoiceModels.Persian, AppSettings.LoadVoiceLanguage()))
                throw new Exception("Recording must show the model's language combo with its current language selected.");
            var pumpLayout = () =>
            {
                window.Measure(new Size(1120, 620));
                window.Arrange(new Rect(0, 0, 1120, 620));
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                    () => { }, System.Windows.Threading.DispatcherPriority.Loaded);
            };
            void CaptureCombo(string state)
            {
                pumpLayout();
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
                    1120, 620, 96, 96,
                    System.Windows.Media.PixelFormats.Pbgra32);
                bitmap.Render(window);
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                Directory.CreateDirectory(@"artifacts\render-checks");
                using var stream = File.Create($@"artifacts\render-checks\voice-combo-{theme}-{state}.png");
                encoder.Save(stream);
            }
            pumpLayout();
            CaptureCombo("closed");
            if (languageCombo.ActualWidth > 180)
                throw new Exception($"The language combo stretched to {languageCombo.ActualWidth:0} px while closed.");
            languageCombo.IsDropDownOpen = true;
            CaptureCombo("open");
            if (languageCombo.ActualWidth > 180)
                throw new Exception($"The language combo stretched to {languageCombo.ActualWidth:0} px with its dropdown open.");
            var englishItem = languageCombo.Items.OfType<ComboBoxItem>().First(i => (string?)i.Tag == "en");
            languageCombo.SelectedItem = englishItem;
            languageCombo.IsDropDownOpen = false;
            CaptureCombo("selected");
            if (languageCombo.ActualWidth > 180)
                throw new Exception($"The language combo stretched to {languageCombo.ActualWidth:0} px after selection.");
            var expectedForeground = ((System.Windows.Media.SolidColorBrush)window.FindResource("ChromeForegroundBrush")).Color;
            var selectionLabel = Descendants((DependencyObject)englishItem.Content).OfType<TextBlock>().FirstOrDefault();
            if (selectionLabel is null ||
                selectionLabel.Foreground is not System.Windows.Media.SolidColorBrush selectedForeground ||
                selectedForeground.Color != expectedForeground)
                throw new Exception("The selected language text is not readable against the combo background.");
            var isLanguageFocus = typeof(MainWindow).GetMethod("IsVoiceLanguageFocus",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            if (!(bool)isLanguageFocus.Invoke(window, [languageCombo])! ||
                !(bool)isLanguageFocus.Invoke(window, [new ComboBoxItem()])! ||
                (bool)isLanguageFocus.Invoke(window, [microphone])!)
                throw new Exception("Focusing the language combo must not count as losing the dictation target.");
            var isFocusLoss = typeof(MainWindow).GetMethod("IsDictationTargetFocusLoss",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            if ((bool)isFocusLoss.Invoke(window, [null, microphone])! ||
                (bool)isFocusLoss.Invoke(window, [languageCombo, microphone])! ||
                (bool)isFocusLoss.Invoke(window, [quick, microphone])!)
                throw new Exception("Same-window non-input focus must not stop dictation.");
            if (!(bool)isFocusLoss.Invoke(window, [new TextBox(), microphone])! ||
                !(bool)isFocusLoss.Invoke(window, [new TerminalView(), microphone])!)
                throw new Exception("Moving focus to another editor or pane must stop dictation.");
            processing.Invoke(window, [true]);
            if (glyph.Stroke != window.FindResource("VoiceRecordingBrush") || ring.Visibility != Visibility.Visible ||
                microphone.ToolTip is not string busyTip || !busyTip.Contains(UiText.Get("Recording and transcribing")))
                throw new Exception("Simultaneous recording and processing must show both indicators.");
            indicator.Invoke(window, [false]);
            if (languageCombo.Visibility != Visibility.Collapsed)
                throw new Exception("Ending capture must hide the language combo.");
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
            bool selectable = dialog.Selected is { TinyAsr: true } selected &&
                selected.LanguageCodes.Length > 1;
            var expectedTags = selectable ? dialog.Selected!.LanguageCodes.Concat(["auto"]).ToArray() : [];
            var tags = languageBox.Items.OfType<ComboBoxItem>().Select(item => item.Tag as string).ToArray();
            if (languageBox.Parent is not FrameworkElement languagePanel ||
                (languagePanel.Visibility == Visibility.Visible) != selectable || !tags.SequenceEqual(expectedTags))
                throw new Exception("The language selector must match the selected model and offer its languages.");
            dialog.UpdateVoiceActivity(recording: false, processing: true);
            var dialogActivity = Descendants(root).OfType<VoiceActivityIcon>().Single();
            if (((FrameworkElement)dialogActivity.FindName("ProcessingRing")).Visibility != Visibility.Visible)
                throw new Exception("The dialog must show processing even if the toolbar is hidden.");
            dialog.UpdateVoiceActivity(recording: false, processing: false);
            var message = Descendants(root).OfType<TextBlock>().Single(block => block.Name == "VoiceLanguageNoResults");
            Border Card(string name) => Descendants(root).OfType<Border>()
                .Single(border => AutomationProperties.GetName(border) == name);
            var persian = Card(VoiceModels.Persian.Name);
            var arabic = Card(VoiceModels.Arabic.Name);
            var german = Card(VoiceModels.FrenchGerman.Name);
            search.Text = "فارسی";
            if (persian.Visibility != Visibility.Visible || arabic.Visibility != Visibility.Collapsed ||
                german.Visibility != Visibility.Collapsed ||
                !Descendants(persian).OfType<Image>().Any(image => image.ToolTip is string names && names.Contains("فارسی")))
                throw new Exception("Persian search must show the Persian model with its flag.");
            search.Text = "عربی";
            if (arabic.Visibility != Visibility.Visible || persian.Visibility != Visibility.Collapsed ||
                german.Visibility != Visibility.Collapsed)
                throw new Exception("Arabic search must show the Arabic model only.");
            search.Text = "آلمانی";
            if (german.Visibility != Visibility.Visible ||
                persian.Visibility != Visibility.Collapsed || arabic.Visibility != Visibility.Collapsed)
                throw new Exception("A Persian query for German must show the German model.");
            search.Text = "English";
            root.UpdateLayout();
            if (search.GetRectFromCharacterIndex(0).X < 24 ||
                !Descendants(root).OfType<TextBlock>().Any(block => block.Text == MainWindow.VoiceTypingShortcut))
                throw new Exception("Search text must clear its icon and show the voice typing shortcut nearby.");
            search.Text = "xx";
            if (message.Visibility != Visibility.Visible || persian.Visibility != Visibility.Collapsed ||
                arabic.Visibility != Visibility.Collapsed || german.Visibility != Visibility.Collapsed)
                throw new Exception("An unsupported language code must show the no-results state.");
            search.Clear();
            if (message.Visibility != Visibility.Collapsed || persian.Visibility != Visibility.Visible ||
                arabic.Visibility != Visibility.Visible || german.Visibility != Visibility.Visible)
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
        text.IsReadOnly = false;
        text.Select(11, 0);
        if (!MainWindow.ReplaceVoiceText(text, 5, "there") || text.Text != "hello there" || text.CaretIndex != 11)
            throw new Exception("Streaming voice text did not replace the open sentence tail.");
        if (!MainWindow.ReplaceVoiceText(text, 0, "!") || text.Text != "hello there!")
            throw new Exception("Streaming voice text did not append at the caret.");
        // Streaming inserts into the Quick Input editor must not drop keyboard
        // focus, and only a move to another dictation target may end a session:
        // focus on buttons/combo of the same window (or nowhere transiently)
        // keeps recording alive.
        var churnDraft = new QuickInputDraft();
        using var churnImages = new QuickInputImages();
        var churnWindow = new QuickInputWindow(churnDraft, _ => Task.FromResult(new TerminalInputResult(false, false, "x")), churnImages, () => new HashSet<string>());
        var lostCount = 0;
        churnDraft.Editor.LostKeyboardFocus += (_, _) => lostCount++;
        churnWindow.Show();
        churnDraft.Editor.Focus();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
        churnDraft.InsertText("draft ");
        churnDraft.Editor.CaretPosition = churnDraft.Editor.Document.ContentEnd;
        var streamingSteps = new[] { (0, "hello"), (0, " wor"), (3, "world"), (0, "!") };
        foreach (var (erase, write) in streamingSteps)
        {
            if (!MainWindow.ReplaceVoiceText(churnDraft.Editor, erase, write))
                throw new Exception("Streaming insert into the Quick Input editor failed.");
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
            if (!churnDraft.Editor.IsKeyboardFocused || lostCount != 0)
                throw new Exception("Streaming inserts dropped editor focus during dictation.");
        }
        if (churnDraft.Text(a => a.Path) != "draft hello world!")
            throw new Exception("Streaming inserts into the Quick Input editor produced wrong text: " + churnDraft.Text(a => a.Path));
        churnWindow.Close();
        var levelIcon = new VoiceActivityIcon();
        levelIcon.SetActivity(true, false);
        levelIcon.SetLevel(0.5);
        var tallestBar = Enumerable.Range(0, 5)
            .Select(i => levelIcon.FindName("LevelBar" + i) is System.Windows.Shapes.Rectangle bar
                ? ((System.Windows.Media.ScaleTransform)bar.RenderTransform!).ScaleY : 0)
            .Max();
        if (levelIcon.FindName("LevelBars") is not FrameworkElement levelBars || levelBars.Visibility != Visibility.Visible ||
            tallestBar <= 0.32)
            throw new Exception("The microphone visualizer cluster did not grow with the input level.");
        levelIcon.SetLevel(0);
        if (levelBars.Visibility != Visibility.Collapsed)
            throw new Exception("The microphone visualizer cluster stayed visible at silence.");
        levelIcon.SetActivity(false, false);
        Console.WriteLine("PASS adjacent microphone, voice dialog preview, and light/dark resources");
    }

    private static void ProbeVoiceInstall(string[] args)
    {
        var model = ResolveModel(args[0]);
        static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
        var local = Optional(args.ElementAtOrDefault(3));
        VoiceModels.InstallAsync(model, _ => { }, default, args[1],
            localSource: local, runtimePackages: Optional(args.ElementAtOrDefault(4)),
            bundledRuntime: Optional(args.ElementAtOrDefault(5)),
            bundledTinyLidRuntime: Optional(args.ElementAtOrDefault(6))).GetAwaiter().GetResult();
        if (!VoiceModels.Installed(model, args[1])) throw new Exception("The CPU package was not activated.");
        if (model.TinyAsr && !File.Exists(Path.Combine(args[1], "tinylid.dll")))
            throw new Exception("The optional TinyLID engine was not staged.");
        if (local is not null &&
            (VoiceModels.ModelSource(model, args[1]) != Path.GetFullPath(local) ||
                model.Files.Any(asset => File.Exists(Path.Combine(args[1], asset.Name)))))
            throw new Exception("The import failed to use local model files in place.");
        Console.WriteLine("PASS published hashes, private runtime extraction and ready marker for " + model.Name);
        ProbeVoiceCpu(args[..3]);
    }
    private static void CheckTinyAsrModel()
    {
        var registry = @"Software\RtlTerminal.Tests\VoiceDefaults-" + Guid.NewGuid().ToString("N");
        try
        {
            if (AppSettings.LoadVoiceLanguage(registry) != "fa" || AppSettings.LoadVoiceEngine(registry) != "streaming" ||
                AppSettings.LoadVoiceTerminalReplace(registry))
                throw new Exception("Voice must default to Persian, the streaming engine and no terminal replacements.");
            AppSettings.SaveVoiceLanguage("en", registry);
            AppSettings.SaveVoiceEngine("segmented", registry);
            AppSettings.SaveVoiceTerminalReplace(true, registry);
            if (AppSettings.LoadVoiceLanguage(registry) != "en" || AppSettings.LoadVoiceEngine(registry) != "segmented" ||
                !AppSettings.LoadVoiceTerminalReplace(registry))
                throw new Exception("Voice language, engine or terminal replacement setting was not persisted.");
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(registry, false); }

        var persian = VoiceModels.Persian;
        if (persian.Id != "tinyasr-en-fa" || persian.Name != "Persian, English" || !persian.TinyAsr ||
            persian.Files.Length != 2 || persian.Files[0].Name != "en-fa.tzf.gz" ||
            persian.Files[1].Name != "silero_vad.onnx.gz" || persian.Runtime.Name != "tinyasr.dll" ||
            !persian.Libraries.SequenceEqual(["tinyasr.dll"]) ||
            !persian.LanguageCodes.SequenceEqual(["fa", "en"]) ||
            !persian.RecognitionCodes.SequenceEqual(["en", "fa"]) ||
            persian.Files.Any(file => file.Size <= 0 || file.Sha256.Length != 64) ||
            persian.Runtime.Size <= 0 || persian.Runtime.Sha256.Length != 64)
            throw new Exception("TinyASR Persian model metadata is incomplete.");
        var tinyModels = VoiceModels.All.Where(model => model.TinyAsr).ToArray();
        if (tinyModels.Length != 38 || VoiceModels.All.Length != 38 ||
            VoiceModels.All.Any(model => model.Id == "phonon-2.5" || model.Name.Contains("TinyASR")) ||
            !ReferenceEquals(VoiceModels.All[0], VoiceModels.Persian) ||
            !ReferenceEquals(VoiceModels.All[1], VoiceModels.PersianOnly) ||
            !ReferenceEquals(VoiceModels.All[2], VoiceModels.Arabic) ||
            !ReferenceEquals(VoiceModels.All[3], VoiceModels.EnglishRussianUkrainian) ||
            tinyModels.Any(model => model.Files.Length != 2 || model.Files[0].Sha256.Length != 64 ||
                model.Files[1].Name != "silero_vad.onnx.gz" || model.RecognitionCodes.Length == 0 ||
                model.LanguageCodes.Length == 0 || model.LanguageCodes.Any(code => VoiceLanguages.Get(code).Name == code)))
            throw new Exception("The TinyASR catalog is incomplete.");
        var kurdish = tinyModels.Single(model => model.Id == "tinyasr-ku");
        if (!VoiceModels.PersianOnly.RecognitionCodes.SequenceEqual(["fa"]) ||
            VoiceModels.PersianOnly.Files[0].Size != 35815690 ||
            VoiceModels.TinyLidModelFile.Size != 3877996 ||
            VoiceModels.RecognitionCodes(kurdish, "ku-Sorani") != "ku-Sorani" ||
            VoiceModels.IsRightToLeft(kurdish, "ku-Kurmanji") ||
            !VoiceModels.IsRightToLeft(kurdish, "ku-Sorani") ||
            tinyModels.Select(model => model.Id).Distinct().Count() != tinyModels.Length)
            throw new Exception("Published model pins or Kurdish script selection are incorrect.");
        if (!VoiceLanguages.Countries(VoiceModels.Persian).SequenceEqual(["ir", "gb"]) ||
            !VoiceLanguages.Countries(VoiceModels.Arabic).SequenceEqual(["sa"]) ||
            VoiceLanguages.Countries(VoiceModels.SouthSlavic).Length != 6 ||
            VoiceLanguages.Countries(VoiceModels.Germanic).Length != 6 ||
            !VoiceLanguages.Countries(VoiceModels.HindiMarathiUrdu).SequenceEqual(["in", "pk"]))
            throw new Exception("The model flags do not match their languages.");
        if (!VoiceModels.MatchesLanguage(VoiceModels.Persian, "فارسی") ||
            !VoiceModels.MatchesLanguage(VoiceModels.Arabic, "عربی") ||
            !VoiceModels.MatchesLanguage(VoiceModels.Arabic, "Arabic") ||
            !VoiceModels.MatchesLanguage(VoiceModels.FrenchGerman, "آلمانی") ||
            VoiceModels.MatchesLanguage(VoiceModels.Persian, "آلمانی") ||
            VoiceModels.MatchesLanguage(VoiceModels.Persian, "xx"))
            throw new Exception("TinyASR language matching is invalid.");
        if (VoiceModels.NormalizeLanguage(VoiceModels.Persian, null) != "fa" ||
            VoiceModels.NormalizeLanguage(VoiceModels.Persian, "en") != "en" ||
            VoiceModels.NormalizeLanguage(VoiceModels.Persian, "auto") != "auto" ||
            VoiceModels.NormalizeLanguage(VoiceModels.Persian, "ar") != "fa" ||
            VoiceModels.NormalizeLanguage(VoiceModels.Arabic, "fa") != "ar" ||
            VoiceModels.NormalizeLanguage(VoiceModels.Arabic, "auto") != "auto" ||
            VoiceModels.NormalizeLanguage(VoiceModels.EnglishRussianUkrainian, null) != "en" ||
            VoiceModels.RecognitionCodes(VoiceModels.Persian, "fa") != "fa" ||
            VoiceModels.RecognitionCodes(VoiceModels.Persian, "auto") != "en,fa" ||
            !VoiceModels.RecognitionCodes(VoiceModels.Arabic, "ar").Contains("ar-EG") ||
            VoiceModels.RecognitionCodes(VoiceModels.HindiMarathiUrdu, "hi") != "hi,hi-Deva" ||
            VoiceModels.RecognitionCodes(VoiceModels.SouthSlavic, "sr") != "sr,sr_latn")
            throw new Exception("TinyASR language selection is invalid.");
        if (!VoiceModels.IsRightToLeft(VoiceModels.Persian) || !VoiceModels.IsRightToLeft(VoiceModels.Persian, "fa") ||
            VoiceModels.IsRightToLeft(VoiceModels.Persian, "en") || !VoiceModels.IsRightToLeft(VoiceModels.Arabic) ||
            !VoiceModels.IsRightToLeft(VoiceModels.HindiMarathiUrdu, "ur") ||
            VoiceModels.IsRightToLeft(VoiceModels.HindiMarathiUrdu, "hi") ||
            VoiceModels.IsRightToLeft(VoiceModels.EnglishRussianUkrainian, "en"))
            throw new Exception("TinyASR text direction is invalid.");

        var merger = new VoiceTranscript();
        if (merger.Append("one two three four") != "one two three four" ||
            merger.Append("two three four five") != " five" ||
            merger.Append("this is a test") != " this is a test" ||
            merger.Append("this is a test") != "")
            throw new Exception("The transcript merger did not drop a repeated suffix/overlap.");
        var persianMerger = new VoiceTranscript();
        if (persianMerger.Append("سلام دنیا") != "سلام دنیا" || persianMerger.Append("دنیا خوب است") != " خوب است")
            throw new Exception("The transcript merger did not drop a repeated Persian boundary word.");
        var single = new VoiceTranscript();
        if (single.Append("hello") != "hello" || single.Append("hello") != "" ||
            single.Append("Done.") != " Done." || single.Append("Again") != " Again")
            throw new Exception("The transcript merger mishandled a single echoed word or sentence boundary.");
        var synced = new VoiceTranscript();
        synced.Sync("hello world");
        if (synced.Append("world again") != " again")
            throw new Exception("The transcript merger did not de-duplicate against synced streaming text.");
        if (VoiceStreamText.Update("", "hello") != (0, "hello") ||
            VoiceStreamText.Update("hello world", "hello there") != (5, "there") ||
            VoiceStreamText.Update("abc", "abc") != (0, "") ||
            VoiceStreamText.Update("abc", "ab") != (1, "") ||
            VoiceStreamText.Update("سلام دنیا", "سلام خوبی") != (4, "خوبی"))
            throw new Exception("Streaming text replacement did not erase only the changed tail.");
        if (VoiceStreamText.Preview("one two three", "one two") != "three" ||
            VoiceStreamText.PreviewPending("one two three", "one two three four five", "one two three") != "four five" ||
            VoiceStreamText.PreviewPending("a b", "a b c d e f g h i j k l m", "a b") != "d e f g h i j k l m")
            throw new Exception("The voice preview did not show the pending last ten words.");
        var held = VoiceStreamText.Next("hello", "hello world now", "hello world", "", VoiceReplaceMode.CommittedOnly, 0, 1000, false, out var heldTyped);
        var confirmed = VoiceStreamText.Next(heldTyped, "hello world now", "hello world", "hello world", VoiceReplaceMode.CommittedOnly, 0, 2000, false, out var confirmedTyped);
        var finished = VoiceStreamText.Next(confirmedTyped, "hello world now", "hello world now", "hello world", VoiceReplaceMode.CommittedOnly, 0, 3000, true, out var finishedTyped);
        if (held != (0, "") || heldTyped != "hello" || confirmed != (0, " world") || confirmedTyped != "hello world" ||
            finished != (0, " now") || finishedTyped != "hello world now")
            throw new Exception("Committed-only streaming did not wait for a confirmed pause before typing.");
        var safeSmall = VoiceStreamText.Next("hello bad", "hello good", "hello", "hello", VoiceReplaceMode.Safe, 0, 1000, false, out var safeTyped);
        var safeHeld = VoiceStreamText.Next("one two three four five", "one six seven eight nine", "one", "one", VoiceReplaceMode.Safe, 0, 1000, false, out var safeHeldTyped);
        var safePeriod = VoiceStreamText.Next("hello world.", "hello mars.", "hello", "hello", VoiceReplaceMode.Safe, 0, 1000, false, out var safePeriodTyped);
        var safeThrottled = VoiceStreamText.Next("hello bad", "hello good", "hello", "hello", VoiceReplaceMode.Safe, 1000, 1100, false, out var throttledTyped);
        if (safeSmall != (3, "good") || safeTyped != "hello good" ||
            safeHeld != (0, "") || safeHeldTyped != "one two three four five" ||
            safePeriod != (0, "") || safePeriodTyped != "hello world." ||
            safeThrottled != (0, "") || throttledTyped != "hello bad")
            throw new Exception("Safe streaming replacements were not bounded and throttled.");

        var silence = TinyLidRecognizer.SpeechOnly(new short[16000]);
        var tone = new short[32000];
        for (var i = 8000; i < 24000; i++) tone[i] = (short)(12000 * Math.Sin(i * 0.05));
        var speech = TinyLidRecognizer.SpeechOnly(tone);
        if (silence.Length != 0 || speech.Length < 16000 ||
            TinyLidRecognizer.MinConfidence(500) != 2 || TinyLidRecognizer.MinConfidence(1500) != 0.85f ||
            TinyLidRecognizer.MinConfidence(3000) != 0.75f || TinyLidRecognizer.MinConfidence(7000) != 0.6f ||
            TinyLidRecognizer.MinConfidence(20000) != 0.5f ||
            TinyLidRecognizer.Verdict(["fa", "en", "other"], [0.9f, 0.05f, 0.05f], 0.85f)?.Sure != true ||
            TinyLidRecognizer.Verdict(["fa", "en", "other"], [0.4f, 0.3f, 0.3f], 0.85f)?.Sure != false ||
            TinyLidRecognizer.Verdict(["fa", "en", "other"], [0.1f, 0.1f, 0.8f], 0.5f)?.Sure != false)
            throw new Exception("TinyLID speech trimming or verdict thresholds are invalid.");
        try
        {
            AppSettings.SaveTinyLidLanguage("fa", registry);
            if (AppSettings.LoadTinyLidLanguage(registry) != "fa")
                throw new Exception("The last sure TinyLID language was not persisted.");
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(registry, false); }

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
        Console.WriteLine("PASS TinyASR catalog, flags, language modes, transcript merging, word joining and bounded model decompression");
    }

    private static async Task CheckVoiceInput()
    {
        CheckTinyAsrModel();
        using (var worker = new VoiceWorker())
        {
            try
            {
                await worker.TranscribeAsync(VoiceModels.Persian, [1], new CancellationToken(canceled: true));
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
            Console.WriteLine("PASS voice download resume, parallel ranges, SHA-256, non-range fallback and speech segmentation");
        }
        finally { root.Delete(recursive: true); }
    }

    private static async Task CheckLocalVoiceSources(string root)
    {
        byte[] bytes = [1, 2, 3];
        string hash = Convert.ToHexString(SHA256.HashData(bytes));
        var bin = VoiceModels.Persian.Files[0] with { Size = bytes.Length, Sha256 = hash };
        var single = VoiceModels.Persian with { Files = [bin] };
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
        var multi = VoiceModels.Arabic with
        {
            Files = VoiceModels.Arabic.Files.Select(file => file with { Size = bytes.Length, Sha256 = hash }).ToArray()
        };
        var folder = Directory.CreateDirectory(Path.Combine(root, "arabic files")).FullName;
        foreach (var file in multi.Files.SkipLast(1)) await File.WriteAllBytesAsync(Path.Combine(folder, file.Name), bytes);
        try
        {
            await VoiceModels.RegisterLocalAsync(multi, folder, saved, default);
            throw new Exception("A model folder without its VAD file was accepted.");
        }
        catch (FileNotFoundException) { }
        await File.WriteAllBytesAsync(Path.Combine(folder, multi.Files[^1].Name), bytes);
        await VoiceModels.RegisterLocalAsync(multi, folder, saved, default);
        if (VoiceModels.ModelSource(multi, saved) != folder) throw new Exception("The multi-file model did not use the selected folder.");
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

    private static async Task ProbeVoiceStream(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var model = ResolveModel(args[0]);
        var pcm = ReadPcm16Wave(args[2]);
        using var session = await StreamingVoiceSession.StartAsync(model, args.ElementAtOrDefault(3) ?? "auto", args[1]);
        VoiceStreamSnapshot last = new("", "", null);
        for (int offset = 0; offset < pcm.Length; offset += 1600)
            last = await session.PushAsync(pcm[offset..Math.Min(offset + 1600, pcm.Length)]);
        var final = await session.FinishAsync();
        Console.WriteLine($"STREAM partial before finish: {last.Text}");
        Console.WriteLine($"STREAM final: {final.Text} (committed {final.Committed.Length} chars, language {final.Language})");
        if (string.IsNullOrWhiteSpace(final.Text)) throw new Exception("Live dictation returned no text.");
        Console.WriteLine("PASS live streaming dictation through the TinyASR session API");
    }

    private static void ProbeVoiceCpu(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var pcm = ReadPcm16Wave(args[2]);
        var model = ResolveModel(args[0]);
        ProbeVoiceWorker(model, args[1], pcm, args.ElementAtOrDefault(3));
    }

    private static VoiceModel ResolveModel(string name) =>
        VoiceModels.All.FirstOrDefault(model => model.Id == name) ?? name switch
        {
            "tinyasr" or "persian" => VoiceModels.Persian,
            "arabic" => VoiceModels.Arabic,
            _ => VoiceModels.Persian
        };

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
                    int divisor = model.TinyAsr ? 2 :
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
