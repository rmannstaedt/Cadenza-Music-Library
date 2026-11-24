# Update catalog genre when a disc moves

| | |
| --- | --- |
| Status | Completed |
| Created | 2026-11-24 |
| Last updated | 2026-11-24 |
| Owner and context | Ruben · Spohr 1903 moved from CLASSICAL to BAROQUE |
| Baseline | 0b1a157 |

The scanner already finds the Spohr FLACs in BAROQUE and has cleared the old filepath observations. Its four catalog tracks are still Classical. Folder Tree uses the physical genre. Ordinary genre views and the editor read each catalog track's stored genre.

## Decision

Apply one catalog genre to the tracks of a disc when a fresh scan verifies its recognized Disc ID in one genre across enabled storage. A split disc qualifies when the complete set of parts moves together. A conflicting location in another genre or evidence of an incomplete split keeps the existing catalog genre. Keep catalog identity and filesystem ownership independent.

Ruben confirmed that verified existing differences qualify under the same evidence rules as new moves. This covers Spohr 1903 after its old Classical path has already cleared. A disc with mixed catalog genres keeps those individual assignments. An editor refresh scans all enabled roots for its selected discs, and a Folder Tree refresh only updates genres when it covers every enabled root.

## Stages

1. Verify scan coverage across enabled storage and derive one destination genre from recognized folder IDs. Check for ambiguous folder identities, missing split parts, and inaccessible roots. Use the configured genre mappings and existing relocation evidence. Keep a scoped scan scoped.
2. Apply any eligible change transactionally in SQL, with the existing scan lock and writer coordination. Check that the scan evidence and catalog identity are still current. Preserve mixed catalog genres and all other catalog fields. Publish the committed catalog change through startup and explicit refresh. Make cached genre views and the editor reflect it, and preserve intentional editor changes across the refresh.
3. Verify both scan orders, complete and incomplete split moves, duplicate IDs in distinct genres, partial or inaccessible scan coverage, and the selected existing-difference policy with disposable storage and SQL. Verify UI state through view-model tests, build the solution, run the non-desktop suite, and update the applicable business rules and guides. Roll back with the source change if needed. No schema migration or filesystem writes are required.

## Final User Test Instructions

Use a disposable catalog if exercising conflict cases. Start with a recognized Classical disc, scan it, close Cadenza, and move the folder to BAROQUE with its Disc ID intact. Reopen Cadenza and wait for the scan to finish. Check the Baroque index and the Genre field in the editor. Repeat with distinct split suffixes, then check that leaving one part in CLASSICAL leaves the catalog genre as it was. Restore or remove the disposable test folders after testing.

Post-completion user test: mandatory.

## Completion log

- Read-only SQL confirmed that Spohr 1903 has twelve known FLACs in BAROQUE, no retained Classical folder record, and four Classical catalog tracks.
- Verified intact and complete split moves with renamed files in both scan orders. Duplicate or ambiguous IDs, missing split parts, unavailable and superseded scans, incomplete root coverage, and mixed catalog genres preserve the saved values.
- Verified a real startup worker and a selected-disc refresh against isolated LocalDB catalogs. The editor rebases untouched genre fields and keeps explicit edits. An older editor save preserves a genre its user did not edit.
- The solution built with zero warnings and errors. All 836 non-desktop tests passed. The Git whitespace and process checks were clean. Owner acceptance in the installed application is pending.
