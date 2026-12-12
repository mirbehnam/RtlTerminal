# Skill statistics completion and tab-scoped installers

- [x] Reproduce UI/UX Pro Max's missing live-feed row versus the validated catalog seed.
- [x] Supplement absent repository observations without replacing feed values or breaking hashes.
- [x] Scope install/uninstall windows to Skill Library visibility; switching tabs must not cancel work.
- [x] Provide a full-width drag handle for pack installation.
- [x] Test partial feeds, cached migration, tab switches during installation, cancellation and tab disposal.
- [x] Verify actual WPF UI, build and update documentation.

Live diagnosis: the independently published statistics commit 39e1d3f contains 19
repositories and omits UI/UX Pro Max. The catalog at 19c5e8a has its observation.
The verified merged view contains 22 distinct repositories. Counts come from data;
no repository names or counts are hardcoded in the consumer.

Regression coverage preserves primary feed bytes and metrics, persists the seed
for offline reopening, migrates fresh incomplete caches, completes a controlled
pack install while another tab is visible, restores the same result, avoids
reinitialization on Loaded, and cancels/disposes a running installer when its tab
closes. Existing cancellation, ownership, snapshot and startup boundary tests pass.
Debug and Release builds pass. No user tools/skills were installed by these tests.
Full-width drag affordance and native window repositioning were checked in WPF;
no automated physical mouse-drag test was performed.

Actual [pack progress screenshot](assets/tab-installer/pack-progress-dark.png).
See [TabOwnedDialog lifecycle](tab-owned-dialog.md) for reuse.
