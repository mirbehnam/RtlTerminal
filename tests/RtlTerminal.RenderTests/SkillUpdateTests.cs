using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using RtlTerminal;
using RtlTerminal.Skills;

internal static partial class Program
{
    private static async Task CheckSkillUpdates()
    {
        var fixture = ChannelFixture();
        var sample = SkillIntegrity.Validate(fixture, fixture.Channel).Skills.First(e =>
            !SkillIntegrity.IsCppSkill(e) && e.Compatibility("codex") != "incompatible" &&
            e.Data.GetProperty("security").Text("reviewStatus") == "metadata-checked" &&
            e.LocalProfile is { Reviewed: true } && SkillInstallService.BlockReason(e) is null);
        var oldBytes = Encoding.UTF8.GetBytes("---\nname: " + sample.Name + "\ndescription: Update fixture\n---\nOriginal\n");
        var newBytes = Encoding.UTF8.GetBytes("---\nname: " + sample.Name + "\ndescription: Update fixture\n---\nUpdated\n");
        SkillBundle Bundle(byte[] bytes, char commit, char sourceCommit)
        {
            return RewriteSkillFile(fixture, "catalog.json", data =>
            {
                var entry = data["skills"]!.AsArray().Single(s => s!["id"]!.GetValue<string>() == sample.Id)!;
                var source = entry["source"]!;
                var hash = SkillIntegrity.Hash(bytes);
                var revision = new string(sourceCommit, 40);
                var file = new { path = "SKILL.md", type = "file", mode = "100644", size = bytes.Length, sha256 = hash, target = (string?)null };
                var tree = SkillIntegrity.TreeHash([JsonSerializer.SerializeToElement(file)]);
                source["commit"] = revision;
                source["contentHash"] = hash;
                source["integrity"] = JsonSerializer.SerializeToNode(new { algorithm = "sha256-tree-v1", scope = "skill-root",
                    entryPointHash = hash, contentId = tree, fileCount = 1, totalBytes = bytes.Length, symlinkCount = 0,
                    submoduleCount = 0, manifest = new[] { file }, externalPathReferences = Array.Empty<string>() });
                var license = entry["license"]!;
                var licensePath = sample.Source.Text("path") + "/SKILL.md";
                source["licensePath"] = licensePath;
                license["path"] = licensePath;
                license["url"] = sample.Source.Text("repository") + "/blob/" + revision + "/" + licensePath;
                license["verifiedCommit"] = revision;
                license["evidenceHash"] = hash;
                if (entry["identity"] is { } identity)
                {
                    identity["revisionId"] = revision;
                    identity["contentId"] = tree;
                }
                entry["security"]!["structuralValidation"]!["commit"] = revision;
                entry["security"]!["automatedScan"]!["commit"] = revision;
                var evidence = entry["localMode"]!["evidence"]!;
                evidence["commit"] = revision;
                evidence["contentId"] = tree;
                evidence["sources"] = JsonSerializer.SerializeToNode(new[] {
                    sample.Source.Text("repository") + "/blob/" + revision + "/" + sample.Source.Text("path") + "/SKILL.md" });
            }) with { Commit = new string(commit, 40) };
        }

        var oldBundle = Bundle(oldBytes, 'a', 'd');
        var newBundle = Bundle(newBytes, 'b', 'e');
        var metadataBundle = Bundle(newBytes, 'c', 'f');
        var root = Path.Combine(Path.GetTempPath(), "rtl-skill-update-tests-" + Guid.NewGuid().ToString("N"));
        var dataPath = Path.Combine(root, "data");
        var homePath = Path.Combine(root, "home");
        var project = Path.Combine(root, "project");
        Directory.CreateDirectory(project);
        try
        {
            var feed = new SkillFixtureTransport(oldBundle);
            using var catalog = new SkillCatalogService(Path.Combine(root, "cache"), feed, fixture.Channel);
            var content = new ContentTransport(oldBytes);
            var install = new SkillInstallService(content, dataPath, homePath);
            var oldCatalog = await catalog.RefreshAsync(default);
            var old = oldCatalog.Skills.Single(s => s.Id == sample.Id);
            var global = await install.InstallAsync(old, install.Target("shared")!, oldCatalog.Version, default);
            var local = await install.InstallAsync(old, install.Target("shared", project)!, oldCatalog.Version, default);
            await install.InstallAsync(old, install.Target("codex", project)!, oldCatalog.Version, default);
            async Task<SkillUpdatePlan> Plan(string destination) => (await install.PlanUpdatesAsync(await install.ReadAsync(default),
                catalog.Memory, default)).Single(p => p.Installed.Destination == destination);
            async Task AssertVersion(string destination, byte[] expected, string revision)
            {
                var records = (await install.ReadAsync(default)).Where(r => r.Destination == destination).ToArray();
                if (records.Length == 0 || records.Any(r => r.Revision != revision) ||
                    !(await File.ReadAllBytesAsync(Path.Combine(destination, "SKILL.md"))).SequenceEqual(expected))
                    throw new Exception("Update lost original files or inventory coherence.");
                foreach (var record in records) await install.VerifyAsync(record, default);
            }

            if ((await Plan(local.Destination)).State != SkillUpdateState.Current) throw new Exception("Current update state.");
            feed.CurrentFixture = newBundle;
            await catalog.RefreshAsync(default);
            install = new SkillInstallService(new ContentTransport(newBytes), dataPath, homePath);
            var planned = await Plan(local.Destination);
            if (planned.State != SkillUpdateState.Available || planned.Owners.Length != 2 ||
                SkillUpdatePlan.Evaluate(local, null, SkillDiskState.Verified) != SkillUpdateState.Unresolved ||
                SkillUpdatePlan.Evaluate(local with { SourceIdentity = "different" }, planned.Entry, SkillDiskState.Verified) != SkillUpdateState.Unresolved ||
                SkillUpdatePlan.Evaluate(local, planned.Entry! with { LocalProfile = null }, SkillDiskState.Verified) != SkillUpdateState.Blocked)
                throw new Exception("Incorrect update identity, review or grouping.");
            var deprecated = JsonNode.Parse(planned.Entry!.Data.GetRawText())!;
            deprecated["status"] = "deprecated";
            if (SkillUpdatePlan.Evaluate(local, new SkillEntry(JsonSerializer.SerializeToElement(deprecated)), SkillDiskState.Verified) != SkillUpdateState.Blocked)
                throw new Exception("Deprecated entry was eligible.");
            var extra = Path.Combine(local.Destination, "notes.txt");
            File.WriteAllText(extra, "keep");
            if ((await Plan(local.Destination)).State != SkillUpdateState.LocalConflict) throw new Exception("Extra file was ignored.");
            await RejectUpdate(() => install.ApplyUpdateAsync(planned, catalog, false, default));
            if (File.ReadAllText(extra) != "keep") throw new Exception("User notes were lost.");
            File.Delete(extra);
            var filePath = Path.Combine(local.Destination, "SKILL.md");
            File.WriteAllText(filePath, "edited");
            var fast = (await install.PlanUpdatesAsync(await install.ReadAsync(default), catalog.Memory, default, verifyDisk: false))
                .Single(p => p.Installed.Destination == local.Destination);
            if (fast.State != SkillUpdateState.Available || fast.Disk != SkillDiskState.Unverified)
                throw new Exception("Metadata preview must not read or certify edited skill bytes.");
            await RejectUpdate(() => install.ApplyUpdateAsync(fast, catalog, false, default));
            if (File.ReadAllText(filePath) != "edited") throw new Exception("Fast preview bypassed update protection.");

            await RejectUpdate(() => install.ApplyUpdateAsync(planned, catalog, false, default));
            if ((await Plan(local.Destination)).Disk != SkillDiskState.Modified) throw new Exception("Local edit was ignored.");
            File.Delete(filePath);
            if ((await Plan(local.Destination)).State != SkillUpdateState.LocalConflict) throw new Exception("Missing file was ignored.");
            File.WriteAllBytes(filePath, oldBytes);

            var bad = new SkillInstallService(new ContentTransport(oldBytes), dataPath, homePath);
            await RejectUpdate(() => bad.ApplyUpdateAsync(planned, catalog, false, default));
            await RejectUpdate(() => install.ApplyUpdateAsync(planned, catalog, false, default,
                checkpoint: stage => { if (stage == "journal") throw new SimulatedSkillUpdateCrash(); }), crash: true);
            var transactionRoot = Directory.GetDirectories(Path.GetDirectoryName(Path.GetDirectoryName(local.Destination)!)!, ".rtl-update-*").Single();
            var unknown = Path.Combine(transactionRoot, "new", "unknown.txt");
            File.WriteAllText(unknown, "preserve");
            await RejectUpdate(() => install.RecoverUpdatesAsync(default));
            if (File.ReadAllText(unknown) != "preserve") throw new Exception("Recovery touched an ambiguous tree.");
            await AssertVersion(local.Destination, oldBytes, old.Revision);
            File.Delete(unknown);
            await install.RecoverUpdatesAsync(default);
            foreach (var boundary in new[] { "journal", "backup", "publish", "inventory" })
            {
                using var stop = new CancellationTokenSource();
                await RejectUpdate(() => install.ApplyUpdateAsync(planned, catalog, false, stop.Token,
                    checkpoint: stage => { if (stage == boundary) throw new IOException("Injected boundary failure"); }));
                await AssertVersion(local.Destination, oldBytes, old.Revision);
                await RejectUpdate(() => install.ApplyUpdateAsync(planned, catalog, false, default,
                    checkpoint: stage => { if (stage == boundary) throw new SimulatedSkillUpdateCrash(); }), crash: true);
                var restarted = new SkillInstallService(new ContentTransport(newBytes), dataPath, homePath);
                await restarted.RecoverUpdatesAsync(default);
                await AssertVersion(local.Destination, oldBytes, old.Revision);
            }
            using (var stop = new CancellationTokenSource())
            {
                await RejectUpdate(() => install.ApplyUpdateAsync(planned, catalog, false, stop.Token,
                    checkpoint: stage => { if (stage == "publish") stop.Cancel(); }));
                await AssertVersion(local.Destination, oldBytes, old.Revision);
            }

            await RejectUpdate(() => install.ApplyUpdateAsync(planned, catalog, false, default,
                checkpoint: stage => { if (stage == "committed") throw new SimulatedSkillUpdateCrash(); }), crash: true);
            await install.RecoverUpdatesAsync(default);
            await AssertVersion(local.Destination, newBytes, planned.Entry.Revision);
            await AssertVersion(global.Destination, oldBytes, old.Revision);
            var updated = await Plan(local.Destination);
            if (updated.Previous?.Revision != old.Revision) throw new Exception("Previous revision is missing.");
            await install.ApplyUpdateAsync(updated, catalog, true, default);
            await AssertVersion(local.Destination, oldBytes, old.Revision);
            var concurrent = await Plan(local.Destination);
            await Task.WhenAll(install.ApplyUpdateAsync(concurrent, catalog, false, default),
                RejectUpdate(() => install.ApplyUpdateAsync(concurrent, catalog, false, default)));
            var stale = await Plan(global.Destination);
            feed.CurrentFixture = metadataBundle;
            await catalog.RefreshAsync(default);
            await RejectUpdate(() => install.ApplyUpdateAsync(stale, catalog, false, default));
            var metadata = await Plan(local.Destination);
            if (metadata.State != SkillUpdateState.MetadataOnly) throw new Exception("Commit-only revision was not recognized.");
            var beforeTime = File.GetLastWriteTimeUtc(filePath);
            await install.ApplyUpdateAsync(metadata, catalog, false, default);
            await AssertVersion(local.Destination, newBytes, metadata.Entry!.Revision);
            if (File.GetLastWriteTimeUtc(filePath) != beforeTime) throw new Exception("Metadata-only update replaced live files.");
            using var offline = new SkillCatalogService(Path.Combine(root, "cache"), new SkillFixtureTransport(metadataBundle) { Fail = true }, fixture.Channel);
            var cached = await offline.CachedAsync(default);
            var offlinePlans = await install.PlanUpdatesAsync(await install.ReadAsync(default), cached, default);
            if (offlinePlans.Single(p => p.Installed.Scope == "User").State != SkillUpdateState.Available)
                throw new Exception("Cached catalog did not support offline planning.");
            CheckUpdateViewOnSta(catalog, install);
            Console.WriteLine("PASS skill update states, shared roots, independent scopes, offline planning, stale consent, cancellation, atomic recovery and rollback");
        }
        finally { Directory.Delete(root, true); }
    }

