# catalog-v2 consumer handoff

The application singleton selects `catalog-v2` lazily. The explicitly available
legacy service keeps the `main` locator and cache format for regression coverage.
There is no redirect or change in the catalog repository, server, IP or API host.
See [Skill Library](skill-library.md#updated-catalog-channel) for the channel and
cache policy.

## Reviewed data

- Immutable catalog commit `8fed5e1d25c65e0a7c61614313df0626f0d25f3b`, catalog 0.8.0.
- Offline compressed fixture `tests/RtlTerminal.RenderTests/Fixtures/Skills/catalog-v2-080.json.gz`.
  It includes the original snapshot and every listed distribution file, verified
  against the snapshot hashes before capture. No model or upstream skill content
  is bundled into the application.
- Existing 0.7.0 fixture is unchanged. Baseline versions and counts occur in tests,
  not as limits on future catalog versions.
- C++ source commit `839fc738a85513fc7bd14fb36076029e3d6ac89f`, 3,870 files,
  46,387,316 bytes, maximum file 2,228,224 bytes. The supported limit is 4,000
  manifest entries. This specific source's installation is bounded to 60,000,000
  bytes including an accompanying external license, and 3,000,000 bytes per file.

## Verification commands

All commands below passed locally on Windows. Debug and Release builds reported
zero warnings and errors. The channel suite was rerun successfully after the
external-license size check was added. The complete library suite passed with
the legacy and 0.8.0 WPF fixtures. Both shared-tool suites passed.

```powershell
dotnet build RtlTerminal.sln -c Debug --no-restore
dotnet build RtlTerminal.sln -c Release --no-restore
dotnet tests/RtlTerminal.RenderTests/bin/Release/net10.0-windows/RtlTerminal.RenderTests.dll --skill-library-tests
dotnet tests/RtlTerminal.RenderTests/bin/Release/net10.0-windows/RtlTerminal.RenderTests.dll --skill-channel-tests
dotnet tests/RtlTerminal.RenderTests/bin/Release/net10.0-windows/RtlTerminal.RenderTests.dll --tool-infrastructure-tests
dotnet tests/RtlTerminal.RenderTests/bin/Release/net10.0-windows/RtlTerminal.RenderTests.dll --tool-installation-tests
```

The channel suite covers frozen and updated feeds, one immutable commit per
single-flight refresh, conditional validators isolated from the legacy cache,
unchanged-commit reuse, failed-refresh last-known-good preservation, offline
reopening and rejection of a copied foreign cache. It validates the real C++
manifest and performs a controlled 3,870-file installation of 46,387,316 bytes
in a temporary home. It checks path progress, persistent inventory reopening,
full byte verification, managed removal, cancellation rollback, exact 4,000-entry
acceptance and 4,001-entry refusal, per-file/total overflow and content tampering.
An oversized external license is rejected too.

The complete library suite additionally exercises native WPF views for legacy and
0.8.0 fixtures, default C++ pack ordering, explicit user sorting, separate Godot
entries, Dark/Light themes, Persian/Arabic RTL, offline states, pack installation,
shared dependencies and zero Skills/tool startup activity counters. Actual WPF
captures are generated in `artifacts/skill-library-screenshots`. The tool suites
exercise detection, shared-package installation, downloads, integrity, archives,
resume, cancellation and fault isolation with controlled providers.

## Limits of this verification

The large installation uses deterministic test bytes with a complete manifest,
not an execution or render of the upstream recipes. No C++ compiler, Bash script,
cloud reviewer or other upstream code is executed by these tests. No tools are
automatically installed. C++20 compilation and g++/Visual Studio compatibility
remain unverified. The independent cloud picture/sound reviewer is excluded from
local mode and remains unverified when unavailable. A verified installation is
not whole-film picture, motion or audio QA.

The builds and tests are local Windows runs. Hosted CI and cold-start benchmarks
are not claimed here. Startup assertions check activity boundaries rather than
asserting an unmeasured timing improvement.
