# Ctrl+N Track Overwrite Race

**Status:** Completed  
**Created:** 2026-07-10  
**Last updated:** 2026-07-10

## Goal

Prevent repeated editor `Ctrl+N` operations from silently reopening the just-saved track in edit mode and overwriting it with the next track.

## Non-goals

- No persistence-schema or installer changes.
- No change to ordinary user-driven browser selection while the editor is open.
- No change to Ctrl+N templating or field values.

## Current Problem

Saving a new track refreshes and selects its browser row. That selection event can asynchronously reload the row into the open editor as `EditTrack` while the Ctrl+N command is also loading `NewTrack`. If the edit load completes last, the next save updates the prior track instead of inserting another track.

## Desired End State

- Editor-originated save refreshes may update browser selection without reopening the saved row in the editor.
- New-track loads invalidate and reject stale single-track loads.
- A deterministic automated test forces the problematic interleaving and proves consecutive saves remain inserts.

## Risks And Mitigations

- **Selection state drift:** Keep accepted browser selection and editor row identity synchronized during the suppressed refresh.
- **Stale asynchronous load:** Use the existing single-track load generation for both edit-track and new-track operations.
- **Behavior regression:** Retain the existing unsaved-change prompt for all user-originated selection changes.

## Stages

1. **Implementation:** Add an editor-save refresh scope in `MainWindowViewModel`; generation-protect `OpenNewTrackForDiscAsync`.
2. **Test:** Add a forced-interleaving regression test that saves two successive new tracks and asserts two inserts and no updates.
3. **Verification:** Run focused tests, the full test project, and the solution build.
4. **Documentation:** Record the Ctrl+N insert-safety behavior in `docs/ui-behaviour.md` if implementation confirms the expected contract.

## Verification

```powershell
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName~EditorSelectionChangeRuleTests" /nodeReuse:false -p:UseSharedCompilation=false
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj /nodeReuse:false -p:UseSharedCompilation=false
dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
```

## Final User Test Instructions

1. Create a new disc and enter its first track.
2. Press Ctrl+N, enter a distinct second track, then press Ctrl+N again.
3. Enter a distinct third track and close or save normally.
4. Confirm all three tracks appear under one disc, including after restarting the application.

Expected safety result: no intermediate track is replaced by the following track.  
Post-completion user test: mandatory.

## Completion Log

- Added an editor-originated browser refresh scope that synchronizes selection without reopening the saved row.
- Added generation protection to new-track loading so stale single-track loads cannot replace it.
- Added a deterministic successive-Ctrl+N regression test and documented the behavior contract.
- Focused tests: 20 passed.
- Full tests: 262 passed.
- Solution build: succeeded with 0 warnings and 0 errors.
