using System.Windows;

namespace RtlTerminal;

// Non-modal operation window scoped to the visual lifetime of one internal tab.
// Switching tabs only hides it: Close/Cancel retain their existing operation semantics.
internal sealed class TabOwnedDialog : IDisposable
{
    private readonly FrameworkElement tab;
    private readonly Window dialog;
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool closed, disposed;
    internal TabOwnedDialog(FrameworkElement tab, Window dialog)
    {
        this.tab = tab; this.dialog = dialog;
        dialog.Owner = Window.GetWindow(tab);
        tab.IsVisibleChanged += VisibilityChanged;
        tab.Unloaded += TabUnloaded;
        tab.Loaded += TabLoaded;
        dialog.Closed += Closed;
    }
    internal Task ShowAsync() { UpdateVisibility(); return completion.Task; }
    private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e) => UpdateVisibility();
    private void TabUnloaded(object sender, RoutedEventArgs e) { if (!closed && dialog.IsVisible) dialog.Hide(); }
    private void TabLoaded(object sender, RoutedEventArgs e) => UpdateVisibility();
    private void UpdateVisibility()
    {
        if (closed || disposed) return;
        if (tab.IsLoaded && tab.IsVisible) { if (!dialog.IsVisible) dialog.Show(); }
        else if (dialog.IsVisible) dialog.Hide();
    }
    private void Detach()
    {
        tab.IsVisibleChanged -= VisibilityChanged; tab.Unloaded -= TabUnloaded; tab.Loaded -= TabLoaded;
    }
    private void Closed(object? sender, EventArgs e)
    {
        closed = true; Detach(); dialog.Closed -= Closed; completion.TrySetResult();
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true; Detach();
        if (!closed) { dialog.Hide(); dialog.Close(); }
    }
}
