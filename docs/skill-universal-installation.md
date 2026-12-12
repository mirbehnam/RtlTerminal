# Universal Skill installation and unified inventory

## Behavior

For skills with a [local profile](free-local-mode.md), standard file deployment
requires explicit opt-in. The two scopes are Global and Current Project. There are no agent checkboxes or
installed-executable prerequisite. Supported Windows destinations are derived from
reviewed local policy, independent of the catalog's descriptions/commands. Unknown
custom configuration roots are omitted rather than guessed. WSL remains unsupported.

Agent rows are informational. Green checks represent verified file installation,
not verified runtime compatibility. Explicit catalog incompatibility still excludes
that agent. Unknown compatibility remains available in Details.

## Why Install was disabled

The former Windows manifest check rejected every textual `externalPathReferences`
entry, even when all copied files were normal, verified files. This is now metadata:
outside references are never fetched or run. The confirmation explains that limit.
Symlinks/submodules, unsafe paths, case collisions and reserved management files
remain rejected.

The former policy also rejected licenses located outside the skill directory.
Reviewed commit-pinned license evidence now authorizes fetching that one license
from the same repository/commit. Its SHA-256 must match the evidence hash. The file
is retained as `.rtl-upstream-license` and included in the local installed verification
manifest. Upstream skill identity/content ID remains unchanged. Corruption aborts
installation; no license or script is executed. Other genuine safety/lifecycle errors
still disable Install with an explanatory tooltip.

## Destination evidence

| Target | Global | Project |
| --- | --- | --- |
| Shared Agent Skills / Codex | `~/.agents/skills` | `.agents/skills` |
| Claude Code | `~/.claude/skills` | `.claude/skills` |
| OpenCode | `~/.config/opencode/skills` | `.opencode/skills` |
| Antigravity CLI | `~/.gemini/config/skills` and retained `~/.gemini/antigravity-cli/skills` | `.agents/skills` |
| MiMo Code | existing Windows `%LOCALAPPDATA%/mimocode/skills` policy | `.mimocode/skills` |

Official references checked on 2026-12-12:
[Codex](https://learn.chatgpt.com/docs/build-skills),
[Claude](https://code.claude.com/docs/en/skills),
[OpenCode](https://opencode.ai/docs/skills/),
[Antigravity](https://antigravity.google/docs/skills/),
[MiMo](https://github.com/XiaomiMiMo/MiMo-Code#skills).
No additional guessed Codex-specific root is created. Existing custom-home guards
are retained. Other documented compatibility paths are already covered by the shared
and dedicated destinations above. Duplicate physical destinations share owned files;
agent associations remain independently recorded. No links are used.

## Inventory and removal

Grouping key is `(SkillId, SourceIdentity)`, never display name. One card contains
every registered environment/scope/project/revision and path, bounded asynchronous
verification, and missing expected destination warnings. Existing records and OwnerId
links are retained without rewriting inventory or adopting unknown files.

One Uninstall confirms all registered destinations/scopes. Removal retains ownership,
exact manifest, reparse-point and edited-file checks. Failure on one destination does
not prevent independent removal elsewhere. Partial uninstall remains visible; shared
tools/dependencies and parent directories are not removed.

## Reuse, startup and validation

Existing `SkillInstallService`, shared byte dictionary, `SkillHttpTransport`, downloader,
atomic inventory and dependency coordinator remain in use. No new downloader or
startup service/scan is introduced. MainWindow tests assert unchanged Skills and tool
startup counters. Cache and installed inventory remain independent.

Release and Debug builds passed with zero warnings/errors. Skills suite covers:
ordinary previously blocked catalog entries, external license verification/corruption,
universal future-agent destinations, one content/license download per batch, shared
ownership, multiple scopes in one card, legacy records, partial install conflicts,
partial removal preserving local edits, cancellation, unsafe paths, hash faults,
cache/snapshot faults, native Light/Dark/RTL UI and zero startup activity.
Shared tool/download and Doctor regression suites passed. No real user tool/skill was
installed or removed; tests used temporary homes and controlled transports. No new
paired cold-start/CPU/memory benchmark was performed.

## Actual WPF captures

These are captures of the running native view with controlled catalog/temporary-path
fixtures. The inventory capture intentionally shows missing legacy destinations,
demonstrating one card across scopes and honest failure status, not fabricated checks.

![Global universal installation](assets/skill-library/install-global-dialog.png)
![Project universal installation](assets/skill-library/install-project-dialog.png)
![Unified inventory with partial/missing destinations](assets/skill-library/installed-unified.png)

Implementation commit: `04c3ad7`. No push, release, version bump or change to the
remote Skills repository is included.
