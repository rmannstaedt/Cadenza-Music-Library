# Read the scoped Music index from existing SQL tables

Status is completed. Created and last updated 2026-11-25 for Ruben's Cadenza startup measurement. The baseline includes the completed November 24 startup optimizations. Normal startup acceptance is pending.

## Goal and boundary

Publish the first complete unsearched Music index in a limiting tier from a narrow SQL read. Compare ALL and PRIME launch time to the first populated WPF frame on the configured catalog. Use the existing catalog, storage root, folder, and file tables. There is no schema or persisted matching change.

The SQL read uses verified storage bindings and the same known-location rules as the shared snapshot. Application keeps ownership of filename confidence and index row projection. Scoped searches, genre views, playback, repair alerts, and Folder Tree use their existing paths. An uncertain match stays visible. NEW continues to include unlocated catalog discs. The first full snapshot can change the displayed membership if a scan or edit changed the underlying data.

Related guidance includes `docs/PROJECT_GUIDE.md`, `docs/ui-behaviour.md` UI-39, `docs/quality-requirements.md` QR-07, `.agents/standards/ui-mechanics.md`, and the November 24 scoped startup plan. Use code-review and documentation-refresh for the cross-layer change.

## Stages

1. **Read and project the SQL candidates.** Implement the scoped existing-table read in `EfCoreLibraryViewRowSource`. Use a coherent read transaction and return paths only for selected discs with eligible competing-tier file evidence. Feed the existing matcher and projection from `CadenzaQueryService`. Verify ordered row equality against the shared snapshot for ordinary, scattered, unlocated, stale, and disabled-root data. Revert the new query and projection together if their results differ.
2. **Publish the first complete result.** Use the query in `LibraryRowsLoader` while the shared snapshot is pending, with the interactive composition checking that SQL storage bindings were verified. Preserve cancellation, selection, atomic publication, and fallback. Compare the first result against the full snapshot so later membership changes reload and unchanged membership preserves the displayed collection. Test delayed publication, a newly in-scope disc, and navigation while filepath data is pending. Revert the presentation wiring to restore the original startup route.
3. **Review, build, and measure.** Review tier boundaries, cancellation, fallback, and read consistency. Run the solution build and complete non-desktop suite. Compare the before and after Release builds on the configured SQL catalog with fresh WPF processes and the same measurement harness. Report sample counts, row parity, and startup timing. Use read-only startup measurements with a controlled selection of view and tier. Refresh the affected architecture and behavior documentation and remove temporary probe output.

The stages can proceed within the approved existing-table approach. Exact startup speed depends on SQL execution, process initialization, and WPF layout. Changed row identity, order, or scope behavior requires fixing the implementation before completing the plan.

## Final User Test Instructions

Use the same catalog and the built executable at `src/Cadenza/bin/Release/net11.0-windows/Cadenza.exe`. Save Music/index in ALL, close Cadenza, and launch it three times. Repeat with Music/index in PRIME and compare launch to complete visible rows. Confirm the expected PRIME rows on a disc that has files in two tiers. Select a different view while an initial load is pending and verify it stays selected. Open Folder Tree to check that stored file and repair details become available. Restore the preferred startup view and tier afterward.

Post-completion user test: mandatory.

## Completion log

- 2026-11-25 · Existing-table approach approved after the read-only SQL proof. Captured the current startup path for comparison.
- 2026-11-25 · The production scoped query and existing matcher returned the same ordered rows as the full snapshot in PRIME, NEW, and 2nd SORT on the LocalDB fixture. The fixture covers a scattered disc, uncertain filename evidence, a known folder without audio files, a stale folder, and a disabled root with retained observations.
- 2026-11-25 · The browser publishes the complete early index and checks it against the full snapshot. Tests cover an in-flight SQL load, newly eligible rows, and a later view waiting for the shared snapshot.
- 2026-11-25 · The Debug and Release solution builds succeeded with zero warnings and errors. All 901 non-desktop tests passed. The project guide, architecture summary, and applicable requirements describe the new read path.

## WPF startup measurements on the configured catalog

The baseline and updated Release builds ran in five fresh processes per tier and build (20 launches total). The variants and tiers ran in alternating order. Both builds used the installer publish flags, actual SQL reads, saved layout, and the production WPF grid. The first frame required a populated grid with a realized visible data row. The probe chose the startup tier in memory and disabled startup maintenance and background filesystem scanning. The settings file hashes matched before and after. Every run within a tier produced the same ordered rows and display fields.

| Music/index | Baseline median | Updated median | Rows |
| --- | ---: | ---: | ---: |
| ALL | 1,718.9 ms | 1,708.0 ms | 8,640 |
| PRIME | 3,305.3 ms | 2,530.0 ms | 7,104 |

PRIME displayed the first complete grid 775.3 ms sooner in the median launch, a 23% reduction. The measurements below are ordered by round and include process creation, SQL data access, and WPF display.

| Music/index | Build | Samples in ms |
| --- | --- | --- |
| ALL | Baseline | 1839.7, 1802.5, 1718.9, 1694.0, 1692.8 |
| ALL | Updated | 1806.3, 1708.0, 1703.2, 1677.4, 1710.6 |
| PRIME | Baseline | 3393.7, 3378.4, 3153.4, 2942.4, 3305.3 |
| PRIME | Updated | 2586.6, 2530.0, 2562.4, 2498.2, 2525.5 |
