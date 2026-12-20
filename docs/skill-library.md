# Skill Library — Phase 1

## Repository statistics and local sorting

Library cards, Featured/Search results, Details, Installed and Updates use the
same repository-statistics lookup. Known zero counts stay zero; unavailable values
are shown as a dash or omitted. Counts describe the **GitHub repository**, not a
rating or runtime/security verification of each skill.

Packs whose members resolve to one repository show that repository's own stars and
forks, once. This includes independent collections such as UI/UX Pro Max,
Software Engineering Books and Godot Prompter. Aliases are normalized and numeric
repository IDs deduplicate moved/renamed sources. Multi-repository packs show the
number of distinct sources, with individual counts in Details and the preview's
tooltip; counts are never summed across skills or repositories.

**Sort by** offers most stars, most forks, A–Z, Z–A, recently added, catalog updated
and publisher, alongside relevance/recommended order. Sorting is local,
retained during navigation, and reset by Reset filters. Packs offer the relevant
repository/name options. Unknown values sort last and ties use names and stable IDs.
`addedAt` and `updatedAt` are catalog dates; repository push dates are never used as
skill revision dates. Catalog updated does not claim that skill content changed.

Discover initially uses **Most forks** (descending, unknown last). Packs initially
use the catalog's recommended `order`, so the featured C++ production pack is
first in the current feed. Explicit user sorting takes precedence and survives
navigation and refresh. Reset filters restores these defaults. Godot packs remain
separate catalog entries.

## Updated catalog channel

Updated builds use the configured `catalog-v2` channel. They resolve
`https://api.github.com/repos/mirbehnam/RtlTerminal-Skills/commits/catalog-v2`
once per refresh (SHA media type bounds the response without downloading commit
patches). Snapshot and all distribution files then come from that exact immutable
commit under raw.githubusercontent.com. A conditional unchanged-ref response
reuses the existing commit and verified bytes. The branch feed is
`https://raw.githubusercontent.com/mirbehnam/RtlTerminal-Skills/catalog-v2/snapshot.json`.

Only the configured channel's branch locator is accepted. Repository and path
allowlists, embedded schema validation, per-file and aggregate hashes remain
required. The legacy `main` feed and its 0.7.0 distribution are unchanged.
The legacy cache stays in `Cache/AI/Skills`; updated builds use
`Cache/AI/Skills/channels/catalog-v2` under `%LOCALAPPDATA%/RtlTerminal`.
Channel identity is also checked inside each persisted bundle, including backups.
ETag and Last-Modified validators never cross channel directories. Invalid refreshes
preserve the last known good data. Managed installations remain outside both caches.

Manifest inventories accept at most 4,000 entries. The reviewed
`petergpt/cpp-3d-styles/code-to-video-cpp` source has a tighter 60,000,000-byte
total and 3,000,000-byte per-file limit, checked before installation. Other skills
and snapshot transport limits retain their existing bounds. All paths, bytes,
license, ownership and security checks still apply. The source is downloaded once
per installation batch and copied into validated destinations.

C++ recipes require Python 3, C++20 clang++, Bash and FFmpeg/FFprobe. Git is useful
for manual source acquisition. Clang and Bash have manual-only registry entries;
Windows Bash detection reuses the Git Bash locator rather than starting WSL.
Compiler detection does not certify C++20 recipe builds. g++ and Visual Studio
builds are unverified. Metadata is never executed. Tools are not installed just
because the feed is opened. Dependency installation remains an explicit reviewed
user action. Upstream independent cloud picture/sound review is outside local
mode and stays unverified when that reviewer is unavailable. File verification
does not constitute whole-film or runtime verification.

Large C++ source acquisition uses a reviewed, fixed-repository GitHub codeload
policy with the shared streaming artifact cache. The exact commit and every
selected file's size/hash remain mandatory. The archive is capped at 60,000,000
bytes and 10,000 entries. Other skill and catalog transports retain their
policies. No archive-supplied paths or scripts are executed.

Pack previews keep runtime dependencies visible even when skill files are already
installed. **Recheck** and installation perform fresh checks as needed. Failed
tool preparation can be retried without redownloading successful copies. Missing
FFprobe in a partial distribution can use Doctor's verified shared-package repair.
Unsupported providers remain manual with an explicit reason.

## Cached installed-pack badges and hourly refresh

