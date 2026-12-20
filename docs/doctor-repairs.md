# AI Setup Doctor repairs

## C and C++ tool paths

In **Suggested Tools**, use **Recheck** for Clang C/C++, GNU C/C++, CMake or
Ninja. Discovery checks known installation folders as well as PATH. A verified
tool found outside PATH exposes **Add to PATH**, with Doctor's usual confirmation,
administrator requirement and recovery backup. The action adds the executable's
folder to User PATH and the Doctor process, preserving Machine PATH. Open a new
terminal afterwards. Tools already reachable through PATH are not added again.
No compiler is installed automatically. See [the live verification report](cpp-pack-live-review.md).

Every Warning, Failed, Unknown, Cancelled or Optional result exposes a primary
Fix, Install or Fix options button. A healthy shell shows a green status, without
a repair button. All shell checks share one compact card. Their original result
IDs, independent statuses and diagnostic report entries remain unchanged.

## Action selection

The UI prefers executable provider remediations (environment refresh or a trusted
command plan). Install is used for installation plans. Documentation/manual-only
items expose Fix options, expanding the relevant guidance and official links.
A missing optional dependency is not treated as required. Unknown states and
network/configuration failures are never repaired by blindly reinstalling tools,
disabling TLS or changing folder ACLs. PATH entries are never removed automatically.

PowerShell 7 and Git Bash offer exact WinGet package installations when missing
and WinGet is available. If absent, official installation documentation remains.
An inaccessible or timed-out installation does not trigger a guessed reinstall.
Built-in Windows shell failures offer the supported SFC system-file repair with
an impact/command preview. The app does not execute repairs during detection.

## Elevation and execution

DoctorRepairCommands wraps confirmed Windows command plans marked RequiresElevation
only when the app is not already elevated. It uses Start-Process -Verb RunAs,
waits for the separate elevated PowerShell process and propagates its exit code.
Paths and arguments are encoded/quoted, never concatenated as untrusted commands.
Cancelling UAC or failure to start is reported as failure, not success.
Linux repairs cannot use Windows UAC. Installers may request their own UAC when
needed; the entire terminal application is not restarted as administrator.

The preview explains that an elevated repair uses a separate window. Closing the
tracking tab does not cancel the elevated process. The wrapper does not attempt
to kill administrator processes from an unelevated application.

Repairs are serialized in the page; scans/rechecks are blocked during mutation.
After command completion, affected checks are invalidated and rerun. Exit zero
alone is not described as proof that the original issue was fixed. Reports retain
each actual recheck status. Shell profile/configuration files and user credentials
are not overwritten by this feature.

## Sources and validation

- https://learn.microsoft.com/powershell/scripting/install/installing-powershell-on-windows
- https://git-scm.com/downloads/win (notes the Git.Git WinGet package is community-maintained)
- https://support.microsoft.com/windows/using-system-file-checker-in-windows-365e0031-36b1-6031-f804-8fd86e0ef4ca

Headless WPF tests verify the grouped shell card, per-issue action buttons, absence
of repair actions for healthy shells, UAC wrapper construction, already-admin and
non-admin decisions, Linux rejection, and the existing ConPTY command/recheck flow.
Tests do not run SFC, install software, or trigger real UAC on user settings.


## Administrator-only Doctor entry

AI Setup Doctor now requires an administrator token before opening. The menu
checks access before creating its view, diagnostic service or cache. In a normal
RTL Terminal process it requests UAC and starts the same executable with
`--ai-setup-doctor`. The original window and its terminal sessions stay open.
Declining UAC does not open a local Doctor page. Launching the dedicated argument
without elevation also requests UAC and exits without constructing a window.
The elevated instance opens directly to Doctor, skipping the initial shell and
folder chooser. Other terminal tabs created inside that elevated window also run
with that instance's administrator privileges. It is not possible to elevate only
one WPF tab within an existing process. When supplying a different Windows account
to UAC, per-user diagnostics apply to that elevated account.

Access tests inject a process launcher and verify already-elevated access, the
runas launch contract, denied UAC and failed launch. They do not trigger a real UAC
prompt or elevate the test runner.


