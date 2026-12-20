using System.Diagnostics;
using System.Windows.Controls;
using System.Windows.Threading;
using RtlTerminal.Downloads;

namespace RtlTerminal.Skills;

// View-owned feedback, only while an explicit operation is active; never startup work.
internal sealed class SkillOperationActivity : IDisposable
{
    private readonly TextBlock target;
    private readonly Func<string?> currentFile;
    private readonly Stopwatch elapsed = Stopwatch.StartNew();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private string detail = "";
    internal SkillOperationActivity(TextBlock target, Func<string?> currentFile)
    {
        this.target = target; this.currentFile = currentFile;
        timer.Tick += Tick; timer.Start(); Tick(null, EventArgs.Empty);
    }
    internal void Report(string stage, string? context = null, DownloadProgress? download = null)
    {
        detail = UiText.Get(stage) + (string.IsNullOrWhiteSpace(context) ? "" : " · " + context);
        if (download is { } d)
            detail += $" · {d.Bytes / 1048576.0:N1}" + (d.Total is { } total ? $" / {total / 1048576.0:N1}" : "") +
                " MB" + (d.BytesPerSecond > 0 ? $" · {d.BytesPerSecond / 1048576.0:N1} MB/s" : "");
        Tick(null, EventArgs.Empty);
    }
    private void Tick(object? sender, EventArgs e) => target.Text = detail +
        (currentFile() is { Length: > 0 } file ? "\n" + file : "") + "\n" + UiText.Format("Elapsed: {0}", elapsed.Elapsed.ToString(@"mm\:ss"));
    public void Dispose() { timer.Stop(); timer.Tick -= Tick; }
}
