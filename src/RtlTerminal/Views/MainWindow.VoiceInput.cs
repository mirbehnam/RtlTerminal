using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace RtlTerminal;

public partial class MainWindow
{
    internal const string VoiceTypingShortcut = "Ctrl+Shift+Alt+H";
    private VoiceModel? _selectedVoiceModel;
    private VoiceWorker? _voiceWorker;
    private VoiceTypingSession? _voiceTyping;
    private VoiceInputWindow? _voiceDialog;
    private bool _voiceRecording, _voiceProcessing, _voiceToggleQueued;
    private bool _voiceModeEnabled;
    private string? _voiceTypingError;
    private Popup? _voicePreviewPopup;
    private TextBlock? _voicePreviewBlock;
    private VoiceModel? _activeVoiceModel;
    private StreamingVoiceSession? _activeVoiceStream;
    private string? _voiceLanguageComboModelId;
    private bool _voiceLanguageComboUpdating;
    private long _voiceToolbarStopAt;

    internal static bool MatchesVoiceTypingShortcut(KeyEventArgs key) =>
        GetEffectiveKey(key) == Key.H && key.KeyboardDevice.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Alt);

    private void InitializeVoiceTyping()
    {
        ApplyVoiceMode(AppSettings.LoadVoiceMode());
        PreProcessInputEventHandler handler = (_, args) =>
        {
            if (!_voiceModeEnabled || args.StagingItem.Input is not KeyEventArgs key || key.RoutedEvent != Keyboard.PreviewKeyDownEvent ||
                !MatchesVoiceTypingShortcut(key) ||
                Keyboard.FocusedElement is not FrameworkElement target ||
                Window.GetWindow(target) is not { IsActive: true } window || !OwnsVoiceTarget(window) || _voiceDialog is not null)
                return;
            if (_voiceTyping is null && !ReferenceEquals(target, VoiceInputButton) &&
                target is not TerminalView and not TextBox { IsReadOnly: false } and not RichTextBox { IsReadOnly: false })
                return;
            key.Handled = true;
            if (key.IsRepeat || _voiceToggleQueued) return;
            _voiceToggleQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                _voiceToggleQueued = false;
                if (ReferenceEquals(target, VoiceInputButton) && ActivePane is { } pane)
                {
                    pane.View.Focus();
                    ToggleVoiceTyping(pane.View);
                }
                else ToggleVoiceTyping(target);
            });
        };
        InputManager.Current.PreProcessInput += handler;
        Closed += (_, _) => InputManager.Current.PreProcessInput -= handler;
        UiText.Changed += UpdateVoiceTypingIndicator;
        Closed += (_, _) => UiText.Changed -= UpdateVoiceTypingIndicator;
    }

    private bool OwnsVoiceTarget(Window window)
    {
        while (window is not MainWindow && window.Owner is { } owner) window = owner;
        return ReferenceEquals(window, this);
    }

    // An explicit click on a microphone (toolbar or Quick Input) turns voice mode on.
    internal void EnableVoiceMode()
    {
        AppSettings.SaveVoiceMode(true);
        foreach (var window in Application.Current.Windows.OfType<MainWindow>()) window.ApplyVoiceMode(true);
    }

    private void ApplyVoiceMode(bool enabled)
    {
        _voiceModeEnabled = enabled;
        VoiceInputButton.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        if (!enabled)
        {
            _voiceTyping?.Stop(flush: false);
            _voiceDialog?.Close();
        }
        UpdateVoiceTypingIndicator();
    }

    private void VoiceInputMenuItem_Click(object sender, RoutedEventArgs e)
    {
        EnableVoiceMode();
        ShowVoiceInput();
    }

    // First ever click opens the Voice input dialog (model/language setup);
    // after that, a click starts or stops dictation in the active pane at once.
    private void VoiceInput_Click(object sender, RoutedEventArgs e)
    {
        if (_voiceTyping is { } typing) { typing.Stop(); return; }
        if (Environment.TickCount64 - _voiceToolbarStopAt < 800) return;
        if (!AppSettings.LoadVoiceInputOpened()) { ShowVoiceInput(); return; }
        if (ActivePane is { View: { } view })
        {
            view.Focus();
            ToggleVoiceTyping(view);
        }
        else ShowVoiceInput();
    }

    private void VoiceInput_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_voiceTyping is not { Recording: true } typing) return;
        // Stop before the button can take focus away from the dictation target.
        e.Handled = true;
        _voiceToolbarStopAt = Environment.TickCount64;
        typing.Stop();
    }

    internal void ShowVoiceInput()
    {
        if (!_voiceModeEnabled || _windowClosed || _voiceDialog is not null) return;
        var dialog = new VoiceInputWindow((model, language, pcm) => RecognizeVoiceAsync(model, language, pcm), _selectedVoiceModel, SetVoiceRecording) { Owner = this };
        _voiceDialog = dialog;
        AppSettings.SaveVoiceInputOpened();
        bool? accepted;
        try { accepted = dialog.ShowDialog(); }
        finally { _voiceDialog = null; SetVoiceRecording(false); }
        _selectedVoiceModel = dialog.Selected;
        if (accepted == true && dialog.Result is { Length: > 0 } text) ShowQuickInput(text);
    }

    private void ToggleVoiceTyping(FrameworkElement target)
    {
        if (!_voiceModeEnabled || _windowClosed || _voiceDialog is not null) return;
        if (_voiceTyping is { } running) { running.Stop(); return; }
        // Focus on the toolbar combo, on buttons/scrollbars of the same window, or
        // transiently nowhere (RichTextBox selection changes) must not count as
        // losing the dictation target, or recording would stop by itself.
        bool Focused() => !_windowClosed && target.IsEnabled &&
            Window.GetWindow(target) is { IsActive: true } &&
            (target.IsKeyboardFocused || !IsDictationTargetFocusLoss(Keyboard.FocusedElement, target));
        if (!Focused()) return;

        Func<bool> valid;
        Func<string, CancellationToken, Task<bool>> insert;
        Func<int, string, CancellationToken, Task<bool>> insertStream;
        if (target is TerminalView view && ActivePane is { Session: { } session, Buffer: { } buffer } pane && ReferenceEquals(pane.View, view))
        {
            valid = () => Focused() && ReferenceEquals(ActivePane, pane) && ReferenceEquals(pane.Session, session) &&
                !pane.SessionEnded && !(_macroPane == pane && (_macroCancellation is not null || _macroPreparing));
            insert = async (text, cancellation) =>
            {
                if (!valid() || cancellation.IsCancellationRequested) return false;
                var payload = QuickInputText.Prepare(text, buffer.QuickInputMode.BracketedPaste);
                buffer.InvalidateQuickInput();
                var result = await session.WriteInputAsync(payload, enter: false, cancellation);
                if (result.Success || result.MayHaveWritten) pane.HasUserInput = true;
                if (!result.Success && valid() && !cancellation.IsCancellationRequested)
                    throw new InvalidOperationException(result.Error ?? UiText.Get("Transcription failed."));
                return result.Success;
            };
            // Streaming mode replaces the open sentence: backspaces erase the changed tail.
            insertStream = async (erase, write, cancellation) =>
            {
                if (!valid() || cancellation.IsCancellationRequested) return false;
                var payload = erase > 0 ? new string('\b', erase) + write : write;
                if (payload.Length == 0) return true;
                buffer.InvalidateQuickInput();
                var result = await session.WriteInputAsync(payload, enter: false, cancellation);
                if (result.Success || result.MayHaveWritten) pane.HasUserInput = true;
                if (!result.Success && valid() && !cancellation.IsCancellationRequested)
                    throw new InvalidOperationException(result.Error ?? UiText.Get("Transcription failed."));
                return result.Success;
            };
        }
        else if (target is TextBoxBase editor && IsEditableVoiceTarget(editor))
        {
            valid = () => Focused() && IsEditableVoiceTarget(editor);
            insert = (text, cancellation) => Task.FromResult(
                valid() && !cancellation.IsCancellationRequested && InsertVoiceText(editor, text));
            insertStream = (erase, write, cancellation) => Task.FromResult(
                valid() && !cancellation.IsCancellationRequested && ReplaceVoiceText(editor, erase, write));
        }
        else return;
        if (!valid()) return;

        var model = PreferredVoiceModel();
        if (model is null || !VoiceNative.IsSupported)
        {
            // An owned editor can already be modal. Keep its draft and direct the user to setup.
            if (Window.GetWindow(target) == this) ShowVoiceInput();
            else MessageBox.Show(Window.GetWindow(target), UiText.Get("Choose a model in Voice input first."), UiText.Get("Voice input"));
            return;
        }
        _voiceTypingError = null;
        _activeVoiceModel = model;
        bool streaming = model.TinyAsr && AppSettings.LoadVoiceEngine() == "streaming";
        // Editors replace text programmatically, so full replacement is safe there.
        // A terminal receives only keystrokes: finished words only, unless the user
        // opted into replacing partial words in Advanced settings.
        var replaceMode = target is TerminalView && AppSettings.LoadVoiceTerminalReplace()
            ? VoiceReplaceMode.Safe : target is TerminalView
                ? VoiceReplaceMode.CommittedOnly : VoiceReplaceMode.Full;
        StreamingVoiceSession? stream = null;
        StreamingVoiceTracker? tracker = null;
        if (streaming)
        {
            try
            {
                // The worker answers on the thread pool; waiting on the UI thread here must not
                // capture the dispatcher context, or the continuation can never run.
                stream = Task.Run(() => StreamingVoiceSession.StartAsync(model, AppSettings.LoadVoiceLanguage()))
                    .GetAwaiter().GetResult();
                _activeVoiceStream = stream;
                tracker = new StreamingVoiceTracker(stream, replaceMode);
            }
            catch (Exception ex)
            {
                streaming = false;
                stream = null;
                _activeVoiceStream = null;
                _voiceTypingError = UiText.Get("Streaming mode is unavailable.") + " " + ex.Message;
            }
        }
        var typing = new VoiceTypingSession(valid,
            (pcm, cancellation) => RecognizeVoiceAsync(model, model.TinyAsr ? AppSettings.LoadVoiceLanguage() : null, pcm, cancellation),
            (text, cancellation) => insert(QuickInputText.SingleLine(text), cancellation), streaming,
            streaming ? (pcm, cancellation) => tracker!.RecognizeAsync(pcm, cancellation) : null,
            streaming ? insertStream : null);
        typing.RecordingChanged += SetVoiceRecording;
        typing.LevelChanged += SetVoiceLevel;
        if (replaceMode == VoiceReplaceMode.CommittedOnly) typing.PreviewChanged += SetVoicePreview;
        typing.Completed += error =>
        {
            if (!ReferenceEquals(_voiceTyping, typing)) return;
            target.LostKeyboardFocus -= LoseTarget;
            _voiceTyping = null;
            _activeVoiceModel = null;
            _activeVoiceStream = null;
            _voiceTypingError = error ?? _voiceTypingError;
            stream?.Dispose();
            SetVoicePreview("", null);
            UpdateVoiceTypingIndicator();
        };
        void LoseTarget(object sender, KeyboardFocusChangedEventArgs args)
        {
            if (!IsDictationTargetFocusLoss(args.NewFocus, target)) return;
            typing.Stop(flush: false);
        }
        _voiceTyping = typing;
        try { typing.Start(); target.LostKeyboardFocus += LoseTarget; }
        catch (Exception ex)
        {
            typing.Stop(flush: false, error: ex.Message);
            MessageBox.Show(Window.GetWindow(target), ex.Message, UiText.Get("Voice input"));
        }
    }

    // True when keyboard focus moved to a different dictation-capable target (or
    // out of the window): only then does dictation stop. Focus on the language
    // combo, on buttons/scrollbars of the same window, or nowhere at all (the
    // transient state while a RichTextBox selection is replaced) keeps it alive.
    private bool IsDictationTargetFocusLoss(object? newFocus, FrameworkElement target)
    {
        if (newFocus is null || ReferenceEquals(newFocus, target)) return false;
        if (IsVoiceLanguageFocus(newFocus)) return false;
        if (newFocus is TerminalView or TextBoxBase) return true;
        if (newFocus is FrameworkElement element)
        {
            var window = Window.GetWindow(element);
            if (window is not null && ReferenceEquals(window, Window.GetWindow(target))) return false;
        }
        return true;
    }

    private bool IsVoiceLanguageFocus(object? focused)
    {
        if (ReferenceEquals(focused, VoiceLanguageComboBox)) return true;
        if (focused is not DependencyObject element) return false;
        for (DependencyObject? current = element; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, VoiceLanguageComboBox)) return true;
            if (current is Popup popup && ReferenceEquals(popup.PlacementTarget, VoiceLanguageComboBox)) return true;
        }
        // Dropdown items keep their own focus element; the toolbar combo is the
        // only combo reachable while a dictation target may hold focus.
        return focused is ComboBoxItem;
    }

    private static bool IsEditableVoiceTarget(TextBoxBase editor) =>
        editor is TextBox { IsReadOnly: false } or RichTextBox { IsReadOnly: false };

    internal static bool InsertVoiceText(TextBoxBase editor, string text)
    {
        if (!IsEditableVoiceTarget(editor)) return false;
        if (editor is TextBox box)
        {
            var start = box.SelectionStart;
            if (box.MaxLength > 0 && box.Text.Length - box.SelectionLength + text.Length > box.MaxLength)
                return false;
            box.SelectedText = text;
            box.Select(start + text.Length, 0);
        }
        else if (editor is RichTextBox rich)
        {
            rich.Selection.Text = text;
            rich.CaretPosition = rich.Selection.End;
            rich.Selection.Select(rich.CaretPosition, rich.CaretPosition);
        }
        return true;
    }

    internal static bool ReplaceVoiceText(TextBoxBase editor, int erase, string text)
    {
        if (!IsEditableVoiceTarget(editor)) return false;
        if (editor is TextBox box)
        {
            var caret = box.SelectionStart + box.SelectionLength;
            var from = Math.Max(0, caret - erase);
            if (box.MaxLength > 0 && box.Text.Length - (caret - from) + text.Length > box.MaxLength) return false;
            box.Select(from, caret - from);
            box.SelectedText = text;
            box.Select(from + text.Length, 0);
        }
        else if (editor is RichTextBox rich)
        {
            var end = rich.CaretPosition;
            var start = erase > 0
                ? end.GetPositionAtOffset(-erase, LogicalDirection.Backward) ?? rich.Document.ContentStart
                : end;
            rich.Selection.Select(start, end);
            rich.Selection.Text = text;
            rich.CaretPosition = rich.Selection.End;
            rich.Selection.Select(rich.CaretPosition, rich.CaretPosition);
        }
        return true;
    }

    internal bool VoiceTypingActive => _voiceTyping is not null;
    internal bool VoiceProcessing => _voiceProcessing;
    internal bool VoiceModeEnabled => _voiceModeEnabled;
    internal event Action<bool>? VoiceRecordingChanged;
    internal event Action<double>? VoiceLevelChanged;

    internal void StopVoiceTyping() => _voiceTyping?.Stop();

    internal void ToggleVoiceTypingFor(FrameworkElement target) => ToggleVoiceTyping(target);

    internal void SetVoiceLevel(double level)
    {
        ToolbarVoiceIcon.SetLevel(level);
        _voiceDialog?.UpdateVoiceLevel(level);
        VoiceLevelChanged?.Invoke(level);
    }

    private VoiceModel? PreferredVoiceModel()
    {
        var preferred = _selectedVoiceModel?.Id ?? AppSettings.LoadVoiceModel();
        return VoiceModels.All.FirstOrDefault(m => m.Id == preferred && VoiceModels.Installed(m)) ??
            VoiceModels.All.FirstOrDefault(VoiceModels.Installed);
    }

    // While recording, a combo sits immediately left of the toolbar microphone
    // with the selected model's languages (default: its first, Persian when present).
    private void UpdateVoiceLanguageCombo()
    {
        var model = _activeVoiceModel ?? PreferredVoiceModel();
        var show = _voiceRecording && model is { TinyAsr: true } && model.LanguageCodes.Length > 1;
        VoiceLanguageComboBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show || model is null) return;
        if (_voiceLanguageComboModelId != model.Id)
        {
            _voiceLanguageComboModelId = model.Id;
            _voiceLanguageComboUpdating = true;
            try
            {
                VoiceLanguageComboBox.Items.Clear();
                var itemStyle = (Style)FindResource("VoiceLanguageComboBoxItemStyle");
                foreach (var language in VoiceLanguages.ForModel(model))
                    VoiceLanguageComboBox.Items.Add(new ComboBoxItem
                    {
                        Tag = language.Code, Content = VoiceLanguageContent(language), Style = itemStyle
                    });
                VoiceLanguageComboBox.Items.Add(new ComboBoxItem
                {
                    Tag = "auto", Content = UiText.Get("Automatic"), Style = itemStyle
                });
            }
            finally { _voiceLanguageComboUpdating = false; }
        }
        var wanted = VoiceModels.NormalizeLanguage(model, AppSettings.LoadVoiceLanguage());
        foreach (ComboBoxItem item in VoiceLanguageComboBox.Items)
        {
            if (item.Tag as string != wanted || ReferenceEquals(VoiceLanguageComboBox.SelectedItem, item)) continue;
            _voiceLanguageComboUpdating = true;
            try { VoiceLanguageComboBox.SelectedItem = item; }
            finally { _voiceLanguageComboUpdating = false; }
            break;
        }
    }

    private static StackPanel VoiceLanguageContent(VoiceLanguageInfo language)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (VoiceLanguages.Flag(language.Country) is { } flag)
            panel.Children.Add(new Image
            {
                Source = flag, Width = 20, Height = 14, Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center
            });
        var label = new TextBlock { Text = language.Name, VerticalAlignment = VerticalAlignment.Center };
        // A local value stays readable in the closed combo (selected item) and in
        // the dropdown (highlighted/selected items) in both themes.
        label.SetResourceReference(TextBlock.ForegroundProperty, "ChromeForegroundBrush");
        panel.Children.Add(label);
        return panel;
    }

    private async void VoiceLanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_voiceLanguageComboUpdating) return;
        if (VoiceLanguageComboBox.SelectedItem is not ComboBoxItem { Tag: string code }) return;
        AppSettings.SaveVoiceLanguage(code);
        // Segmented mode reads the saved language for the next segment; a live
        // stream switches language for audio from now on.
        if (_activeVoiceStream is not { } stream) return;
        try
        {
            var snapshot = await stream.SetLanguageAsync(code);
            SetVoicePreview("", snapshot.Language);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ObjectDisposedException)
        {
            _voiceTypingError = UiText.Get("Streaming mode is unavailable.") + " " + ex.Message;
            UpdateVoiceTypingIndicator();
        }
    }

    // Partial words that are not typed into the terminal yet, shown next to the
    // toolbar microphone (last ten words). Finished words go to the terminal.
    private void SetVoicePreview(string preview, string? language)
    {
        if (_windowClosed) return;
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => SetVoicePreview(preview, language)));
            return;
        }
        preview = preview.Trim();
        if (preview.Length == 0)
        {
            if (_voicePreviewPopup is not null) _voicePreviewPopup.IsOpen = false;
            return;
        }
        if (_voicePreviewPopup is null)
        {
            var block = new TextBlock
            {
                FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = 320, IsHitTestVisible = false
            };
            block.SetResourceReference(TextBlock.ForegroundProperty, "ChromeForegroundBrush");
            AutomationProperties.SetName(block, UiText.Get("Voice input"));
            var border = new Border
            {
                Child = block, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 5, 8, 5), IsHitTestVisible = false
            };
            border.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundBrush");
            border.SetResourceReference(Border.BorderBrushProperty, "ToolbarBorderBrush");
            _voicePreviewPopup = new Popup
            {
                Child = border, PlacementTarget = VoiceInputButton, Placement = PlacementMode.Bottom,
                HorizontalOffset = -292, VerticalOffset = 4, AllowsTransparency = true, StaysOpen = true
            };
            _voicePreviewBlock = block;
        }
        _voicePreviewBlock!.Text = preview;
        var rightToLeft = language is not null
            ? VoiceLanguages.Get(language).RightToLeft
            : preview.Any(LooksRtl);
        _voicePreviewBlock.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        _voicePreviewBlock.TextAlignment = rightToLeft ? TextAlignment.Right : TextAlignment.Left;
        if (!_voicePreviewPopup.IsOpen) _voicePreviewPopup.IsOpen = true;
    }

    private static bool LooksRtl(char c) =>
        (c >= '\u0590' && c <= '\u08FF') || (c >= '\uFB50' && c <= '\uFDFF') || (c >= '\uFE70' && c <= '\uFEFF');

    private void SetVoiceRecording(bool recording)
    {
        _voiceRecording = recording;
        UpdateVoiceTypingIndicator();
        VoiceRecordingChanged?.Invoke(recording);
    }

    private void UpdateVoiceTypingIndicator()
    {
        if (_windowClosed) return;
        ToolbarVoiceIcon.SetActivity(_voiceRecording, _voiceProcessing);
        _voiceDialog?.UpdateVoiceActivity(_voiceRecording, _voiceProcessing);
        var title = UiText.Get((_voiceRecording, _voiceProcessing) switch
        {
            (true, true) => "Recording and transcribing",
            (true, false) => "Recording voice input",
            (false, true) => "Transcribing on CPU",
            _ => "Voice input"
        });
        VoiceInputButton.ToolTip = title + " (" + VoiceTypingShortcut + ")" +
            (_voiceTypingError is null ? "" : Environment.NewLine + _voiceTypingError);
        AutomationProperties.SetName(VoiceInputButton, title);
        AutomationProperties.SetAcceleratorKey(VoiceInputButton, VoiceTypingShortcut);
        UpdateVoiceLanguageCombo();
    }

    private void SetVoiceProcessing(bool processing)
    {
        _voiceProcessing = processing;
        UpdateVoiceTypingIndicator();
    }

    private async Task<string> RecognizeVoiceAsync(VoiceModel model, string? language, short[] pcm, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        SetVoiceProcessing(true);
        try { return await (_voiceWorker ??= new VoiceWorker()).TranscribeAsync(model, pcm, cancellation, language); }
        finally { SetVoiceProcessing(false); }
    }
}
