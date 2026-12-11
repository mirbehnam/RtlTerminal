# Skill installation and dependencies

- [x] Review current dialog, inventory, requirement evaluation and shared tool providers.
- [x] Shared dependency selection and package-deduplicated execution coordinator.
- [x] Global/project selection, default eligible agents and compatibility warnings.
- [x] Required/optional dependency UI, command preview and explicit consent.
- [x] Linked cancellation, progress and independent agent results.
- [x] Shared-destination ownership and removal regression coverage.
- [x] Native screenshots and offline installation/fault tests.
- [x] Regression builds, startup boundary and documentation.

Validation: Release/Debug builds; Skills, shared tools/downloads/installers, Suggested
Tools UI, Doctor, AI Agents, Voice, full RenderTests and BufferTests passed. Real
startup probe: all twelve Skills/shared-tool/download counters zero. Paired cold-start
and CPU/memory benchmarks were not measured; no numeric regression claim is made.

Known provider limits: Windows only, missing-tool installation only; manual upgrades,
unmapped/package-environment dependencies and unsupported package-manager prerequisites
remain explicit/manual. Required unknown checks block skill installation. No unsafe
override or recursive installer was introduced. See skill-dependency-installation.md.

No remote Skills repository modifications, no real user tool installation, no push
or release. Preserve pinned manifest and ownership safeguards.
