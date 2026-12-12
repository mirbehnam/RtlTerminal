# Skill installation terminal behavior

- [x] Reproduce Image & Graphics Studio's failure through the actual library.
- [x] Identify the valid packaged ImageMagick alias being rejected as a Store stub.
- [x] Install the requested pack globally and verify all three managed skills.
- [x] Default Discover and Packs to descending fork count.
- [x] Background command tabs, verified-success cleanup and failure selection.
- [x] Independently verify scoped packages before a success tab can close.
- [x] Regressions for ConPTY tab behavior and valid aliases/Python stubs.
- [x] Build, native UI review and documentation.

Real installation result: Image installed; Canvas Design and Slack GIF Creator
already installed; zero unresolved items. The existing packaged ImageMagick
7.1.2-37 was verified through its actual `-version` command. Initial WinGet install
returned -1978335189 (already installed/no upgrade); its official repair completed
successfully. The software defect was the blanket rejection of valid zero-byte
WindowsApps aliases. Generic known-tool aliases now receive real bounded probes;
Python Store acquisition stubs stay excluded. Cache policy v2 avoids stale missing
results. No forced reinstall, hash bypass or unreviewed download was introduced.

Passing suites: AI Agents (actual ConPTY, background selection preservation,
success cleanup, failed command and failed verification retention/selection,
pre-cancel and active cancellation), tool infrastructure, Skill Library and tool
installation. Startup boundary checks remain part of those suites. Debug and
Release builds pass. Native WPF screenshot is captured from the requested actual
global installation, not a mockup: [Image & Graphics Studio](assets/image-graphics/global-installed.png).
