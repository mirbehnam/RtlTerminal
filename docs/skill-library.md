# Skill Library — Phase 1

Open **AI → Skill Library**. The library is a singleton internal-content tab in
each main window. It does not create a shell, ConPTY session or separate app.
Reopening the menu selects the existing tab. Closing it cancels its waits and
releases its UI, localization subscriptions and service lease.

## Available features

- Discover: local name/description/tag/publisher/category search, exact-name
  priority, category/publisher/agent/compatibility filters, featured and lifecycle
  filters, and responsive cards. Rendering is paginated at 24 results; the featured
  section is bounded at eight. There is no network access on typing or hovering.
- Details: real publisher, lifecycle, source revision, full manifest identity,
  compatibility claims, dependencies, license evidence and distinct security
  signals. Technical paths and hashes reuse copy-to-clipboard with toast feedback.
- Packs: catalog-defined groupings, real member resolution, per-skill review.
  Packs never silently install their members or dependencies.
- Installed: independent records for each managed skill/agent/environment/scope,
  paths, revision and installation time; user-confirmed, ownership-checked removal.
- Updates: identity/revision/content comparison. A different commit is **Revision
  changed — review required**, not proof of a newer ordered version. Open Details
  to review it; automatic or in-place updates are not implemented.
- Sources: actual source definitions and health/capability information. Only the
  native provider is active. External sources remain reference-only or unavailable;
  there are no functioning toggles for unimplemented adapters. Add Custom Source
  is explicitly disabled with an explanation.

The workflow is localized in English, Persian and Arabic with live locale changes.
Skill and publisher names/descriptions remain the upstream originals. Technical
identifiers stay LTR; RTL text uses the appropriate direction. Dynamic application
brushes support both themes, and native controls retain keyboard/focus behavior.

## Native contract and integrity