Verified Installed badges are persisted separately in
`%LocalAppData%/RtlTerminal/Cache/AI/Skills/pack-status-cache.json`. Opening the
library reads this small cache and the managed inventory asynchronously before
displaying catalog cards, so known installed states appear without waiting for
manifest hashing. Pack membership, relevant inventory records, scope/project and
current agent destination paths form the cache identity. An unrelated skill install
or unrelated catalog edit does not invalidate every pack badge. The cache holds at
most 256 positive entries; new state replaces older fingerprints of the same pack
and project. It is presentation data, never ownership or uninstall authorization.

All packs are revalidated in the background on opening the library. Missing or
modified installations remove their Installed cache entry and update visible badges;
managed ownership records and user files remain intact. Access/temporary I/O errors
do not establish absence and keep the last cached status. Duplicate badge checks
are joined, with a five-minute in-session verification cache (shorter for errors),
so search/navigation rerenders do not hash every file again. Verification remains
bounded by the existing two-operation semaphore.

While a Skill Library tab remains open, including when another tab is selected, one
cancellation-aware loop requests catalog refresh every hour. Busy installation or
refresh operations defer that maintenance to a later interval. Existing immutable
download, single-flight, integrity checks, atomic cache and Last Known Good policies
are reused. Changed snapshots replace old data only after validation; unchanged
content reuses its index and card data. Repository-statistics freshness remains
independent. Inventory and pack states are also rechecked at maintenance time.
Closing the tab cancels its scheduled work. There is no initialization, cache read,
timer or network activity from this feature in application startup.

