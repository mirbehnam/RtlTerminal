using System.IO;

namespace RtlTerminal.AI;

internal static class AgentWslInstall
{
    internal static string? Package(string id) => id switch
    {
        "codex" => "@openai/codex",
        "claude" => "@anthropic-ai/claude-code",
        "mimo" => "@mimo-ai/cli",
        "opencode" => "@opencode/cli",
        _ => null
    };

    internal static CommandPlan Plan(AgentDefinition definition, AgentSnapshot snapshot, string workingDirectory)
    {
        var package = Package(definition.Id) ?? throw new NotSupportedException("This agent has no verified WSL installation adapter. See the official installation instructions in Details.");
        if (snapshot.Environment == "Windows" || snapshot.State != AgentState.NotInstalled || snapshot.Installations.Length != 0)
            throw new NotSupportedException("Installation requires a confirmed absent agent in the selected WSL distribution.");
        var script = "set -eu; command -v node >/dev/null 2>&1 && command -v npm >/dev/null 2>&1 || { printf '%s\\n' 'Node.js and npm are required in this WSL distribution. Install the prerequisites, then retry. No dependencies were installed automatically.' >&2; exit 127; }; exec npm install --global '" + package + "@latest'";
        return new(Guid.NewGuid(), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "wsl.exe"),
            ["--distribution", snapshot.Environment, "--cd", "~", "--exec", "sh", "-lc", script], workingDirectory,
            snapshot.Environment, "Installing: " + definition.Name, "npm in selected WSL distribution; requires Node.js/npm and a writable global prefix; no sudo");
    }
}
