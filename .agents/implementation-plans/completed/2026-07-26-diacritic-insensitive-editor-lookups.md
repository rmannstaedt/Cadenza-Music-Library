# Diacritic-Insensitive Editor Lookups

**Status:** Completed  
**Created:** 2026-07-26  
**Last updated:** 2026-07-26  
**Owner/context:** MusicLibrary editor lookup usability fix

## Goal

Make every editable editor lookup match user input without requiring the user to enter the
database value's diacritics. For example, typing `andre pr` must suggest the canonical stored
value `André Previn`.

## Non-Goals

- Do not normalize, rewrite, or otherwise change database values.
- Do not remove accents from displayed or accepted suggestions.
- Do not change free-form editing, suggestion-count thresholds, lookup loading, ordering, or save
  behavior.
- Do not change fixed-choice editor dropdowns.

## Assumptions

- The shared `EditorLookupTypeAhead` matcher is the correct Presentation-layer owner.
- Matching should remain current-culture, case-insensitive substring matching and additionally
  ignore nonspacing diacritic marks.
- Canonical suggestion values must flow through unchanged after a match.

## Current Problem

`EditorLookupTypeAhead` uses `StringComparison.CurrentCultureIgnoreCase`. That comparison ignores
case but distinguishes `e` from `é`, so `andre pr` does not match `André Previn`. The same gap
affects every editable string lookup and both composer display/list matching paths.

## Desired End State

All editable editor lookup filtering is case- and diacritic-insensitive. The result collection
still contains the original canonical values, including their accents, and all existing free-form
and popup behavior remains unchanged.

## Behavior-Preserving Boundary

Lookup scope, source data, result ordering, duplicate handling, maximum automatic popup count,
keyboard/mouse acceptance, validation, persistence, and fixed-choice fields remain unchanged.

## Intentional Behavior Change

Equivalent base letters with or without diacritics match during editor suggestion filtering.

## Affected Areas

- `Presentation/ViewModels/EditorLookupTypeAhead.cs`
- `MusicLibrary.Tests/Phase1DEditorViewModelTests.cs`
- `docs/ui-behaviour.md`

No schema, migration, configuration, dependency, or installer change is required.

## Risks And Mitigations

- **Over-broad equivalence:** use only current-culture `IgnoreCase | IgnoreNonSpace`; do not ignore
  symbols or punctuation.
- **Canonical value loss:** apply equivalence only to the comparison and return source values
  unchanged.
- **Inconsistent composer behavior:** cover both composer display and surname-first list forms.

## Stages

### Stage 1 — Shared Matcher And Characterization Tests

**Type:** Implementation and test  
**Status:** Completed

**Goal:** Add diacritic-insensitive substring matching to the shared lookup helper and prove that
canonical accented values are returned.

**Affected files:** `EditorLookupTypeAhead.cs`, `Phase1DEditorViewModelTests.cs`

**Steps:**

1. Replace the accent-sensitive substring check with current-culture comparison using
   `IgnoreCase | IgnoreNonSpace`.
2. Add ordinary-string coverage for unaccented input matching an accented canonical value.
3. Add composer coverage proving display/list matching remains diacritic-insensitive and returns
   the original lookup value.
4. Preserve existing unmatched and case-insensitive behavior.

**Verification:** Run the focused Phase 1D editor ViewModel tests.

**Rollback point:** Revert the matcher and its new tests; no durable data is affected.

**Stop criteria:** Existing lookup behavior regresses or the canonical value is transformed.

**Documentation impact:** None in this stage.

**Automatic continuation:** Yes.

**Stage result:**

- Replaced accent-sensitive substring matching with current-culture
  `IgnoreCase | IgnoreNonSpace` matching in the one shared editor lookup helper.
- Added ordinary-string coverage proving `andre pr` returns the unchanged canonical
  `André Previn` value.
- Added composer coverage for unaccented input matching both accented display and surname-first
  list forms while preserving the original `EditorLookupValue`.
- Focused Phase 1D editor ViewModel tests passed: 37/37.
- No blocking user action.

### Stage 2 — Behavior Documentation And Full Verification

**Type:** Documentation, verification, and review  
**Status:** Completed

**Goal:** Record the user-visible contract and verify the complete non-UI application.

**Affected files:** `docs/ui-behaviour.md`, this plan

**Steps:**

1. Update UI-31.2 to state that matching is case- and diacritic-insensitive.
2. Inspect the diff for MVVM/layering drift and unintended lookup changes.
3. Run `git diff --check`.
4. Run the required solution build.
5. Run the complete non-UI suite.

**Verification commands:**

```powershell
dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
```

**Rollback point:** Revert this focused change without affecting persistence.

**Stop criteria:** Build or required tests fail.

**Documentation impact:** UI-31.2 changes.

**Automatic continuation:** Yes.

**Stage result:**

- Updated UI-31.2 to document case- and diacritic-insensitive matching while preserving canonical
  displayed/accepted values.
- Diff review confirmed the change remains in the Presentation-owned pure matcher and introduces
  no WPF branching, persistence change, dependency, or layer-boundary drift.
- `git diff --check` passed (line-ending conversion warnings only).
- Required solution build passed with 0 warnings and 0 errors.
- Complete non-UI suite passed: 543/543.
- Process-name audit found no remaining `dotnet`, `MusicLibrary`, or `VBCSCompiler` process.
- No blocking user action; mandatory post-completion owner acceptance remains.

## Verification Strategy

- Pure unit tests establish matching semantics independently of WPF popup timing.
- The solution build confirms all production projects compile.
- The complete non-UI suite checks editor and unrelated behavior for regressions.
- Phase 2 WPF automation is not required for the pure matcher change; the owner performs the
  mandatory final interaction check with production lookup data.

## Decision Points

None. The owner explicitly approved diacritic-insensitive lookup input while retaining correctly
accented values.

## Final User Test Instructions

**Prerequisites/setup**

- Launch the current development build against the normal catalog.
- Open any saved track in the editor.

**Actions and expected success**

1. In `Conductor`, type `andre pr`.
2. Expect the suggestions to narrow to and display `André Previn`.
3. Accept the suggestion and confirm the field retains `André Previn`, including the accent.
4. In another editable lookup containing an accented known value, type the equivalent unaccented
   text and confirm the canonical accented suggestion appears.
5. Type a genuinely unknown free-form value and confirm it remains editable and is not replaced.

**Expected failure/safety result**

- Unaccented input must not rewrite or strip accents from known values.
- Filtering must not force a suggestion when no known value matches.
- Fixed-choice dropdowns remain unchanged.

**Where to inspect**

- The editor dropdown suggestions and accepted field text.

**Cleanup/reset**

- Close the editor without saving test changes, or restore the original field value before saving.

Post-completion user test: mandatory.

## Completion Log

- Stage 1 completed: shared matcher and characterization coverage implemented; focused tests passed
  37/37.
- Stage 2 completed: UI behavior documentation and current context refreshed; diff check, required
  build, and complete non-UI verification passed.
- Plan completed and moved to `completed/`.
- Owner production-data acceptance passed: unaccented `andre pr` correctly suggested the canonical
  `André Previn` value. The accepted fix is packaged in version 2.3.8.
