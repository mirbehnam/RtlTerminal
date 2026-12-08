using System.Runtime.InteropServices;
using System.Windows;

namespace RtlTerminal;

/// <summary>Copies text on the caller's STA dispatcher, with bounded clipboard-busy retries.</summary>
internal static class ClipboardCopyService
{
    internal static async Task<bool> TryCopyAsync(string text, Action<string>? write = null)
    {
        write ??= Clipboard.SetText;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try { write(text); return true; }
            catch (ExternalException) when (attempt < 2) { await Task.Delay(60); }
            catch (Exception ex) when (ex is ExternalException or System.Threading.ThreadStateException)
            { System.Diagnostics.Trace.TraceWarning("Clipboard copy failed: {0}", ex.GetType().Name); return false; }
        }
        return false;
    }
    internal static async Task CopyWithFeedbackAsync(string text, ToastPresenter toast) =>
        toast.Show(UiText.Get(await TryCopyAsync(text) ? "Text copied" : "Could not copy text. Try again."));
}
