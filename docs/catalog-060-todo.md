# Catalog consumer update
- [x] Inspect upstream commits through 154b594 and compare embedded schemas.
- [x] Add current immutable fixtures and verify legacy/current catalogs offline.
- [x] Cover new dependency IDs and expose skill-files-only pack installation.
- [x] Embed reviewed static pack vector artwork as the optional-artwork fallback.
- [x] Update user-facing README highlights, run regressions and verify live refresh.

Validation: Debug and Release builds; Skill Library (legacy 0.3.1, 0.5.0,
current 0.6.0, future-compatible fixtures), pack installation, tool infrastructure,
tool installation, AI Doctor and Suggested Tools WPF suites. Live immutable
refresh resolved 154b594fa3e31ac405c2646948b41dcc841d947b and reused validated
bytes on the second refresh (one metadata request).

Startup boundary tests assert no Skills/tool/download activation while constructing
MainWindow. These are boundary checks, not a new before/after startup benchmark.
No real Blender/Godot installation or skill runtime execution was performed.
Those native installers remain manual; existing Free Local execution restrictions
are preserved. Remote SVG rendering is intentionally unused.

Actual WPF screenshots: [Discover](assets/catalog-060/discover-dark.png),
[Packs](assets/catalog-060/packs-dark.png),
[Persian narrow layout](assets/catalog-060/discover-persian-narrow.png).
