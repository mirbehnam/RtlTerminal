using System.Text;

namespace RtlTerminal.AI;

internal static class DoctorGitInstaller
{
    internal static CommandPlan Plan(string? winget, string directory)
    {
        var plan = winget is not null
            ? new CommandPlan(Guid.NewGuid(), winget, ["install", "--id", "Git.Git", "--exact", "--source", "winget"], directory, "Windows", "Installing: Git for Windows", "WinGet")
            : new CommandPlan(Guid.NewGuid(), TerminalCommandEnvironment.PowerShell,
                ["-NoProfile", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(OfficialInstaller))], directory, "Windows", "Installing: Git for Windows", "Official Git for Windows installer");
        return plan with { Verify = async ct =>
        {
            await Tools.ToolDetectionService.Shared.InvalidateAsync(["git"], ct).ConfigureAwait(false);
            var git = (await Tools.ToolDetectionService.Shared.ObserveAsync("git", "Windows", true, ct, force: true).ConfigureAwait(false)).Result;
            return git.Found && git.Runnable && git.Version is not null;
        } };
    }
    internal const string OfficialInstaller = """
$ErrorActionPreference='Stop'
[Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
$arch=[Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
if ($arch -notin @('X64','Arm64')) { throw 'Unsupported Windows architecture.' }
$suffix=if ($arch -eq 'Arm64') {'arm64'} else {'64-bit'}
Write-Host 'Finding the official Git for Windows installer...'
$release=Invoke-RestMethod -Uri 'https://api.github.com/repos/git-for-windows/git/releases/latest' -Headers @{'User-Agent'='RtlTerminal'} -TimeoutSec 30
$asset=$release.assets | Where-Object { $_.name -match ('^Git-[0-9][0-9.]*-'+$suffix+'\.exe$') } | Select-Object -First 1
if (!$asset) { throw 'No compatible official Git installer was found.' }
$url=[Uri]$asset.browser_download_url
if ($url.Scheme -ne 'https' -or $url.Host -ne 'github.com' -or !$url.AbsolutePath.StartsWith('/git-for-windows/git/releases/download/')) { throw 'Unexpected installer source.' }
if ($asset.digest -notmatch '^sha256:[a-fA-F0-9]{64}$') { throw 'The official release did not provide an installer SHA256 digest.' }
$folder=Join-Path ([IO.Path]::GetTempPath()) ('RtlTerminal-Git-'+[Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($folder) | Out-Null
$file=Join-Path $folder $asset.name
try {
    Write-Host ('Downloading '+$asset.name+'...')
    Invoke-WebRequest -UseBasicParsing -Uri $url.AbsoluteUri -OutFile $file -TimeoutSec 600
    $stream=[IO.File]::OpenRead($file); $sha=[Security.Cryptography.SHA256]::Create()
    try { $actual=([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-','') } finally { $stream.Dispose(); $sha.Dispose() }
    if ($actual -ne $asset.digest.Substring(7)) { throw 'Git installer SHA256 verification failed.' }
    if ((Get-AuthenticodeSignature -LiteralPath $file).Status -ne 'Valid') { throw 'Git installer signature verification failed.' }
    Write-Host 'Verified installer. Installing Git for Windows...'
    $process=Start-Process -FilePath $file -ArgumentList @('/SILENT','/NORESTART','/SP-') -Wait -PassThru
    exit $process.ExitCode
} finally {
    if ([IO.File]::Exists($file)) { [IO.File]::Delete($file) }
    if ([IO.Directory]::Exists($folder)) { [IO.Directory]::Delete($folder, $false) }
}
""";
}
