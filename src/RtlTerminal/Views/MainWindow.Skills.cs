using System.Windows;
using RtlTerminal.Skills;

namespace RtlTerminal;

public partial class MainWindow
{
    private void SkillLibrary_Click(object sender, RoutedEventArgs e)
        => OpenSkillLibrary(() => new SkillLibraryView(openDoctor: OpenDoctorAsync, projectDirectory: ActivePane is { Profile: not TerminalProfile.Wsl } pane ? pane.CurrentDirectory : null, commandHost: RunTerminalCommandAsync));

    private void OpenSkillLibrary(Func<SkillLibraryView> createView)
    {
        try
        {
            var existing = _tabs.FirstOrDefault(t => t.InternalContent is SkillLibraryView);
            if (existing is not null)
            {
                if (ActivePane is { Profile: not TerminalProfile.Wsl } currentPane && existing.InternalContent is SkillLibraryView library) library.SetProjectDirectory(currentPane.CurrentDirectory);
                ShowTab(existing); return;
            }
            using var span = StartupPerformance.Measure("Skills.ViewConstruct");
            // Explicit user entry point only. Never called by AI preparation.
            var view = createView();
            var pane = CreatePane(TerminalProfile.PowerShell); // Existing visual tab template, no session.
            var tab = new TerminalTab(pane) { InternalContent = view, CustomTitle = UiText.Get("Skill Library"), BackgroundColor = AppTheme.TabAccent };
            _tabs.Add(tab); ShowTab(tab); view.Focus();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("Skill Library open: {0}", ex.GetType().Name);
            UiText.Show(this, "Skill Library could not be opened. Other terminals are unaffected.", "Skill Library");
        }
    }
}
