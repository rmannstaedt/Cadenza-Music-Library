# Editor Lookup State Isolation

**Status:** Completed  
**Created:** 2026-09-03  
**Last updated:** 2026-09-03  
**Owner/context:** Cadenza editor cross-record contamination reported during 2.4.3 acceptance

## Goal

Prevent any editable lookup ComboBox from copying a suggestion or prior record's value into a newly opened disc/track unless the user explicitly types or accepts that value.

## Non-Goals

- Do not change catalog persistence, validation, lookup contents, or free-form editing semantics.
- Do not change fixed-choice fields such as Media, File format, or Genre.
- Do not bump the version or rebuild an installer in this change.

## Current Problem

After saving `Omsk Philharmonic Orchestra` on one track, another track whose stored Orchestra is `The Metropolitan Opera Orchestra & Chorus` can show Omsk when opened. Closing without saving and reopening repeats the problem. Repository reads use a fresh EF Core context with `AsNoTracking`, while the editor workspace retains lookup suggestion collections across windows. Editable WPF ComboBoxes currently use ordinary two-way property-changed Text bindings and can synchronize with the collection view's retained current item, allowing framework-owned selection state to write into a new editor model.

## Desired End State

- A newly bound editor context always displays values from that context.
- Framework/current-item changes never update editable lookup model properties.
- Only keyboard text entry or an explicitly accepted suggestion updates a lookup property.
- A disc/track context change clears old ComboBox selections and restores the new bound values.
- The rule applies consistently to all ten editable lookup fields.

## Behavior-Preserving Boundary

Filtering, automatic popup thresholds, mouse/keyboard suggestion acceptance, unmatched free-form text, validation, persistence identity, and fixed-choice ComboBoxes remain unchanged.

## Affected Areas

- `EditorWindow.xaml`
- `EditorWindow.xaml.cs`
- `Cadenza.Tests/WpfViewPaneMechanicsTests.cs`
- `docs/ui-behaviour.md`
- project progress and handoff context

## Risks And Mitigations

- **Explicit binding updates could lose typed text.** Existing user-input handlers already call `UpdateSource`; tests will require that event wiring and explicit binding mode coexist.
- **Old selection could still be accepted after an in-place context switch.** Reset all editable lookup selections and binding targets when `SelectedDisc` or `SelectedTrack` changes.
- **Keyboard acceptance could reuse collection-view state.** Remove the `Items.CurrentItem` fallback; accept only a control selection, a focused item, or the first currently displayed suggestion.
- **The database may already contain a contaminated value.** This correction prevents future contamination but intentionally does not guess or rewrite catalog data.

## Stages

### 1. Isolate WPF Lookup State

**Type:** Implementation  
Set `IsSynchronizedWithCurrentItem=False` and use explicit Text source updates on every editable lookup ComboBox. Clear control selection and refresh binding targets whenever the editor disc/track context changes. Remove shared collection-current-item acceptance.

**Unchanged behavior:** User typing and explicit mouse/keyboard choice continue to update the active editor model.  
**Rollback point:** Revert the XAML binding properties and context-reset helper.  
**Continue automatically:** Yes.

### 2. Characterize The Safety Contract

**Type:** Test  
Extend XAML/code mechanics tests to cover all ten editable fields, prohibit automatic current-item synchronization, require explicit Text source updates, and prohibit `Items.CurrentItem` as acceptance evidence.

**Verification:** Run the focused WPF mechanics test class, then the complete non-UI suite.  
**Rollback point:** Tests fail before behavior is considered complete.  
**Continue automatically:** Yes.

### 3. Documentation And Review

**Type:** Documentation, verification, and review  
Record the state-isolation invariant, update release-candidate status, run the required solution build, and review for WPF/MVVM or persistence drift.

**Verification commands:**

```powershell
dotnet test Cadenza.Tests\Cadenza.Tests.csproj --filter "FullyQualifiedName~WpfViewPaneMechanicsTests" /nodeReuse:false -p:UseSharedCompilation=false
dotnet test Cadenza.Tests\Cadenza.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
dotnet build Cadenza.slnx /nodeReuse:false -p:UseSharedCompilation=false
```

**Continue automatically:** Yes.

## Decision Points

No open product decision is required. The safe default is that framework-generated ComboBox state is never a catalog edit; only explicit user input is.

## Final User Test Instructions

1. Open a track and change Orchestra to a distinctive value such as `Omsk Philharmonic Orchestra`; save and close.
2. Open a different track whose stored Orchestra differs.
3. Confirm its original Orchestra appears and no previous lookup value is substituted.
4. Close without saving and reopen the second track; confirm the original value still appears.
5. Repeat once for another editable lookup such as Label or Composer.
6. Confirm typing a new free-form value and accepting a suggestion with mouse/keyboard still work and save normally.

Post-completion user test: mandatory.

## Completion Log

- Confirmed editor loads use a new EF Core context with `AsNoTracking`, while track updates require the intended track ID and disc ID; no repository or persistence change was needed.
- Disabled current-item synchronization and automatic Text source updates for every editable lookup ComboBox.
- Reset all editable lookup selections/suggestion views and refreshed their binding targets whenever the editor disc/track context changes or a new editor window renders.
- Removed collection `Items.CurrentItem` as keyboard-acceptance evidence.
- Added WPF mechanics coverage for all ten fields and documented UI-29.11/UI-31.5/UI-31.9.
- Focused WPF mechanics passed 63/63; complete non-UI passed 685/685; required Debug solution build passed with zero warnings/errors.
- UI automation was not run because no fresh desktop-free confirmation was requested. Owner reproduction testing remains mandatory before a new version/installer.
- Follow-on packaging produced the version 2.4.4 test candidate after the correction: `artifacts/installer/MusicLibrarySetup-2.4.4.exe` (54,786,474 bytes; SHA-256 `797C14824A8E8F9EC7E4C6089A3E27CAFA9B63D70059780D133D68108DF87A09`). Packaging tests pass 4/4, the release-time complete non-UI suite passes 685/685, and the Release solution build is clean at 0 warnings/errors. The installer remains unaccepted until the mandatory lifecycle test above is completed.
- Version 2.4.5 supersedes 2.4.4 for current testing and packages this correction together with the later New-disc template reset. Its exact artifact evidence is recorded in `.agents/context/progress.md`; owner lifecycle acceptance remains mandatory.
