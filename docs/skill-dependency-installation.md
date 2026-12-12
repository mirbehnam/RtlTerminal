# Skill installation and shared dependency management

Current policy: [Universal installation](skill-universal-installation.md). Choose
Current project or Global; all supported reviewed destinations are automatic, regardless
of installed agent executables. There is no per-agent selection. Unknown compatibility
is retained in Details, not presented as incompatibility. The shared dependency workflow
below remains in use.

Required and optional requirements use the existing catalog-ID allowlist and shared
`ToolRegistry`/`ToolDetectionService` through `SkillRequirementService`. Installed,
missing, outdated and unverifiable requirements remain distinct. Checking happens
asynchronously after explicit dialog opening, with no startup registration or warmup.

Missing required tools with reviewed install providers start checked; optional tools
start unchecked. Shared packages have one checkbox and one operation. First click
prepares a preview; Confirm install authorizes the displayed commands/downloads and
destinations. Scope, method and environment are shown, official source is available
on the command preview tooltip. Tools' package scope is independent of skill scope:
Current project does not imply a project-local FFmpeg or system package installation.

## Execution and reuse

`SkillDependencyInstaller` is a small orchestration adapter, not another installer.
It groups by package identity and invokes the existing tool planner/installer, which
owns process verification, package locks, integrity checks, environment refresh,
download policy and targeted detection-cache invalidation. The existing command
host is marshalled onto the owning WPF dispatcher; commands run in interactive real
terminal tabs. The owned install dialog is modeless, keeping those terminals usable.

After tools complete, required requirements are rechecked with their version constraints.
Missing/outdated/unknown required items stop skill installation; there is no bypass.
Pinned source/manifest verification, safe staging and independent destination results
remain in `SkillInstallService`. Verified bytes are reused only within the batch.
Each destination is independently verified; a conflict does not block other targets.

Shared destinations add a separate agent record referencing the original ownership
marker, only after byte verification and matching skill/source/revision/content identity.
Removing an association retains remaining owners' files; final removal validates the
marker, exact manifest and links before quarantine/delete. Modified or unmanaged files
remain protected. Existing inventory records remain readable (optional OwnerId field).

## Cache and lifecycle

The existing tool cache is invalidated per package component after each tool operation.
Requirement fingerprints include dependency metadata, skill revision/content ID,
project, PATH identity, relevant tool generations/executable stamps and package context.
The catalog cache, artifact cache and installed inventory remain separate.

Dialog work is cancellable. Closing a running dialog requests cancellation and closes
after settlement; Cancel retains a result view. Closing the library cancels its owned
dialog. Cancellation of a package manager does not promise rollback. Existing terminal
sessions are not restarted. Portable PATH publishing follows the existing shared tool
provider's validated User/Process behavior; the dialog introduces no new PATH mechanism.

The downloader now forwards bounded byte-transfer progress through the existing
`SkillHttpTransport`; origin allowlists, no redirects and pinned integrity stay intact.
Tool progress and skill byte progress use the fixed footer. Unknown sizes and package
manager output remain indeterminate; percentages are never inferred from output text.

## Supported methods and limitations

- Native Windows only. WSL/UNC skill targets remain unsupported; opening the dialog
  never starts WSL. Tool installations use the existing Windows scope/provider policy.
- Automatic dependencies are those already supported by the reviewed Tool Registry:
  WinGet/npm plans and the verified FFmpeg portable fallback. Missing WinGet, Node/npm
  or provider prerequisites are reported; they are not recursively installed.
- Current providers install missing tools. Outdated tools require manual upgrade;
  no guessed update command or redundant reinstall is offered.
- Python/Node package environments, external services and unmapped dependencies retain
  existing read-only checks/manual verification. No arbitrary pip/npm command is built
  from remote names. Required unknown checks block installation conservatively.
- Agent roots and supported project roots are unchanged from the existing documented
  Skill Library target policy. This change does not add runtime compatibility claims.
- No live package manager was used to install a tool on the developer/user system.
  Automated installation tests use controlled temporary probes, hosts and HTTP fixtures.

## Validation (Windows, 2026-12-12)

- Release application/test build and Debug application build: zero warnings/errors.
- Skill suite: real WPF Global/project/default selection, required/optional defaults,
  shared-package deduplication, preview, running/cancel states, Light/Dark/Persian,
  modeless owner access; verified temporary skill install/removal/shared ownership;
  unselected required dependency refusal, successful dependency recheck, unmapped IDs,
  cancellation, unmanaged conflict with independent successful target, manifest/hash
  failures, cache fault cases and prior snapshot tests.
- Shared tool/download suites: allowed origins, bounds, hashes, cache, timeouts,
  cancellation, package serialization, independent FFprobe verification and resume.
- Doctor, AI Agents and Voice Input regression suites passed. Voice/full-suite registry
  fixtures require access to their isolated `Software/RtlTerminal.Tests` keys.
- Full RenderTests and BufferTests passed, including actual ConPTY, renderer, keyboard,
  settings, themes, tab/split/window management and clipboard regressions.
- MainWindow construction asserts no new Skills or shared-tool counter changes.
  A real Release `--performance-probe` run recorded first frame 1087.318 ms and first
  terminal output 1235.307 ms; all six Skills and six tool/download startup counters
  were zero. This is a startup-boundary check, not a paired cold-start benchmark;
  no statistically controlled before/after timing or CPU/memory comparison is claimed.

## Actual native captures

Running WPF controls, using the existing immutable catalog fixture and isolated
detected-agent/tool/command fixtures. No generated mockups or real user installations.

![Global](assets/skill-library/install-global-dialog.png)
![Current project](assets/skill-library/install-project-dialog.png)
![Missing required and optional tools](assets/skill-library/install-missing-dependencies.png)
![Reviewed installation plan](assets/skill-library/install-command-preview.png)
![Running dependency installation](assets/skill-library/install-progress.png)
![Persian RTL](assets/skill-library/install-persian.png)
![Light theme](assets/skill-library/install-light.png)

Implementation commit: `80636b2`. No push, release, version change or remote catalog
repository modification is part of this task.
