using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using RtlTerminal;
using RtlTerminal.AI;

internal static partial class Program
{
    private static void CheckAgentFailureFeedback()
    {
        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        AppTheme.Apply(AppThemeKind.Dark); UiText.Select(UiLanguage.English, false);
        var button = new Button { Content = "Install" };
        using (new ButtonBusyScope(button))
        {
            if (button.IsEnabled || button.Content is not StackPanel row || row.Children.Count != 2)
                throw new Exception("A busy action must disable duplicate clicks and show an inline spinner.");
        }
        if (!button.IsEnabled || !Equals(button.Content, "Install"))
            throw new Exception("Completed actions must restore their button content and interaction.");
        var opened = 0;
        using var view = new AgentsView((_, _) => Task.FromResult(new CommandResult(1, false)), System.IO.Path.GetTempPath(),
            openDoctor: () => { opened++; return Task.CompletedTask; });
        var watcher = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        var sawSanitizedError = false;
        watcher.Tick += (_, _) =>
        {
            var dialog = Application.Current!.Windows.OfType<Window>().FirstOrDefault(w => w.Title == "Agent installation failed");
            if (dialog is null) return;
            watcher.Stop();
            var error = Descendants(dialog).OfType<TextBox>().Single();
            sawSanitizedError = error.Text.Contains("npm") && !error.Text.Contains("secret-password");
            var fix = Descendants(dialog).OfType<Button>().Single(b => Equals(b.Content, "Fix problem"));
            fix.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        watcher.Start();
        var task = view.ShowOperationFailureAsync("Codex", "Windows", "npm unavailable; proxy http://user:secret-password@localhost:1080");
        var frame = new DispatcherFrame();
        task.ContinueWith(_ => Application.Current!.Dispatcher.BeginInvoke(new Action(() => frame.Continue = false)), TaskScheduler.Default);
        Dispatcher.PushFrame(frame); task.GetAwaiter().GetResult(); watcher.Stop();
        if (opened != 1 || !sawSanitizedError)
            throw new Exception("Installation errors must be sanitized and Fix problem must navigate to Doctor exactly once.");
        Console.WriteLine("PASS busy-button feedback restoration and sanitized installation failure dialog with Doctor navigation");
    }
}