Statistics follow the [upstream consumer contract](https://github.com/mirbehnam/RtlTerminal-Skills/blob/main/docs/REPOSITORY-STATISTICS.md).
The consumer resolves `data/repository-stats` through GitHub's small Git-reference
endpoint, then downloads the data, schema and checksum file from that immutable
commit through the existing bounded Shared Download transport. Both SHA-256 values
are checked. Only the bundled, reviewed schema v1 and local identity/state invariants
are interpreted. Publication checksums detect mismatches, not an independent signature.
An unavailable feed can fall back to the validated seed at the resolved catalog
commit. A feed that has not yet caught up with a catalog expansion also uses the
seed for missing repositories only. Published feed observations take precedence;
known numeric IDs retain seed aliases across renames. Original feed bytes and
checksums are preserved, and the separately validated seed is cached alongside
them. Per-repository tooltips identify seed observations. This fixes incomplete
published feeds omitting independent collections such as UI/UX Pro Max.
Statistics cannot affect catalog integrity or installation admission.

The separate `repository-stats-cache.json` and one backup live beside catalog cache
under `%LocalAppData%/RtlTerminal/Cache/AI/Skills/`. Cache reads and validation are
async and on demand. A successful check is reused for 24 hours; Refresh Catalog
also explicitly refreshes statistics. Observations older than 96 hours are marked
stale. Offline/error refresh keeps the last valid data. JSON, file sizes, row/alias
counts and timeouts are bounded; writes are atomic and refreshes single-flight.
Closing the last library consumer cancels its shared refresh. There are no timers,
per-card requests, GitHub credentials or startup warm-up.

Install, pack-install and uninstall windows are scoped to their Skill Library tab.
Switching tabs hides the window without cancelling its operation; returning restores
the same window, progress and result. Closing the library tab cancels its operations
and closes the associated installer. The non-modal windows allow access to the
terminal during package-manager installation. Pack windows can be dragged using
the full-width title area, including its empty space. Visibility is event-driven,
without polling; see [TabOwnedDialog](tab-owned-dialog.md) for reuse.

Skills' generated installation command tabs open in the background. A tab with a
verified green success indicator closes automatically without changing the selected
tab or taking keyboard focus. Failed or inconclusive operations keep their output
and select that terminal so the user can read the error. Explicit cancellation does
not force a tab switch. Other command-host consumers retain their original behavior.
Scoped package commands verify the package/browser before the final success marker;
preparing a Python environment verifies its created interpreter. Background ConPTY
sessions get a usable initial grid even before their terminal visual is measured.

Image & Graphics Studio was installed through the real WPF library in Global scope:
Image was installed, Canvas Design and Slack GIF Creator were already installed,
and all three verified successfully. The blocker was a valid zero-byte Windows App
Execution Alias for packaged ImageMagick 7.1.2-37, previously rejected as though it
were a Python Store acquisition stub. Shared detection now retains registered tool
aliases for bounded execution/version verification, while Python acquisition stubs
remain excluded. The known-directory alias `imagemagick` is also handled correctly.

The 0.7.0 regression fixture contains 153 skills and 22 packs. These are test
baselines, not application limits. Legacy 0.3.1/0.5.0/0.6.0 support is retained.
Actual WPF captures: [Discover](assets/repository-stats/discover-dark.png),
[independent pack](assets/repository-stats/independent-pack-dark.png),
[Persian layout](assets/repository-stats/discover-persian-narrow.png).

The consumer supports catalog schema v2, including 0.3.1, 0.5.0 and the expanded
0.6.0/0.7.0 distributions. It resolves the current main commit on refresh, verifies all
snapshot bytes and keeps the previous valid cache on failure. Counts and catalog
versions are data, not application limits. The 0.6.0 reference has 96 entries and
19 packs, including 3D, game development, research, learning and creative workflows.

**Install skill files only** in the pack preview skips dependency installation.
Missing Blender, Godot or other runtimes remain visible as requirements for running
the workflow. Exact reviewed native runtime versions can be detected; unsupported
automatic providers remain manual. New registry mappings cover Blender, Godot,
Gitleaks, Bandit and Phaser. Unity accounts, activation and editor launch are never
part of installing skill files.

Pack icons use reviewed, embedded Material paths keyed by the catalog's icon token,
with a generic vector fallback for future tokens. This follows the optional-artwork
fallback contract without fetching a separate asset for each card or interpreting
remote SVG/XAML. Apache-2.0 notices are included under Features/Skills/Artwork.

Discover opens with compact horizontal Skill Packs and Featured shelves, with
installation and details actions on pack cards. Search
and filters still operate locally across the catalog. Scroll normally for the page
or Shift+wheel for a Featured shelf. The pack row scrolls horizontally with the
ordinary mouse wheel and its scrollbar. **More** opens the complete Packs page.
No additional startup or network work is introduced.

Agent Browser detection reuses its official `~/.agent-browser/browsers/chrome-*`
cache rather than assuming a fresh browser download is needed. It also respects the
user's `AGENT_BROWSER_EXECUTABLE_PATH` override from the [official configuration](https://agent-browser.dev/configuration).
Browser Quality
was installed through the real WPF Skill Library on Windows, reusing Agent Browser
0.45.0 and Chromium 159.0.8154.59. One missing skill installation completed and two
were already installed. This verifies installation, not agent runtime compatibility
or the unavailable managed Free Local execution boundary.

Pack previews disclose unmanaged folders that need replacement. After confirmation,
the previous folder is moved into a uniquely named backup beneath the agent root's
sibling `.rtl-skill-backups` directory. Verified new content is staged first. The
inventory records the backup path and pack Details shows it. Backups are retained
when uninstalling the new managed skill. Modified managed files and unexpected
conflicts that appear after preview still require review.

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
  **Install pack** previews the skills and their required tools. Global is selected
  by default. Choose Current Project for a project install. Select Install once
  to start the batch. Verified Global skills are skipped in project installs.

Chromium/browser downloads are user-managed under the helper-only policy. Existing
browser detection and version constraints remain supported. Skill/pack installation
does not download a browser, set browser overrides or install engines, suites or
models. Prepare the browser manually using the official tool documentation.

On Windows x64, repairing a broken FFmpeg or FFprobe downloads the complete
FFmpeg distribution and verifies the published SHA-256. The two tools are
installed and checked together. Existing files are preserved if the original
installation is broken.
- Installed: independent records for each managed skill/agent/environment/scope,
  paths, revision and installation time; user-confirmed, ownership-checked removal.
- Updates: once an hour while the library is open, Skill Library checks the
  validated catalog and verifies managed destinations. Offline checks use the
  last validated catalog, with check time and stale status shown in the tab.
  Select destinations or use **Update all eligible**, then review revisions, file
  changes, license, local profile, dependencies, agents and scopes before confirming.
  A changed commit with the same tree is a metadata-only update. Source migrations,
  inactive or unreviewed entries, and local edits require separate review.
- Sources: actual source definitions and health/capability information. Only the
  native provider is active. External sources remain reference-only or unavailable;
  there are no functioning toggles for unimplemented adapters. Add Custom Source
  is explicitly disabled with an explanation.

Skill updates use immutable source pins from `catalog-v2`. Each physical
destination commits independently under the inventory lock, including all agent
associations sharing that directory. A journal records the verified staging tree
and previous revision before publication. On reopening Skill Library, an
interrupted update uses the inventory to determine whether to restore the old
tree or finish cleanup. Trees with edits or ambiguous ownership require review.
Use **Roll back skill** to restore the last verified revision. Backups are kept
outside the agent discovery root. Close affected sessions before confirming and
start fresh sessions to load the updated skills. Tool installation remains a
separate action.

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

See [local profiles, dependency preparation and execution limits](free-local-mode.md).
For a profiled entry the initial action prepares tools only. Opt in to standard
deployment to copy upstream files into agent directories without isolation.

Click **Install** on a card or in Details. Choose **Global** or **Current project**.
No agent selection or installed-agent prerequisite is involved. Reviewed Windows
paths are prepared for supported agents even before those agents are installed.
Custom/unknown configuration roots are conservatively omitted rather than guessed.
The dialog lists destinations for information; a green check means verified installed
bytes, not runtime compatibility. Documented incompatibility still excludes a target.

Shared `.agents/skills` roots are covered alongside dedicated Claude, OpenCode, MiMo
and Antigravity roots. Antigravity includes both the retained legacy CLI root and
`~/.gemini/config/skills`. The existing cross-process inventory/ownership mechanism
prevents duplicate writes to shared physical destinations. Verified pinned bytes
are reused across the entire batch. No symlink or junction is created.

Required/optional tools still use the same reviewed registry, shared detector and
installation providers as Doctor, with explicit confirmation and real terminal output.
The dialog is modeless so an interactive package-manager terminal remains usable.
Missing or unverified runtimes do not block copying verified skill files. The
preview and result retain unmet requirements. Only positively allowlisted helper
packages can be selected for installation; full applications such as Godot,
Blender and LibreOffice show detection/version information and official manual
installation links. A failed helper does not block independent skill files or
indicate runtime readiness. Cancel still stops the operation. Skills are never
automatically executed. Managed local execution remains unavailable where its
security/runtime requirements cannot be enforced; external agents executing
upstream commands are outside this boundary.

Preview ownership checks do not rehash every installed file. Full manifest/hash
checks remain mandatory before accepting installed copies and before removal.
Requirement previews reuse shared detection caches, use at most three concurrent
checks and a ten-second budget. Timeout is Unknown, never Not Installed.
Progress shows the stage, skill/tool, download size/speed when known, current
file/count during verification and elapsed time below the progress bar.

Installed groups by stable skill ID plus source identity, presenting one card across
agents, revisions, scopes and projects. Existing records are read without a destructive
migration. Each recorded destination is checked asynchronously with bounded concurrency;
missing/modified copies and missing expected destinations are reported. One Uninstall
confirms all registered paths/scopes, processes independent destinations, preserves local
edits/unmanaged files, and reports partial removal. Shared dependencies are never removed.

See [universal installation report and native captures](skill-universal-installation.md)
and [shared dependency architecture](skill-dependency-installation.md).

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
A license outside the skill root is fetched from the same pinned repository commit,
checked against the catalog evidence hash and preserved as `.rtl-upstream-license`
in the owned verification manifest. Textual external references are not fetched or run. Existing destinations are never overwritten or
adopted. Credentials, keys and authentication settings are not read or stored.

Removal re-reads the inventory under an exclusive cross-process file lock, validates
the agent root and unique ownership marker, checks links and the full exact file
set, then asks confirmation. Modified or additional files block removal. Verified
content is moved to a sibling quarantine before inventory changes; failure before
deletion restores the directory. Only that owned child is deleted; agent roots,
other skills and project files remain intact. Removal intent is durable so a
partially completed deletion is not silently forgotten.

## Fault boundaries and known limits

- No automatic updates, external source adapters,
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

## Fast Updates preview

Opening Updates uses a metadata preview against the shared validated catalogue; it does not query individual upstream repositories or hash installed skill files. Disk state remains Unverified until an explicit inspection or update. Update application still fully verifies the selected destination and backup before publishing and rejects modified/extra files. Each eligible item has its own Update available action and displays the catalogue updatedAt date; selection and batch actions remain available. Version/content hashes determine changes, not the local installation timestamp.

Validation: Debug build succeeded without warnings; update transaction/recovery/rollback tests and English/Persian/Arabic WPF previews passed. The regression verifies that edited local bytes do not slow/block metadata classification yet cannot be overwritten when the selected update is applied.

### Returning to Updates after applying

Current revisions are grouped in a collapsed Up-to-date installations section, rather than appearing alongside pending changes. Returning from Installed or Discover rereads persisted inventory and recalculates eligibility. Concurrent checks coalesce and retry against the latest inventory/catalog instead of silently dropping the final refresh. A WPF regression confirms an update, navigates away and back twice, checks that no update action returns and verifies the persisted revision; the Arabic flow exercises Update all, while English/Persian exercise individual/selected preview actions. Failed updates remain pending with their operation outcome visible; confirmation is required before applying.