    private static void CheckUpdateViewOnSta(SkillCatalogService catalog, SkillInstallService installs)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                AppTheme.Apply(AppThemeKind.Dark);
                foreach (var language in new[] { UiLanguage.English, UiLanguage.Persian, UiLanguage.Arabic })
                {
                    UiText.Select(language, false);
                    using var controller = new SkillLibraryController(catalog, installs);
                    using var view = new SkillLibraryView(controller);
                    var window = new Window { Width = 900, Height = 660, Content = view, ShowInTaskbar = false };
                    try
                    {
                        window.Show();
                        SkillsPump(() => controller.Catalog is not null && !controller.Busy);
                        Button Find(string key) => FindVisuals<Button>(view).FirstOrDefault(b => Equals(b.Content, UiText.Get(key))) ??
                            throw new Exception("Missing action " + key + " in " + language + ". " + controller.Error + " Buttons: " +
                                string.Join("|", FindVisuals<Button>(view).Select(b => b.Content)));
                        Find("Updates").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        SkillsPump(() => controller.UpdatesCheckedAt is not null && !controller.CheckingUpdates);
                        var checkbox = FindVisuals<CheckBox>(view).Single(c => Equals(c.Content, UiText.Get("Select for update")));
                        checkbox.IsChecked = true;
                        Find(language == UiLanguage.English ? "Update available" : language == UiLanguage.Arabic ? "Update all eligible" : "Update selected").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        SkillsPump(() =>
                        {
                            window.UpdateLayout();
                            return FindVisuals<Button>(view).Any(b => Equals(b.Content, UiText.Get("Confirm skill updates")));
                        });
                        if (!Find("Confirm skill updates").IsEnabled ||
                            !FindVisuals<TextBlock>(view).Any(t => t.Text.StartsWith(UiText.Get("Files changed"), StringComparison.Ordinal)))
                            throw new Exception("Localized skill update preview missing.");
                        if (language != UiLanguage.English && view.FlowDirection != FlowDirection.RightToLeft)
                            throw new Exception("Update view did not use RTL.");
                        if (language == UiLanguage.Arabic)
                        {
                            var target = controller.UpdatePlans.Single(plan => plan.CanUpdate).Entry!.Revision;
                            Find("Confirm skill updates").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            SkillsPump(() => controller.UpdateOutcomes.Length == 1 && !controller.Mutating &&
                                !controller.CheckingUpdates && controller.Installed.Any(r => r.Scope == "User" && r.Revision == target));
                            if (!controller.UpdateOutcomes[0].EndsWith(UiText.Get("Skill update committed"), StringComparison.Ordinal))
                                throw new Exception("The confirmed WPF operation did not publish successfully.");
                            var nav = (Panel)view.FindName("Navigation");
                            foreach (var index in new[] { 2, 0 })
                            {
                                var away = (Button)nav.Children[index];
                                var updates = (Button)nav.Children[3];
                                SkillsPump(() => updates.IsEnabled && Equals(updates.Content, UiText.Get("Updates")));
                                away.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                                SkillsPump(() => away.IsEnabled && away.Content is string);
                                updates.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                                SkillsPump(() => !controller.CheckingUpdates && controller.UpdatePlans.Length > 0 && updates.Content is string);
                                if (controller.UpdatePlans.Any(p => p.Installed.Scope == "User" && p.CanUpdate) ||
                                    FindVisuals<Button>(view).Any(b => Equals(b.Content, UiText.Get("Update available"))))
                                    throw new Exception("A committed update reappeared after changing tabs.");
                                if (Find("Update all eligible").IsEnabled)
                                    throw new Exception("Update all offered an already committed revision.");
                            }
                                                        SkillsPump(() => !controller.CheckingUpdates);
                            var persisted = installs.ReadAsync(default).GetAwaiter().GetResult();
                            if (persisted.Any(r => r.Scope == "User" && r.Revision != target))
                                throw new Exception("Updated revision was not persisted to inventory.");

                        }
                    }
                    finally { window.Close(); }
                }
            }
            catch (Exception ex) { error = ex; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(50))) throw new TimeoutException("Localized skill update UI checks timed out.");
        if (error is not null) throw new Exception("Localized skill update UI checks failed.", error);
        Console.WriteLine("PASS WPF skill update preview in English, Persian and Arabic and confirmed update publication");
    }

    private static async Task RejectUpdate(Func<Task> attempt, bool crash = false)
    {
        try { await attempt(); }
        catch (SimulatedSkillUpdateCrash) when (crash) { return; }
        catch (Exception ex) when (!crash && ex is IOException or InvalidDataException or OperationCanceledException or HttpRequestException) { return; }
        throw new Exception("An unsafe or interrupted skill update was reported as successful.");
    }
}
