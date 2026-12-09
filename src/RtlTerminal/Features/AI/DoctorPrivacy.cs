using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using RtlTerminal.Proxy;

namespace RtlTerminal.AI;

internal static class DoctorPrivacy
{
    private static readonly (Regex Pattern, string Replacement)[] SecretPatterns =
    [
        (new Regex(@"(?i)\b(bearer\s+)[A-Za-z0-9._\-+/=]{8,}", RegexOptions.CultureInvariant), "$1[redacted]"),
        (new Regex(@"\b(sk-(?:proj-|ant-[a-z0-9]+-)?[A-Za-z0-9_-]{12,})\b", RegexOptions.CultureInvariant), "[redacted-key]"),
        (new Regex(@"\b(AIza[0-9A-Za-z_-]{20,})\b", RegexOptions.CultureInvariant), "[redacted-key]"),
        (new Regex(@"\b(gh[pousr]_[A-Za-z0-9_]{16,})\b", RegexOptions.CultureInvariant), "[redacted-token]"),
        (new Regex(@"(?im)((?:password|passwd|secret|token|authorization|api[-_]?key|access[-_]?token|session[-_]?token|_authToken)\s*[=:]\s*""?)[^\r\n""]+", RegexOptions.CultureInvariant), "$1[redacted]")
    ];

    [return: NotNullIfNotNull(nameof(text))]
    internal static string? Sanitize(string? text, bool anonymizePaths = false)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var result = ProxyDiagnostics.Sanitize(text);
        foreach (var (pattern, replacement) in SecretPatterns)
            result = pattern.Replace(result, replacement);
        if (anonymizePaths)
            result = AnonymizeUserIdentity(result);
        return result;
    }

    internal static string? SanitizePathForCache(string? path) =>
        string.IsNullOrEmpty(path) ? path : ProxyDiagnostics.Sanitize(path);

    internal static string AnonymizeUserIdentity(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var result = text;
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(localAppData))
            result = result.Replace(localAppData, "%LOCALAPPDATA%", StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(appData))
            result = result.Replace(appData, "%APPDATA%", StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(userProfile))
            result = result.Replace(userProfile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);

        var user = Environment.UserName;
        if (!string.IsNullOrWhiteSpace(user))
        {
            result = Regex.Replace(result, @"(/home/)" + Regex.Escape(user) + @"(?=/|\b)", "$1<user>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            result = Regex.Replace(result, @"(?i)(C:\\Users\\)" + Regex.Escape(user) + @"(?=\\|\b)", "$1<user>", RegexOptions.CultureInvariant);
            result = Regex.Replace(result, @"\b" + Regex.Escape(user) + @"\b", "<user>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
        var machine = Environment.MachineName;
        if (!string.IsNullOrWhiteSpace(machine) && machine.Length >= 3)
            result = Regex.Replace(result, @"\b" + Regex.Escape(machine) + @"\b", "<machine>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return result;
    }
}

internal static class DoctorReportBuilder
{
    internal static string BuildMarkdown(DiagnosticReportSnapshot snapshot, bool anonymize = true)
    {
        var summary = snapshot.Summary;
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "unknown";
        var sb = new StringBuilder();
        sb.AppendLine("# RTL Terminal — AI Setup Doctor Diagnostic Report");
        sb.AppendLine();
        sb.AppendLine($"- **RTL Terminal:** {version}");
        sb.AppendLine($"- **OS:** {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
        sb.AppendLine($"- **Target Environment:** {Clean(snapshot.Environment, anonymize)}");
        sb.AppendLine($"- **Scan Mode:** {snapshot.Mode}");
        sb.AppendLine($"- **Checked At (UTC):** {snapshot.CompletedAt:yyyy-MM-dd HH:mm:ss}Z");
        sb.AppendLine($"- **Overall Status:** {DiagnosticMetadata.StatusLabel(summary.OverallStatus)}{(snapshot.Cancelled ? " (Cancelled)" : "")}");
        sb.AppendLine($"- **Summary:** Passed={summary.Passed}, Warnings={summary.Warning}, Failed={summary.Failed}, Optional={summary.Optional}, Unknown={summary.Unknown}, NotChecked={summary.NotChecked}");
        sb.AppendLine();

        foreach (var group in snapshot.Results.GroupBy(r => r.Category))
        {
            sb.AppendLine($"## {DiagnosticMetadata.CategoryLabel(group.Key)}");
            sb.AppendLine();
            foreach (var item in group)
            {
                var freshness = item.FromCache ? (item.IsStale ? " [cached-stale]" : " [cached]") : "";
                sb.AppendLine($"- **[{DiagnosticMetadata.StatusLabel(item.Status)}]** {Clean(item.Title, anonymize)}{freshness}: {Clean(item.Summary, anonymize)}");
                if (!string.IsNullOrWhiteSpace(item.Version))
                    sb.AppendLine($"  - Version: `{Clean(item.Version, anonymize)}`");
                if (!string.IsNullOrWhiteSpace(item.TargetPath))
                    sb.AppendLine($"  - Path: `{Clean(item.TargetPath, anonymize)}`");
                if (!string.IsNullOrWhiteSpace(item.AffectedComponent))
                    sb.AppendLine($"  - Affected: {Clean(item.AffectedComponent, anonymize)}");
                if (!string.IsNullOrWhiteSpace(item.Impact))
                    sb.AppendLine($"  - Impact: {Clean(item.Impact, anonymize)}");
                if (!string.IsNullOrWhiteSpace(item.Details))
                    sb.AppendLine($"  - Details: {Clean(item.Details, anonymize)!.Replace("\r\n", " ").Replace("\n", " ")}");
                foreach (var rem in item.SafeRemediations)
                    sb.AppendLine($"  - Suggested Fix ({rem.Kind}): {Clean(rem.Title, anonymize)} — {Clean(rem.Summary, anonymize)}");
            }
            sb.AppendLine();
        }
        return sb.ToString().TrimEnd() + "\n";
    }

    [return: NotNullIfNotNull(nameof(value))]
    private static string? Clean(string? value, bool anonymize) =>
        DoctorPrivacy.Sanitize(value, anonymize);
}
