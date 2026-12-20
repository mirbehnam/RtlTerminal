# Shared tools and downloads

Open **AI → AI Setup Doctor → Suggested tools**. The clickable summary shows the
number of capabilities, while the inventory counts packages. FFmpeg/FFprobe and
uv/uvx each share a card and installer, with independent component checks.

## Registry and providers

`Features/Tools/ToolRegistry.cs` is the reviewed local source of identities,
executables, version arguments, dependency IDs, categories, licenses, prerequisites
and upstream evidence. Definitions initialize only on explicit feature use.
Remote catalog descriptions never become commands. Add an entry with a stable ID,
official evidence and an explicit probe contract; group components under the same
`ToolPackage`. The UI derives categories and cards from this registry.

Only the positive local helper list in `ToolInstallationPolicy` can authorize
installation. Registry membership, a WinGet ID and remote metadata are insufficient.
The final installer enforces the same policy. LibreOffice, Blender, Godot, IDEs,
engines, suites and model/browser downloads are user-managed; detection and official
documentation remain available. Adding a tool definition does not grant permission.

Windows automatic helper methods currently implemented:

| Capabilities | Provider / exact package |
| --- | --- |
| FFmpeg + FFprobe | WinGet `Gyan.FFmpeg`, or verified Gyan portable ZIP (x64) |
| ImageMagick | WinGet `ImageMagick.Q16-HDRI` |
| Pandoc | WinGet `JohnMacFarlane.Pandoc` |
| Typst | WinGet `Typst.Typst` |
| jq | WinGet `jqlang.jq` |
| yq | WinGet `MikeFarah.yq` |
| ripgrep | WinGet `BurntSushi.ripgrep.MSVC` |
| fd | WinGet `sharkdp.fd` |
| GitHub CLI | WinGet `GitHub.cli` |
| uv + uvx | WinGet `astral-sh.uv` |
| 7-Zip | WinGet `7zip.7zip` |
| SQLite CLI | WinGet `SQLite.SQLite` |
| Agent Browser | npm global `agent-browser`, Node >=22 |
| Agent Desktop | npm global `agent-desktop`, Node >=18 |
| Playwright CLI | npm global `@playwright/cli`, Node >=20 |
| pnpm | npm global `pnpm`, Node >=18 |

HyperFrames, MediaInfo CLI, libvips, ExifTool, MarkItDown, Poppler,
Docling, Tesseract OCR, Whisper.cpp, SoX, DuckDB, Magika and ast-grep currently
provide official documentation rather than an unreviewed automatic installer.
Python/Node applications are identified separately from arbitrary project packages.
Models, browser downloads, service credentials and API subscriptions are not installed.

