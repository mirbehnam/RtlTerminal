# AI Agents — Phase 1

Open **AI → Agents**. The page is an internal, singleton tab in the main window,
not a separate application. Windows is the initial environment. Select a registered
WSL distribution from the environment menu to inspect Linux tools.
That action can start the chosen distribution; opening Agents never starts WSL.

Installed executables are discovered independently of package-manager availability.
Opening the page automatically checks update metadata after local discovery.
A top **Update available** banner and per-agent status appear when a newer version
can be compared against an installed version. The **Update** button enables only
when both an update and a supported mutation adapter are available. Nothing is
automatically installed. The installation selector supports multiple paths. **Details → Locate executable**
adds an executable outside the known locations. An unknown installation method is
inspect-only, with Doctor available if supported. Launch is absent from management
cards and available separately through **AI → Launch Agent**.
This prevents guessing how to upgrade/remove a tool.

## Verified catalog and supported operations

| Agent | Executable | Confirmed Windows installation route | Source |
| --- | --- | --- | --- |
| OpenAI Codex CLI | `codex` | `npm install -g @openai/codex` | [OpenAI CLI docs](https://developers.openai.com/codex/cli), [repository](https://github.com/openai/codex) |
| Claude Code | `claude` | `npm install -g @anthropic-ai/claude-code@latest` | [Anthropic setup](https://code.claude.com/docs/en/setup) |
| OpenCode | `opencode` | Standalone Windows binary; automatic install disabled | [OpenCode installation](https://opencode.ai/docs/) |
| Antigravity CLI | `agy` | Official Windows PowerShell installer; native updates use `agy update` | [Google installation](https://antigravity.google/docs/getting-started/?tab=cli), [CLI reference](https://antigravity.google/docs/cli/reference/) |
| MiMo Code | `mimo` | `npm install -g @mimo-ai/cli` | [Xiaomi announcement](https://mimo.mi.com/docs/en-US/news/latest/mimocode), [repository](https://github.com/XiaomiMiMo/MiMo-Code) |

Sources checked during implementation on 2026-12-08. Current OpenCode documentation
explicitly does not support Windows package managers. No legacy npm package name
is guessed. Follow its official standalone download instructions instead.

Gemini CLI is no longer listed. Antigravity uses the official
`https://antigravity.google/cli/install.ps1` installer, shown explicitly in the
command preview before it is downloaded/executed in a real terminal. No script is
run merely by opening Agents. Its default Windows installation directory is
`%LocalAppData%/agy/bin`; a verified executable there supports `agy update`.
Unknown/custom installation provenance does not authorize update or removal.
Known native executables support selected-file removal as described below;
reinstall remains restricted to verified npm installations.

The npm adapter supports install, update, uninstall and reinstall. It verifies both
the shim content and adjacent package manifest before classifying a detected
installation as npm, and checks that the npm executable uses the same prefix.
Reinstall explicitly previews `install --force`. Dependencies are never installed
automatically. Details lists prerequisites, publisher and official links.

Scoop, Chocolatey, Bun and manual installations are detected through executable/shim
discovery; unsupported provenance remains **Unknown**. Claude's WinGet installation
and known native locations are recognized separately. No guessed uninstall command
is used. WSL discovery, supported npm installs and version-confirmed Doctor commands
are available; WSL update/removal adapters remain unsupported.

## Architecture and startup boundary

- `Features/AI/AgentModels.cs`: provider catalog, installation and operation states.
- `AgentDetection.cs`: extensible `IAgentProvider`, local/explicit WSL discovery,
  bounded version probes, shim provenance and argument-safe process execution.
- `AgentManager.cs`: memory/persistent cache, single-flight discovery, a two-probe
  process limit, cross-window conflict prevention and official version metadata.
- `AgentsView.cs`: native WPF cards, installation selector, details, localized
  controls and explicit command preview. The view delegates I/O to services.
- `Views/MainWindow.AiAgents.cs`: lazy page factory and existing-tab integration.
- `Services/TerminalCommandPlan.cs` and `Terminal/TerminalCommandScript.cs`:
  reusable command contract and completion transport, independent of AI providers.

The existing MainWindow tab strip, pane creation, ConPTY output/input, themes,
title-bar styling, localization, startup instrumentation and test executable are
reused. An internal-content tab has no running shell and cannot be split, joined
or detached into a terminal pane. Other terminal tabs continue operating normally.

Before the first terminal is usable (or an explicit user request), there are no AI
views, services, cache reads, discovery probes or network requests. Lightweight menu
items and an empty content host are created at startup. After a prompt is ready,
one bounded, idle-priority, offline preparation loads the shared cache and validates
local installations. No periodic scanner or WSL startup is scheduled. Opening the
Agents page remains lazy. Tests assert zero counters during window construction and
no shell for the internal page. Session-only PowerShell integration provides an
atomic prompt check for Smart Launch; see the behavior and limits below.

To add an agent, register its definition in `AgentCatalog`; use the shared local
provider or add an `IAgentProvider` for tool-specific requirements. No terminal
engine changes are required. No Skills catalog, repository, network service or
placeholder menu has been created for future phases.

## Commands, verification and cancellation

Each action first re-detects the installation, builds a provider-owned plan and
shows its executable/arguments, method, environment and working directory. Nothing
runs until **Run Command** is confirmed; this also confirms removal/reinstallation.
Unknown or incompatible mutation methods are disabled.

The command host creates a real PowerShell ConPTY tab using the existing output
loop. A locally generated, encoded script invokes the executable with individually
quoted arguments. It records the child command's `$LASTEXITCODE` through a unique
operation result file watched asynchronously. The shell uses `-NoExit`, so output
remains and the terminal accepts further commands after completion. No execution
policy or agent security settings are changed.

Success requires exit code zero **and** fresh provider verification. An Update
also requires a verified resulting version at least as new as the advertised
version; a gradual vendor rollout cannot be reported as a successful update while
the older version remains. Uninstall
requires no remaining discovered installation; another override is reported rather
than silently accepted. The tab becomes Verifying and then Installed/Removed or
Failed, with a green check only after verification. Installation state is separate
from transient operation failure/cancellation.

Closing an active command tab asks for confirmation. Cancellation terminates that
tab's session, not another tab. Closing the Agents page cancels its jobs; closing
the app cancels all jobs. A missing completion result or early shell exit is not
reported as success. Completed output tabs are not auto-closed.

## Cache and fault handling

`%LocalAppData%/RtlTerminal/Cache/AI/agents-v4.json` is limited to 256 KiB and 50
recent entries. Unique temporary files are atomically renamed into place. Discovery
results have a five-minute freshness window; version metadata has a one-hour
window and is checked when the Agents page is opened; **Check updates** forces
revalidation. Antigravity metadata comes from the strictly scoped CLI section of
Google's official changelog (bounded to 2 MiB), not from its App/IDE version numbers.
OpenCode uses its official repository release metadata. Other supported agents use
npm registry version metadata. Network content never supplies executable commands.
Cached paths are revalidated
before use; actions re-detect even when the displayed cache is fresh. Cache is not
an authorization or installation source of truth.

Network metadata supplies version strings only, never commands. Offline/invalid
responses preserve last-known metadata. No credentials, account configuration,
tokens, terminal output or authentication files are read or cached. Process
arguments are structured or PowerShell-quoted; probes have ten-second timeouts
and bounded output. Provider/cache failures are isolated and diagnostics use
exception types rather than raw command output. User-facing operations have a
fault boundary and retain the other terminal sessions.

## Validation and measured performance

Release solution build: **0 errors, 0 warnings**.

Executed headlessly, without controlling the screen:

- `--ai-agents-tests`: zero startup activity, singleton/internal tab, theme resources,
  corrupt cache, persistent cache round trip, mocked access denial/provider faults,
  automatic page-entry update checks, banner/button enablement, semantic version
  comparison, CLI-only Antigravity metadata parsing, offline/invalid metadata, multiple executable paths/versions, verified npm shim,
  unknown-method restrictions, timeout/cancellation and conflict prevention.
- Real ConPTY tests: child exit codes 0/7/9, live output, persistent interactive
  shell, integrated command tabs, verifier callback and cancellation.
- Regression suites: Quick Input, startup directory picker, tab colors and all
  18 buffer tests (RTL, OSC 8, resize/reflow, terminal modes and scrollback).

Six alternating, identically configured Release self-contained x64 probes compared
base `747c550` with the AI working tree on the same machine before first AI use:

| Metric (median) | Baseline | AI candidate |
| --- | ---: | ---: |
| First UI frame | 1667.69 ms | 1619.07 ms |
| First terminal output | 1817.0 ms | 1773.89 ms |
| UI + terminal ready | 1905.04 ms | 1837.2 ms |
| Peak sampled working set | 151.8 MiB | 152.75 MiB |
| Peak sampled threads | 32.5  | 33.0  |
| Last sampled process CPU time | 1859.38 ms | 1835.94 ms |

These are warm OS-cache measurements, not reboot-cold starts. Sampling uses 25 ms
intervals; fractional thread medians reflect an even sample count. The small timing
differences are normal run variability, not a claimed speed improvement. This
sample showed no startup regression. Raw local data is under
`artifacts/ai-benchmarks/final/`; an initial three-run comparison was noisier and was not
used to claim a performance change. No formal cold-start, rendering-throughput or
UI-latency benchmark was performed.

## Remaining technical limits

- No real agents were installed/uninstalled during tests. Command execution and
  detection were tested with controlled fixtures and real ConPTY sessions, without
  modifying the user's agent installations or authentication.
- Live WSL distro execution and every external installer/version combination have
  not been certified. WSL operations require explicit distro selection.
- Package-manager provenance beyond verified npm is intentionally read-only.
- The command preview uses a themed WPF modal; the main manager remains an internal
  tab. No WebView or additional UI framework was added.
- Crash recovery across interrupted package-manager mutations is not transactional.
  On reopening Agents, Refresh determines current installation state; terminal
  output is not persisted as a potentially sensitive log.

No release, repository creation, commit or push is performed by this implementation.

### Read-only probe on the developer machine

The provider was also run against the actual Windows PATH and known locations:
Codex was detected as npm, version `0.174.0`; Claude Code was detected as runnable,
version `2.1.50` (the WinGet-located executable retains unknown mutation provenance).
OpenCode's command returned successfully without a parseable version. The legacy
Gemini entry has since been replaced by Antigravity. MiMo's version probe timed out
and correctly remained **Unknown**, rather than being reported as absent.
Antigravity was not present on PATH during the replacement check; its native
installer and self-update were not executed as part of testing. No installer or uninstall operation was run by this probe.


## Update workflow and card UI refinement

The page now keeps stable card controls during discovery and version checks.
Single installations show a compact LTR path with Copy path, a full tooltip and
selectable full path in Details. Multiple installations alone show a selector
labeled by installation method/version. Selection and expanded Details survive
refreshes. Launch/Install/Update are primary actions; destructive actions live
under More.

Refresh installation reads local paths, versions and provenance without forcing
an online version request. It also resets the manual-check guard. After a successful
manual Check updates, the control becomes disabled Checked until Refresh or the
Agents tab is closed/reopened. A failed manual check remains retryable, and automatic
page-entry checks do not consume the manual check. Request state is kept per
environment and agent instead of in disposable buttons.

Claude's default WinGet package location is recognized. Its available version is
queried from the exact Anthropic.ClaudeCode WinGet source, not npm. Before a confirmed
upgrade, the package is validated with winget list; the real command tab uses
winget upgrade --id Anthropic.ClaudeCode --exact --source winget. Claude's verified
native .local/bin installation uses claude update. MiMo's native .mimocode/bin
installation supports mimo upgrade only after a successful non-mutating
upgrade --help capability probe. Unknown methods still have no guessed updater.
A newer version without a verified updater has an inline explanatory message.
Native Claude/MiMo metadata uses their official GitHub releases; npm and WinGet
keep their respective release sources. No actual user installation was upgraded
or removed during automated validation.

Tests additionally cover persistent Checked state, Refresh reset, network-failure
Retry, stable Details, source-aware WinGet enablement, MiMo capability gating and
compact-path preservation. UI resources and command-host regression tests pass.


### OpenCode provenance and compact card transitions

Existing OpenCode npm installations now verify both the shim and manifest against
an explicit allowlist (@opencode/cli or opencode-ai). That identity is carried into
update/uninstall plans and npm version checks. If a successful executable probe
returns no version, a verified manifest version is displayed with a package label;
failed or timed-out executable probes are not hidden by this fallback. The cache
schema was advanced to v2 so older Unknown records are rediscovered once.

Cards use a one-time 160 ms fade and 6 px upward transition with at most 100 ms of
stagger, respecting the Windows client-area animation preference. Refresh does not
restart the animation. Padding, heading size and vertical spacing were reduced.
No animation library, startup task or additional process was introduced.


### Compact actions, badges and automatic WSL discovery

Path/Copy path controls are now inside Details. Launch, Update, Check updates and
More share one horizontally scrollable action row rather than wrapping onto two
rows. Refresh installation controls were removed from the page/cards; closing and
reopening the tab resets the manual Checked state. Status and installation method
are shown as adjacent badges beside the agent heading. The AI tab defaults to the
palette red #DC0F3E, with the existing inactive-tab dimming behavior.

The manual WSL distribution field and its toolbar were removed. The small environment
button beside the title asynchronously enumerates registered distro names through
the existing WslProfiles registry provider. Listing names does not start WSL. A distro
is started for agent detection only after it is explicitly selected.

### Selected-installation removal and WSL installation

Uninstall now supports npm installations, Claude's verified WinGet package, and
native launchers at the exact known Windows locations for Claude, MiMo, OpenCode
and Antigravity. Native removal removes only the selected executable. It does not
invoke MiMo's data-deleting uninstaller, recursively delete directories, remove
credentials or conversations, or edit shared PATH entries. Cached versions and
other residual files intentionally remain. Reparse-point ancestry is rejected;
the executable's SHA-256 is checked again in the command tab before removal.
Running agents must be closed first. Removal is confirmed by the user and then
verified against the selected path; other installations are retained and shown.
Unknown installation methods and WSL removal remain unsupported.

WSL Install is available for Codex, Claude, MiMo and OpenCode using their official
npm packages, including `@opencode/cli` as documented at
https://opencode.ai/docs/. The command runs in the explicitly selected distribution
through the existing ConPTY command host. Node/npm are required in that environment;
missing prerequisites produce an actionable terminal error. No sudo, automatic
dependency installation, or Windows npm fallback is used. The resulting agent is
detected again inside that distribution. Antigravity's WSL installation adapter is
not yet implemented. No actual user installation was performed during tests.

Absent agents show Install and Details, with Launch/Update/Check updates/More and
the installation-method badge hidden. Unknown detection does not authorize an
installation. Version arrows are displayed only for strictly newer remote versions,
so a lagging Antigravity changelog cannot suggest a downgrade.

Validation: Release solution build passed without warnings; all AI tests passed,
including temporary-file native removal, changed-file refusal, configuration
preservation, multiple-installation verification, WSL command construction, absent
agent UI actions and older-release presentation. Real WSL installs and removal of
actual user agents were not executed. A self-contained preview is available under
`artifacts/ai-agents-preview/win-x64`.

### Doctor and compact scrolling

Launch has been removed from management cards and the CRUD action model. More contains Doctor for
Codex and Claude only when a successful root `--help` command advertises `doctor`.
Capability probing runs during on-demand, bounded asynchronous detection; only the
boolean is cached with the installation path/version in cache v4. Failed help probes
do not invalidate a successful installation/version probe. Other agents, absent
agents and versions without Doctor do not display the command.

Doctor previews the exact command before running it in an existing ConPTY command
tab. It uses the selected Windows executable or the selected WSL executable and
distribution; the working directory is that environment's home. It does not require
npm, invoke auto-fix flags or automatically answer interactive questions. Output
stays in the terminal and is not copied to the AI cache or application diagnostics.
Installed state is not replaced by diagnostic results. The tab displays the actual
exit code with no installation-verification checkmark, including for exit zero.
Generic command plans now optionally customize exit titles and verification marks.

Page horizontal margins are 12 DIPs and card horizontal padding is 8 DIPs. Mouse
wheel events over the horizontal action scroller, read-only path field and closed
installation selector are forwarded to the outer page scroller; open selection
popups retain their normal scrolling behavior.

Release build and AI tests passed, including fixture-based help capability detection,
exact Windows/WSL command plans, hidden unsupported Doctor actions, removal of Launch,
mouse wheel forwarding, real ConPTY diagnostic exit codes (0 and 2), and independent
result/verification indicators. No real Doctor command or automatic fix was executed.
The self-contained preview is `artifacts/ai-doctor-preview/win-x64/RtlTerminal.exe`.

## Smart Launch Agent and shared cache

Implementation responsibilities: `Features/AI/AgentLaunch.cs` owns target selection,
validation and command construction; `Views/MainWindow.AgentLaunch.cs` integrates
menus, deferred preparation, cancellation and existing tabs/panes;
`Terminal/ShellLaunchBridge.cs` owns the temporary shell handshake. Shared state is
in `AgentManager`; card/theme resources remain in the existing presentation system.
`tests/RtlTerminal.RenderTests/AiLaunchTests.cs` covers policy, cache, live UI/ConPTY
integration and the shell component benchmark. Existing terminal command hosting,
profile construction and startup instrumentation are reused.

**AI → Launch Agent** lists previously verified runnable installations, including
unknown installation methods. Agent/environment/path choices come from a shared
in-memory snapshot; merely opening the menu performs no I/O. Multiple environments
are grouped under the agent, with explicit Windows/WSL distribution choices. Multiple
copies can be selected by version/path. Empty menus are disabled. Cached installations
are re-detected and the exact selected executable is validated before launch; a stale
entry never silently switches to a different installation.

The Agents page uses the same lazy `AgentManager.Shared` service. Memory/disk data
appears first, then cancellable background discovery refreshes each card. Provider
changes publish immutable snapshots to the page and menus after install/update/remove
without restarting. Unknown, Installed, Not installed and Update available retain
their own states; installed/absent/update badges have green/amber/blue tints from the
existing Light/Dark resource system.

After the first prompt (or output from a shell without prompt reporting), a single
context-idle preparation waits for quiet output, with a bounded 15-second deferral.
It runs only after UI/terminal startup readiness. The shared preparation has a
25-second cancellation deadline. It reads cache first; valid cached Windows files
need only local existence checks. Missing/stale entries use sequential, below-normal
priority local version probes. No update HTTP, package-manager commands, Doctor
probes or WSL starts occur during preparation. UNC/network paths are excluded.
WSL data stays cached until the user explicitly selects that environment or launches
its agent. No periodic scanner is created. After initialization, Windows Environment
change notifications coalesce into a bounded offline refresh; user PATH changes do
not modify existing sessions. New launch shells receive the refreshed PATH.

Smart reuse is authorized by the shell itself, not terminal text, cursor positions,
keyboard-history counts, or the permanent `HasUserInput` flag. PowerShell/PowerShell 7
install a session-only PSReadLine handoff during their first input read, after the
first prompt is displayed. The existing read-line function is preserved. A nonempty
accepted line permanently marks that shell used, even when history is disabled or
the screen is cleared. On an explicit launch request, PSReadLine atomically checks
its real buffer is empty and no earlier command was accepted before inserting and
accepting the selected quoted executable. Typing and erasing text remains reusable.
The handoff uses a per-pane token, expiring local request and an unbound
Ctrl+Alt+F12 binding; existing bindings are not overwritten and no profile files are
edited. Request files are removed after success, refusal or cancellation. Ambiguous
handoffs are reported without automatically launching a second copy.

The host additionally checks pane/session identity, environment compatibility,
PATH freshness, macro/operation activity and absence of child processes. Uncertain
states, internal AI tabs, used/dirty PowerShell prompts, incompatible environments,
Git Bash and WSL shells without this verified bridge use a **new tab**. This is an
intentional safety fallback: reliable empty-buffer introspection for those shells
is not implemented. Split operations target only the captured active pane.

CMD has an explicit user-requested manual-input exception for Windows agents:
append the safely quoted selected executable and Enter to the current active pane,
even if it contains pending text or has previously executed commands. Existing text
is never cleared, the working directory/environment is unchanged, and no claim of
successful application startup is made merely from input delivery. Input goes to
the pane's current foreground program just as manual typing would. WSL targets,
changed/closed destinations and managed macro/operation conflicts retain the existing
environment/identity guards. Real CMD tests confirm that a pending `rem` prefix
keeps the command commented out, then a later launch executes in the same used CMD
session without creating another tab.

Launch reuses the existing terminal views, pane/tab lifecycle, native ConPTY,
directory handling, RTL rendering and keyboard input. No second terminal engine is
created. Compatible current directories are retained; otherwise Windows home or the
target distribution's home is used. No unsafe flags, elevation or automatic Agent
execution are added. WSL direct-agent tabs finish when that agent exits; Windows
launch tabs retain their PowerShell shell. Doctor remains under each supported
agent's More menu; no future AI Hub placeholder menus were added.

### Validation and performance (2026-12-08)

Release solution build passed with no warnings. Tests passed for shared cache-first
loading, cache-driven menu updates, unknown-method launch, stale-entry rejection,
environment policy matrix, dual-theme badges, real integrated tab reuse/new-tab
fallback, and independent Windows/WSL menu groups. Real ConPTY tests on both Windows
PowerShell and PowerShell 7 passed for pristine, typed-and-erased, nonempty, previously
executed/cleared and changed-target cases. Regression checks passed for Quick Input,
WSL/shell profiles, split distribution retention, startup directory choices, tab
colors and all 18 buffer tests. Live Agent accounts or paid requests were not used.
Actual WSL Agent launches and Linux shell reuse were not exercised.

Three self-contained process samples per build, with the same user settings and
25 ms process sampling, compared `ai-doctor-preview` to `ai-smart-launch-preview`:

| Median metric | Before | Smart Launch |
| --- | ---: | ---: |
| First UI frame | 939.17 ms | 937.95 ms |
| First terminal output | 1026.69 ms | 1043.62 ms |
| UI + first-output probe ready | 1145.74 ms | 1166.73 ms |
| Peak sampled working set | 165.92 MiB | 164.56 MiB |
| Peak sampled threads | 32 | 33 |
| Sampled process CPU time | 1437.50 ms | 1343.75 ms |

These are small, warm-OS-cache samples, not reboot-cold startup, a UI-latency study
or a rendering-throughput benchmark. They do not establish a speed improvement or
literal zero cost. In a separate three-pair Windows PowerShell component probe,
median first prompt was 256.77 → 270.19 ms and acceptance of an empty first line was
332.11 → 370.23 ms. Lazy first-read initialization reduced the original pre-prompt
registration cost, but the shell bridge still has a measurable first-input cost.
Raw timings are in `artifacts/ai-smart-benchmark/`; reproduction uses
`--performance-probe`, `--ai-shell-benchmark`, `--ai-launch-tests` and
`--ai-agents-tests`. Preview: `artifacts/ai-smart-launch-preview/win-x64/RtlTerminal.exe`.


## Windows shell manual launch update

Launch Agent now appends the quoted executable command and Enter directly to the
active CMD, Windows PowerShell or PowerShell 7 pane for Windows agents. Existing
input is preserved; prior command execution no longer forces a new tab. This is
manual input delivery: the foreground application receives it, and existing text
can affect the command. Managed operation and destination identity guards remain.
Normal shell startup no longer installs the PSReadLine launch bridge or reserves
a key binding. No PSReadLine dependency is required for agent launch. Cross-environment
launches and nonterminal pages still create an appropriate terminal tab.
The launch submenu uses the short label Codex.
This behavior supersedes the earlier PowerShell atomic handoff description above;
the historical benchmark measurements describe that earlier implementation.
