using System.Windows;



namespace RtlTerminal;



public partial class App : Application
{
    internal static bool PerformanceProbe { get; private set; }
    internal static bool SystemSessionEnding { get; private set; }
    private const int MinimumWindowsBuild = 17763;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Length is 2 or 3 && e.Args[0] == "--voice-worker")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _ = RunVoiceWorkerAsync(e.Args[1], e.Args.ElementAtOrDefault(2));
            return;
        }
        if (e.Args.Length is 3 or 4 && e.Args[0] == "--voice-stream-worker")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _ = RunVoiceStreamWorkerAsync(e.Args[1], e.Args[2], e.Args.ElementAtOrDefault(3));
            return;
        }
        if (e.Args.Length == 3 && e.Args[0] == "--proxy-machine-helper" && int.TryParse(e.Args[2], out var parentPid))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _ = RunMachineHelperAsync(e.Args[1], parentPid);
            return;
        }
        if (e.Args.Length == 2 && e.Args[0] == "--proxy-machine-probe")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _ = ProbeMachineHelperAsync(e.Args[1]);
            return;
        }

        var doctorRequested = e.Args.Contains(AI.DoctorAccess.Argument);
        if (doctorRequested && !AI.DoctorRepairCommands.IsAdministrator())
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _ = RequestDoctorAccessAsync();
            return;
        }

        var timingArgument = Array.IndexOf(e.Args, "--performance-log");
        PerformanceProbe = e.Args.Contains("--performance-probe");
        StartupPerformance.Start(timingArgument >= 0 && timingArgument + 1 < e.Args.Length ? e.Args[timingArgument + 1] : null);
        if (!OperatingSystem.IsWindowsVersionAtLeast(
                major: 10,
                minor: 0,
                build: MinimumWindowsBuild))
        {
            var version = Environment.OSVersion.Version;
            MessageBox.Show(
                "RtlTerminal requires Windows 10 version 1809 " +
                "(build 17763) or Windows Server 2019 or later." +
                Environment.NewLine +
                Environment.NewLine +
                $"Detected Windows version: {version}",
                "Unsupported Windows version",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown();
            return;
        }

        using (StartupPerformance.Measure("Startup.ThemeAndSettings"))
            AppTheme.Apply(AppSettings.LoadTheme(), ColorScheme.Find(AppSettings.LoadColorScheme()));
        using (StartupPerformance.Measure("Startup.MainWindow.Construct")) MainWindow = new MainWindow { OpenDoctorOnFirstRender = doctorRequested };
        using (StartupPerformance.Measure("Startup.MainWindow.Show")) MainWindow.Show();
        if (PerformanceProbe)
        {
            var started = System.Diagnostics.Stopwatch.StartNew();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            timer.Tick += (_, _) =>
            {
                if (!StartupPerformance.StartupReady && started.Elapsed < TimeSpan.FromSeconds(30)) return;
                timer.Stop(); StartupPerformance.Mark(StartupPerformance.StartupReady ? "Probe.Ready" : "Probe.Timeout");
                StartupPerformance.Mark("Probe.SkillsViews", Skills.SkillActivity.Views);
                StartupPerformance.Mark("Probe.SkillsServices", Skills.SkillActivity.Services);
                StartupPerformance.Mark("Probe.SkillsDiskReads", Skills.SkillActivity.DiskReads);
                StartupPerformance.Mark("Probe.SkillsNetworkRequests", Skills.SkillActivity.NetworkRequests);
                StartupPerformance.Mark("Probe.SkillsParses", Skills.SkillActivity.Parses);
                StartupPerformance.Mark("Probe.SkillsWorkers", Skills.SkillActivity.Workers);
                StartupPerformance.Mark("Probe.ToolRegistryBuilds", Tools.ToolActivity.RegistryBuilds);
                StartupPerformance.Mark("Probe.ToolDetectionReads", Tools.ToolActivity.DetectionReads);
                StartupPerformance.Mark("Probe.ToolDetectionProbes", Tools.ToolActivity.DetectionProbes);
                StartupPerformance.Mark("Probe.DownloadServices", Tools.ToolActivity.DownloadServices);
                StartupPerformance.Mark("Probe.DownloadRequests", Tools.ToolActivity.DownloadRequests);
                StartupPerformance.Mark("Probe.DownloadDiskReads", Tools.ToolActivity.DownloadDiskReads);
                MainWindow.Close();
            };
            timer.Start();
        }
    }
    private async Task RequestDoctorAccessAsync()
    {
        var access = await Task.Run(() => AI.DoctorAccess.Request(false));
        if (access == AI.DoctorAccessResult.Failed)
            MessageBox.Show("Administrator permission is required to open AI Setup Doctor.", "AI Setup Doctor", MessageBoxButton.OK, MessageBoxImage.Warning);
        Shutdown(access == AI.DoctorAccessResult.Relaunched ? 0 : 5);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Skills.SkillCatalogService.StopIfCreated();
        Tools.ToolDetectionService.StopIfCreated();
        StartupPerformance.Mark("App.Exit");
        StartupPerformance.StopAsync().Wait(TimeSpan.FromMilliseconds(500));
        base.OnExit(e);
    }
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        SystemSessionEnding = !e.Cancel;
    }
    private async Task RunVoiceWorkerAsync(string modelId, string? language)
    {
        try { Shutdown(await Task.Run(() => VoiceWorker.Run(modelId, language: language))); }
        catch { Shutdown(2); }
    }

    private async Task RunVoiceStreamWorkerAsync(string modelId, string language, string? location)
    {
        try { Shutdown(await Task.Run(() => VoiceStreamWorker.Run(modelId, language, location))); }
        catch { Shutdown(2); }
    }

    private async Task RunMachineHelperAsync(string pipe, int parentPid)
    {
        try { Shutdown(await Proxy.MachineProxyElevation.RunHelperAsync(pipe, parentPid)); }
        catch { Shutdown(5); }
    }
    private async Task ProbeMachineHelperAsync(string path)
    {
        try { await Proxy.MachineProxyElevation.ProbeToFileAsync(path); Shutdown(0); }
        catch { Shutdown(6); }
    }
}
