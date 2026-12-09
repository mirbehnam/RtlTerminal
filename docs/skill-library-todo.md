# Skill Library — Phase 1 tracking

Scope: native schema-v2 consumer in RTL Terminal. No changes to the catalog repository, terminal engine, automatic dependency installation, external adapters or releases.

- [x] Architecture review and baseline measurements
- [x] Read current catalog contracts and confirm official agent installation paths
- [x] Bounded native HTTP, immutable snapshot resolution, local contract validation and integrity
- [ ] Atomic persistent cache, backup recovery, memory reuse and shared refresh lifecycle (basic offline/single-flight tests passed; lifecycle edge tests pending)
- [x] Lazy internal tab and zero-startup boundary tests
- [x] Discover: local search, filters, featured skills and bounded card rendering
- [x] In-tab readable details and honest compatibility/security metadata
- [x] Packs and source cards from validated data
- [x] Persistent managed installation inventory, safe staging and verified installation
- [x] Ownership-checked removal, local-change conflict handling and revision-change detection
- [ ] Cancellation, offline, retry and fault isolation
- [ ] English/Persian/Arabic, themes, accessibility and resizing
- [ ] Deterministic integrity/cache/install/lifecycle tests
- [ ] Real catalog integration, actual WPF screenshots and visual review
- [ ] Build, regressions, before/after timings and documentation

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
