# Doctor tools and shared downloads

Status: implementation in progress. Only verified work is checked.

- [x] Audit Doctor, Skills, command hosting, downloads, theme and tests; capture baseline.
- [x] Verify upstream tool identities, installation methods and catalog dependency IDs.
- [x] Central lazy tool/package registry, evidence and environment contracts.
- [x] Shared bounded detection, context cache and requirement integration.
- [x] Feature-independent streaming/metadata downloads, security and integrity.
- [x] Bounded artifact cache, atomic writes, cancellation and single-flight.
- [ ] Installation providers, previews, package coordination and independent verification.
- [ ] FFmpeg/FFprobe and uv/uvx package components.
- [ ] Dedicated Suggested Tools view, filters, search and on-demand checks.
- [ ] Doctor summary contrast, responsive layout and accessibility.
- [ ] Skill transport adapter and requirement-cache invalidation.
- [ ] Fault/cancellation/security fixtures and startup boundary regression.
- [ ] Actual WPF screenshots, light/dark/Persian, preview/progress and resize checks.
- [ ] Build, regressions, comparable performance measurements, documentation and review.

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
