using System.Text;

namespace RtlTerminal.AI;

internal static class DoctorNpmInstaller
{
    internal static CommandPlan Plan(string? winget, string directory)
    {
        var plan = winget is not null
            ? new CommandPlan(Guid.NewGuid(), winget, ["install", "--id", Tools.ToolRegistry.NodeLtsId, "--exact", "--source", "winget", "--force"],
                directory, "Windows", "Installing: npm and Node.js LTS", "WinGet")
            : new CommandPlan(Guid.NewGuid(), TerminalCommandEnvironment.PowerShell,
                ["-NoProfile", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(OfficialInstaller))],
                directory, "Windows", "Installing: npm and Node.js LTS", "Official nodejs.org MSI (SHA256 and signature verified)");
        return plan with { Verify = async ct =>
        {
            await Tools.ToolDetectionService.Shared.InvalidateAsync(["node", "npm"], ct).ConfigureAwait(false);
            var result = (await Tools.ToolDetectionService.Shared.ObserveAsync("npm", "Windows", true, ct, force: true).ConfigureAwait(false)).Result;
            return result.Found && result.Runnable && result.Version is not null;
        } };
    }

    // Provider-owned code. Remote metadata chooses only a validated version and
    // architecture on the fixed official HTTPS host; it never supplies commands.
    internal const string OfficialInstaller = """
$ErrorActionPreference='Stop'
[Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
$arch=[System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()
if ($arch -notin @('x64','arm64')) { throw 'Unsupported Windows architecture for this installer.' }
Write-Host 'Finding the official Node.js LTS installer (includes npm)...'
$releases=Invoke-RestMethod -Uri 'https://nodejs.org/dist/index.json' -TimeoutSec 30
$release=$releases | Where-Object { $_.lts -and $_.version -match '^v[0-9]+\.[0-9]+\.[0-9]+$' -and $_.files -contains ('win-'+$arch+'-msi') } | Select-Object -First 1
if (!$release) { throw 'No compatible LTS installer was returned by nodejs.org.' }
$name='node-'+$release.version+'-'+$arch+'.msi'
$base='https://nodejs.org/dist/'+$release.version+'/'
$folder=Join-Path ([IO.Path]::GetTempPath()) ('RtlTerminal-Node-'+[Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($folder) | Out-Null
$file=Join-Path $folder $name
try {
    Write-Host ('Downloading '+$name+' from nodejs.org...')
    Invoke-WebRequest -UseBasicParsing -Uri ($base+$name) -OutFile $file -TimeoutSec 600
    $sums=(Invoke-WebRequest -UseBasicParsing -Uri ($base+'SHASUMS256.txt') -TimeoutSec 30).Content
    $line=$sums -split "`n" | Where-Object { $_ -match ('^[a-fA-F0-9]{64}\s+'+[Regex]::Escape($name)+'\s*$') } | Select-Object -First 1
    if (!$line) { throw 'Official installer checksum was not found.' }
    $stream=[IO.File]::OpenRead($file); $sha=[Security.Cryptography.SHA256]::Create()
    try { $actual=([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-','') } finally { $stream.Dispose(); $sha.Dispose() }
    if ($actual -ne ($line -split '\s+')[0]) { throw 'Installer SHA256 verification failed.' }
    if ((Get-AuthenticodeSignature -LiteralPath $file).Status -ne 'Valid') { throw 'Installer signature verification failed.' }
    Write-Host 'Verified installer. Installing Node.js LTS and npm; Windows Installer shows progress...'
    $installer=Start-Process -FilePath (Join-Path $env:SystemRoot 'System32\msiexec.exe') -ArgumentList @('/i',('"'+$file+'"'),'/passive','/norestart') -Wait -PassThru
    if ($installer.ExitCode -eq 3010) { Write-Host 'Installation requires a Windows restart. npm must still pass verification.'; exit 0 }
    exit $installer.ExitCode
} finally {
    if ([IO.File]::Exists($file)) { [IO.File]::Delete($file) }
    if ([IO.Directory]::Exists($folder)) { [IO.Directory]::Delete($folder, $false) }
}
""";
}
