# Reconcile reorganized files within a disc folder

| | |
| --- | --- |
| Status | Completed |
| Created | 2026-11-23 |
| Last updated | 2026-11-23 |
| Owner decision | Clear complete matches automatically |

## Scope

Disc 19 reorganized its two numbered disc subdirectories into work subdirectories. All 19 FLACs were found under the same recognized disc folder. Four Serenade movements changed numbers. Read-only inspection matched all 19 old paths one to one by work and movement after expanding the filename abbreviations and checking the same performer credit or an appended orchestra credit.

The owner confirmed automatic cleanup for complete matches within the same disc folder. Application will own the exact filename-description comparison. The repository will use a currently verified folder and its confirmed missing file observations. The comparison allows case, spacing around hyphens, recognized minor-key and instrumentation abbreviations, and an appended performer credit joined by an ampersand. It preserves the full work and movement text after those normalizations. Every old file must have one compatible current file, and every pair must use a different current file. The existing exact filename and complete numbered move rules keep their normal scope.

## Stages

1. Reproduce with disposable SQL using the Bruch pattern. Add Application tests for compatible credits, conflicting credits, changed work and movement, and ambiguous or incomplete matching.
2. Call the matcher only for present disc folders checked by the current successful scan. Retire matched missing path observations in the existing reconciliation transaction. The change uses the current schema, scan format, and filepath snapshot.
3. Verify the new workflow and run the solution build and full non-desktop suite. Update the rules and project guide.

## Completion log

- The disposable SQL regression reproduced the old paths persisting on both root and selected-disc scans. Both now clear a complete rearrangement. The ambiguous destination case retains its missing paths.
- The compiled matcher accepted a complete one-to-one match for all 19 missing and 19 known Bruch paths read from the owner's catalog. The catalog diagnostic ran read-only.
- Verified conflicting credits, key and movement differences, ambiguous normalization, and reuse of a candidate path. The solution built with zero warnings or errors, and all 819 non-desktop tests passed. The process audit and Git whitespace check were clean.

## Final User Test Instructions

Start the rebuilt application and let startup scanning complete. In **ALL > Classical > folder tree**, find disc 19 in **FILES** and verify the current work subfolders. Check that the 19 obsolete paths of disc 19 have cleared from **MISSING**. The same check can be performed by refreshing the selected disc. For a disposable ambiguity case, leave two current files with the same work, movement, and compatible performer text. After refresh, the ambiguous old path should still appear in **MISSING**.

Post-completion user test: mandatory.
