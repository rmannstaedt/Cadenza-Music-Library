# MusicLibrary Quality Requirements

This document describes quality and performance requirements for user-visible behaviour in the WPF application.

## QR-01 — Common UI actions should resolve quickly

- QR-01.1 Common UI actions should normally complete in less than 1 second on a representative development machine with a representative local database.
- QR-01.2 Common UI actions include opening the application to a usable state, selecting a view, selecting a category, searching within already-loaded data, opening the editor, cancelling the editor, and saving ordinary edits.
- QR-01.3 If an action cannot complete within 1 second, the application should push remaining work to a background thread and provide visible feedback that work is in progress.
- QR-01.4 Automated tests may use a more generous regression threshold to avoid flaky results caused by normal machine load.
