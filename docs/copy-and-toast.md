# Copyable text and toast feedback

These WPF components live in the existing RtlTerminal assembly and use dynamic
application theme resources. No network or startup service is required.

## ClipboardCopyService

`await ClipboardCopyService.TryCopyAsync(text)` copies exact text and returns a
boolean. Call from the WPF STA dispatcher. Clipboard contention is retried at most
three times, 60 ms apart, without blocking the UI. Content is never logged. A test
writer can be injected to check failure behavior without modifying the clipboard.

`await ClipboardCopyService.CopyWithFeedbackAsync(text, toast)` adds localized
success/failure feedback. Only successful clipboard writes show Text copied.

## ToastPresenter

Add one ToastPresenter last in a page Grid so it overlays content. Call
`toast.Show(UiText.Get("Text copied"))` on the dispatcher. It is bottom centered,
uses theme resources, fades in over 140 ms, disappears after three seconds, and
does not capture focus or intercept clicks. A new message replaces the previous
message and restarts its timeout. Unloading stops its timer. A polite live region
announces feedback to accessibility clients when a peer is present.

## CopyableText

`CopyableText.Create(text, toast)` returns a wrapping TextBlock. Each recognized
HTTP(S) URL, Windows drive path or UNC path is an individual keyboard-focusable
Hyperlink. Hover and focus use the application accent color. Clicking or pressing
Enter copies the address; it never opens or executes it. Windows paths extend to
the end of their line, preserving spaces. Use `entireValue: true` for a dedicated
path field of any format. Do not feed Markdown links or several paths on one line;
use separate fields or one path per line. Other text stays plain.

AI Setup Doctor uses these components for TargetPath and diagnostic Details.


## ButtonBusyScope

Wrap an awaited button action in `using (new ButtonBusyScope(button))` on the UI
dispatcher. It inserts an accent spinner, disables the button and publishes Working
as the automation item status. Dispose restores content, binding target and the
original enabled state, including failure paths. After disposal, recompute any
operation-specific enabled state (for example a completed update check). Call
Dispatcher.Yield(Render) before work so the state can paint. It uses no polling,
resident timer or new process; its rotation stops on disposal.
