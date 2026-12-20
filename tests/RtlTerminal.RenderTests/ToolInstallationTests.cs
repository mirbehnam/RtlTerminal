using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using RtlTerminal;
using RtlTerminal.AI;
using RtlTerminal.Downloads;
using RtlTerminal.Tools;

internal static partial class Program
{
    private static byte[] ToolArchive(params (string Path, byte[] Bytes, int Attributes)[] entries)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
            foreach (var item in entries)
            {
                var entry = zip.CreateEntry(item.Path, CompressionLevel.NoCompression);
                entry.ExternalAttributes = item.Attributes;
                using var output = entry.Open(); output.Write(item.Bytes);
            }
        return buffer.ToArray();
    }
    private static async Task CheckToolInstallations()
    {
        var root = Path.Combine(Path.GetTempPath(), "rtl-tool-installs-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var bin = Path.Combine(root, "bin"); Directory.CreateDirectory(bin);
            await File.WriteAllTextAsync(Path.Combine(bin, "winget.exe"), "not executed");
            var probe = new DoctorToolProbe((path, args, _, _) => Task.FromResult((0,
                Path.GetFileNameWithoutExtension(path) is "ffmpeg" or "ffprobe" ? "ffmpeg version 7.1.0" : "1.10.0", false)), () => bin, () => bin, false);
            var detection = new ToolDetectionService(probe, Path.Combine(root, "detections"), () => bin);
            var installer = new ToolInstallationService(detection, Path.Combine(root, "managed"),
                downloadFactory: () => throw new Exception("A command-provider fixture attempted a real download."),
                publishPaths: _ => throw new Exception("A fixture attempted to modify real PATH."));
            var plan = await installer.PlanAsync(ToolRegistry.Find("ffmpeg")!, "Windows", root, default);
            if (plan.Command is null || !plan.Command.Arguments.SequenceEqual(["install", "--id", "Gyan.FFmpeg", "--exact", "--source", "winget"]))
                throw new Exception("FFmpeg plan must install the one reviewed shared distribution.");
            var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var commands = 0;
            async Task<CommandResult> Host(CommandPlan actual, CancellationToken ct)
            {
                Interlocked.Increment(ref commands); reached.TrySetResult(); await release.Task.WaitAsync(ct);
                await File.WriteAllTextAsync(Path.Combine(bin, "ffmpeg.exe"), "not executed", ct);
                await File.WriteAllTextAsync(Path.Combine(bin, "ffprobe.exe"), "not executed", ct);
                return new(0, false);
            }
            var first = installer.InstallAsync(plan, Host, null, default);
            await reached.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var second = installer.InstallAsync(plan with { Tool = ToolRegistry.Find("ffprobe")! }, Host, null, default);
            release.TrySetResult();
            var installed = await Task.WhenAll(first, second);
            if (commands != 1 || installed.Any(r => !r.Verified || r.Components.Length != 2))
                throw new Exception("Concurrent FFmpeg/FFprobe requests installed the shared package twice or skipped component verification.");
            try { await installer.PlanAsync(ToolRegistry.Find("ffmpeg")!, "Windows", root, default); throw new Exception("Redundant installation was offered."); }
            catch (InvalidOperationException) { }
            File.Delete(Path.Combine(bin, "ffprobe.exe"));
            var partialFfmpeg = await installer.PlanAsync(ToolRegistry.Find("ffmpeg")!, "Windows", root, default);
            var missingProbe = await installer.PlanAsync(ToolRegistry.Find("ffprobe")!, "Windows", root, default);
            if (!partialFfmpeg.Portable || !missingProbe.Portable || partialFfmpeg.Command is not null || missingProbe.Command is not null)
                throw new Exception("A missing FFprobe tried an already-installed WinGet package instead of repairing the shared distribution.");
            await File.WriteAllTextAsync(Path.Combine(bin, "ffprobe.exe"), "not executed");
            try { await installer.PlanAsync(ToolRegistry.Find("ffmpeg")!, "Ubuntu", root, default); throw new Exception("Windows installer was offered to WSL."); }
            catch (NotSupportedException) { }
            try { await installer.PlanAsync(ToolRegistry.Find("jq")! with { Name = "untrusted" }, "Windows", root, default); throw new Exception("Remote definition created an installer."); }
            catch (NotSupportedException) { }
            try { await installer.PlanAsync(ToolRegistry.Find("agent-browser")!, "Windows", root, default); throw new Exception("npm installation ignored missing Node.js."); }
            catch (NotSupportedException) { }
            File.Delete(Path.Combine(bin, "ffprobe.exe"));
            var componentRepair = await installer.PlanAsync(ToolRegistry.Find("ffprobe")!, "Windows", root, default, preferPortable: true);
            if (!componentRepair.Portable || componentRepair.Command is not null)
                throw new Exception("Doctor cannot repair a missing FFprobe through the verified shared distribution.");
            var partial = await installer.PlanAsync(ToolRegistry.Find("ffmpeg")!, "Windows", root, default);
            if (!partial.Portable) throw new Exception("Partial FFmpeg must use the component repair provider.");
            // Command-result semantics use a separate missing tool. A partial media
            // distribution now correctly selects verified direct repair instead.
            var commandOnly = await installer.PlanAsync(ToolRegistry.Find("jq")!, "Windows", root, default);
            var unverified = await installer.InstallAsync(commandOnly, (_, _) => Task.FromResult(new CommandResult(0, false)), null, default);
            if (unverified.Verified || unverified.Components.Any(c => c.Verified))
                throw new Exception("Exit zero marked an absent executable as installed.");
            var failed = await installer.InstallAsync(commandOnly, (_, _) => Task.FromResult(new CommandResult(2, false)), null, default);
            if (failed.Verified || failed.ExitCode != 2) throw new Exception("A failed package command reported verified success.");
            var cancelled = await installer.InstallAsync(commandOnly, (_, _) => Task.FromResult(new CommandResult(null, true)), null, default);
            if (!cancelled.Cancelled || cancelled.Verified || cancelled.Components.Any(c => c.Verified) ||
                !(await detection.ObserveAsync("ffmpeg", "Windows", true, default, force: true)).Verified)
                throw new Exception("Cancellation lost actual installed state.");
            var archiveBytes = ToolArchive(("ffmpeg-test/bin/ffmpeg.exe", "fixture"u8.ToArray(), 0), ("ffmpeg-test/bin/ffprobe.exe", "fixture"u8.ToArray(), 0), ("ffmpeg-test/LICENSE.txt", "fixture license"u8.ToArray(), 0));
            var hash = Convert.ToHexString(SHA256.HashData(archiveBytes)); var network = 0;
            var portableRoot = Path.Combine(root, "portable"); var portableBin = Path.Combine(portableRoot, "ffmpeg-distribution", "bin");
            var portableProbe = new DoctorToolProbe((_, _, _, _) => Task.FromResult((0, "ffmpeg version 7.1.0", false)), () => portableBin, () => portableBin, false);
            var portableDetection = new ToolDetectionService(portableProbe, Path.Combine(root, "portable-observations"), () => portableBin);
            DownloadService Factory() => new(new HttpClient(new DownloadFixture((request, _) =>
            {
                Interlocked.Increment(ref network);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(request.RequestUri!.AbsolutePath.EndsWith(".sha256") ? Encoding.ASCII.GetBytes(hash) : archiveBytes) });
            })));
            string[]? published = null;
            var portableInstaller = new ToolInstallationService(portableDetection, portableRoot, Factory, Path.Combine(root, "artifact-cache"), paths => published = paths);
            var portablePlan = await portableInstaller.PlanAsync(ToolRegistry.Find("ffprobe")!, "Windows", root, default, preferPortable: true);
            var portable = await portableInstaller.InstallAsync(portablePlan, (_, _) => throw new Exception("Portable install created a command process."), null, default);
            if (!portable.Verified || network != 2 || !File.Exists(Path.Combine(portableBin, "ffmpeg.exe")) || !File.Exists(Path.Combine(portableBin, "ffprobe.exe")))
                throw new Exception("Controlled portable installation did not verify both components from one archive.");
            await File.WriteAllTextAsync(Path.Combine(bin, "ffprobe.exe"), "broken FFprobe fixture");
            var brokenProbe = new DoctorToolProbe((file, _, _, _) => Task.FromResult(
                Path.GetFileName(file).Equals("ffprobe.exe", StringComparison.OrdinalIgnoreCase)
                    ? (unchecked((int)0xC0000135u), "", false)
                    : (0, "version 9.1", false)), () => bin, () => bin, false);
            var brokenDetector = new ToolDetectionService(brokenProbe, Path.Combine(root, "broken-cache"), () => bin);
            var repair = await new ToolInstallationService(brokenDetector, portableRoot)
                .PlanAsync(ToolRegistry.Find("ffprobe")!, "Windows", root, default);
            if (!repair.Portable || repair.Command is not null)
                throw new Exception("A broken FFprobe with WinGet available must use the built-in downloader.");
            if (published is not { Length: 2 } || published.Any(path => !File.Exists(path)) ||
                DoctorPathRepair.PrioritizeDirectories("C:\\old;C:\\new;C:\\keep", ["C:\\new"]) != "C:\\new;C:\\old;C:\\keep")
                throw new Exception("Installed package PATH publication must include both executables and prioritize without duplicates.");
            var archive = Path.Combine(root, "unsafe.zip");
            foreach (var (name, attributes) in new[] { ("../escape.exe", 0), ("C:/escape.exe", 0), ("root/CON.txt", 0), ("root/link", unchecked((int)0xA0000000)) })
            {
                await File.WriteAllBytesAsync(archive, ToolArchive((name, "fixture"u8.ToArray(), attributes)));
                var target = Path.Combine(root, "refused");
                try { await PortableToolArchive.InstallAsync(archive, target, ["ffmpeg.exe", "ffprobe.exe"], default); throw new Exception("Unsafe archive accepted: " + name); }
                catch (InvalidDataException) { }
                if (Directory.Exists(target) || Directory.EnumerateDirectories(root, ".staging-*").Any()) throw new Exception("Failed extraction published files or leaked staging.");
            }
            await File.WriteAllBytesAsync(archive, ToolArchive(("root/A.txt", [], 0), ("root/a.TXT", [], 0)));
            try { await PortableToolArchive.InstallAsync(archive, Path.Combine(root, "collision"), ["ffmpeg.exe"], default); throw new Exception("Case-collision accepted."); }
            catch (InvalidDataException) { }
            Console.WriteLine("PASS tool install plans, prerequisite refusal, no WSL installers, package serialization, independent verification, cancellation and no exit-code-only success");
            Console.WriteLine("PASS controlled direct FFmpeg/FFprobe download, published hash, safe staging, no command execution, traversal/reserved/link/collision refusal and rollback");
        }
        finally { Directory.Delete(root, true); }
    }
    private sealed class InterruptedDownload(byte[] bytes) : MemoryStream(bytes)
    {
        private bool emitted;
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (emitted) throw new IOException("Simulated connection interruption.");
            emitted = true; return base.ReadAsync(buffer[..Math.Min(buffer.Length, 8)], ct);
        }
    }
    private static async Task CheckArtifactResume()
    {
        await CheckChromiumArchiveRoot();
        var root = Path.Combine(Path.GetTempPath(), "rtl-resume-" + Guid.NewGuid().ToString("N"));
        var data = "a resumed artifact must never mix revisions"u8.ToArray();
        var hash = Convert.ToHexString(SHA256.HashData(data)); var calls = 0;
        var policy = new DownloadPolicy("resume-fixture", ["fixtures.invalid"]) { Retries = 0 };
        var request = new DownloadRequest(new("https://fixtures.invalid/archive"), policy, 1024, data.Length, hash);
        using var http = new HttpClient(new DownloadFixture((message, _) =>
        {
            var first = Interlocked.Increment(ref calls) == 1;
            if (!first && (message.Headers.Range?.Ranges.Single().From != 8 || message.Headers.IfRange?.EntityTag?.Tag != "\"version-1\""))
                throw new Exception("Resume did not use a pinned strong ETag and exact offset.");
            var response = new HttpResponseMessage(first ? HttpStatusCode.OK : HttpStatusCode.PartialContent)
            { Content = first ? new StreamContent(new InterruptedDownload(data)) : new ByteArrayContent(data[8..]) };
            response.Headers.ETag = new EntityTagHeaderValue("\"version-1\"");
            response.Content.Headers.ContentLength = first ? data.Length : data.Length - 8;
            if (!first) response.Content.Headers.ContentRange = new ContentRangeHeaderValue(8, data.Length - 1, data.Length);
            return Task.FromResult(response);
        }));
        using var service = new DownloadService(http); var cache = new ArtifactCache(service, root);
        try
        {
            try { using var fail = await cache.FetchAsync(request, "resume", "1", default); throw new Exception("Interrupted transfer succeeded."); }
            catch (IOException) { }
            using (var resumed = await cache.FetchAsync(request, "resume", "1", default))
                if (!File.ReadAllBytes(resumed.Path).SequenceEqual(data) || calls != 2 || !resumed.PublishedHashVerified)
                    throw new Exception("Resumed artifact failed byte integrity.");
            Console.WriteLine("PASS shared artifact resume uses pinned SHA-256, strong ETag, exact Content-Range and verified final bytes");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    private static async Task CheckChromiumArchiveRoot()
    {
        var root = Directory.CreateTempSubdirectory("rtl-browser-archive-").FullName;
        try
        {
            var archive = Path.Combine(root, "chrome.zip");
            await File.WriteAllBytesAsync(archive, ToolArchive(("chrome-headless-shell-win64/chrome-headless-shell.exe", "fixture"u8.ToArray(), 0)));
            var target = Path.Combine(root, "installed");
            var verified = false;
            await PortableToolArchive.InstallAsync(archive, target, ["chrome-headless-shell.exe"], default,
                "chrome-headless-shell-win64", (path, _) =>
                {
                    if (!File.Exists(Path.Combine(path, "chrome-headless-shell.exe"))) throw new Exception("Browser verification saw the wrong root.");
                    verified = true; return Task.CompletedTask;
                });
            if (!verified || !File.Exists(Path.Combine(target, "chrome-headless-shell.exe"))) throw new Exception("Top-level Chromium directory was rejected.");
            try
            {
                await PortableToolArchive.InstallAsync(archive, Path.Combine(root, "rejected"), ["chrome-headless-shell.exe"], default,
                    "chrome-headless-shell-win64", (_, _) => throw new InvalidDataException("fixture integrity rejection"));
                throw new Exception("Failed integrity verification was published.");
            }
            catch (InvalidDataException) { }
            if (Directory.Exists(Path.Combine(root, "rejected"))) throw new Exception("Unverified browser was published.");
            Console.WriteLine("PASS top-level Chromium archive, verification before publication and failed-integrity rollback");
        }
        finally { Directory.Delete(root, true); }
    }
}
