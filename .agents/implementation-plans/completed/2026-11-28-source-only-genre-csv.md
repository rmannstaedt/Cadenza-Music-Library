# Keep genre navigation separate from the source CSV

- **Status** Completed
- **Created and updated** 2026-11-28
- **Context** Ruben corrected the scope of the Manage Genres CSV. It supplies tier, genre, and path combinations. Arrange Genres controls navigation order.
- **Related** [User guide](../../../docs/USER_GUIDE.md), [business rules](../../../docs/business-rules.md), [UI behaviour](../../../docs/ui-behaviour.md), and the implementation-plan and UI-review skills.

## Contract

Export active source folders with TierName, GenreName, and SourcePath. Each populated row supplies a path and may leave GenreName blank for a folder without a genre. Match populated genre names to existing active genres. Show an actionable row error for an unfamiliar genre. Match unfamiliar tier names using the existing prompt. A valid header with no rows represents an empty folder list and requires the existing removal review before any deactivation.

Review the complete source list. Applying it changes folder assignments and their observations. Genre definitions, track assignments, tier names, and the saved genre and spacer order are supplied by the receiving catalog. A sorted copy of the same file has the same effect. The original preset and full native backup restore continue to handle their existing configuration scope.

## Implementation and verification

1. Rewrite the file projection and Application resolution around source rows. Reuse name and path validation, stale-file checks, reviewed deactivations, and the shared SQL transaction. Skip writes to unchanged tier and navigation settings. Verify sorted imports, invalid rows, preserved genre records and layout, and header-only reviews.
2. Label import and export as source-folder operations and adjust the documentation. Run the solution build, focused SQL and CSV tests, and full non-desktop tests. Update the existing desktop scenario for arranging genres, importing a source CSV, and observing the order and genres. The desktop run requires Ruben's confirmation that the computer is free.

Continue through passing checks. Stop for any unintended navigation or catalog changes. The targeted edits are the rollback boundary.

## Final User Test Instructions

Use a disposable catalog. Drag a genre to the top in Arrange Genres and place a spacer below it. Export from Manage Genres, sort the data rows, and import. Review that the source folders match and close the review. Edit a path and omit another path, import again, and confirm the listed folder changes. Close Manage Genres and check that the genre, spacer, and track assignments are still in the order and state you saved. Remove the disposable catalog when finished.

Post-completion user test: mandatory.

## Completion log

- 2026-11-28. Recorded the corrected scope and acceptance checks.

- 2026-11-28. Implemented a complete source-folder list with case-insensitive matching to saved genre and tier names. The import preview handles folder deactivation, including an empty list. Applying skips unchanged navigation and tier settings. Updated the dialogs, guides, and durable decision.
- 2026-11-28. The build completed with zero warnings or errors. All 10 focused tests and 958 non-desktop tests passed. Resorted rows produce the same folder review. SQL verification covered a saved arrangement and track assignments through both an ordinary import and complete source-folder deactivation. The desktop test scenario now exercises arrange, import, and verification in the view selector. Live desktop verification and owner acceptance are pending. No build or test processes remained.
