# Skill Library — Phase 1 tracking

Scope: native schema-v2 consumer in RTL Terminal. No changes to the catalog repository, terminal engine, automatic dependency installation, external adapters or releases.

- [ ] Architecture review and baseline measurements
- [ ] Read current catalog contracts and confirm official agent installation paths
- [ ] Bounded native HTTP, immutable snapshot resolution, local contract validation and integrity
- [ ] Atomic persistent cache, backup recovery, memory reuse and shared refresh lifecycle
- [ ] Lazy internal tab and zero-startup boundary tests
- [ ] Discover: local search, filters, featured skills and bounded card rendering
- [ ] In-tab readable details and honest compatibility/security metadata
- [ ] Packs and source cards from validated data
- [ ] Persistent managed installation inventory, safe staging and verified installation
- [ ] Ownership-checked removal, local-change conflict handling and revision-change detection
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