The only catalog origin is
[`mirbehnam/RtlTerminal-Skills`](https://github.com/mirbehnam/RtlTerminal-Skills).
The client follows the current [integration](https://github.com/mirbehnam/RtlTerminal-Skills/blob/main/docs/INTEGRATION.md),
[snapshot](https://github.com/mirbehnam/RtlTerminal-Skills/blob/main/docs/SNAPSHOT.md),
[v2 specification](https://github.com/mirbehnam/RtlTerminal-Skills/blob/main/docs/CATALOG-SPECIFICATION.md),
[source](https://github.com/mirbehnam/RtlTerminal-Skills/blob/main/docs/SOURCE-PROVIDERS.md),
[platform integrity](https://github.com/mirbehnam/RtlTerminal-Skills/blob/main/docs/PLATFORM-INTEGRITY.md)
and [migration](https://github.com/mirbehnam/RtlTerminal-Skills/blob/main/docs/MIGRATION-v1-to-v2.md) contracts.

1. Resolve `main` once through the unauthenticated GitHub commits API, using cached
   ETag/Last-Modified when available. No Git, Node, Python or personal API key.
2. Fetch `snapshot.json` from that exact 40-character commit.
3. Check identity, supported schema version, snapshot/catalog version agreement,
   distribution locator, exact supported distribution paths and size limits.
4. Download all listed files from the same commit, reusing already verified bytes
   whose file hashes have not changed. Download order cannot mix branch revisions.
5. Check every raw byte length/SHA-256 and the sorted UTF-8
   `<path>\t<sha256>\n` aggregate (`sha256-files-v1`).
6. Validate the four consumer documents against bundled, locally reviewed schemas
   and cross-file relationships. Downloaded schemas are hashed but never interpreted
   as executable or unlimited validation instructions. Discovery/candidate data is
   never consumed. Unknown schemas and invalid relations preserve the prior cache.
7. Check full skill manifest identity (`sha256-tree-v1`), entry-point consistency,
   scoped review/scan evidence, source identities and pack/category references.
8. Atomically publish only a completely validated bundle.

The bundled contracts and offline fixture come from commit
`135eac85f2e79dd1fdfb669f00a265c858343c1f`; their MIT notice is retained in
`Features/Skills/Schemas/LICENSE.txt`. RTL Terminal's own code remains GPL-3.0-only.
Catalog versions and collection counts are read from data, not fixed in the client.

## Cache and lifecycle

Cache: `%LOCALAPPDATA%\RtlTerminal\Cache\AI\Skills\`.
Managed inventory: `%LOCALAPPDATA%\RtlTerminal\AI\Skills\installed.json`.
These are deliberately separate. **Clear catalog cache** never deletes installed
skill files or their inventory.

The validated bundle retains original snapshot/file bytes, resolved commit, version,
content ID, per-file hashes/sizes, fetch/check timestamps and conditional headers.
One bounded in-memory snapshot is reused. A fresh cache opens without HTTP; stale
content appears before background refresh. Native `refreshPolicy` controls age
(locally bounded to 1–168 hours), and `manual` disables automatic revalidation.
There is no polling or warm-up. Manual Refresh always remains available.

There are at most two committed cache bundles: primary and last known good backup.
Temporary writes use write-through, flush and same-directory atomic replacement;
cancelled/failed writes clean their temporary file. Backup publication uses validated
memory, so a corrupt primary recovered from backup cannot poison the next backup.
An invalid primary falls back to the backup. A failed refresh retains readable
content and shows a nonmodal warning; errors never turn the catalog into an empty
successful result. Fetch time, successful check time and the current error time
remain distinct. Offline search/filter/navigation do not invoke the transport.

Shared refresh is single-flight across windows. Individual waiters can cancel
without cancelling another window. The last lease cancels unneeded refresh work.
Cache clear coordinates with refresh and cache I/O. Shutdown cancels the shared
service only if it was created. Disposed views do not accept delayed results.

Limits: snapshot document 128 KiB; each distribution file 8 MiB; combined files
24 MiB; three simultaneous catalog downloads; 20-second HTTP timeout; two-minute
refresh deadline; one 500 ms retry for server errors. Redirects are rejected (zero
redirect budget). 403/429 are reported without an automatic retry storm. HTTP uses
the native .NET/system proxy policy and never bypasses TLS verification.

## Startup boundary

Before explicit use, the only addition is a localized menu entry and its handler.
No Skills view, controller, service, directory, cache read, JSON parser, HTTP request,
hash, agent scan, thread, timer or WSL process is created. The feature is not part
of the existing AI idle preparation. Its XAML resources load with its view only.

`SkillActivity` counters and existing `StartupPerformance` spans make this
testable. Performance-probe shutdown logs counters as `Probe.Skills*`; all six
were zero in every measured startup trial. MainWindow construction has a separate
regression assertion. The tab's shell is rendered before async initialization.

## Installation support and official evidence

Click **Install** on a card or in Details. A compact owned dialog asks **Current project**
or **Global**. The project is the Windows terminal's working directory captured
when opening the library (also refreshed when reopening its menu from a terminal).
Project mode chooses one installed agent. Global mode shows one checkbox for each
supported installed agent, initially selected; Select all/Deselect all are available.
Only checked agents are modified. Discovery reuses the
shared `AgentManager` cache and runs only on explicit dialog use, never Discover
startup. Recent executable verification is reused, and the path is checked again
before writing. Each selected target reports its own verified result; failures do
not masquerade as success for the whole selection.
Verified pinned file bytes are reused across the selected agents within that one
batch, avoiding repeated downloads; each destination is still verified independently.
The dialog stays modeless so an interactive package-manager terminal remains usable.
Required/optional tools are checked asynchronously through the same reviewed registry,
detector and cache as Doctor. Missing required tools with install providers are selected
by default; optional tools are not. A second confirmation shows the actual tool plan
and skill destinations. No dependency is installed before that confirmation.

`SkillDependencyInstaller` only coordinates existing `ToolInstallationService` plans;
it does not download tools, discover executables or generate commands independently.
Package-manager plans use the existing real ConPTY terminal host. Direct verified
FFmpeg downloads and skill byte transfers use the shared downloader with their own
origin/integrity policies. FFmpeg/FFprobe share one selected package/install operation
and remain independently verified. Fixed footer progress and Cancel remain accessible
while scrolling. Required missing, outdated or unknown requirements block skill files;
there is no unsafe override. Missing package managers/prerequisites require explicit
separate repair; dependencies of dependencies are not silently installed.

Codex/Antigravity project targets can share `.agents/skills`. The first managed copy
is fully verified before adding another agent ownership record; no unmanaged folder
is adopted. Removing one association retains the files for other owners; only removal
of the final verified owner removes the directory. Repeated confirmed installations
verify an existing matching record rather than overwriting it.

See [dependency integration and validation](skill-dependency-installation.md) for
provider limitations, cache synchronization and actual dialog captures.

| Agent | User skill root | Official documentation |
| --- | --- | --- |
| Codex | `~/.agents/skills/<name>` | [Local skill discovery](https://developers.openai.com/codex/skills/) |
| Claude Code | `~/.claude/skills/<name>` | [Personal skills](https://code.claude.com/docs/en/skills) |
| OpenCode | `~/.config/opencode/skills/<name>` | [Global sources](https://opencode.ai/docs/skills/) |
| MiMo Code | `%LOCALAPPDATA%/mimocode/skills/<name>` | [Official skill roots and Windows XDG locations](https://github.com/XiaomiMiMo/MiMo-Code#skills) |
| Antigravity CLI | `~/.gemini/antigravity-cli/skills/<name>` | [Documented CLI-compatible discovery root](https://antigravity.google/docs/skills/) |

Project roots are `.agents/skills` for Codex/Antigravity, `.claude/skills` for Claude,
`.opencode/skills` for OpenCode and `.mimocode/skills` for MiMo, beneath the captured
directory. A Project record persists that directory independently of Global/User
records, so uninstall validates the exact original scope. UNC/WSL paths and drive
roots are refused. Project files outside the managed child are never deleted.

After a verified installation, the card shows a green check and a red **Uninstall**
action. That dialog lists only managed Global or current-project copies and lets
the user choose which ones to remove. A locally changed skill remains protected.

Custom `CODEX_HOME`, `CLAUDE_CONFIG_DIR`, `XDG_CONFIG_HOME` or `MIMOCODE_HOME` configurations are
conservatively excluded by their respective adapter until their effective paths
can be supported safely. MiMo and Antigravity have explicit documented adapters,
not aliases inferred from another agent. WSL is an explicit environment
field, but installation is unsupported; opening the library never starts WSL.

An installation adapter is **not** a runtime compatibility claim. Metadata for
`openai-codex`/`claude-code` is mapped to the application's actual agent IDs; missing
claims remain Unknown, separate from Incompatible. No agent executes a skill as a
compatibility test. Supporting the Agent Skills standard does not verify each skill.

## Safe managed files

Installation requires an active pinned GitHub entry, full manifest, a matched
commit-scoped declared license and explicit review/confirmation in the tab.
Only raw files from that skill's exact upstream commit are copied. Files are staged,
byte lengths/hashes and the exact installed file set are verified, then published
by directory move. A durable Pending intent precedes publication; the final record
is saved after verification. Normal failures compensate by removing only their new
staging tree. No fetched command, hook or skill script is executed. Explicitly selected
dependencies use reviewed local tool providers, never remote catalog commands.

Skill limits: 2,048 manifest entries, 8 MiB/file and 64 MiB/tree. Unsupported links,
submodules, external path references, Windows reserved names, traversal, absolute
paths, junction/reparse ancestors and case-insensitive collisions are refused.
License notices outside the skill root require manual installation instead of
silently omitting those notices. Existing destinations are never overwritten or
adopted. Credentials, keys and authentication settings are not read or stored.

Removal re-reads the inventory under an exclusive cross-process file lock, validates
the agent root and unique ownership marker, checks links and the full exact file
set, then asks confirmation. Modified or additional files block removal. Verified
content is moved to a sibling quarantine before inventory changes; failure before
deletion restores the directory. Only that owned child is deleted; agent roots,
other skills and project files remain intact. Removal intent is durable so a
partially completed deletion is not silently forgotten.

## Fault boundaries and known limits

- No automatic updates, batch pack installation, external source adapters,
  external-install adoption or runtime compatibility tests. Dependency installation
  is limited to the existing reviewed Windows tool providers.
- Opening Details checks only that skill's declared requirements, using reviewed
  catalog-ID mappings and the shared Doctor tool probe. Green checks mean found/
  version-satisfied, red crosses mean missing/unsatisfied and amber question marks
  mean not verifiable (including external services). Unknown is never claimed missing.
  Python distribution metadata is read with `-I -S` without importing packages,
  sitecustomize or `.pth` code; a project's `.venv` is inspected as metadata only.
  Node package metadata is read from the project ancestry and standard global npm
  location. Unrecognized constraints, custom environments and external services can
  require manual verification. Authentication secrets are not inspected. Opening Details
  never installs dependencies. Confirmed dependency installation is available in the
  install dialog; **Open AI Setup Doctor** remains an optional separate action.
- Windows checks raw bytes and paths; POSIX executable mode verification is reduced
  and explicitly reported. Checksums do not authenticate a publisher or prove safety.
- Filesystem/registry/network operations are not one atomic transaction. Normal
  errors have compensating cleanup. An actual OS/power crash can leave a Pending or
  Removing inventory record or hidden staging/quarantine directory requiring manual
  inspection. This phase does not guess how to recover edited interrupted trees.
- A crash during a temporary write can leave a `.tmp-*` file. On the next explicit
  cache open, recognized temporary files older than one day are removed only if they
  are not reparse points and can be opened exclusively. Unrelated files are preserved.
  This recovery path is fixture-tested; forced physical power-loss testing is not claimed.
- File integrity checks and reparse checks protect normal use, not a hostile process
  concurrently changing filesystem links under the same Windows account.
- Cached source verification dates and publisher review claims remain upstream data,
  clearly separated from this client's content-integrity check.

## Tests and measurements

```powershell
dotnet build RtlTerminal.sln -c Release
dotnet run --project tests/RtlTerminal.RenderTests -c Release --no-build -- --skill-library-tests
# Opt-in network integration, not required by the offline suite:
dotnet run --project tests/RtlTerminal.RenderTests -c Release --no-build -- --skill-catalog-live --skill-install-live
```

Offline fixtures cover native schemas/hashes/tree identities, unknown versions,
broken category/pack references, stale evidence, malformed primary/envelope/backup,
single-flight, cancellation isolation, unchanged-commit reuse, cache preservation,
temporary install/removal, local edits, destination conflicts, rollback, cancellation,
exclusive inventory locks, concurrent destination operations and revision differences.
Native UI tests verify singleton tabs, no session creation, local search, all five
pages, both themes, Persian/Arabic resizing, offline-with-cache and disposal.

Release and Debug builds, the full existing Buffer/Render suites, and separate AI
Agents, Doctor and Launch suites passed locally. The live probe verified the current
native snapshot and an actual pinned upstream skill install/verify/remove in a
temporary home. No real user skills were changed. Hosted CI was updated but has not
been run for this unpushed branch. Screen-reader and physical high-DPI hardware
testing, power-loss fault injection and WSL installation were not performed.

Local startup probe, same executable configuration/shell, three trials each:

| Trial | Before first window / output (ms) | After first window / output (ms) |
| --- | --- | --- |
| 1 | 10689.91 / 10821.14 | 1117.00 / 1246.40 |
| 2 | 813.37 / 936.44 | 811.94 / 928.91 |
| 3 | 854.59 / 1012.33 | 784.33 / 896.77 |

The first baseline trial was an uncontrolled OS/JIT/cache outlier. These are not
disk-cache-flushed cold-start benchmarks or evidence of a speed improvement. Warm
trials remained in the same range; structural zero counters are the stronger startup
evidence. UI-first rendering passed all trials. First output does not imply prompt
readiness. No CPU/memory baseline or physical cold-boot claim is made.

A controlled local UI run measured about 0.8–1.54 s for window + uncached library
with an in-memory HTTP fixture, 12–20 ms for search plus card construction, 66–83 ms
for full validated disk-cache read, 10–19 ms for reopening the lightweight view shell,
and under 0.01 ms for in-memory catalog access. The live initial catalog download
took 5.4 s; repeat checks used one HTTP request. These are observations on this PC,
not guarantees; shell construction is distinct from full view readiness.

## Architecture and extension points

`Features/Skills` is independent of the terminal engine:

- `SkillModels`: immutable catalog, source identities, local search and policy.
- `SkillSchema` / `SkillIntegrity`: trusted local contract interpreter and raw hashes.
- `ISkillTransport` / `SkillHttpTransport`: bounded native HTTPS boundary.
- `SkillCatalogService`: lazy shared memory/cache/refresh lifecycle.
- `SkillInstallService`: target policy, file staging, inventory and managed removal.
- `SkillLibraryController`: asynchronous use cases and view state.
- `SkillLibraryView`: native themed presentation, in-tab confirmation and navigation.
- `MainWindow.Skills`: existing internal-tab entry point only.
- `UiText.Skills`: localized workflow captions.

Existing tab hosting, close/dispose behavior, AgentManager, dynamic theme brushes,
UiText, ButtonBusyScope, ClipboardCopyService/CopyableText/ToastPresenter and timing
instrumentation are reused. The engine/renderer/buffer/ConPTY are unchanged.
Add an agent target policy only after documenting its official skill root and tests.
Future source adapters belong behind the transport/validation/model boundary; they
must not execute external commands or enable themselves. Future AI Hub features
can reuse internal tabs without loading Skills at startup.

## Implementation commits

- `5510a85` — living implementation/validation plan.
- `3586e17` — verified native catalog, persistent cache and managed installation backend.
- `4848598` — lazy localized native view and AI menu integration.
- `24aea07` — cancellation, validated backup recovery and existing AI regression updates.
- `14577eb` — durable pre-staging ownership, path collision defenses and orphan-cache recovery.

The final documentation commit contains this guide, README/project-layout updates,
the completed tracking list and the actual application captures. No branch push,
release, version increment or catalog-repository change was performed for this task.

## Actual application captures

Compact Project/Global chooser (actual native dialog using a controlled five-agent
detection fixture for repeatable UI tests):

![Installation scope chooser](assets/skill-library/install-global-dialog.png)

These are WPF-rendered captures from the running MainWindow using the immutable
real catalog fixture, not mockups or generated images. Installed shows a truthful
empty temporary inventory; no fake managed installation was inserted for a photo.

![Discover](assets/skill-library/discover-dark.png)
![Skill Details](assets/skill-library/details-dark.png)
![Packs](assets/skill-library/packs-dark.png)
![Sources](assets/skill-library/sources-dark.png)
![Installed](assets/skill-library/installed-dark.png)