## Executable PATH repairs and move/resize regression

Confirmed missing PATH entries now provide Fix PATH. The repair revalidates each
selected entry immediately before writing, removes only those still definitely
missing and preserves raw unrelated entries, empty segments and registry value
kinds. It applies to User, Machine and the current Doctor process. Unavailable
storage, network shares and access errors are not removal candidates.
Missing verified agent binary directories provide an action to append them to
User/current-process PATH, preserving Machine PATH and existing precedence.
The executable and directory must still exist before addition.

Before either change, DoctorPathRepair commits and decrypt-verifies a user-DPAPI
snapshot of the exact User, Machine and Process PATH values in
`%LocalAppData%/RtlTerminal/DoctorRecovery`. The directory is restricted to that
account, overlapping repairs use a file lock, and the latest ten completed
snapshot files are retained after successful operations. Registry changes use
optimistic conflict checks and independent readback. On failure already-written
values are restored only if no intervening change is detected. No backup or PATH
contents are logged. Existing shell processes retain their inherited environment.
Windows receives an Environment setting-change notification after successful repair.
Snapshots require the same Windows account to decrypt; the files are retained for
recovery and are not an interactive restoration UI in this version.

Fix options opens a dedicated themed dialog rather than merely expanding an
already-expanded Details panel. It exposes available official actions and recheck/
deep-scan controls. Unknown network, permission and arbitrary config failures do
not have a guessed one-click mutation.

Internal pages no longer contribute an intrinsic size to their containing overlay.
Native offscreen Win32 movement/resizing tests cover an expanded 4000-character
path, verify the caption remains in bounds and confirm the Doctor title remains
in the visual tree. These run without mouse automation. PATH filtering tests use
injected filesystem states; tests do not alter real User or Machine PATH.


### Root cause of window movement corruption

MainWindow.LocationChanged invokes UpdatePaneSizing for native moves. When Doctor
is selected, PaneScroller is collapsed and reports ActualWidth zero. The terminal
minimum-width calculation mistakenly counted the entire window as terminal chrome
and added pane minimum width to it. Repeated moves increased Window.MinWidth up to
the monitor width, producing sudden resizing and clipping of caption/content.
A regression test reproduced MinWidth = 1512 before the fix. UpdatePaneSizing now
resets the page minimum to 480 and returns for internal pages; normal terminal
layout also waits for a nonzero viewport. Switching to an internal page resets
this minimum immediately. Native offscreen tests cover normal chrome, menu-only
auto-hide and full auto-hide and assert the minimum does not grow during movement.


## npm/Git priority and agent-install failures

Missing npm is now always Required/Failed in the package-manager check, including
native-only agent inventories. Missing Git is Recommended/Warning independently
of Claude installation. Unknown/timeout results remain unknown; detection is not
converted to missing. The red overall summary follows failed results. Missing npm
and Git are promoted in that order above unrelated categories after each scan.
Native agents can still run without npm; this is the Doctor readiness policy for
npm-based installation/update workflows rather than an execution prerequisite.

Install npm runs in a real operation terminal. When WinGet is available it installs
OpenJS.NodeJS.LTS. Otherwise it downloads a Windows MSI from the fixed official
nodejs.org host, validates the selected version/architecture, matches SHA256 from
SHASUMS256.txt and checks a valid Authenticode signature before launching Windows
Installer with progress. Neither metadata nor remote content supplies commands.
The preview explains installation impact, including existing version managers.
The terminal verifier runs npm --version independently; exit zero alone does not
establish success. Affected Doctor checks are then rerun in Deep mode.

Agent Install/Reinstall exceptions before execution and non-cancelled failed or
unverified command results display a themed error dialog. Error text is sanitized,
the operation terminal remains available, and Fix problem invokes the MainWindow
Doctor-access callback. Administrator access/UAC follows the existing gate.
Cancellation does not show a failure prompt. The terminal engine does not depend
on Doctor; navigation is an optional presentation callback.

