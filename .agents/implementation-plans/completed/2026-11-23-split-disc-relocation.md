# Match renamed disc moves across split folders

| | |
| --- | --- |
| Status | Completed |
| Created | 2026-11-23 |
| Last updated | 2026-11-23 |
| Owner and context | Ruben · Track numbers match across split parts even when the filenames change |
| Baseline | `b88b7fe` with the workspace startup deadlock fix |

## Change

Use the same catalog disc identity and a complete match of distinct physical FLAC numbers across both folder groups. Each group may consist of one folder or several folders with distinct segment suffixes. The split boundaries can change. Take the union across enabled roots without restricting the match to a particular genre or tier.

The scan repository will use confirmed missing folders as the source and available, known folders as the destination. Every matching file has a recorded sighting. Folders and files can have independent last-seen dates. Compare the whole inventories before retiring any of their rows in the current transaction. Entries with unavailable roots, incomplete evidence, duplicate or unnumbered files, conflicting segment groups, or a different observed Disc ID are ineligible for the number match. The existing exact-filename rule still handles independently confirmed file moves. Cleanup applies to SQL path observations. The scanner continues to read the audio storage and preserves physical and catalog track identities.

## Stages

1. Implement a pure Application matcher for a single folder or a group of uniquely suffixed split folders. Compare all recognized physical numbers, with equal set coverage and unique numbers on each side.
2. Feed the matcher from the SQL reconciliation transaction and retire matching missing folders and their file observations. Retain the current SQL application lock, the existing filename fallback, the root binding checks, and current schema and backup format.
3. Verify with real temporary folders, LocalDB, both scan orders, and repository safety cases. Build and run the non-desktop regression suite. Update the business rules and guides. The source change can be reverted without a catalog migration.

## Completion log

- Verified numbered moves with temporary FLAC paths and LocalDB for intact folders, split destinations, merged destinations, and a change in how tracks are divided across split parts. The test moved parts across genre roots and verified both scan orders.
- Verified incomplete and duplicate numbering, ambiguous suffixes, different Disc IDs, and an unavailable source root. The exact filename fallback still clears individually matched paths.
- The solution built with zero warnings or errors. All 806 non-desktop tests passed. The process audit and Git whitespace check were clean.

- Owner acceptance exposed a historical inventory for disc 1810 whose folder and 12 file observations had different last-seen dates. A disposable SQL test reproduced the retained old paths and passed after matching was based on the observed file numbers and scan status. The follow-up solution build had zero warnings and errors, and all 807 non-desktop tests passed.

## Final User Test Instructions

Use a disposable catalog and two test storage roots. Use a recognized Disc ID with a copy of several numbered FLACs. Scan an old folder or split parts with distinct suffixes. Move the files into two destination folders using the same Disc ID and distinct suffixes. Preserve the track numbers and change the file descriptions. Refresh the source and destination. Check that the destination shows every file in FILES and the obsolete paths clear from MISSING. Repeat with a duplicate track number in one part. Check that entries whose renamed files cannot be matched remain in MISSING. Close the fixture app and remove only the disposable catalog and test directories.

Post-completion user test: mandatory.
