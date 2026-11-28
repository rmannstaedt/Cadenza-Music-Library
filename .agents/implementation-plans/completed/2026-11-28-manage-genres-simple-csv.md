# Simplify the Manage Genres CSV

- **Status** Completed
- **Created and updated** 2026-11-28
- **Context** Ruben replaced the configuration export with three human-readable fields and asked to map unfamiliar tier names during import.
- **Related** [User guide](../../../docs/USER_GUIDE.md), [business rules](../../../docs/business-rules.md), [UI behaviour](../../../docs/ui-behaviour.md), and the implementation-plan and UI-review skills.

## Goal

Export only TierName, GenreName, and SourcePath. Use the first occurrence of each genre and the placement of spacer rows as the navigation order. Resolve unfamiliar tier names against the receiving catalog before reviewing any changes.

The existing complete-configuration review covers omitted folders and genres. Explicit track dispositions, stale review protection, atomic SQL apply, and the historical reset preset continue to govern the operation. SQL and native backups retain catalog identities and source observations.

## Format and state

- Keep the quoted semicolon export and accept comma-delimited input. Ignore blank rows. Export only active sources and genres. The importer accepts the three-column header. Ruben confirmed there are no earlier CSV exports to carry forward.
- A folder with a blank GenreName has no genre. An ordinary name with an empty path keeps a genre with zero sources. A single character with both other fields blank creates a spacer showing that character. Enter a tier for a single-character genre with no paths to distinguish it from a spacer.
- Resolve names case-insensitively against active genres. Preserve their catalog keys, type, and credit rule. A new name starts with the same defaults as Add Genre. A different name and an omitted old name require the normal retirement review. Music stays first.
- Resolve each distinct unfamiliar tier in a single prompt. Choices refer to current tier names and stable roles. This includes a missing tier on a folder row. Import does not rename tiers. Check that tier labels, genre definitions, and menu order still match the snapshot used to prepare the import. Keep the selected file fingerprint and every reviewed change bound to apply.
- Require at least one usable record before reviewing the file. Preserve the existing safe rejection of blank configuration input.

## Implementation

1. **File and application contract.** Replace the export and read the three columns as ordered rows. Resolve rows to the catalog in Application, validate paths and names, and reuse unchanged genre, source, and spacer identities. Preserve an imported spacer character through the existing presentation data. Update CSV, planner, SQL and backup regression coverage. Verify round trips and no-op application. Stop on a lost association, unreviewed retirement, or unintended tier change. This stage can continue after the contract and test checks.
2. **WPF mapping.** Show one clearly labeled choice per unfamiliar tier with Continue enabled only after all choices. Cancel returns to Manage Genres before review. Reuse the current reviewed replacement window and saved overview. Verify WPF bindings, selection, cancellation, and the complete import lifecycle. Stop on a preselected mapping or unreviewed write. This stage can continue after automated checks.
3. **Documentation and verification.** Update the guide, UI and business rules, and durable decision. Run the solution build, full non-desktop suite, and whitespace check. Desktop tests require desktop availability confirmed by Ruben. Review layering and the file, catalog, and approval lifetimes before closing the plan.

Rollback consists of the focused changes from each stage. The current SQL schema and catalog backup format remain readable without a migration.

## Final User Test Instructions

In a disposable catalog, export configuration and confirm the three headers. Move a genre row, add a spacer with the other fields blank, and change a folder tier in the CSV to an unfamiliar name. Import, cancel the tier prompt, and confirm the configuration is unchanged. Reopen the import, map the name, inspect the affected folders and any omissions, then apply. Verify the menu order and the chosen tier's folder in Manage Genres. Check that the tier name itself remains the one saved in Tier Names. Re-export to verify the order and paths. Remove the disposable catalog when finished.

Post-completion user test: mandatory.

## Completion log

- 2026-11-28. Recorded the revised format, identity resolution, and reviewed import workflow.

- 2026-11-28. Implemented the three-column format, including folderless genres, row-order navigation, spacer characters, and explicit mapping to saved tiers. Confirmed that the existing SQL review tracks omissions and reassignments. The updated file reader accepts the new header.
- 2026-11-28. The focused checks passed. The final solution build reported zero warnings or errors and all 957 non-desktop tests passed. Coverage includes SQL reassignments and stale imports, native backup settings, and independent WPF mapping controls. The desktop test scenario was updated. Live desktop and owner acceptance are pending. No build or test processes remained.