ButtonBusyScope provides shared immediate button feedback in Agents and Doctor:
an accent spinner beside the original label, disabled duplicate clicks, a Working
accessibility status and deterministic restoration in Dispose. Animation respects
Windows animation/high-contrast preferences. A dispatcher render yield allows the
busy indicator to paint before action execution, without artificial delay.

Tests cover severity independent of native/npm provenance, result promotion,
installer command construction and verification hooks, syntax-only PowerShell
parsing, sanitized error presentation, the Doctor navigation callback and busy
button restoration. They do not download Node or install software on the machine.
The scripted MSI fallback is a newly implemented installation path whose real
installation was not exercised during these checks.


## Prominent quick-install actions

npm/Git priority cards now put a 44-DIP primary button in its own row below the
issue summary. The shared PrimaryActionButton style pairs the dark-theme mint
background with a dark foreground, and the light-theme teal with white text.
Hover/pressed states preserve that palette. An optional slowly pulsing outline
attracts attention without fading the label; unloading/disabled states stop it,
and Windows animation/high-contrast preferences suppress continuous motion.
The agent failure dialog uses the same primary style for Fix problem.

Quick-install confirmation for npm/Git has a title, short plain-language summary,
one download/install button and a normal window close control. Technical commands
stay out of this dialog; real output and installer errors stay in the operation
terminal. Details on the issue card remain available but are initially collapsed.
Git now also has a fixed-official-source, SHA256-digest and Authenticode-verified
installer fallback when WinGet is unavailable, with independent git --version
verification. Missing official digest/signature blocks the fallback.

## Successful commands with pending verification

A verifier exception no longer discards a captured successful installer exit code.
Exit zero with an unsuccessful/inconclusive executable probe yields Verification
pending and a neutral tab icon, not Failed and not a green verified result.
Actual nonzero installer exits remain failures. Post-npm-install verification reads
the actual global npm prefix, including custom prefixes, before discovery.
NpmShimCommand resolves known package shims to an existing .js/.cjs/.mjs entry
inside the confirmed package root and invokes it through Node with structured
arguments, avoiding a secondary PowerShell process for those probes. Unknown shims
retain the existing fallback. No remote commands are read from package metadata.
Tests exercise the npm Codex fixture through real Node when available, preserve
exit zero when verification throws/returns false, and check the concise dialogs.
Real Codex/npm/Git installation is not performed by these tests.


## Version-prefix parsing correction

DoctorToolProbe previously used a word boundary immediately before the numeric
version. For Node/WinGet output such as v24.14.0 this skipped the major version
and matched 14.0, causing a false below-minimum failure after a valid install.
The parser now accepts an explicit v/V prefix, forbids matching inside another
version, and handles four-part PowerShell versions and Git's Windows suffix.
Tests cover modern/old Node probes with minimum-version comparisons, other tool
output formats and partial-number rejection. Doctor cache uses doctor-v2.json so
previous misparsed versions are not loaded from the old cache before rescanning.


## Status dashboard and Suggested tools

The summary uses four equal-width compact tinted cards: Passed, Warnings, Issues,
and Suggested, with small vector icons and real diagnostic counts. There is no
Last Scan card or Scan as Administrator button. Dark/light palettes share the app
resources and all four cards stay in a single responsive row. Counters start at a
dash until results exist. Unknown/unchecked states are never counted as passed.

Suggested is a curated tools category rather than every Optional diagnostic.
Its counter includes only missing suggested tools; clicking the blue card selects
that category. Initial tools are FFmpeg (media conversion/frame extraction) and
ImageMagick (resize/crop/format conversion for agent workflows). They are CLI media
utilities, not bundled AI models. A local registry makes additional tools easy to
add without changing the view or terminal engine.

SuggestedToolsCheck is registered lazily with Doctor and performs no startup work.
Windows Quick Scan checks executable paths without spawning version commands;
Deep Scan verifies -version. Installed tools show Passed and no install action.
Missing tools are Optional, never errors. An unknown/access-denied installation
cannot authorize a redundant installation.

