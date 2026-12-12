using System.IO;
using System.Threading.Channels;
using RtlTerminal.Skills;

internal static partial class Program
{
    private static async Task CheckSkillMaintenance()
    {
        var root = Directory.CreateTempSubdirectory("rtl-skill-maintenance-").FullName;
        try
        {
            var path = Path.Combine(root, "pack-status-cache.json");
            var key = "sha256:" + new string('a', 64);
            var cache = new SkillPackStatusCache(path);
            await cache.LoadAsync(default);
            if (File.Exists(path) || cache.Installed(key)) throw new Exception("Empty badge cache caused writes or false installed status.");
            await cache.SetAsync(key, true, default);
            var reopened = new SkillPackStatusCache(path); await reopened.LoadAsync(default);
            if (!reopened.Installed(key)) throw new Exception("Installed pack status did not survive reopening.");
            await reopened.SetAsync(key, false, default);
            var removed = new SkillPackStatusCache(path); await removed.LoadAsync(default);
            if (removed.Installed(key)) throw new Exception("A missing installation remained in the persistent badge cache.");
            await File.WriteAllTextAsync(path, "{"); await removed.LoadAsync(default);
            if (removed.Installed(key)) throw new Exception("Corrupt badge cache introduced installed status.");

            var ticks = Channel.CreateUnbounded<bool>(); var waits = 0;
            var fixture = SkillFixture(); var transport = new SkillFixtureTransport(fixture);
            using var catalog = new SkillCatalogService(Path.Combine(root, "catalog"), transport);
            var store = new SkillInstallService(transport, Path.Combine(root, "data"), Path.Combine(root, "home"));
            using var controller = new SkillLibraryController(catalog, store, waitForMaintenance: async ct =>
            { Interlocked.Increment(ref waits); await ticks.Reader.ReadAsync(ct); });
            if (waits != 0 || controller.MaintenanceCompletion is not null || transport.Requests != 0)
                throw new Exception("Maintenance began before explicit library use.");
            var initial = SkillIntegrity.Validate(fixture); var pack = initial.Packs[0];
            var catalogProperty = typeof(SkillLibraryController).GetProperty("Catalog", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            catalogProperty.SetValue(controller, initial);
            var packKey = controller.PackStatusKey(pack, null);
            var priorStatus = new SkillPackStatusCache(store.PackStatusCachePath);
            await priorStatus.SetAsync(packKey, true, default); catalogProperty.SetValue(controller, null);
            var sawCachedBadge = false;
            controller.Changed += () => sawCachedBadge |= controller.Catalog is not null && controller.CachedPackInstalled(pack, null);
            await controller.LoadAsync();
            if (!sawCachedBadge || controller.CachedPackInstalled(pack, null))
                throw new Exception("Cached status was not shown before background verification or stale installed status was retained.");
            if (waits != 1) throw new Exception("Opening the library did not schedule exactly one maintenance loop.");
            var count = transport.Requests; var content = controller.Catalog!.ContentId; var skills = controller.Catalog.Skills;
            async Task Tick(int expected)
            {
                ticks.Writer.TryWrite(true);
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                while (Volatile.Read(ref waits) < expected) await Task.Delay(5, deadline.Token);
            }
            await Tick(2);
            if (transport.Requests <= count || controller.Catalog!.ContentId != content || !ReferenceEquals(controller.Catalog.Skills, skills))
                throw new Exception("Hourly refresh failed or rebuilt unchanged catalog data.");
            transport.CurrentFixture = RewriteSkillFile(fixture, "catalog.json", j => j["skills"]![0]!["description"] = "Hourly refreshed catalog description") with { Commit = new string('d', 40) };
            await Tick(3);
            var updated = controller.Catalog!.ContentId;
            if (updated == content || controller.Catalog.Skills[0].Description != "Hourly refreshed catalog description")
                throw new Exception("A valid hourly catalog update was not published.");
            transport.Fail = true; await Tick(4);
            if (controller.Catalog!.ContentId != updated || controller.Error is null) throw new Exception("Failed background refresh lost last known good data.");
            controller.Dispose(); await controller.MaintenanceCompletion!;
            if (!controller.MaintenanceCompletion.IsCompletedSuccessfully) throw new Exception("Tab closure did not stop its maintenance loop cleanly.");
            Console.WriteLine("PASS persistent pack status, eviction/corruption, lazy hourly scheduler, unchanged catalog reuse, failed-refresh preservation and cancellation on tab close");
        }
        finally { Directory.Delete(root, true); }
    }
}