Evidence was reviewed on December 11, 2026: upstream links are retained per definition.
WinGet identities were checked against
[Microsoft's manifest repository](https://github.com/microsoft/winget-pkgs).
[FFmpeg links Gyan as a Windows build provider](https://ffmpeg.org/download.html).
[Agent Browser](https://agent-browser.dev/installation),
[Agent Desktop](https://github.com/vercel-labs/agent-desktop/blob/main/docs/install.md),
[Playwright CLI](https://playwright.dev/agent-cli/installation) and
[pnpm](https://pnpm.io/installation) document their npm packages.

`ToolInstallationService` rechecks prerequisites and the plan before execution.
Package managers use the existing `CommandPlan`/`TerminalCommandHost`, so output
and interaction remain in a real terminal tab. Scope is the installer's default
or global npm prefix, shown before confirmation; no unsupported scope is invented.
No hidden dependency/runtime installation is initiated. Package managers may fetch
their declared package dependencies, as disclosed in the preview.

Portable FFmpeg installs under `%LocalAppData%/RtlTerminal/Tools/ffmpeg-distribution`.
The ZIP is checked against Gyan's published SHA-256, extracted in staging with
path/link/reserved-name/collision/size guards, and published without overwriting
existing files. After publication its verified bin directory is prioritized in
User PATH and RTL Terminal's process PATH through the existing backed-up Doctor
PATH repair service. Machine PATH is unchanged. Newly launched children inherit
the updated process PATH; already-running shells and agents retain their own
environment and may need to be reopened. No commands are injected into active CLIs.

Cross-process package leases prevent parallel FFmpeg/FFprobe installations. A
second operation re-verifies the first one's result instead of reinstalling it.
Exit zero alone is insufficient: each component must execute and expose a version.
Cancellation rechecks reality and never claims complete package-manager rollback.
WSL discovery is separate; probes run only on request and may start the chosen
distribution. Automatic WSL installation is deliberately unsupported.

## Shared detection and requirements

`ToolDetectionService` reuses `DoctorToolProbe`, with two concurrent probes and a
25-second operation deadline. It considers PATH and reviewed known locations,
retains multiple candidates and tries up to eight, rather than running every package
manager. A locate-only result does not verify a Suggested Tool as runnable.
Help-only probes do not extract incidental example numbers as versions.

The atomic, disposable detection cache is under
`%LocalAppData%/RtlTerminal/Cache/AI/Tools`. Context includes environment,
user/domain, effective PATH identity and probe policy version. File stamps are
revalidated; successful results expire after ten minutes, absence after two minutes,
and transient failures after twenty seconds. Transient errors are not persisted.
The cache holds at most 256 records. Quick Scan consumes this inventory without
executing the newly added optional tools. Missing optional tools do not affect health.

Skills uses the same reviewed dependency mappings and detector. Its bounded result
cache has a two-minute TTL and includes dependency metadata, project, PATH,
executable/interpreter stamps, selected package locations and per-tool invalidation
revisions. Python metadata and Node package reads remain context-specific providers.
Installing a tool invalidates its components rather than all unrelated requirements.

## Download infrastructure

`Services/Downloads` has no UI, tool, Skill or voice model dependency.
`DownloadService` streams files and bounds metadata memory to 16 MiB. Requests
declare HTTPS origin allowlists, redirect limits, maximum/expected size, optional
SHA-256, header/read/deadline limits, conditional headers and bounded retries.
No TLS bypass, credentials, cookies or executable launch is introduced. The normal
.NET/system proxy policy applies. Request logging records counts/timing, not URLs
or credentials. Progress is throttled and percentages require a known total.

Example (explicit use only):

```csharp
using var transport = new DownloadService();
var policy = new DownloadPolicy("my-reviewed-source-v1", ["example.org"]);
var response = await transport.GetBytesAsync(
    new DownloadRequest(new Uri("https://example.org/metadata.json"), policy, 65536), ct);
```

For files, use `ArtifactCache.FetchAsync` with artifact/version identity, size
limits and a published hash. Dispose the returned artifact lease after consuming
its path. A computed local hash alone is not publisher authentication. Optional
signature validators require their own stable policy identity.

The artifact cache is `%LocalAppData%/RtlTerminal/Cache/Downloads`, independent of
catalog and installation data. Default bounds: 1 GiB, seven-day artifacts and
one-day partials. Maintenance is on explicit use, never a timer. A cache-wide
cross-process lease serializes file publication and quota reservation; metadata
transport permits three concurrent requests. Same-policy requests coalesce and
caller cancellation does not cancel other consumers. With no consumers, work stops.
Active artifact leases prevent cleanup deleting files in use.

Resume requires a pinned hash and a strong ETag; offsets, Content-Range and final
SHA-256 are checked. Servers returning full content restart the partial safely.
Invalid integrity or size deletes the partial. Cache keys include artifact,
version, URI identity, integrity and security policy, not just filenames.

Skills' `SkillHttpTransport` is a thin adapter with its original two GitHub origins,
no redirects, bounded bytes and conditional requests. Snapshot/manifest validation
remains in Skills. Voice reuses the integrity primitive; its existing parallel
range/resume/mirror transport is intentionally retained to avoid a broad regression.
Legacy Node/Git official-installer scripts also remain; this task does not migrate
the app updater or optional fonts.

## Validation and limits

Offline fixtures cover cache corruption, independent cancellation, origins,
redirect rejection, size/hash limits, retries, deadlines, strong-ETag resume,
shared-package serialization, component verification, cancelled/failed commands,
malicious archives, and temporary portable installation. No real user tool is
installed by these tests. Native WPF screenshots under
`artifacts/doctor-tools-screenshots` use controlled diagnostic/installation fixtures,
including actual streamed bytes for the progress view, not generated mockups.

MainWindow tests assert unchanged activity counters. Performance probe logs expose
registry, detection, download service, network and disk counters; all must remain
zero before explicit use. The baseline and comparison are local, with unflushed
OS/antivirus caches, not a statistically controlled cold-start benchmark.

Known limitations: no automatic WSL installers; manual-only tools listed above;
no generic Python application installer; no tool update/uninstall manager; provenance
can remain Unknown for external installations; no guarantee of complete rollback
for package managers; Authenticode validation is an optional provider hook rather
than an automatic assertion for all downloads. Download size is unknown until
the server supplies it. Installation support is limited to the reviewed providers.

## Packaged tool aliases

ImageMagick can be installed as a Windows packaged application exposing `magick.exe`
through App Execution Aliases in WindowsApps. Such aliases can have a zero file
length and still run correctly. Generic registered tools are probed normally;
Python Store acquisition stubs remain excluded. An alias is not installation
verification: a bounded successful version probe is still required. Detection policy
v2 invalidates older cached missing results on explicit use, without a startup scan.