Download and install directly executes the registered exact WinGet package after
the user's explicit click, in the existing operation terminal with live output and
independent executable/version verification. It does not show a second confirmation
dialog or automatically install anything during scanning. Packages: Gyan.FFmpeg
(the Gyan Windows provider linked by ffmpeg.org) and ImageMagick.Q16-HDRI (documented
by ImageMagick). If WinGet is unavailable, the one-click button is visibly disabled
with an explanatory tooltip; official download links remain available. WSL is not
started to detect or install these Windows suggestions.

Sources: https://ffmpeg.org/download.html and https://imagemagick.org/download/.
Tests mock installed/missing tools, validate exact package plans and verifiers,
confirm no version child processes in Quick Scan, exclude unrelated optional items
from Suggested counts, and cover the missing-WinGet state. They do not install
these tools on the user's system.

### Add to PATH completion

Tool-specific PATH repair no longer waits for a full refresh of every AI agent.
Only cached Suggested Tools diagnostics are rechecked in Quick mode, followed by a
bounded tool verification. Pre-repair and post-repair verification each have an
eight-second deadline. A failed pre-repair verification does not modify PATH.
The wider PATH diagnostics are invalidated and refreshed on the next user scan;
enumerating every PATH directory is not part of this button's completion path.

Environment-change notification uses a shared one-second budget across top-level
windows, with up to 50 ms per recipient. This replaces HWND_BROADCAST's timeout
per recipient, which could accumulate a long delay when other applications hung.
This is notification only: encrypted backup and verified registry writes still
finish normally; transactions are not abandoned in the middle of a mutation.
Existing terminals retain their inherited environments.

`--doctor-path-tests` covers hung recipients, remaining-time enforcement, targeted
refresh and cancellation without registry writes. `--suggested-tools-ui-tests`
checks that the real WPF button restores its content and enabled state after
completion, failure and cancellation. It routes through a controlled repair
callback; it does not mutate the user's PATH or close their running application.

## Codex background server repair

`CodexDaemonCheck` inspects `%CODEX_HOME%` (default `%USERPROFILE%\.codex`) on Windows
when Codex's background server directories exist. Quick Scan flags:

- a junction/reparse point at `packages\app-server-daemon\current` (which can trigger Windows
  `os error 448` / untrusted mount point failures),
- a missing `packages\app-server-daemon\current\bin\codex.exe`, or
- stale daemon PID files (`daemon.pid`, `daemon-updater.pid`, `app-server.pid`,
  `app-server-updater.pid`) left behind while no Codex process is running (which can trigger
  `os error 5` / Access is denied).

Deep Scan additionally runs `codex.exe app-server daemon version` read-only with a bounded
timeout to detect an unreachable or stale server socket.

When an installed CLI package is verified (`codex-package.json` + PE `codex.exe` + resources),
Doctor offers **Repair Codex server** (`InternalRepair` with explicit confirmation):

1. Refuses to run if any Codex process (`codex`, `codex-code-mode-host`,
   `codex-command-runner`, `codex-windows-sandbox-setup`, `codex-exec-server`) is running.
2. Acquires `.rtl-repair.lock`, copies the verified CLI package physically (no symlinks or
   junctions) into a staging directory, flushes to disk, and SHA-256 verifies every file.
3. Writes a repair journal, moves any previous `current` entry to `current.rtl-backup-<id>`,
   publishes the staged directory as `current`, and rolls back automatically on failure or
   cancellation.
4. After commit, safely removes only the allowlisted stale PID files and AF_UNIX socket files
   (`app-server-control.sock`, `daemon-updater.sock`, verified via Win32 reparse tag
   `IO_REPARSE_TAG_AF_UNIX`). User settings (`config.toml`, `app-server-daemon\settings.json`),
   authentication (`auth.json`), SQLite databases and chat history (`sessions\`) are never touched.

`--codex-repair-paste-tests` verifies package validation, running-process rejection, NTFS
junction replacement, rollback on injected failures/cancellation, stale PID/socket cleanup,
user-data preservation, DEC 9001 Win32 input encoding and asynchronous FIFO paste.
`--codex-paste-live` verifies DEC 9001 typing/shortcuts and 258k-char bracketed paste against
an isolated local `codex.exe --no-daemon` session without using user credentials or history.
