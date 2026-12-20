using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using RtlTerminal;
using RtlTerminal.AI;
using RtlTerminal.Downloads;
using RtlTerminal.Tools;

internal static partial class Program
{
    private sealed class DownloadFixture(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => send(request, ct);
    }
    private static async Task CheckToolInfrastructure()
    {
        // This test creates WPF controls before its first await.
        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        AppTheme.Apply(AppThemeKind.Dark);
        var before = (ToolActivity.RegistryBuilds, ToolActivity.DetectionReads, ToolActivity.DetectionProbes, ToolActivity.DownloadServices, ToolActivity.DownloadRequests, ToolActivity.DownloadDiskReads);
        var window = new MainWindow(); window.Close();
        if (before != (ToolActivity.RegistryBuilds, ToolActivity.DetectionReads, ToolActivity.DetectionProbes, ToolActivity.DownloadServices, ToolActivity.DownloadRequests, ToolActivity.DownloadDiskReads))
            throw new Exception("MainWindow startup activated tool or download infrastructure.");
        await CheckCppToolDetection();
        var tools = ToolRegistry.All;
        if (tools.Select(t => t.Id).Distinct().Count() != tools.Count || ToolRegistry.Suggested.Count() < 30 || ToolRegistry.Suggested.Select(t => t.Category).Distinct().Count() != 8)
            throw new Exception("Tool registry must provide distinct stable identities and eight useful categories including 3D.");
        if (ToolRegistry.Find("ffprobe")!.Package != ToolRegistry.Find("ffmpeg")!.Package || ToolRegistry.Find("uv")!.Package != ToolRegistry.Find("uvx")!.Package ||
            ToolRegistry.ForDependency("system-tool/ffprobe")?.Id != "ffprobe" || ToolRegistry.ForDependency("untrusted/execute-me") is not null)
            throw new Exception("Registry package components or reviewed dependency mappings are incorrect.");
        foreach (var tool in tools)
            if (!Uri.TryCreate(tool.Website, UriKind.Absolute, out var uri) || uri.Scheme != "https" || tool.VersionArguments.Length == 0)
                throw new Exception("Tool definitions require evidence and explicit version contracts.");
        var root = Path.Combine(Path.GetTempPath(), "rtl-tools-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var aliases = Path.Combine(root, "Microsoft", "WindowsApps"); Directory.CreateDirectory(aliases);
            await File.WriteAllBytesAsync(Path.Combine(aliases, "magick.exe"), []);
            await File.WriteAllBytesAsync(Path.Combine(aliases, "python.exe"), []);
            var aliasCalls = 0;
            var aliasProbe = new DoctorToolProbe((_, arguments, _, _) =>
            {
                aliasCalls++;
                if (!arguments.SequenceEqual(["-version"])) throw new Exception("Packaged ImageMagick needs its real version command.");
                return Task.FromResult((0, "Version: ImageMagick 7.1.2-37 Q16-HDRI", false));
            }, () => aliases, () => aliases, false);
            var packaged = await aliasProbe.ProbeAsync("imagemagick", "Windows", true, null, default);
            var pythonStub = await aliasProbe.ProbeAsync("python", "Windows", true, null, default);
            if (!packaged.Runnable || packaged.Version is null || pythonStub.Found || aliasCalls != 1)
                throw new Exception($"Packaged alias regression: found={packaged.Found}, runnable={packaged.Runnable}, version={packaged.Version}; pythonFound={pythonStub.Found}; calls={aliasCalls}.");
            var calls = 0;
            await File.WriteAllTextAsync(Path.Combine(root, "ffmpeg.exe"), "not executed");
            var probe = new DoctorToolProbe(async (_, args, _, ct) =>
            {
                Interlocked.Increment(ref calls); await Task.Delay(20, ct);
                if (!args.SequenceEqual(["-version"])) throw new Exception("FFmpeg version syntax changed.");
                return (0, "ffmpeg version 7.1.0", false);
            }, () => root, () => root, false);
            var identity = "A";
            var detector = new ToolDetectionService(probe, Path.Combine(root, "detections"), () => identity);
            var first = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => detector.ObserveAsync("ffmpeg", "Windows", true, default)));
            if (calls != 1 || first.Any(r => !r.Verified)) throw new Exception("Tool detection did not coalesce executable verification.");
            var cached = await detector.ObserveAsync("ffmpeg", "Windows", true, default);
            if (!cached.Cached || calls != 1) throw new Exception("Shared detection cache missed a verified result.");
            var persistent = new ToolDetectionService(probe, Path.Combine(root, "detections"), () => identity);
            if (!(await persistent.ObserveAsync("ffmpeg", "Windows", true, default)).Cached || calls != 1) throw new Exception("Persistent detection cache was not reused.");
            var missingComponent = await detector.ObserveAsync("ffprobe", "Windows", true, default);
            if (missingComponent.Result.Found || missingComponent.State != ToolState.NotInstalled) throw new Exception("FFprobe was inferred from FFmpeg.");
            await CheckMediaHealthAsync(root);
            identity = "B"; await detector.ObserveAsync("ffmpeg", "Windows", true, default);
            if (calls != 2) throw new Exception("PATH context change reused a stale tool result.");
            await detector.InvalidateAsync(["ffmpeg"], default); await detector.ObserveAsync("ffmpeg", "Windows", true, default);
            if (calls != 3) throw new Exception("Package verification did not invalidate detection.");
            await File.WriteAllTextAsync(Path.Combine(root, "ffmpeg.exe"), "changed file identity");
            await detector.ObserveAsync("ffmpeg", "Windows", true, default);
            if (calls != 4) throw new Exception("Executable changes did not invalidate cached verification.");
            var policy = new DownloadPolicy("fixture-v1", ["fixtures.invalid"]) { Retries = 0 };
            var data = Encoding.UTF8.GetBytes("verified fixture content");
            var hash = Convert.ToHexString(SHA256.HashData(data));
            var request = new DownloadRequest(new("https://fixtures.invalid/file"), policy, 1024, data.Length, hash);
            var network = 0;
            using var http = new HttpClient(new DownloadFixture(async (_, ct) =>
            {
                Interlocked.Increment(ref network); await Task.Delay(25, ct);
                return new(HttpStatusCode.OK) { Content = new ByteArrayContent(data) };
            }));
            using var download = new DownloadService(http);
            var cache = new ArtifactCache(download, Path.Combine(root, "downloads"), new(4096, TimeSpan.FromDays(1), TimeSpan.FromHours(1)));
            var artifacts = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => cache.FetchAsync(request, "sample", "1", default)));
            try
            {
                if (network != 1 || artifacts.Any(a => !a.PublishedHashVerified) || !File.ReadAllBytes(artifacts[0].Path).SequenceEqual(data))
                    throw new Exception("Artifact downloads were duplicated or integrity was not verified.");
            }
            finally { foreach (var artifact in artifacts) artifact.Dispose(); }
            using (var hit = await cache.FetchAsync(request, "sample", "1", default))
                if (!hit.FromCache || network != 1) throw new Exception("Verified artifact cache was not reused.");
            var cachedPath = artifacts[0].Path;
            await File.WriteAllTextAsync(cachedPath, "tampered");
            using (var repaired = await cache.FetchAsync(request, "sample", "1", default))
                if (network != 2 || repaired.FromCache) throw new Exception("Corrupt cached artifact was trusted.");
            await ExpectDownloadError(() => download.GetBytesAsync(request with { MaximumBytes = 1, ExpectedSize = null }, default), DownloadErrorKind.Size);
            await ExpectDownloadError(() => download.GetBytesAsync(request with { Source = new("http://fixtures.invalid/file") }, default), DownloadErrorKind.InvalidSource);
            await ExpectDownloadError(() => download.GetBytesAsync(request with { Source = new("https://other.invalid/file") }, default), DownloadErrorKind.InvalidSource);
            await ExpectDownloadError(() => download.GetBytesAsync(request with { Sha256 = new string('0', 64) }, default), DownloadErrorKind.Integrity);
            using var redirects = new DownloadService(new HttpClient(new DownloadFixture((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect)
                { Headers = { Location = new Uri("https://evil.invalid/file") } }))));
            await ExpectDownloadError(() => redirects.GetBytesAsync(request, default), DownloadErrorKind.InvalidSource);
            var rateCalls = 0;
            using var limits = new DownloadService(new HttpClient(new DownloadFixture((_, _) => Task.FromResult(
                Interlocked.Increment(ref rateCalls) == 1 ? new HttpResponseMessage(HttpStatusCode.TooManyRequests) : new(HttpStatusCode.OK) { Content = new ByteArrayContent(data) }))));
            var rateResult = await limits.GetBytesAsync(request with { Policy = policy with { Retries = 1 } }, default);
            if (rateCalls != 2 || !rateResult.Bytes.SequenceEqual(data)) throw new Exception("Bounded rate-limit retry failed.");
            using var slow = new DownloadService(new HttpClient(new DownloadFixture(async (_, ct) => { await Task.Delay(5000, ct); return new(HttpStatusCode.OK); })));
            await ExpectDownloadError(() => slow.GetBytesAsync(request with { Policy = policy with { HeaderTimeout = TimeSpan.FromMilliseconds(30) } }, default), DownloadErrorKind.Timeout);
            using var cancel = new CancellationTokenSource(5);
            var retained = cache.FetchAsync(request, "cancellation", "1", default);
            try { using var cancelled = await cache.FetchAsync(request, "cancellation", "1", cancel.Token); throw new Exception("Cancelled caller completed."); }
            catch (OperationCanceledException) { }
            using var survivor = await retained;
            if (!survivor.PublishedHashVerified) throw new Exception("One consumer cancelled another consumer's transfer.");
            await cache.ClearAsync(default); // Active artifact leases are preserved by Windows sharing rules.
            if (!File.Exists(survivor.Path)) throw new Exception("Clearing cache deleted a leased artifact.");
            Console.WriteLine("PASS tool registry, reviewed mappings, independent FFprobe, context/persistent cache, single-flight and invalidation");
            Console.WriteLine("PASS shared downloads: HTTPS origins, redirects, bounds, SHA-256, corruption, atomic cache, rate limit, timeout, cancellation and leased cleanup");
        }
        finally { Directory.Delete(root, true); }
    }

    private static async Task CheckMediaHealthAsync(string root)
    {
        var broken = Directory.CreateDirectory(Path.Combine(root, "broken-media")).FullName;
        var working = Directory.CreateDirectory(Path.Combine(root, "working-media")).FullName;
        await File.WriteAllTextAsync(Path.Combine(broken, "ffprobe.exe"), "broken fixture");
        var path = broken;
        var probe = new DoctorToolProbe((file, _, _, _) => Task.FromResult(
            file.StartsWith(broken, StringComparison.OrdinalIgnoreCase)
                ? (unchecked((int)0xC0000135u), "", false)
                : (0, "ffprobe version 9.1", false)), () => path, () => path, false);
        var detector = new ToolDetectionService(probe, Path.Combine(root, "media-cache"), () => path);
        var service = new DiagnosticService(cache: new DoctorCache(Path.Combine(root, "doctor-media-cache")),
            checks: [new MediaToolsHealthCheck(detector)], toolProbe: probe);
        var report = await service.ScanAsync("Windows", DiagnosticScanMode.Quick, root);
        var result = report.Results.Single(r => r.Id == "media-health.ffprobe");
        if (result.Status != DiagnosticStatus.Failed || result.Summary != DoctorToolProbe.MissingDllError)
            throw new Exception("Quick Scan missed the broken FFprobe or its loader error.");
        await File.WriteAllTextAsync(Path.Combine(working, "ffprobe.exe"), "working fixture");
        path += ";" + working;
        report = await service.ScanAsync("Windows", DiagnosticScanMode.Quick, root);
        result = report.Results.Single(r => r.Id == "media-health.ffprobe");
        if (result.Status != DiagnosticStatus.Warning || result.TargetPath != Path.Combine(broken, "ffprobe.exe"))
            throw new Exception("A working fallback hid the broken PATH entry.");
        path = working;
        File.Delete(Path.Combine(working, "ffprobe.exe"));
        await File.WriteAllTextAsync(Path.Combine(working, "ffmpeg.exe"), "working fixture");
        report = await service.ScanAsync("Windows", DiagnosticScanMode.Quick, root);
        result = report.Results.Single(r => r.Id == "media-health.ffprobe");
        if (result.Status != DiagnosticStatus.Failed || result.Summary != "Missing package component")
            throw new Exception("Doctor omitted the repairable missing FFprobe component.");
        Console.WriteLine("PASS Doctor quick scan reports a missing-DLL FFprobe and names the broken first PATH copy");
    }

    private static async Task ExpectDownloadError(Func<Task> operation, DownloadErrorKind kind)
    {
        try { await operation(); throw new Exception("Expected download error: " + kind); }
        catch (DownloadException ex) when (ex.Kind == kind) { }
    }
}
