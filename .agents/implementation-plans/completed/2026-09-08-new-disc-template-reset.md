# New Disc Template Reset

**Status:** Completed  
**Created:** 2026-09-08  
**Last updated:** 2026-09-08  
**Owner/context:** Cadenza owner correction to the selected-row template used by New disc

## Related Guidance

- `docs/ui-behaviour.md`
- `docs/USER_GUIDE.md`
- `.agents/standards/ui-mechanics.md`
- `.agents/skills/code-review/SKILL.md`
- `.agents/skills/ui-review/SKILL.md`

## Goal

Ensure New disc never carries Filed under, Label, Sound quality, Music notes, or Disc notes from the selected disc/track, and render the field label as `Music notes`.

## Non-Goals

- Do not change New track template behavior.
- Do not change the intentional New disc template behavior for Media, file-audio metadata, Genre, Composer, Title, Conductor, Orchestra, or Performed by.
- Do not change persistence, validation, lookup contents, database schema, or filesystem behavior.
- Do not bump the version or rebuild the installer in this change. The existing 2.4.4 installer will predate this source correction.

## Assumptions

- Blank Filed under is represented by `null`; the other four cleared values use empty strings.
- The request applies both when New disc is started from the main window and when the editor saves the current record and starts another new disc.

## Current Problem And Mutation Paths

`DiscEditorWorkspaceViewModel.CreateNewDisc` deliberately creates a new editor model but currently copies the selected disc's Filed under, Label, Sound quality, and Disc notes. Its selected track is created through `CreateNewTrack`, which currently copies Music notes. These are explicit template-copy paths rather than WPF current-item leakage. Both New disc entry routes converge on `OpenNewDiscAsync`, so correcting the model factory should cover their shared state lifetime without changing unrelated editor modes.

## Desired End State

- Each New disc editor context starts with blank Filed under, Label, Sound quality, Music notes, and Disc notes.
- Those fields remain blank regardless of values on the selected or just-saved disc.
- Other currently intentional template fields retain their behavior.
- The visible label reads `Music notes`.

## Stages

### 1. Correct New Disc Initialization — Completed

**Type:** Implementation  
Update the New disc model construction so the five requested fields are blank while New track and the remaining template fields are unchanged.

**Tests:** Extend the selected-row New disc ViewModel regression with distinctive source values and explicit blank assertions, plus preserved-field assertions.  
**Rollback point:** Revert the factory and focused test changes.  
**Continue automatically:** Yes.

### 2. Correct UI Text And Documentation — Completed

**Type:** Implementation and documentation  
Change the XAML label and human-facing documentation to `Music notes`; update the stable New disc behavior rule and add a XAML assertion for the exact label.

**Unchanged behavior:** Layout, automation IDs, tab order, bindings, and notes persistence remain unchanged.  
**Continue automatically:** Yes.

### 3. Verify And Review — Completed

**Type:** Verification and review  
Run focused editor ViewModel and WPF mechanics tests, the complete non-UI suite, the required solution build, diff checking, and scoped code/UI review. Update progress and handoff truthfully and move this plan to completed only after the gates pass.

## Verification Strategy

```powershell
dotnet test Cadenza.Tests\Cadenza.Tests.csproj --filter "FullyQualifiedName~Phase1DEditorViewModelTests|FullyQualifiedName~WpfViewPaneMechanicsTests" /nodeReuse:false -p:UseSharedCompilation=false
dotnet test Cadenza.Tests\Cadenza.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
dotnet build Cadenza.slnx /nodeReuse:false -p:UseSharedCompilation=false
```

The producer-transition-observer regression is: populate the selected disc and track with distinctive values, enter New disc, and verify the five requested fields are blank while intentionally retained fields still match the template. Manual acceptance repeats this through the editor's save-and-start-new-disc transition.

## Risks And Mitigations

- **Over-clearing useful template data:** Assert representative fields that must remain copied.
- **Fixing only one command path:** Keep the rule in the shared New disc factory reached by both entry routes.
- **Accidentally changing New track:** Add no global clearing to `CreateNewTrack`; make Music-notes clearing specific to New disc creation.
- **Stale release claim:** Mark installer 2.4.4 as predating this correction in project context after implementation.

## Decision Points

No open decision is required. The user explicitly identified the five fields to clear and requested the label casing.

## Final User Test Instructions

1. Select a disc whose Filed under, Label, Sound quality, Music notes, and Disc notes are all populated with recognizable values.
2. Start New disc from the main window and confirm all five fields are blank.
3. Confirm the intended template fields such as Media, Genre, Composer, track Title, Conductor, Orchestra, and Performed by still behave as before.
4. Fill and save the new disc, then use the editor's New disc command and confirm the five fields are blank again.
5. Confirm the visible label reads `Music notes`.
6. Close without saving and verify the original source disc was not modified.

Post-completion user test: mandatory.

## Completion Log

- Stage 1 centralized the five requested resets in the shared New disc factory. Filed under is `null`; Label, Sound quality, Disc notes, and Music notes are empty strings. New track explicitly retains its existing Music-notes template behavior.
- The selected-row regression now seeds distinctive source values, proves the five fields are blank, and proves representative Media/audio-format and track metadata remain templated.
- The fake editing service now clones every disc field so the regression exercises the same complete editor-model boundary as production.
- Focused `Phase1DEditorViewModelTests` pass 37/37.
- No blocking user action; continue to Stage 2.
- Stage 2 changed the XAML label and user-facing terminology to `Music notes`, expanded stable rule UI-24.5 with the complete New disc reset contract, and updated the user guide.
- A WPF mechanics assertion now requires both notes labels to use sentence case.
- Combined focused editor ViewModel and WPF mechanics tests pass 101/101.
- No blocking user action; continue to Stage 3.
- Scoped code review confirmed that both New disc entry routes converge on the corrected factory and that every New track call explicitly retains Music notes. Scoped UI review found no unresolved state, wording, layout, accessibility, or MVVM issue in the change.
- The New track regression now explicitly proves Music notes remain templated; the combined focused editor ViewModel and WPF mechanics suite continues to pass 101/101.
- The complete non-UI suite passes 686/686. The required solution build succeeds with 0 warnings and 0 errors. `git diff --check` is clean apart from line-ending notices.
- Restricted first attempts to restore packages failed because the sandbox lacked Windows credentials for NuGet; the equivalent normal-Windows test and build runs succeeded. No product failure was involved.
- Phase 2 WPF UI automation was not run because this turn did not obtain a fresh desktop-free confirmation. The final user test below remains mandatory.
- Documentation and handoff context now state that installer 2.4.4 predates this correction. No version bump or installer rebuild was performed.
- Follow-on release plan `.agents/implementation-plans/completed/2026-09-08-release-2.4.5.md` packages this correction in the 2.4.5 test candidate. Owner acceptance of the New-disc lifecycle remains mandatory.
