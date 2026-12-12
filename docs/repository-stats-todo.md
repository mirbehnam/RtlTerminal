# Skill Library repository statistics

- [x] Review catalog commits 19c5e8a, 3ed577d and f16dffc and statistics contract.
- [x] Validate and cache the independently published statistics feed, preserve last good data.
- [x] Join repository names and aliases; deduplicate pack sources without summing counts.
- [x] Add local sort options and theme-aware statistics in library surfaces.
- [x] Test current catalog, malformed feeds, offline/cache, sorting and startup boundary.
- [x] Capture actual WPF UI and document behavior and limitations.

Verified Debug/Release builds and Skill Library, tool infrastructure and tool
installation regression suites. WPF covers actual sort-menu clicks, independent
pack details, light/dark themes and narrow Persian/Arabic layouts. Fixtures remain
offline and include catalogs 0.3.1, 0.5.0, 0.6.0 and 0.7.0.

Live check: catalog 0.7.0 at 19c5e8af64d9f6e7a21ebda6f8c479a8ca3d30c7
(153 skills, 22 packs), independent statistics at
39e1d3f183612e27a94216bf82555c096ddd95d0 (19 repositories, verified feed rather
than seed). Counts and SHAs here are observed test baselines, not program constants.
The catalog's large commit patch exceeded the former commit-detail response limit;
both consumers now resolve small Git-reference responses without raising bounds.

Startup tests verify no Skills services, disk/network access or workers are
activated when constructing MainWindow. No new before/after startup timing
benchmark was performed. No skill or external tool runtime was installed or run
for this metadata-only change. Repository popularity is not skill quality or
security evidence, and catalog update dates do not prove content changes.

Actual [Discover](assets/repository-stats/discover-dark.png),
[independent pack](assets/repository-stats/independent-pack-dark.png) and
[Persian layout](assets/repository-stats/discover-persian-narrow.png) captures.
