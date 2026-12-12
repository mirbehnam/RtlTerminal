# Pack status cache and open-tab maintenance

- [x] Audit repeated badge verification and the existing catalog refresh lifetime.
- [x] Persist bounded positive pack status separately from ownership inventory.
- [x] Display cached state first; revalidate asynchronously and remove stale status.
- [x] Reuse in-flight/recent checks and preserve unrelated pack cache entries.
- [x] Schedule hourly validated catalog refresh only after explicit library use.
- [x] Complete controlled scheduler, real-file invalidation and startup regressions.
- [x] Complete Debug/Release builds and final documentation review.

Skill Library regressions pass, including native WPF badge persistence/no-flicker,
actual temporary-file modification followed by persistent status eviction, cache
reopening/corruption, cached-first rendering before validation, controlled hourly
ticks, unchanged-index reuse, publishing a new validated catalog, offline Last Known
Good preservation and clean cancellation when the tab closes. Existing install,
uninstall, pack, ownership, snapshot and startup boundary tests are retained.
Debug and Release builds pass with no warnings. The hourly interval was driven by
controlled test ticks rather than a real one-hour wait. No user installations were
modified and no new startup benchmark was claimed.
