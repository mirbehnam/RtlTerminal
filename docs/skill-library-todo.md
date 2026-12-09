# Skill Library — Phase 1 tracking

Scope: native schema-v2 consumer in RTL Terminal. No changes to the catalog repository, terminal engine, automatic dependency installation, external adapters or releases.

- [x] Architecture review and baseline measurements
- [x] Read current catalog contracts and confirm official agent installation paths
- [x] Bounded native HTTP, immutable snapshot resolution, local contract validation and integrity
- [x] Atomic persistent cache, backup recovery, memory reuse and shared refresh lifecycle
- [x] Lazy internal tab and zero-startup boundary tests
- [x] Discover: local search, filters, featured skills and bounded card rendering
- [x] In-tab readable details and honest compatibility/security metadata
- [x] Packs and source cards from validated data
- [x] Persistent managed installation inventory, safe staging and verified installation
- [x] Ownership-checked removal, local-change conflict handling and revision-change detection
- [x] Cancellation, offline, retry and fault isolation
- [x] English/Persian/Arabic, themes, keyboard/focus accessibility and resizing (physical assistive-technology testing deferred below)
- [x] Deterministic integrity/cache/install/lifecycle tests
- [x] Real catalog integration, actual WPF screenshots and visual review
- [x] Build, regressions, before/after timings and documentation

Decisions / findings:

- Reuse MainWindow internal-content tabs, shared AgentManager and dynamic theme resources. Skills services must not participate in AI idle preparation.
- Native v2 snapshot currently contains eleven distribution files, including maintenance schemas. Verify them all, but never consume discovery/candidate data.
- Catalog checksums provide integrity, not authenticity. Windows byte/path verification does not establish POSIX executable mode or runtime compatibility.
- External adapters, WSL installation, automatic updates and external-install adoption remain explicitly unsupported in this phase.
- First backend build and deterministic tests pass against immutable native fixture 135eac85f2e79dd1fdfb669f00a265c858343c1f. Isolated installation tests verify byte-exact writes, inventory, existing-folder conflict, edited-file refusal, removal and rollback.
- Baseline process-to-window / first-output (ms): 10689.91/10821.14, 813.37/936.44, 854.59/1012.33. First run is an OS/JIT/cache outlier, not a controlled cold-start measurement.
- Native UI captures cover all five pages, search, details, light/dark and Persian/Arabic narrow layouts. Visual review corrected dark expander headers and oversized standalone actions.
- Live network probe verified the current native snapshot, unchanged-commit reuse, and real pinned upstream install/verify/remove in a temporary home. No real user installations were changed.
- Conservative install exclusions include external path references and license notices outside the skill root. These remain inspectable with a precise reason.

## Validation and follow-ups

- Release and Debug builds: passed with zero warnings/errors.
- Full existing Buffer/Render regressions and separate AI Agents, Doctor and Launch suites: passed locally. Exact menu tests were extended for the new entry without removing prior assertions.
- All six Skills startup activity counters were zero in all three actual startup probes. Warm first-window/output timings remained in the baseline range; no cold-cache or CPU/memory improvement is claimed.
- UI captures and measurements: `artifacts/skill-library-screenshots`; five reviewed captures are retained under `docs/assets/skill-library`.
- See `skill-library.md` for measured values, supported operations and source references.

Deliberately deferred, not claimed complete:

- WSL installation, MiMo/Antigravity installation adapters and custom agent-root resolution.
- External source adapters/custom sources, external-install adoption, automatic or in-place skill updates and batch installation.
- Automatic recovery of edited Pending/Removing trees after an OS/process crash; retain intent and require manual inspection.
- Forced power-loss tests; normal failure/cancellation cleanup and old recognized orphan cache-file cleanup are fixture-tested.
- Physical high-DPI hardware and screen-reader testing, controlled disk-cache-flushed cold boot and CPU/memory comparison.
- Hosted GitHub CI for this branch: not run because no push was requested.
