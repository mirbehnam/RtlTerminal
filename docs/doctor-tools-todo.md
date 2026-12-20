# Doctor tools and shared downloads

## Add to PATH completion

- [x] Replace per-recipient HWND_BROADCAST waits with one shared 1-second budget
  and at most 50 ms per recipient, reused by tool publication and PATH repair.
- [x] Tool PATH repairs skip unrelated agent discovery and use Quick rechecks.
- [x] Bound pre-repair and post-repair executable verification to 8 seconds;
  surface timeout status without leaving busy feedback active.
- [x] Controlled hung-recipient/deadline and targeted-refresh/cancellation tests.
- [x] Actual WPF Add to PATH success/failure/cancel busy-state restoration tests.
- [x] Debug build and targeted suites passed without writing user/system PATH.
- [x] Final Release build (zero warnings/errors), complete Doctor regressions and
  Suggested Tools WPF regressions passed, including busy-state restoration.

The installed application and active sessions were not closed. Actual registry
mutation was not exercised by these regression tests; the existing encrypted
backup, ownership/stamp checks, elevation and rollback requirements are preserved.

## C++ discovery and PATH repair follow-up

- [x] Bounded LLVM, MinGW, MSYS2, Scoop and Visual Studio installation roots.
- [x] Separate Clang C/C++, GNU C/C++, CMake and Ninja registry capabilities.
- [x] Suggested Tools PATH action reuses Doctor confirmation, elevation, recovery
  snapshots, rollback and targeted detection invalidation.
- [x] Offline empty-PATH/changed-file tests and actual WPF callback verification.
- [x] Real installed compiler/utility probes and complete pinned C++ skill-file
  installation in an isolated project. See `cpp-pack-live-review.md`.
- [x] Reviewed C++ source archive provider uses shared streaming downloads and
  artifact caching, the exact commit and complete manifest hashes. Other sources
  retain the existing raw-file policy.
- [x] Partial FFmpeg distributions select verified component repair when WinGet
  already registers the package. Explicit tool checks bypass transient failures.
- [x] Installed skill files do not hide missing tools; tool-only repair and Retry
  retain successful copies without redownloading skills.

Status: implemented and locally validated, with follow-up limitations below.

- [x] Audit Doctor, Skills, command hosting, downloads, theme and tests; capture baseline.
- [x] Verify upstream tool identities, installation methods and catalog dependency IDs.
- [x] Central lazy tool/package registry, evidence and environment contracts.
- [x] Shared bounded detection, context cache and requirement integration.
- [x] Feature-independent streaming/metadata downloads, security and integrity.
- [x] Bounded artifact cache, atomic writes, cancellation and single-flight.
- [x] Installation providers, previews, package coordination and independent verification.
- [x] FFmpeg/FFprobe and uv/uvx package components.
- [x] Dedicated Suggested Tools view, filters, search and on-demand checks.
- [x] Doctor summary contrast, responsive layout and accessible control names.
- [x] Skill transport adapter and requirement-cache invalidation.
- [x] Fault/cancellation/security fixtures and startup boundary regression.
- [x] Actual WPF screenshots, light/dark/Persian, preview/progress and resize checks.
- [x] Build, regressions, startup comparison, documentation and local review.

Final validation:

- Release and Debug builds pass without warnings. Buffer, full render, Doctor,
  Skills, Voice, AI Agents, Launch and new tools/download/install/UI suites pass.
- Native UI fixtures verify 32 capabilities in 30 package cards, one FFmpeg/FFprobe
  installation action, partial state, local filters, light/dark foreground and
  Persian layout. Actual streamed-byte progress uses controlled HTTP fixtures.
- After (same Release apphost/shell, three runs): first frame
  1166.867 / 896.130 / 914.098 ms; first output 1297.048 / 1012.795 / 1026.939 ms.
  All six tools/download activity counters remain zero on each launch.
- The trials show no slowdown, but do not prove a statistically significant speedup.

Follow-up limitations:

- Memory/CPU/thread-count and controlled cold-cache comparisons were not measured.
- Automatic WSL and generic Python application installers are unsupported.
- External installation provenance can remain Unknown; technical upstream notes
  may remain English. UI labels and tool descriptions have Persian/Arabic entries.
- Full Voice transport and legacy Node/Git script migration are deferred; shared
  integrity and Skills transport already use the infrastructure.
- Broad live-installer/architecture and assistive-technology testing are not claimed
  from controlled fixtures. No real user tool was installed by the tests.

Decisions and constraints:

- Preserve the pending, tested submenu-icon fix in its own commit before this work.
- No changes to the remote Skills repository, no tool installation on the user's system,
  no push and no release as part of this task.
- Preserve Voice's proven parallel-range/resume/mirror behavior unless a limited shared
  primitive can be extracted without changing that contract.
- Baseline (Release apphost, configured shell, three local runs): first frame
  1335.100 / 1011.890 / 1002.937 ms; first output 1510.960 / 1144.000 / 1126.282 ms.
  Logs: `artifacts/doctor-upgrade-baseline`. OS/antivirus caches were not flushed.
- The live catalog IDs were read from the public Native catalog. Poppler and Pandoc
  are present; ImageMagick is a reviewed local mapping, not a guessed remote command.
- WinGet identities were checked against Microsoft's manifest directories. Some
  directories also contain subpackages; only the exact reviewed IDs are used.
- Core fixtures pass: registry IDs/categories, independent FFprobe, PATH/file-stamp
  invalidation, shared persistent detection, single-flight transfers, HTTPS/origins,
  rejected redirects, bounds, SHA-256, corrupt artifact recovery, rate limits,
  deadlines, independent cancellation and leased cache cleanup.
- Existing Doctor, Skill Library and Voice regression suites pass after shared
  detector/transport/integrity integration. Additional resume, archive and UI cases
  remain in the test stage below; no installation acceptance is claimed yet.
- User refinement: show FFmpeg/FFprobe in one package card and download/install once,
  while retaining separate executable observations and verification.
