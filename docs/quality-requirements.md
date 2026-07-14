# MusicLibrary Quality Requirements

This document describes quality and performance requirements for user-visible behaviour in the WPF application.

## QR-01 — Common UI actions should resolve quickly

- QR-01.1 Common UI actions should normally complete in less than 1 second on a representative development machine with a representative local database.
- QR-01.2 Common UI actions include opening the application to a usable state, selecting a view, searching within already-loaded data, opening and closing the editor, and saving ordinary edits.
- QR-01.3 If an action cannot complete within 1 second, the application should push remaining work to a background thread and provide visible feedback that work is in progress.
- QR-01.4 Automated tests may use a more generous regression threshold to avoid flaky results caused by normal machine load.

## QR-02 — Persistence tests should protect data integrity risks

- QR-02.1 Save workflows that intentionally span multiple persisted records should have focused automated coverage for rollback or no-partial-save behaviour where practical.
- QR-02.2 Transaction-oriented persistence tests should use an isolated temporary database, not the live music catalog.
- QR-02.3 Explicit retry tests should cover uncertain successful commits with fresh EF contexts where replay could duplicate or misreport catalog data.
- QR-02.4 At least one isolated integration test should migrate representative data from an older schema through the current EF migration chain.

## QR-03 — Filesystem views remain responsive and non-destructive by default

- QR-03.1 Opening Folder Tree, switching its panes, and opening an editor must use the shared last-known SQL snapshot and must not enumerate or probe the audio filesystem.
- QR-03.2 Folder Tree projection and publication must run outside blocking UI work and publish pane rows in bulk. Grouped row virtualization must remain enabled for real catalog scale.
- QR-03.3 Only explicit refresh or later explicitly approved transformation commands may access the audio filesystem. Backup import must never access or mutate it.
- QR-03.4 Filesystem and migration integration tests must use disposable roots/databases and must not write to the live `F:` audio library.
