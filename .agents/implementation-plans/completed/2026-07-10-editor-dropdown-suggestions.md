# Editor Dropdown Suggestions

**Status:** Completed  
**Created:** 2026-07-10  
**Last updated:** 2026-07-10  
**Owner/context:** MusicLibrary editor usability request

## Goal

Give every editable ComboBox in the editor consistent, free-form type-ahead suggestions. Typing narrows the available values without replacing the user's text, and a short list can be accepted with the mouse or keyboard.

## Non-Goals

- Do not make fixed-choice fields such as media, file format, or genre editable.
- Do not change database values, validation rules, or persistence behavior.
- Do not change the separate multi-line performer editor.

## Current Problem

WPF text search currently completes a unique composer match directly into the field. It does not present ambiguous surname matches and can prevent the user from diverging from a known value. Other editable dropdowns do not share one predictable suggestion behavior.

## Desired Behavior

- All editable dropdowns filter their own suggestion lists case-insensitively as the user types.
- Composer-backed fields match both display form and surname-first list form, while suggestions remain surname-first.
- The dropdown opens automatically when one through five suggestions remain.
- Mouse selection, Up/Down plus Enter, and Up/Down plus Tab accept a suggestion.
- Unmatched or deliberately divergent text remains valid free-form input and is never forcibly replaced.
- Leaving a field restores its full lookup list for the next interaction.

## Behavior-Preserving Boundary

Existing values, bindings, validation, save behavior, tab order, fixed-choice controls, and lookup loading remain unchanged.

## Affected Areas

- `EditorWindow.xaml` and `EditorWindow.xaml.cs`
- `Presentation/ViewModels/DiscEditorWorkspaceViewModel.cs`
- `Presentation/ViewModels/EditorLookupTypeAhead.cs`
- Editor view-model and XAML mechanics tests
- `docs/ui-behaviour.md`

## Risks And Mitigations

- **WPF selection events can overwrite editable text.** Guard programmatic list refreshes and explicitly preserve text and caret position.
- **Shared lookup collections can leak filtering between controls.** Give every editable field an independent suggestion collection.
- **Enter could invoke the editor's OK command.** Consume Enter while an open suggestion dropdown is being handled; allow Tab to continue normal focus traversal.

## Stages

### 1. Characterize And Implement Filtering

**Type:** Implementation and test  
Add pure case-insensitive contains matching for string and composer lookup values. Add independent suggestion properties and update/reset methods to the editor workspace. Preserve full source lookup collections.

**Verification:** Focused view-model tests for ambiguous surnames, ordinary string lists, unmatched free-form text, and independent field state.  
**Rollback point:** Revert helper and suggestion properties without changing persistence.  
**Continue automatically:** Yes.

### 2. Wire WPF Interaction

**Type:** Implementation and test  
Wire every editable ComboBox to shared text, selection, keyboard, and focus handlers. Disable built-in WPF text search. Keep fixed-choice ComboBoxes unchanged.

**Verification:** XAML mechanics tests for complete editable-control coverage and fixed-control boundaries.  
**Rollback point:** Revert XAML and code-behind event wiring.  
**Continue automatically:** Yes.

### 3. Documentation And Full Verification

**Type:** Documentation, verification, and review  
Document the interaction contract, run the full unit suite and solution build, and inspect the final diff for MVVM or behavior drift.

**Verification commands:**

```powershell
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj /nodeReuse:false -p:UseSharedCompilation=false
dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
```

**Continue automatically:** Yes.

## Decision Points

Resolved by the user's requirements:

- Suggestions open automatically at five or fewer matches.
- Matching is substring-based so surnames can be found regardless of stored forename order.
- Suggestions never force a completion.
- The behavior applies to all editable dropdowns; fixed-choice fields remain fixed.

## Final User Test Instructions

1. Open an existing disc in the editor.
2. In `Filed under` or `Composed by`, type `hayd` and confirm the list offers both Haydn entries in surname-first form.
3. Use Up/Down and Enter on one attempt, Up/Down and Tab on another, and mouse selection on a third.
4. Type a value that is not in the list and confirm it remains exactly as typed and can be saved.
5. Repeat the filtering and acceptance checks in Label, Sound quality, file-audio metadata, Conductor, and Orchestra.
6. Confirm Media, File format, and Genre remain fixed-choice fields.

Post-completion user test: mandatory.

## Completion Log

- Added case-insensitive substring matching for composer and ordinary string lookups.
- Added independent suggestion state for all ten editable editor dropdowns.
- Disabled WPF forced text search and added shared mouse, keyboard, focus, and popup mechanics while preserving free-form text.
- Documented the durable interaction contract in `docs/ui-behaviour.md`.
- Focused editor/WPF tests passed: 56.
- Full test suite passed: 259.
- Solution build passed with zero warnings and zero errors.
- Final UI-mechanics review found no important issues; manual interaction acceptance remains as specified above.
