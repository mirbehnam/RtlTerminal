# C++ pack and compiler discovery verification

## Findings

The first real pack preview reported Python 3.14.7, Bash 5.2.37 and
FFmpeg/FFprobe 9.1 as available. Clang was reported missing even though LLVM was
installed under `C:\Program Files\LLVM\bin`. This location was absent from PATH
and from the original tool discovery roots. The full prerequisite flow installed
the other three skills and blocked the C++ skill with an unverified-tool result.

After adding bounded installation-root discovery, the same requirement check
reported Clang 23.1.4 and all five prerequisites passed. A separate scan also
found Clang C 23.1.4, gcc/g++ 16.2.0, Visual Studio CMake 3.31.6-msvc6 and
Ninja 1.12.1. The GNU compilers were already in PATH. Clang, CMake and Ninja were
outside PATH. No compiler or other tool was installed during diagnosis.

Both installed C++ compilers passed a small, locally authored C++20 syntax-only
test using concepts, span and consteval. This does not certify the upstream film
recipes. The pinned `library/print_study.py` explicitly calls `clang++` and
`-std=c++20`; g++ is not automatically substituted for that requirement.

## Actual skill installation

Catalog 0.8.0 was resolved to
`8fed5e1d25c65e0a7c61614313df0626f0d25f3b`. Source files came from the pinned
`petergpt/cpp-3d-styles` commit
`839fc738a85513fc7bd14fb36076029e3d6ac89f`.

The normal raw-file acquisition was slow because it fetched thousands of files
sequentially. That diagnostic attempt was stopped before completion. The reviewed
C++ source now has a production archive provider, described below.

To independently complete actual-content verification, the opt-in diagnostic
downloaded the pinned source ZIP with the shared download service and an explicit,
test-only codeload origin policy. It read only manifest-selected entries, enforced
the size bounds, checked every original hash and supplied those verified bytes
to the real Skill Library controller and installation service. It did not execute
or modify upstream scripts, extract arbitrary archive paths, change production
origin policies or add a new production installation provider.

All four skills installed successfully for all six agent associations in the
isolated project `artifacts/cpp-pack-archive-review/project`. The inventory contains
24 installed records over 16 physical destinations. C++ content includes 3,870
files and its external license, totaling 46,388,398 bytes. Every persisted
installation was verified again. Results are in
`artifacts/cpp-pack-archive-review/files-only-result.json`.

This was a files-only installation through the controller, with manual diagnostic
source acquisition. No global agent folders or real PATH registry values were
changed. Full upstream rendering and cloud picture/sound review were not run.

## Doctor support

Clang C/C++, GNU C/C++, CMake and Ninja have distinct reviewed local registry
entries. Discovery checks PATH, known LLVM, MinGW, MSYS2, Scoop and supported
Visual Studio tool locations. There is no recursive drive scan or automatic WSL
startup. Missing tools are manual-install only.

Suggested Tools shows **Add to PATH** for a runnable, fresh, verified executable
outside the effective Windows PATH. Its callback uses Doctor's existing repair
confirmation, elevation requirement, encrypted recovery snapshot, rollback and
User/process PATH publication. It rechecks the executable and its file stamp
after confirmation. Machine PATH is preserved. Existing terminal shells retain
their inherited environment. Detection is invalidated for the affected tool.

Offline fixture tests cover discovery with empty PATH, distinct compiler identities,
bounded roots, invalid/stale/already-visible results and changed-file refusal
without registry writes. The WPF test clicks the new button through an injected
repair callback and captures `artifacts/doctor-tools-screenshots/compiler-outside-path.png`.

Local Release/Debug builds passed with zero warnings and errors. The compiler
discovery fixtures, shared tool/download suite, Suggested Tools WPF suite and full
AI Setup Doctor regression suite passed. The latter includes startup boundaries,
theme/RTL, corrupt-cache and cancellation handling and real ConPTY remediation.
The normal per-file acquisition attempt was not counted as a successful complete
download. Its owned diagnostic staging data and absent pending installation record
were cleaned up without touching global agent folders or the successful installs.

## Production installation and media recovery

The normal WPF pack dialog was then run with the real Global inventory and real
terminal command host, with no dependency-install override or manual archive
adapter. Its result was **3 installed, 1 already installed, 0 need review**.
All four skills were installed/retained in the real supported agent destinations.
Python, Bash, Clang, FFmpeg and FFprobe were already usable and were not reinstalled.
The actual capture is `artifacts/cpp-video-animation-production-live/ui-global-result.png`.

The production C++ provider constructs a fixed HTTPS codeload URL from the exact
reviewed repository and full commit. It uses shared streaming downloads and the
artifact cache, caps the archive at 60,000,000 bytes and 10,000 entries, reads only
manifest-selected files/license, rejects links and duplicates, and checks every
size/hash before publishing prepared bytes. Existing staging and ownership checks
still apply. Catalog HTTP origins and snapshot/channel rules are unchanged. No
archive-supplied scripts are executed. Artifact-cache hashes are not presented as
publisher signatures; the full manifest is verified on every acquisition/reuse.

Explicit installation forces a fresh tool check rather than reusing a cached
timeout. Both media components share known installation directories and are still
independently probed. A partial FFmpeg distribution selects verified portable
repair, even if WinGet already registers the package. Runtime requirements remain
available for installed skill files, enabling tool-only repair without skill
redownloads.

The dialog offers Recheck and Retry, includes actual dependency/destination
failures, and reports tool preparation separately from verified skill files.
Generic Needs review is no longer the label for every failure. Controlled tests
cover transient FFprobe recovery, component repair selection, archive safety and
cache reuse, native WPF retry, and missing-tool repair for an installed pack.

The local `scripts/build-release.ps1` build produced
`artifacts/release/RtlTerminal-Setup-1.1.13-cpp-fix-x64.exe`. It was not published
to GitHub or WinGet. Single-file publish retains the existing IL3000 warning for
`ProcessPrivileges.cs` (Assembly.Location fallback), and Inno Setup reports the
existing missing RunOnceId warning for UninstallRun. Those unrelated source files
were not modified.

## Non-installed validation and session preservation

The installed application and its active terminal sessions were left open at the
user's request. The setup executable was not run. Debug and Release validation
used the repository build/test binaries instead.

A subsequent read-only, real-user-inventory preview confirmed all four pack
members installed, each with seven agent associations, and no destination errors.
It also freshly confirmed Python 3.14.7, Bash 5.2.37, Clang 23.1.4 and both media
executables at 9.1. No tool was downloaded or reinstalled by that check.

Debug and Release solution builds passed with zero warnings/errors. The separate
pack, Doctor, shared tool infrastructure and tool installation suites passed.
The Doctor fixture now explicitly covers partial-distribution portable repair,
and verifies that FFprobe alone cannot satisfy shared-package verification.
These are controlled tests; no complete upstream film render or cloud review is
claimed. The existing installed executable does not acquire these fixes until
the user chooses to replace/restart it.

The final full Release Skill Library regression suite also passed, including the
controlled 3,870-file / 46,387,316-byte installation, immutable channel isolation,
archive and manifest checks, cancellation rollback, persistent inventory,
installed-pack tool-only recovery and shared dependency failure isolation. The
separate Debug native pack UI suite passed with startup activity counters zero.
