using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace RtlTerminal.AI;

internal sealed class AgentManager : IDisposable
{
    private static readonly Lazy<AgentManager> shared = new(() => new AgentManager());
    internal static AgentManager Shared => shared.Value;
    internal event Action? Changed;
    private AgentSnapshot[] published = [];
    internal IReadOnlyList<AgentSnapshot> MemorySnapshot => Volatile.Read(ref published);
    private int preparationStarted;
    private void Publish()
    {
        Volatile.Write(ref published, memory.Values.ToArray());
        foreach (var callback in Changed?.GetInvocationList() ?? [])
            try { ((Action)callback)(); }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("AI cache observer: {0}", ex.GetType().Name); }
    }
    internal async Task PrepareOnceAsync(CancellationToken ct)
    {
        if (Interlocked.Exchange(ref preparationStarted, 1) != 0) return;
        await RefreshLocalAsync(false, ct).ConfigureAwait(false);
    }
    internal async Task RefreshLocalAsync(bool force, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(25));
        var cached = await CachedAsync("Windows", deadline.Token).ConfigureAwait(false);
        AgentProcesses.LocalPreparation.Value = true;
        try
        {
        foreach (var definition in providers.Select(p => p.Definition))
        {
            deadline.Token.ThrowIfCancellationRequested();
            var prior = cached.FirstOrDefault(s => s.Id == definition.Id);
            if (prior?.Installations.Any(i => !AgentProcesses.IsLocalPath(i.Path)) == true) continue;
            // Previously verified files need only inexpensive local validation here.
            // Live re-detection happens on page refresh or explicit launch.
            if (!force && prior is { State: AgentState.NotInstalled } && DateTimeOffset.UtcNow - prior.Checked < TimeSpan.FromMinutes(5)) continue;
            if (!force && prior?.Installations.Any(i => i.Runnable) == true && prior.Installations.Where(i => i.Runnable).All(i => File.Exists(i.Path))) continue;
            await DetectAsync(definition.Id, "Windows", prior?.Installations.FirstOrDefault()?.Path, deadline.Token).ConfigureAwait(false);
        }
        }
        finally { AgentProcesses.LocalPreparation.Value = false; }
    }
    private readonly IAgentProvider[] providers;
    private readonly string cacheFile;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> detectionGates = new();
    private static readonly ConcurrentDictionary<string, byte> jobs = new();
    private static readonly SemaphoreSlim probeSlots = new(2, 2);
    private readonly Dictionary<string, AgentSnapshot> memory = new();
    private bool cacheLoaded;
    private readonly Func<HttpClient> httpFactory;
    private static string Key(string id, string environment) => environment + ":" + id;
    private static bool Valid(AgentSnapshot? s) => s is not null && Enum.IsDefined(s.State) && s.Environment is { Length: > 0 and < 128 } &&
        !s.Environment.Any(char.IsControl) && s.Installations is { Length: <= 16 } && s.Installations.All(i => i is not null &&
            i.Path is { Length: > 0 and < 32768 } && !i.Path.Any(char.IsControl) &&
            (s.Environment == "Windows" ? Path.IsPathFullyQualified(i.Path) : i.Path.StartsWith('/')) &&
            i.Method is { Length: > 0 and < 128 } && (i.Version is null || i.Version.Length < 80));
    internal AgentManager(string? directory = null, IAgentProvider[]? providers = null, Func<HttpClient>? httpFactory = null)
    {
        this.providers = providers ?? AgentCatalog.All.Select(d => (IAgentProvider)new LocalAgentProvider(d)).ToArray();
        this.httpFactory = httpFactory ?? (() => new HttpClient());
        cacheFile = Path.Combine(directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RtlTerminal", "Cache", "AI"), "agents-v4.json");
    }
    internal async Task<AgentSnapshot[]> CachedAsync(string environment, CancellationToken ct)
    {
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!cacheLoaded)
            {
                Interlocked.Increment(ref AiActivity.CacheReads);
                try
                {
                    if (File.Exists(cacheFile) && new FileInfo(cacheFile).Length <= 262144)
                    {
                        var entries = JsonSerializer.Deserialize<AgentSnapshot[]>(await File.ReadAllTextAsync(cacheFile, ct));
                        foreach (var item in (entries ?? []).Take(50))
                            if (Valid(item) && providers.Any(p => p.Definition.Id == item.Id))
                                memory[Key(item.Id, item.Environment)] = item;
                    }
                }
                catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { System.Diagnostics.Trace.TraceWarning("AI cache: {0}", ex.GetType().Name); }
                cacheLoaded = true;
                Publish();
            }
            return memory.Values.Where(s => s.Environment == environment).ToArray();
        }
        finally { gate.Release(); }
    }
    internal async Task<AgentSnapshot> DetectAsync(string id, string environment, string? custom, CancellationToken ct)
    {
        var requested = DateTimeOffset.UtcNow;
        var single = detectionGates.GetOrAdd(Key(id, environment) + ":" + custom, _ => new SemaphoreSlim(1, 1));
        await single.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (memory.TryGetValue(Key(id, environment), out var existing) && existing.Checked >= requested &&
                    (custom is null || existing.Installations.Any(i => i.Path == custom))) return existing;
            }
            finally { gate.Release(); }
            return await DetectCoreAsync(id, environment, custom, ct).ConfigureAwait(false);
        }
        finally { single.Release(); }
    }
    private async Task<AgentSnapshot> DetectCoreAsync(string id, string environment, string? custom, CancellationToken ct)
    {
        var provider = providers.Single(p => p.Definition.Id == id);
        AgentSnapshot result;
        try
        {
            await probeSlots.WaitAsync(ct).ConfigureAwait(false);
            try { result = await Task.Run(() => provider.DetectAsync(environment, custom, ct), ct).ConfigureAwait(false); }
            finally { probeSlots.Release(); }
            if (!Valid(result) || result.Id != id || result.Environment != environment) throw new InvalidDataException("Agent provider returned an invalid snapshot.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("AI provider {0}: {1}", id, ex.GetType().Name);
            result = new(id, environment, AgentState.Unknown, [], DateTimeOffset.UtcNow, "Detection failed: " + ex.GetType().Name);
        }
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (memory.TryGetValue(Key(id, environment), out var old))
            {
                if (AgentProcesses.LocalPreparation.Value)
                    result = result with { Installations = result.Installations.Select(i => old.Installations.FirstOrDefault(p => p.Path == i.Path && p.Version == i.Version && p.Method == i.Method) is { } prior
                        ? i with { DoctorSupported = prior.DoctorSupported, UpdateSupported = prior.UpdateSupported } : i).ToArray() };
                if (result.Installations.Any(i => old.Installations.Any(p => p.Path == i.Path && p.Method == i.Method)))
                    result = result with { LatestVersion = old.LatestVersion, LatestChecked = old.LatestChecked, LatestSource = old.LatestSource };
            }
            memory[Key(id, environment)] = result;
            Publish();
            var directory = Path.GetDirectoryName(cacheFile)!;
            try
            {
                Directory.CreateDirectory(directory);
                await WriteCacheAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { System.Diagnostics.Trace.TraceWarning("AI cache write: {0}", ex.GetType().Name); }
        }
        finally { gate.Release(); }
        return result;
    }
    internal async Task<string?> LatestAsync(AgentDefinition definition, CancellationToken ct, bool force = false, AgentInstallation? installation = null)
    {
        var metadataUrl = AgentUpdates.MetadataUrl(definition, installation);
        var source = definition.Id == "claude" && installation?.Method == "WinGet" ? "WinGet" : (installation?.Method ?? "Default") + (definition.Id == "opencode" ? ":" + installation?.PackageId : "");
        if (metadataUrl is null) return null;
        string? cached = null;
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var prior = memory.Values.FirstOrDefault(s => s.Id == definition.Id && s.LatestVersion is not null && s.LatestSource == source);
            cached = prior?.LatestVersion;
            if (!force && prior?.LatestChecked is { } checkedAt && DateTimeOffset.UtcNow - checkedAt < TimeSpan.FromHours(1)) return cached;
        }
        finally { gate.Release(); }
        Interlocked.Increment(ref AiActivity.NetworkRequests);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            string version;
            if (source == "WinGet")
            {
                var winget = AgentProcesses.Find("winget").FirstOrDefault() ?? throw new IOException("WinGet is unavailable.");
                var output = await AgentProcesses.RunAsync(winget, ["show", "--id", "Anthropic.ClaudeCode", "--exact", "--source", "winget", "--versions", "--disable-interactivity"], timeout.Token);
                version = output.Code == 0 ? System.Text.RegularExpressions.Regex.Matches(output.Text, @"(?m)^\s*(\d+\.\d+\.\d+)\s*$").Select(m => m.Groups[1].Value)
                    .OrderByDescending(v => Version.Parse(v)).FirstOrDefault() ?? throw new IOException("WinGet version information is unavailable.") : throw new IOException("WinGet version query failed.");
            }
            else
            {
            using var client = httpFactory();
            client.DefaultRequestHeaders.UserAgent.ParseAdd("RtlTerminal-AIAgents/1.0");
            using var response = await client.GetAsync(metadataUrl, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var data = new MemoryStream(); var buffer = new byte[4096]; int read;
            while ((read = await stream.ReadAsync(buffer, timeout.Token)) != 0)
            { if (data.Length + read > (definition.Id == "antigravity" ? 2097152 : 262144)) throw new IOException("Metadata exceeds limit."); await data.WriteAsync(buffer.AsMemory(0, read), timeout.Token); }
            version = AgentUpdates.ParseMetadata(definition, data.ToArray(), installation) ?? throw new IOException("Invalid version metadata.");
            }
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                foreach (var key in memory.Keys.ToArray())
                    if (memory[key].Id == definition.Id) memory[key] = memory[key] with { LatestVersion = version, LatestChecked = DateTimeOffset.UtcNow, LatestSource = source };
                Publish();
                Directory.CreateDirectory(Path.GetDirectoryName(cacheFile)!);
                await WriteCacheAsync(ct).ConfigureAwait(false);
            }
            finally { gate.Release(); }
            return version;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("AI latest {0}: {1}", definition.Id, ex.GetType().Name); return cached; }
    }
    internal static async Task<string?> NpmPrefixAsync(CancellationToken ct)
    {
        var npm = await Task.Run(() => AgentProcesses.Find("npm").FirstOrDefault(), ct).ConfigureAwait(false);
        if (npm is null) return null;
        var result = await AgentProcesses.RunAsync(npm, ["prefix", "--global"], ct).ConfigureAwait(false);
        var prefix = result.Text.Trim();
        return result.Code == 0 && Path.IsPathFullyQualified(prefix) && !prefix.Any(char.IsControl) ? Path.TrimEndingDirectorySeparator(prefix) : null;
    }
    internal static async Task ValidateUpdaterAsync(AgentDefinition definition, AgentInstallation? selected, CancellationToken ct)
    {
        if (definition.Id != "claude" || selected?.Method != "WinGet") return;
        var winget = await Task.Run(() => AgentProcesses.Find("winget").FirstOrDefault(), ct).ConfigureAwait(false) ?? throw new IOException("WinGet is unavailable.");
        var result = await AgentProcesses.RunAsync(winget, ["list", "--id", "Anthropic.ClaudeCode", "--exact", "--disable-interactivity"], ct).ConfigureAwait(false);
        if (result.Code != 0 || !result.Text.Contains("Anthropic.ClaudeCode", StringComparison.Ordinal))
            throw new IOException("The selected Claude installation could not be confirmed by WinGet. Refresh installation.");
    }
    internal static CommandPlan Plan(AgentDefinition definition, AgentSnapshot snapshot, AgentInstallation? selected, AgentAction action, string workingDirectory, string? verifiedNpmPrefix = null)
    {
        if (action == AgentAction.Doctor) return AgentDoctor.Plan(definition, snapshot, selected);
        if (!Directory.Exists(workingDirectory)) throw new IOException("The working directory no longer exists.");
        if (action == AgentAction.Install && (snapshot.State != AgentState.NotInstalled || snapshot.Installations.Length != 0))
            throw new NotSupportedException("Install is available only after confirming that the agent is not installed.");
        if (snapshot.Environment != "Windows" && action == AgentAction.Install) return AgentWslInstall.Plan(definition, snapshot, workingDirectory);
        if (snapshot.Environment != "Windows") throw new NotSupportedException("WSL update and removal are not verified by this adapter. Use the official instructions in a WSL terminal.");
        if (action == AgentAction.Uninstall && AgentRemoval.Supports(definition, selected))
            return AgentRemoval.Plan(definition, selected!, workingDirectory);
        if (action == AgentAction.Uninstall && definition.Id == "claude" && selected?.Method == "WinGet")
        {
            var winget = AgentProcesses.Find("winget").FirstOrDefault() ?? throw new IOException("WinGet is unavailable.");
            return new(Guid.NewGuid(), winget, ["uninstall", "--id", "Anthropic.ClaudeCode", "--exact"], workingDirectory, "Windows", "Uninstalling: Claude Code", "WinGet");
        }
        if (action == AgentAction.Update && definition.Id == "claude" && selected?.Method == "WinGet")
        {
            if (!AgentUpdates.Supports(definition, snapshot, selected, action)) throw new NotSupportedException("The update is not confirmed in WinGet.");
            var winget = AgentProcesses.Find("winget").FirstOrDefault() ?? throw new IOException("WinGet is unavailable.");
            return new(Guid.NewGuid(), winget, ["upgrade", "--id", "Anthropic.ClaudeCode", "--exact", "--source", "winget"], workingDirectory, "Windows", "Updating: Claude Code", "WinGet");
        }
        if (action == AgentAction.Update && selected is { Method: "Native", Runnable: true } && definition.Id is "claude" or "mimo")
        {
            if (!AgentUpdates.Supports(definition, snapshot, selected, action) || !File.Exists(selected.Path)) throw new NotSupportedException("The native updater could not be verified.");
            return new(Guid.NewGuid(), selected.Path, [definition.Id == "claude" ? "update" : "upgrade"], workingDirectory, "Windows", "Updating: " + definition.Name, "Native");
        }
        if (definition.Id == "antigravity")
        {
            if (action == AgentAction.Update && selected is { Method: "Native", Runnable: true } && File.Exists(selected.Path) && AgentUpdates.Available(snapshot, selected))
                return new(Guid.NewGuid(), selected.Path, ["update"], workingDirectory, "Windows", "Updating: " + definition.Name, "Native");
            if (action == AgentAction.Install && snapshot.Installations.Length == 0)
            {
                const string installer = "$ErrorActionPreference='Stop'; try { Invoke-RestMethod -Uri 'https://antigravity.google/cli/install.ps1' | Invoke-Expression; if ($LASTEXITCODE) { exit $LASTEXITCODE }; exit 0 } catch { Write-Error $_; exit 1 }";
                return new(Guid.NewGuid(), AgentProcesses.PowerShell, ["-NoProfile", "-Command", installer], workingDirectory, "Windows", "Installing: " + definition.Name, "Official Google installer (downloads and executes install.ps1)");
            }
            throw new NotSupportedException("This Antigravity operation is not verified for the selected installation. Use its official documentation.");
        }
        var packageId = definition.Id == "opencode"
            ? action == AgentAction.Install ? definition.Package : selected?.Method == "npm" && selected.PackageId is "@opencode/cli" or "opencode-ai" ? selected.PackageId : null
            : definition.Package;
        if (packageId is null) throw new NotSupportedException("Use the official standalone Windows installation instructions.");
        if (action != AgentAction.Install && selected?.Method != "npm") throw new NotSupportedException("Installation method is unknown. Update and removal are disabled to avoid modifying the wrong installation.");
        var npm = AgentProcesses.Find("npm").FirstOrDefault() ?? throw new NotSupportedException("npm is missing. Install the documented prerequisites first.");
        // A mutation must target the same prefix as the verified shim.
        if (selected?.Method == "npm" && !string.Equals(verifiedNpmPrefix, Path.GetDirectoryName(selected.Path), StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("The selected installation and npm use different prefixes. Use its original package manager.");
        var verb = action == AgentAction.Uninstall ? "uninstall" : "install";
        var arguments = new List<string> { verb, "--global", packageId + (verb == "install" ? "@latest" : "") };
        if (action == AgentAction.Reinstall) arguments.Add("--force");
        var title = action switch { AgentAction.Install => "Installing", AgentAction.Update => "Updating", AgentAction.Uninstall => "Uninstalling", _ => "Reinstalling" };
        return new(Guid.NewGuid(), npm, arguments.ToArray(), workingDirectory, "Windows", title + ": " + definition.Name, "npm");
    }
    private async Task WriteCacheAsync(CancellationToken ct)
    {
        var entries = memory.Values.OrderByDescending(s => s.Checked).Take(50).ToList();
        var json = JsonSerializer.Serialize(entries);
        while (System.Text.Encoding.UTF8.GetByteCount(json) > 262144 && entries.Count > 0)
        { entries.RemoveAt(entries.Count - 1); json = JsonSerializer.Serialize(entries); }
        var temporary = cacheFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, json, ct).ConfigureAwait(false);
            File.Move(temporary, cacheFile, true);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { System.Diagnostics.Trace.TraceWarning("AI cache cleanup: {0}", ex.GetType().Name); }
        }
    }
    internal bool TryBegin(string id, string environment) => jobs.TryAdd(Key(id, environment), 0);
    internal void End(string id, string environment) => jobs.TryRemove(Key(id, environment), out _);
    public void Dispose() { /* No dedicated workers or timers. In-flight callers own cancellation. */ }
}
