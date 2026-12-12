# Reviewed local profiles in Skill Library

Open **AI → Skill Library → Details**. Free and Hybrid describe the operations in the
[catalog review](https://github.com/mirbehnam/RtlTerminal-Skills/blob/main/docs/FREE-LOCAL-MODE.md).
The full upstream skill may describe cloud services and paid operations.

**Managed local execution is unavailable.** An agent can read the original files
and launch arbitrary upstream instructions directly. RTL Terminal cannot enforce
a credential-free home, block external egress for that process tree, prevent
local relays, enforce telemetry settings or stop remote fallback. There is no
Local Mode launch or active Local Mode installation. No environment flags,
firewall changes, API credentials or shell commands are inferred from catalog prose.
The app does not edit the upstream skill. A green check only verifies installed bytes.

## Preparation and deployment

1. Open Install. For a reviewed profile, **Prepare tools** previews the checked
   packages without deploying a skill. Approve only the commands you want to run.
   Package acquisition uses the network. Missing Node.js should be prepared first.
   Reopen the dialog to plan the CLI after npm is available.
2. **Install standard skill files without isolation** opts into ordinary agent
   deployment. Choose Global or Current Project and inspect the destination list.
   Confirm any remaining manual requirements separately. Only this ordinary mode
   makes the original instructions available to agents. Agents may use network
   access and incur costs. WSL deployment remains unsupported.
3. Installed groups by logical ID and source across scopes. Uninstall checks
   ownership and local edits per destination. Shared tools survive removal.

## Dependency decisions

| Local requirement | Windows behavior |
| --- | --- |
| Node.js | WinGet Node.js LTS package including npm, with both components checked. No forced upgrades. |
| HyperFrames | Exact npm release by [reviewed commit A](https://github.com/heygen-com/hyperframes/blob/f2aa3c60e2860f37228a0c7b0405189e52304f60/packages/cli/package.json) (0.10.26) or [B](https://github.com/heygen-com/hyperframes/blob/18d67e145a3e8f28a039adb074d2030055fda88a/packages/cli/package.json) (0.10.36). Node.js 22.19.0 or later. |
| Playwright CLI | Reviewed Microsoft revision only, npm @playwright/cli 0.1.26. |
| FFmpeg and FFprobe | Shared WinGet distribution or existing verified portable provider. Independent component checks. |
| pnpm | Existing Doctor npm provider. |
| Agent Browser, Agent Desktop, Chromium | Manual review. Browser builds, sessions and caches are outside the installation provider. |
| Python, Pillow, ImageIO, NumPy, PyYAML, MCP Python SDK, Playwright, pypdf, openpyxl | Python and package metadata detection, project .venv when present, manual provisioning. |
| docx, pptxgenjs, Parcel, html-inline, p5.js | Local Node package metadata in project or ancestors. No automatic global library installation. Other library layouts need manual verification. |

Pinned CLI preparation uses the global npm prefix with lifecycle scripts disabled.
Detection reads the Windows command shim location, package identity, declared entry
point, file presence and exact version. This checks package layout only. It does
not certify runtime behavior or pin transitive packages. A different CLI version
or unsupported installation layout requires review. No CLI operation such as
rendering, media search or publishing is invoked. Skills may need additional
manual setup for assets, models and browser binaries.

## Contract and verification

The consumer resolves main on refresh and verifies immutable snapshot bytes with
the embedded schema. The original schema fingerprint permits historical profiles
to be absent. Profiles are bound to commit, tree ID and pinned source references.
Rejected refreshes leave the last verified snapshot available. General upstream
dependencies remain disclosures for profiled entries. Unknown local IDs cannot
create tool commands. Skill, tool and download services stay lazy.

The offline suite uses the original 0.3.1 fixture and a gzip-compressed bundle
from [the reference revision](https://github.com/mirbehnam/RtlTerminal-Skills/tree/1a60643cb41c40cde6608ffa8a2a7a0f6d96110d).
It also rehashes mutated bundles to test semantic rejection, future versions and
cache recovery. Installation tests use temporary directories and controlled hosts.
Windows Release startup probes alternated baseline 85a21ff and the feature build
six times each. First-run process-to-content times were 826 and 1013 ms, and
process-to-output times were 923 and 1109 ms. The next five medians were 818
and 821 ms for content and 909 and 912 ms for output. All twelve feature counters
remained zero. OS caches were not reset, so these measurements cannot establish
a cold-start guarantee.

### Native WPF captures with controlled data

[Suggested tools](assets/profiles/suggested-dark.png) ·
[Discover](assets/profiles/discover-dark.png) ·
[Details](assets/profiles/details-dark.png) ·
[Light](assets/profiles/discover-light.png) ·
[Persian](assets/profiles/discover-persian-narrow.png)
