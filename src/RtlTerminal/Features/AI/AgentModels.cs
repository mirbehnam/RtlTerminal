using System.IO;

namespace RtlTerminal.AI;

internal enum AgentState { Unknown, NotInstalled, Installed, UpdateAvailable, Unavailable }
internal enum AgentOperation { Idle, Detecting, Installing, Updating, Uninstalling, Verifying, Failed, Cancelled, Diagnosing, Unverified }
internal enum AgentAction { Install, Update, Doctor, Uninstall, Reinstall }
internal record AgentDefinition(string Id, string Name, string Publisher, string Description,
    string Command, string? Package, string Website, string Docs, string Repository, string Prerequisites);
internal record AgentInstallation(string Path, string? Version, string Method, bool Runnable, bool UpdateSupported = false, string? PackageId = null, bool VersionFromPackage = false, bool DoctorSupported = false);
internal record AgentSnapshot(string Id, string Environment, AgentState State, AgentInstallation[] Installations,
    DateTimeOffset Checked, string? Diagnostic = null, string? LatestVersion = null, DateTimeOffset? LatestChecked = null, string? LatestSource = null);
internal static class AgentCatalog
{
    internal static readonly AgentDefinition[] All =
    [
        new("codex", "OpenAI Codex CLI", "OpenAI", "Coding assistance in your terminal", "codex", "@openai/codex",
            "https://openai.com/codex/", "https://developers.openai.com/codex/cli", "https://github.com/openai/codex", "Node.js and npm; an OpenAI account or API access"),
        new("claude", "Claude Code", "Anthropic", "An agent for coding and development workflows", "claude", "@anthropic-ai/claude-code",
            "https://claude.com/product/claude-code", "https://code.claude.com/docs/en/setup", "https://github.com/anthropics/claude-code", "Node.js 22+ and npm for this adapter; Git for Windows recommended; Anthropic access"),
        new("opencode", "OpenCode", "Anomaly", "An open source coding agent for multiple models", "opencode", null,
            "https://opencode.ai", "https://opencode.ai/docs/", "https://github.com/anomalyco/opencode", "Official standalone Windows binary; automatic Windows package-manager installation is not supported by current upstream docs"),
        new("antigravity", "Antigravity CLI", "Google", "Google's agentic coding terminal", "agy", null,
            "https://antigravity.google", "https://antigravity.google/docs/getting-started/?tab=cli", "", "Windows 10/11 x64 or supported platform; Google account. Install runs Google's official PowerShell installer after confirmation. Updates use agy update. Published releases may roll out gradually."),
        new("mimo", "MiMo Code", "Xiaomi MiMo", "A terminal coding agent built on OpenCode", "mimo", "@mimo-ai/cli",
            "https://mimo.xiaomi.com/mimocode", "https://mimo.mi.com/docs/en-US/tokenplan/integration/mimo-code", "https://github.com/XiaomiMiMo/MiMo-Code", "Node.js and npm; MiMo or another supported model provider")
    ];
}

// Read only by tests/diagnostics; no timers, disk access or initialization at application startup.
internal static class AiActivity
{
    internal static int Views, Detections, CacheReads, NetworkRequests, Processes, DoctorScans;
}
