using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace RtlTerminal;

internal sealed class VoiceInputWindow : Window
{
    private readonly Dictionary<VoiceModel, Button> _models = [];
    private readonly Dictionary<VoiceModel, TextBlock> _modelDetails = [];
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, MinHeight = 20 };
    private readonly ProgressBar _progress = new() { Height = 4, Maximum = 1, Visibility = Visibility.Collapsed };
    private readonly ProgressBar _inputLevel = new() { Height = 4, Maximum = 1, Visibility = Visibility.Collapsed };
    private readonly TextBox _transcript = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxLength = 200000,
        MinHeight = 110, Padding = new Thickness(10), FontSize = 16, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly Button _record = Action("Start recording"), _cancel = Action("Pause download"),
        _use = Action("Open in Quick Input"), _advanced = Action("Advanced settings");
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly Stopwatch _elapsed = new();
    private readonly Func<VoiceModel, string?, short[], Task<string>> _recognize;
    private readonly Action<bool>? _recordingChanged;
    private readonly VoiceActivityIcon _voiceActivity = new() { Width = 28, Height = 28, Margin = new Thickness(0, 0, 7, 0) };
    private readonly VoiceTranscript _merger = new();
    private readonly ComboBox _languageBox = new();
    private FrameworkElement? _languagePanel;
    private string _languageMode;
    private VoiceModel? _selected;
    private VoiceRecording? _recording;
    private readonly Queue<short[]> _pendingSpeech = new();
    private bool _recognizedSpeech;
    private string? _recordingIssue;
    private CancellationTokenSource? _download;
    private bool _transcribing;
    private bool _closeAfterDownload;
    private string? _runtimePackages;

    internal string? Result { get; private set; }

    internal VoiceInputWindow(Func<VoiceModel, string?, short[], Task<string>> recognize, VoiceModel? previous, Action<bool>? recordingChanged = null)
    {
        _recognize = recognize;
        _recordingChanged = recordingChanged;
        _languageMode = AppSettings.LoadVoiceLanguage();
        Title = UiText.Get("Voice input"); Width = 560; MinWidth = 460; MinHeight = 540; Height = 585;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        UseLayoutRounding = true;
        FontSize = 13;
        ApplyStyles(this);
        SetResourceReference(BackgroundProperty, "MenuBackgroundBrush");
        SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        WindowCaptionTheme.Attach(this);
        SourceInitialized += (_, _) => { if (Owner != null) WindowWorkArea.PlaceDialog(this, Owner); };

        var root = new DockPanel { Margin = new Thickness(20, 16, 20, 16), LastChildFill = true };
        Content = root;
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        _advanced.Margin = new Thickness(12, 0, 0, 0);
        _advanced.Click += async (_, _) => await OpenAdvancedAsync();
        DockPanel.SetDock(_advanced, Dock.Right);
        header.Children.Add(_advanced);

        _languageBox.MinWidth = 112;
        _languageBox.Height = 28;
        _languageBox.VerticalAlignment = VerticalAlignment.Center;
        _languageBox.Items.Add(UiText.Get("Persian"));
        _languageBox.Items.Add(UiText.Get("English"));
        _languageBox.Items.Add(UiText.Get("Automatic"));
        _languageBox.SelectedIndex = _languageMode switch { "en" => 1, "auto" => 2, _ => 0 };
        _languageBox.ToolTip = UiText.Get("Recognition language");
        AutomationProperties.SetName(_languageBox, UiText.Get("Recognition language"));
        _languageBox.SelectionChanged += (_, _) => LanguageChanged();
        var languagePanel = new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed
        };
        var languageLabel = new TextBlock
        {
            Text = UiText.Get("Language"), Margin = new Thickness(0, 0, 5, 0),
            VerticalAlignment = VerticalAlignment.Center, FontSize = 12
        };
        languageLabel.SetResourceReference(TextBlock.ForegroundProperty, "MutedForegroundBrush");
        languagePanel.Children.Add(languageLabel);
        languagePanel.Children.Add(_languageBox);
        _languagePanel = languagePanel;
        DockPanel.SetDock(languagePanel, Dock.Right);
        header.Children.Add(languagePanel);

        DockPanel.SetDock(_voiceActivity, Dock.Left);
        header.Children.Add(_voiceActivity);
        header.Children.Add(new TextBlock { Text = UiText.Get("Speech models"), FontSize = 18,
            FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);

        var searchRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var keycap = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1),
            Margin = new Thickness(10, 0, 0, 0), Padding = new Thickness(9, 0, 9, 0),
            ToolTip = UiText.Get("Voice typing shortcut") };
        keycap.SetResourceReference(Border.BackgroundProperty, "DirectoryBadgeBrush");
        keycap.SetResourceReference(Border.BorderBrushProperty, "ToolbarBorderBrush");
        keycap.Child = new TextBlock { Text = MainWindow.VoiceTypingShortcut, FontSize = 12,
            FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(keycap, UiText.Get("Voice typing shortcut") + " " + MainWindow.VoiceTypingShortcut);
        DockPanel.SetDock(keycap, Dock.Right);
        searchRow.Children.Add(keycap);

        var searchHost = new Grid();
        var search = new TextBox { Name = "VoiceLanguageSearch", Height = 34, Padding = new Thickness(31, 5, 32, 5),
            VerticalContentAlignment = VerticalAlignment.Center };
        search.SetResourceReference(BackgroundProperty, "TerminalBackgroundBrush");
        search.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        AutomationProperties.SetName(search, UiText.Get("Search by language"));
        searchHost.Children.Add(search);
        var searchIcon = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M10,6 A4,4 0 1 1 2,6 A4,4 0 1 1 10,6 M9,9 L13,13"), StrokeThickness = 1.4,
            Width = 14, Height = 14, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false
        };
        searchIcon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "MutedForegroundBrush");
        searchHost.Children.Add(searchIcon);
        var hint = new TextBlock { Text = UiText.Get("Search by language"), Margin = new Thickness(32, 0, 32, 0),
            VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        hint.SetResourceReference(ForegroundProperty, "MutedForegroundBrush");
        searchHost.Children.Add(hint);
        var clearSearch = Action("Clear language search");
        AutomationProperties.SetName(clearSearch, UiText.Get("Clear language search"));
        clearSearch.ToolTip = UiText.Get("Clear language search");
        clearSearch.Content = "×";
        clearSearch.MinHeight = 24;
        clearSearch.Width = 24;
        clearSearch.Padding = new Thickness(0);
        clearSearch.Margin = new Thickness(0, 0, 5, 0);
        clearSearch.HorizontalAlignment = HorizontalAlignment.Right;
        clearSearch.VerticalAlignment = VerticalAlignment.Center;
        clearSearch.Visibility = Visibility.Collapsed;
        clearSearch.Click += (_, _) => { search.Clear(); search.Focus(); };
        searchHost.Children.Add(clearSearch);
        searchRow.Children.Add(searchHost);
        DockPanel.SetDock(searchRow, Dock.Top);
        root.Children.Add(searchRow);

        var list = new StackPanel { Margin = new Thickness(0, 0, 0, 9) };
        var modelCards = new Dictionary<VoiceModel, Border>();
        foreach (var model in VoiceModels.All)
        {
            var card = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(11, 8, 8, 8) };
            card.SetResourceReference(Border.BorderBrushProperty, "ToolbarBorderBrush");
            card.SetResourceReference(Border.BackgroundProperty, "ToolbarBrush");
            AutomationProperties.SetName(card, model.Name);
            modelCards.Add(model, card);
            var row = new DockPanel();
            var button = Action("Download");
            button.MinWidth = 102;
            button.Margin = new Thickness(8, 0, 0, 0);
            button.Click += async (_, _) => await SelectModelAsync(model);
            _models.Add(model, button);
            DockPanel.SetDock(button, Dock.Right);
            row.Children.Add(button);
            var labels = new StackPanel();
            labels.Children.Add(new TextBlock { Text = model.Name, FontWeight = FontWeights.SemiBold });
            var details = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap };
            details.SetResourceReference(TextBlock.ForegroundProperty, "MutedForegroundBrush");
            labels.Children.Add(details);
            _modelDetails.Add(model, details);
            row.Children.Add(labels);
            card.Child = row;
            list.Children.Add(card);
        }
        var noModels = new TextBlock { Name = "VoiceLanguageNoResults",
            Text = UiText.Get("No matching models. Try Persian or English."), Visibility = Visibility.Collapsed,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 5) };
        noModels.SetResourceReference(ForegroundProperty, "MutedForegroundBrush");
        AutomationProperties.SetLiveSetting(noModels, AutomationLiveSetting.Polite);
        list.Children.Add(noModels);
        search.TextChanged += (_, _) =>
        {
            var active = search.Text.Length > 0;
            hint.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
            clearSearch.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            bool matched = false;
            foreach (var (model, card) in modelCards)
            {
                var visible = VoiceModels.MatchesLanguage(model, search.Text);
                card.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                matched |= visible;
            }
            noModels.Visibility = matched ? Visibility.Collapsed : Visibility.Visible;
        };
        search.PreviewKeyDown += (_, args) =>
        {
            if (args.Key != Key.Escape || search.Text.Length == 0) return;
            search.Clear();
            args.Handled = true;
        };
        DockPanel.SetDock(list, Dock.Top);
        root.Children.Add(list);

        var footer = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        _progress.SetResourceReference(ForegroundProperty, "AccentBrush");
        _progress.SetResourceReference(BackgroundProperty, "DirectoryBadgeBrush");
        _progress.BorderThickness = new Thickness(0);
        _progress.Margin = new Thickness(0, 0, 0, 5);
        footer.Children.Add(_progress);
        _inputLevel.SetResourceReference(ForegroundProperty, "AccentBrush");
        _inputLevel.SetResourceReference(BackgroundProperty, "DirectoryBadgeBrush");
        _inputLevel.BorderThickness = new Thickness(0);
        _inputLevel.Margin = new Thickness(0, 0, 0, 5);
        AutomationProperties.SetName(_inputLevel, UiText.Get("Microphone level"));
        footer.Children.Add(_inputLevel);
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        footer.Children.Add(_status);
        var commands = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        _record.Click += (_, _) => ToggleRecord();
        AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(HandleVoiceShortcut), handledEventsToo: true);
        _cancel.Click += (_, _) => _download?.Cancel();
        _use.Click += (_, _) =>
        {
            var text = _transcript.Text.Trim();
            if (System.Text.Encoding.UTF8.GetByteCount(text) > QuickInputText.MaximumBytes - 2)
            {
                SetStatus(UiText.Get("The transcript is too long for Quick Input."));
                return;
            }
            Result = text;
            DialogResult = true;
        };
        _use.SetResourceReference(BackgroundProperty, "AccentBrush");
        _use.Foreground = AppTheme.IsLight ? Brushes.White : Brushes.Black;
        commands.Children.Add(_record);
        commands.Children.Add(_cancel);
        var close = Action("Close");
        close.IsCancel = true;
        commands.Children.Add(close);
        commands.Children.Add(_use);
        footer.Children.Add(commands);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        var transcriptLabel = new Label { Content = UiText.Get("Transcript"), Target = _transcript,
            Padding = new Thickness(0, 2, 0, 6), FontWeight = FontWeights.SemiBold };
        transcriptLabel.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        DockPanel.SetDock(transcriptLabel, Dock.Top);
        root.Children.Add(transcriptLabel);
        _transcript.SetResourceReference(BackgroundProperty, "TerminalBackgroundBrush");
        _transcript.SetResourceReference(ForegroundProperty, "TerminalForegroundBrush");
        _transcript.SetResourceReference(BorderBrushProperty, "ToolbarBorderBrush");
        AutomationProperties.SetName(_transcript, UiText.Get("Transcript"));
        _transcript.TextChanged += (_, _) => UpdateTranscriptAction();
        root.Children.Add(_transcript);

        _timer.Tick += (_, _) =>
        {
            if (_recording is not { } current) return;
            bool finished;
            try { finished = current.Poll(); }
            catch (Exception ex)
            {
                _timer.Stop();
                current.Dispose();
                _recording = null;
                _recordingChanged?.Invoke(false);
                _recordingIssue = ex.Message;
                RefreshRecordingStatus();
                UpdateActions();
                return;
            }
            _inputLevel.Value = Math.Sqrt(current.InputLevel);
            if (finished) ToggleRecord();
            else
            {
                QueueSpeech(current.TakeSegments());
                RefreshRecordingStatus();
            }
        };
        Closing += (_, args) =>
        {
            if (_transcribing) args.Cancel = true;
            if (_download is not null)
            {
                _closeAfterDownload = true;
                _download.Cancel();
                args.Cancel = true;
            }
        };
        Closed += (_, _) => { _timer.Stop(); _recording?.Dispose(); _recordingChanged?.Invoke(false); };
        var savedModel = AppSettings.LoadVoiceModel();
        previous ??= VoiceModels.All.FirstOrDefault(model => model.Id == savedModel);
        _selected = previous is not null && VoiceModels.Installed(previous) ? previous : VoiceModels.All.FirstOrDefault(VoiceModels.Installed);
        SetStatus(!VoiceNative.IsSupported ? UiText.Get("Voice input requires the x64 version of RTL Terminal.") :
            _selected is null ? UiText.Get("Download a model or choose a local file in Advanced settings.") :
            UiText.Get("Record and transcribe on this computer."));
        UpdateActions();
    }

    internal VoiceModel? Selected => _selected;

    internal void UpdateVoiceActivity(bool recording, bool processing) => _voiceActivity.SetActivity(recording, processing);

    private void HandleVoiceShortcut(object sender, KeyEventArgs args)
    {
        if (!MainWindow.MatchesVoiceTypingShortcut(args)) return;
        args.Handled = true;
        if (!args.IsRepeat && _record.IsEnabled) ToggleRecord();
    }

    private void LanguageChanged()
    {
        _languageMode = _languageBox.SelectedIndex switch { 1 => "en", 2 => "auto", _ => "fa" };
        AppSettings.SaveVoiceLanguage(_languageMode);
        if (_selected is { } model)
            _transcript.FlowDirection = VoiceModels.IsRightToLeft(model, _languageMode)
                ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    }

    private async Task OpenAdvancedAsync()
    {
        if (!_advanced.IsEnabled) return;
        var picker = new Window
        {
            Title = UiText.Get("Advanced settings"), Owner = this, Width = 530, SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false, FontSize = FontSize, UseLayoutRounding = true
        };
        picker.SetResourceReference(BackgroundProperty, "MenuBackgroundBrush");
        picker.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        ApplyStyles(picker);
        WindowCaptionTheme.Attach(picker);
        var panel = new StackPanel { Margin = new Thickness(20) };
        picker.Content = panel;
        var capture = AppSettings.LoadVoiceCapture();
        var pause = new ComboBox { MinWidth = 105, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        foreach (var milliseconds in VoiceCaptureSettings.PauseChoices)
            pause.Items.Add((milliseconds / 1000d).ToString("0.#", CultureInfo.CurrentCulture) + " " + UiText.Get("sec"));
        pause.SelectedIndex = Array.IndexOf(VoiceCaptureSettings.PauseChoices, capture.PauseMilliseconds);
        var threshold = new Slider
        {
            Minimum = VoiceCaptureSettings.MinimumThresholdDb, Maximum = VoiceCaptureSettings.MaximumThresholdDb,
            Value = capture.ThresholdDb, TickFrequency = 1, IsSnapToTickEnabled = true, MinWidth = 128,
            Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center
        };
        var thresholdValue = new TextBlock { VerticalAlignment = VerticalAlignment.Center, MinWidth = 48 };
        threshold.ValueChanged += (_, _) => UpdateThresholdLabel();
        UpdateThresholdLabel();
        var sensitivity = new StackPanel { Orientation = Orientation.Horizontal };
        sensitivity.Children.Add(threshold);
        sensitivity.Children.Add(thresholdValue);
        AddCaptureSetting("Pause before transcribing", pause);
        AddCaptureSetting("Minimum speech level", sensitivity, threshold);
        var sensitivityHint = new TextBlock { Text = UiText.Get("Lower the level for a quiet microphone."), TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8) };
        sensitivityHint.SetResourceReference(TextBlock.ForegroundProperty, "MutedForegroundBrush");
        panel.Children.Add(sensitivityHint);
        AddCaptureSetting("Voice typing shortcut", new TextBlock { Text = MainWindow.VoiceTypingShortcut, FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(new TextBlock
        {
            Text = UiText.Get("Use a model already on this computer."), FontSize = 15, FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
        });
        var packagePath = new TextBlock { TextWrapping = TextWrapping.Wrap };
        packagePath.SetResourceReference(TextBlock.ForegroundProperty, "MutedForegroundBrush");
        packagePath.ToolTip = string.Join(Environment.NewLine,
            VoiceModels.All.Select(model => model.Runtime.Name).Append(VoiceModels.DesktopRuntime.Name));
        packagePath.Text = _runtimePackages ?? UiText.Get("Runtime packages are downloaded when needed.");
        AddRow(UiText.Get("CPU runtime packages") + " (" + UiText.Get("Optional") + ")",
            packagePath, "Browse folder", () =>
            {
                var browser = new OpenFolderDialog { Title = UiText.Get("CPU runtime packages"),
                    InitialDirectory = _runtimePackages ?? "" };
                if (browser.ShowDialog(picker) != true) return;
                _runtimePackages = browser.FolderName;
                packagePath.Text = _runtimePackages;
            });
        VoiceModel? chosen = null;
        string? source = null;
        foreach (var model in VoiceModels.All)
        {
            var existing = VoiceModels.LocalSource(model, VoiceModels.Location(model));
            var details = new TextBlock { Text = existing ?? string.Join(", ", model.Files.Select(file => file.Name)),
                TextWrapping = TextWrapping.Wrap };
            details.SetResourceReference(TextBlock.ForegroundProperty, "MutedForegroundBrush");
            bool oneFile = model.Files.Length == 1;
            AddRow(model.Name, details, oneFile ? "Browse file" : "Browse folder", () =>
            {
                if (oneFile)
                {
                    var browser = new OpenFileDialog { Title = model.Name, CheckFileExists = true,
                        Filter = "GGML (*.bin)|*.bin", InitialDirectory = Path.GetDirectoryName(existing ?? "") ?? "" };
                    if (browser.ShowDialog(picker) != true) return;
                    source = browser.FileName;
                }
                else
                {
                    var browser = new OpenFolderDialog { Title = model.Name, InitialDirectory = existing ?? "" };
                    if (browser.ShowDialog(picker) != true) return;
                    source = browser.FolderName;
                }
                chosen = model;
                picker.DialogResult = true;
            });
        }
        var close = Action("Done");
        close.IsCancel = true;
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Margin = new Thickness(0, 6, 0, 0);
        panel.Children.Add(close);
        var result = picker.ShowDialog();
        var updated = new VoiceCaptureSettings(VoiceCaptureSettings.PauseChoices[pause.SelectedIndex], (int)threshold.Value);
        if (updated != capture) AppSettings.SaveVoiceCapture(updated);
        if (result == true && chosen is not null && source is not null)
            await SelectModelAsync(chosen, source);

        void UpdateThresholdLabel() => thresholdValue.Text = ((int)threshold.Value).ToString(CultureInfo.CurrentCulture) + " dB";

        void AddCaptureSetting(string title, FrameworkElement control, FrameworkElement? target = null)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(control, Dock.Right);
            row.Children.Add(control);
            AutomationProperties.SetName(target ?? control, UiText.Get(title));
            var label = new Label { Content = UiText.Get(title), Target = target ?? control, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
            label.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
            row.Children.Add(label);
            panel.Children.Add(row);
        }

        void AddRow(string title, TextBlock details, string action, Action click)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 6) };
            var button = Action(action);
            button.Margin = new Thickness(12, 0, 0, 0);
            button.MinWidth = 105;
            AutomationProperties.SetName(button, title + " · " + UiText.Get(action));
            button.Click += (_, _) => click();
            DockPanel.SetDock(button, Dock.Right);
            row.Children.Add(button);
            var labels = new StackPanel();
            labels.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold });
            labels.Children.Add(details);
            row.Children.Add(labels);
            panel.Children.Add(row);
        }
    }

    private async Task SelectModelAsync(VoiceModel model, string? localSource = null)
    {
        if (localSource is null && VoiceModels.Installed(model))
        {
            _selected = model;
            AppSettings.SaveVoiceModel(model.Id);
            SetStatus("");
            UpdateActions();
            return;
        }
        using var cancellation = new CancellationTokenSource();
        _download = cancellation;
        var root = VoiceModels.Location(model);
        bool preparingLocal = localSource is not null || VoiceModels.LocalSource(model, root) is not null;
        var loading = preparingLocal ? "Preparing local model" : "Downloading model and CPU runtime";
        var total = VoiceModels.BytesToInstall(model, preparingLocal);
        SetStatus(UiText.Get(loading));
        _progress.IsIndeterminate = true;
        _progress.Value = 0;
        UpdateActions();
        long lastUpdate = 0;
        void Report(long bytes)
        {
            long now = Environment.TickCount64;
            long last = Interlocked.Read(ref lastUpdate);
            if (bytes != total && (now - last < 100 || Interlocked.CompareExchange(ref lastUpdate, now, last) != last)) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (!ReferenceEquals(_download, cancellation)) return;
                if (total <= 0) return;
                _progress.IsIndeterminate = bytes == 0 || bytes >= total;
                _progress.Value = (double)bytes / total;
                SetStatus(bytes >= total ? UiText.Get("Finishing model setup") :
                    UiText.Get(loading) + "  " + FormatSize(bytes) + " / " + FormatSize(total));
            });
        }
        try
        {
            await Task.Run(() => VoiceModels.InstallAsync(model, Report, cancellation.Token,
                localSource: localSource, runtimePackages: _runtimePackages));
            _selected = model;
            AppSettings.SaveVoiceModel(model.Id);
            SetStatus(UiText.Get("Model is ready to record."));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        { SetStatus(UiText.Get("Setup paused. Select the model to resume.")); }
        catch (Exception ex) { SetStatus(UiText.Get(preparingLocal ? "Model setup failed." : "Download failed.") + " " + ex.Message); }
        finally
        {
            _download = null;
            _progress.IsIndeterminate = false;
            UpdateActions();
            if (_closeAfterDownload) Close();
        }
    }

    private void ToggleRecord()
    {
        if (_selected is null || _download is not null) return;
        if (_recording is null)
        {
            if (_transcribing) return;
            try
            {
                _recording = new VoiceRecording();
                _recordingChanged?.Invoke(true);
                _recognizedSpeech = false;
                _recordingIssue = null;
                _inputLevel.Value = 0;
                _elapsed.Restart(); _timer.Start();
                RefreshRecordingStatus();
                UpdateActions();
            }
            catch (Exception ex) { SetStatus(ex.Message); }
            return;
        }

        _timer.Stop();
        var recording = _recording;
        _recording = null;
        short[][] finalSegments = [];
        try
        {
            recording.Stop();
            if (recording.SampleCount == 0)
                _recordingIssue ??= UiText.Get("No microphone signal received. Check the input device and microphone access in Windows.");
            else if (recording.SampleCount < VoiceRecording.SampleRate / 5)
                _recordingIssue ??= UiText.Get("The recording was too short.");
            else
            {
                if (!recording.HasInputSignal)
                    _recordingIssue ??= UiText.Get("No microphone signal received. Check the input device and microphone access in Windows.");
                finalSegments = recording.TakeSegments(final: true).ToArray();
            }
        }
        catch (Exception ex) { _recordingIssue ??= ex.Message; }
        finally
        {
            recording.Dispose();
            _recordingChanged?.Invoke(false);
            QueueSpeech(finalSegments);
            RefreshRecordingStatus();
            UpdateActions();
        }
    }

    private void QueueSpeech(IEnumerable<short[]> segments)
    {
        foreach (var segment in segments) _pendingSpeech.Enqueue(segment);
        if (!_transcribing && _pendingSpeech.Count > 0 && _selected is { } model)
            _ = TranscribeQueueAsync(model);
    }

    private async Task TranscribeQueueAsync(VoiceModel model)
    {
        _transcribing = true;
        _progress.IsIndeterminate = true;
        RefreshRecordingStatus();
        UpdateActions();
        try
        {
            while (_pendingSpeech.TryDequeue(out var pcm))
            {
                try
                {
                    var text = await _recognize(model,
                        ReferenceEquals(model, VoiceModels.TinyAsr) ? _languageMode : null, pcm);
                    var delta = _merger.Append(text);
                    if (delta.Length == 0) continue;
                    _recognizedSpeech = true;
                    _transcript.FlowDirection = VoiceModels.IsRightToLeft(model,
                        ReferenceEquals(model, VoiceModels.TinyAsr) ? _languageMode : null)
                        ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                    var start = _transcript.SelectionStart;
                    var length = _transcript.SelectionLength;
                    _transcript.AppendText(delta);
                    if (_transcript.IsKeyboardFocusWithin) _transcript.Select(start, length);
                    else _transcript.ScrollToEnd();
                }
                catch (Exception ex) { _recordingIssue ??= UiText.Get("Transcription failed.") + " " + ex.Message; }
            }
        }
        finally
        {
            _transcribing = false;
            _progress.IsIndeterminate = false;
            RefreshRecordingStatus();
            UpdateActions();
        }
    }

    private void RefreshRecordingStatus()
    {
        if (_recording is not null)
        {
            var key = _transcribing ? "Recording and transcribing" : "Recording";
            SetStatus(UiText.Get(key) + "  " + _elapsed.Elapsed.ToString(@"mm\:ss"));
        }
        else
            SetStatus(_transcribing ? UiText.Get("Transcribing on CPU") :
                _recordingIssue ?? (_recognizedSpeech ? "" : UiText.Get("No speech was recognized.")));
    }

    private void UpdateActions()
    {
        bool idle = _download is null && !_transcribing;
        foreach (var (model, button) in _models)
        {
            var root = VoiceModels.Location(model);
            bool local = VoiceModels.LocalSource(model, root) is not null;
            bool ready = VoiceModels.Installed(model, root);
            bool selected = ready && ReferenceEquals(model, _selected);
            var label = selected ? "Selected" : ready ? "Use model" : local ? "Set up runtime" : "Download";
            var detail = local ? UiText.Get("Local model") : ready ? UiText.Get("Downloaded") : FormatSize(model.DownloadBytes);
            _modelDetails[model].Text = UiText.Get(model.LanguageLabel) + " · " + detail;
            button.Content = UiText.Get(label);
            AutomationProperties.SetName(button, model.Name + " · " + UiText.Get(label));
            button.IsEnabled = idle && _recording is null && VoiceNative.IsSupported && !selected;
        }
        _progress.Visibility = idle ? Visibility.Collapsed : Visibility.Visible;
        _inputLevel.Visibility = _recording is null ? Visibility.Collapsed : Visibility.Visible;
        if (_languagePanel is not null)
            _languagePanel.Visibility = _selected is not null && ReferenceEquals(_selected, VoiceModels.TinyAsr)
                ? Visibility.Visible : Visibility.Collapsed;
        _languageBox.IsEnabled = idle && _recording is null;
        if (_selected is { } activeModel)
            _transcript.FlowDirection = VoiceModels.IsRightToLeft(activeModel, _languageMode)
                ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        _record.IsEnabled = _recording is not null ||
            (idle && _selected is not null && VoiceModels.Installed(_selected) && VoiceNative.IsSupported);
        _advanced.IsEnabled = idle && _recording is null && VoiceNative.IsSupported;
        _record.Content = UiText.Get(_recording is null ? "Start recording" : "Stop and transcribe");
        _cancel.Visibility = _download is null ? Visibility.Collapsed : Visibility.Visible;
        UpdateTranscriptAction();
    }

    private void UpdateTranscriptAction() => _use.IsEnabled =
        _download is null && !_transcribing && _recording is null && !string.IsNullOrWhiteSpace(_transcript.Text);

    private void SetStatus(string text) => _status.Text = text;
    private static string FormatSize(long bytes) => (bytes / 1048576d).ToString("0.#", CultureInfo.CurrentCulture) + " MiB";

    private static void ApplyStyles(Window window) =>
        window.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/RtlTerminal;component/Views/ProxyManagerStyles.xaml", UriKind.Relative)
        });

    private static Button Action(string label)
    {
        var button = new Button { Content = UiText.Get(label), MinHeight = 32, Margin = new Thickness(0, 0, 5, 0),
            Padding = new Thickness(9, 3, 9, 3) };
        button.SetResourceReference(BackgroundProperty, "ToolbarBrush");
        button.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        button.SetResourceReference(BorderBrushProperty, "ToolbarBorderBrush");
        return button;
    }
}
