using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RtlTerminal.AI;
using RtlTerminal.Downloads;
using RtlTerminal.Skills;
using RtlTerminal.Tools;

internal static partial class Program
{
    private static async Task CheckSkillArchiveAndMediaRecovery()
    {
        var root = Directory.CreateTempSubdirectory("rtl-skill-archive-").FullName;
        try
        {
            var template = SkillIntegrity.Validate(ChannelFixture(), "catalog-v2").Skills.Single(SkillIntegrity.IsCppSkill);
            var bytes = Encoding.UTF8.GetBytes("---\nname: code-to-video-cpp\ndescription: controlled source\n---\n");
            var node = JsonNode.Parse(template.Data.GetRawText())!;
            var hash = SkillIntegrity.Hash(bytes);
            var entry = JsonSerializer.SerializeToElement(new { path = "SKILL.md", type = "file", mode = "100644", size = bytes.Length, sha256 = hash, target = (string?)null });
            node["source"]!["contentHash"] = hash;
            node["source"]!["integrity"] = JsonSerializer.SerializeToNode(new { algorithm = "sha256-tree-v1", scope = "skill-root", entryPointHash = hash,
                contentId = SkillIntegrity.TreeHash([entry]), fileCount = 1, totalBytes = bytes.Length, symlinkCount = 0, submoduleCount = 0, manifest = new[] { entry } });
            node["license"]!["path"] = template.Source.Text("path") + "/SKILL.md";
            var skill = new SkillEntry(JsonSerializer.SerializeToElement(node));
            var prefix = "cpp-3d-styles-" + skill.Revision + "/" + skill.Source.Text("path") + "/SKILL.md";
            var archive = ToolArchive((prefix, bytes, 0));
            var requests = 0;
            using var download = new DownloadService(new HttpClient(new DownloadFixture((request, _) =>
            {
                requests++;
                if (request.RequestUri!.AbsoluteUri != "https://codeload.github.com/petergpt/cpp-3d-styles/zip/" + skill.Revision)
                    throw new Exception("Unpinned archive origin.");
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(archive) });
            })));
            var content = new Dictionary<string, byte[]>(); var cache = Path.Combine(root, "cache");
            await SkillArchiveContent.LoadAsync(download, skill, content, default, cacheDirectory: cache);
            await SkillArchiveContent.LoadAsync(download, skill, content, default, cacheDirectory: cache);
            await SkillArchiveContent.LoadAsync(download, skill, new(), default, cacheDirectory: cache);
            if (requests != 1 || content.Count != 1 || !content.Values.Single().SequenceEqual(bytes)) throw new Exception("Archive content/cache reuse failed.");
            foreach (var broken in new[] { ToolArchive((prefix, new byte[bytes.Length], 0)), ToolArchive((prefix, bytes, unchecked((int)0xA1FF0000))),
                ToolArchive((prefix, bytes, 0), (prefix, bytes, 0)), ToolArchive(("../outside", bytes, 0)) })
            {
                using var invalid = new DownloadService(new HttpClient(new DownloadFixture((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(broken) }))));
                var target = new Dictionary<string, byte[]>();
                try { await SkillArchiveContent.LoadAsync(invalid, skill, target, default, cacheDirectory: Path.Combine(root, Guid.NewGuid().ToString("N"))); throw new Exception("Unsafe archive accepted."); }
                catch (InvalidDataException) { }
                if (target.Count != 0) throw new Exception("Failed archive published partial content.");
            }
            using (var stop = new CancellationTokenSource())
            {
                stop.Cancel();
                try { await SkillArchiveContent.LoadAsync(download, skill, new(), stop.Token, cacheDirectory: cache); throw new Exception("Cancelled archive continued."); }
                catch (OperationCanceledException) { }
            }
            var bin = Directory.CreateDirectory(Path.Combine(root, "bin")).FullName;
            await File.WriteAllTextAsync(Path.Combine(bin, "ffprobe.exe"), "inert fixture");
            var probes = 0;
            var probe = new DoctorToolProbe((_, _, _, _) => Task.FromResult(++probes == 1 ? (-1, "", true) : (0, "ffprobe version 9.1", false)), () => bin, () => bin, false);
            var detector = new ToolDetectionService(probe, Path.Combine(root, "detections"), () => bin);
            var requirements = new SkillRequirementService(testProbe: (id, run, minimum, ct) => detector.ProbeAsync(id, "Windows", run, minimum, ct),
                testRecheck: (id, run, minimum, ct) => detector.ProbeAsync(id, "Windows", run, minimum, ct, force: true));
            var deps = new SkillPackDependencies(requirements: requirements);
            var dependency = new PackDependency("probe", "system-tool/ffprobe", "FFprobe", "", [], null, "");
            var failed = await deps.CheckAsync(dependency, null, default);
            var cached = await deps.CheckAsync(dependency, null, default);
            var recovered = await deps.RecheckAsync(dependency, null, default);
            if (failed.State != SkillRequirementState.Unknown || cached.State != SkillRequirementState.Unknown || recovered.State != SkillRequirementState.Passed || probes != 2)
                throw new Exception("A cached transient FFprobe failure blocked an explicit fresh recheck.");
            Console.WriteLine("PASS reviewed pinned archive, per-file hashes, warm cache/batch reuse, symlink/duplicate/traversal/tamper refusal, cancellation and transient FFprobe recheck recovery");
        }
        finally { Directory.Delete(root, true); }
    }
}
