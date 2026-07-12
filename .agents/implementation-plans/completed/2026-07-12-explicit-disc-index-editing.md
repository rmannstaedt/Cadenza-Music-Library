# Explicit Disc Index Editing

Status: Complete
Created: 2026-07-12
Last updated: 2026-07-12
Owner/context: MusicLibrary editor UI and selection-edit workflow

## Goal

Require a deliberate `Edit disc ID` action before the user can change the user-visible disc index, remove the direct `Delete disc...` editor action, and preserve automatic disc deletion when the final track is deleted.

## Non-goals

- No database schema or persistence-format changes.
- No rename of the domain/application `DiscIndex` concept.
- No change to confirmation or atomic deletion behavior.
- No removal of application-layer delete-disc capabilities that may remain useful outside this editor surface.

## Current State

- Edit Selection makes `DiscIndex` editable automatically.
- The editor exposes separate `Delete track...` and `Delete disc...` actions.
- Track deletion already includes a disc in the confirmed delete plan when every track on that disc is selected.

## Desired State

- Disc index is read-only in every existing-disc editor mode until `Edit disc ID` is invoked.
- `Edit disc` and `Edit disc ID` are independent permissions.
- The editable index control is compact and limited to five characters.
- The editor exposes only `Delete track...`; deleting all tracks deletes the now-empty disc through the existing atomic delete path.

## Behavior Boundary

Track/disc saving, selection-edit batching, navigation, confirmation, validation, and automatic empty-disc deletion remain unchanged. The intentional changes are the explicit disc-index unlock and removal of direct disc deletion from the editor.

## Risks And Mitigations

- Selection edits could silently stop applying an intended index change: focused tests will unlock the field explicitly before editing and verify the batch model.
- State could leak between editor modes: the index-edit flag will reset whenever editor state is loaded.
- Removing the button could weaken deletion: tests will retain coverage that delete-track plans can include and remove the final disc.
- Compact layout could disrupt tab order: XAML mechanics tests will verify the control remains present and constrained.

## Stages

### 1. ViewModel behavior

Type: implementation/test

- Add independent disc-index editing state and command.
- Reset that state on every editor load.
- Remove the editor-level direct disc-delete command and handlers.
- Update focused ViewModel tests for explicit index editing and final-track deletion.
- Preserve all save and selection-edit persistence paths.

Verification: focused `Phase1DEditorViewModelTests`.
Rollback point: ViewModel and focused tests.
Stop criteria: index editing is independent in single- and multi-track modes and delete-track behavior remains covered.
Plan-runner may continue automatically: yes.

### 2. Editor surface

Type: implementation/test

- Add `Edit disc ID` beside `Edit disc`.
- Remove `Delete disc...`.
- Constrain the editable index box to five characters and a compact width.
- Update XAML mechanics tests.

Verification: focused `WpfViewPaneMechanicsTests` and solution build.
Rollback point: XAML and mechanics tests.
Stop criteria: bindings, visibility, sizing, and toolbar contents match the requested behavior.
Plan-runner may continue automatically: yes.

### 3. Documentation and review

Type: documentation/review

- Refresh the Quick Reference, user guide, UI behavior, decisions, progress, and handoff where the old editor behavior is stated.
- Review the diff for MVVM boundaries and unintended deletion-contract changes.
- Run the complete non-UI test suite and build.

Verification:

```powershell
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests" /nodeReuse:false -p:UseSharedCompilation=false
dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
```

UI automation is excluded unless the project owner separately confirms the desktop is free.
Rollback point: documentation-only stage.
Stop criteria: docs describe only behavior that is implemented and verified.
Plan-runner may continue automatically: yes.

## Decision Points

Resolved from the request:

- User-facing action text is `Edit disc ID`; internal code retains `DiscIndex` terminology.
- Five characters is both the visual capacity and input maximum for this editor field.
- Direct disc deletion is removed from the editor, while empty-disc cleanup remains automatic through track deletion.

## Final User Test Instructions

1. Open a single existing track. Confirm the disc index is read-only; click `Edit disc ID`, enter up to five digits, save, and confirm the view shows the new index.
2. Open Edit Selection for two or more tracks. Confirm the disc index is initially read-only; click `Edit disc ID`, change it, save, and confirm the selected tracks move/update according to the existing selection-edit behavior.
3. Confirm `Edit disc` changes ordinary disc fields but does not unlock the disc index.
4. Confirm there is no `Delete disc...` button.
5. Delete one track from a multi-track disc and confirm the disc remains. Delete the final remaining track and confirm the prompt identifies the disc removal and the disc disappears after confirmation.
6. Confirm more than five characters cannot be entered in the disc ID field.

Post-completion user test: mandatory.

## Completion Log

- 2026-07-12: Plan created after tracing the editor state and confirming automatic empty-disc deletion already exists in `MusicLibraryDeleteService`.
- 2026-07-12: Added independent Disc index edit state and focus, persisted explicit index changes through existing atomic disc-save paths, removed direct disc deletion from the editor, constrained the field to five characters, and refreshed focused tests and documentation.
- 2026-07-12: Focused suite passed 62/62; complete non-UI suite passed 243/243; solution build completed with zero warnings and zero errors. UI automation was intentionally not run because the change is covered by non-interactive ViewModel/XAML tests and desktop automation requires separate owner coordination.
- 2026-07-12: Reopened after manual testing showed that changing Disc ID in a single-track editor still attempted to renumber the whole source disc and failed when the destination index already existed. The correction will route an actual index change through the atomic track-selection move path while preserving single-track Title and Opus edits.
- 2026-07-12: Corrected the single-track path to move the saved track to an existing or newly-created destination disc through `UpdateTrackSelectionAsync`. The batch now carries optional single-track Title and Opus changes, returns the moved track's destination identity, and keeps Disc ID editing unavailable for unsaved New track mode.
- 2026-07-12: Reverification passed 244/244 non-UI tests and the solution build completed with zero warnings and zero errors. Three focused regression tests also passed after strengthening the destination-identity assertion. Manual repetition of the reported 1822-to-1821 move remains the final acceptance check.
