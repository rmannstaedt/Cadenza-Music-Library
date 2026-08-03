# Scoped Playback Uncertainty Status

Status: Completed pending owner acceptance
Created: 2026-08-03
Last updated: 2026-08-03
Owner/context: MusicLibrary catalog playback and scoped browsing

## Related guidance

- `AGENTS.md`
- `.agents/standards/architecture-principles.md`
- `.agents/standards/coding-standards.md`
- `.agents/standards/ui-mechanics.md`
- `.agents/context/architecture.md`
- `.agents/context/decisions.md`
- `docs/business-rules.md`
- `docs/ui-behaviour.md`
- Skills: `implementation-plan`, followed by `plan-runner`, `code-review`, `ui-review`, and `documentation-refresh`

## Goal

Use the existing main-window bottom status line to report filename-matching uncertainty truthfully:

1. When an ordinary catalog entry is selected in `PRIME`, `NEW`, or `2nd SORT`, warn when its disc has active occurrences in more than one storage role and no credible physical-file match was found in the selected role.
2. When Play hands the deterministic first-file fallback to Windows because no credible match exists, report that fallback instead of presenting the normal successful-match message alone.

## Non-goals

- Do not filter or hide catalog rows.
- Do not persist or claim a catalog-track/physical-file mapping.
- Do not change matching scores, candidate eligibility, tier membership, fallback selection, Folder Tree, or file/folder storage behavior.
- Do not change database schema, backup format, settings, or installer artifacts.
- Do not rebuild or replace the 2.4.1 installer.

## Assumptions and decisions

- `ALL` does not show selection-time tier uncertainty because it is not a limiting tier.
- A single-tier disc does not show selection-time uncertainty even when playback would use fallback; all of its retained files are presumed to be in that only known role.
- A scattered disc means active `Known` disc occurrences in more than one configured storage role.
- Playback fallback is reported for every scope, including `ALL`, because it is relevant to what was actually handed to Windows.
- Messages are informational and do not disable Play, List files, Open folder, selection, or navigation.
- The existing bottom `StatusMessage` surface is used; no additional dialog, icon, or XAML control is introduced.

## Current state

- `CatalogAudioFileCandidateMatcher.FindBestMatch` returns a credible match or `null`.
- `CatalogDiscAudioTargetResolver` silently substitutes the first eligible candidate when matching returns `null`.
- `CatalogDiscAudioTarget` does not expose whether the selected file was matched or was fallback, nor whether the disc spans storage roles.
- `MainWindowViewModel` writes `Selected <disc title>` on accepted row selection and forwards the external-player success message after Play.

## Desired end state

- Target resolution preserves the same physical target while exposing immutable resolution metadata.
- Accepted selection in a limiting scope shows a concise uncertainty message only for scattered discs whose selected-role target is fallback.
- Successful fallback playback shows a concise message stating that no confident match was found and that the first available file was handed to Windows.
- Credibly matched playback and all unrelated status behavior remain unchanged.

## Risks and mitigations

- **False warning:** Reuse the exact existing confidence gate; do not invent a second matching rule.
- **Behavior drift:** Add metadata only; assert that selected paths remain unchanged.
- **Status churn:** Update status only at established selection/scope/snapshot boundaries and after explicit Play.
- **Layer drift:** Keep pure matching in Application, occurrence/resolution metadata in Presentation services, and message wording in the main-window ViewModel.
- **UI regression:** Reuse the bound status line and avoid WPF mechanics or code-behind changes.

## Stages

### Stage 1 — Resolution metadata

Type: Implementation and test

- Extend the resolved catalog audio target with an explicit credible-match/first-file-fallback outcome and a multi-active-role flag.
- Derive the flag from active configured disc occurrences, without filesystem I/O.
- Add resolver tests covering credible match, fallback, single-role, multi-role, and scoped behavior.
- Preserve every selected path and role-ordering rule.
- Rollback point: target record and resolver/test changes only.
- Continue automatically when focused tests pass.

### Stage 2 — Main-window status behavior

Type: Implementation and test

- On accepted ordinary catalog selection, use the target metadata to choose normal selection text or scoped scattered-disc uncertainty text.
- Re-evaluate after data-scope and filepath-snapshot changes where selection publication is suppressed.
- After successful Play, preserve the player result for credible matches and replace it with truthful fallback handoff text for fallback targets.
- Add ViewModel tests for quiet single-tier selection, quiet `ALL` selection, scattered limited-tier warning, matched selection, matched Play, and fallback Play.
- Preserve error paths and command availability.
- Rollback point: Stage 1 remains harmless metadata if this stage is reverted.
- Continue automatically when focused tests pass.

### Stage 3 — Verification and review

Type: Verification and review

- Run focused resolver/ViewModel tests.
- Run `dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false`.
- Run the documented complete non-UI suite.
- Perform code review for target-contract and status-state regressions.
- Perform UI review for truthfulness, message clarity, status persistence, and MVVM ownership.
- Do not run UI automation without the project owner's separate computer-free confirmation.
- Continue automatically unless review finds a material decision issue.

### Stage 4 — Documentation and context

Type: Documentation

- Update business rules and UI behavior for selection-time and play-time informational messages.
- Refresh architecture/decision/progress/handoff context only where the new public behavior or active state requires it.
- Move this plan to `completed/` and record verification.
- Do not create an installer.

## Verification strategy

- Focused unit tests for resolver metadata and ViewModel status decisions.
- Clean solution build.
- Complete non-UI test suite excluding Phase 2 UI automation and Phase 3 performance smoke tests.
- Manual verification in the existing UI after automated verification.

## Decision points / open questions

None blocking. Message wording may be refined during UI review while preserving the two distinctions requested by the project owner.

## Final User Test Instructions

Prerequisite: run the updated application against the normal library after automated verification.

1. Select a track on a disc present in only one tier while that tier is selected. Expect the ordinary `Selected <disc title>` status.
2. Select a confidently matchable track on a disc split across tiers while a limiting tier is selected. Expect the ordinary selection status.
3. Select an entry such as Haydn Hob. III:24/op. 9.6 in `NEW` when its disc spans `MUSIC` and `CD-RIP` but no credible `CD-RIP` filename matches. Expect an informational uncertainty message in the bottom status line.
4. Press Play for that uncertain selection. Expect the existing first eligible file to be handed to Windows and the status line to say that fallback was used.
5. Select `ALL` and select the same row. Expect no selection-time tier warning; Play should report fallback only if no credible match exists anywhere.
6. Confirm Play, List files, Open folder, editor selection, and normal status/error messages still work.

No cleanup is required. No files, database rows, settings, or installer artifacts are changed by the user test.

Post-completion user test: mandatory.

## Completion log

- 2026-08-03 — Stage 1 completed. `CatalogDiscAudioTarget` now reports folder/credible-match/fallback resolution and whether its catalog disc has active occurrences in multiple configured storage roles. Resolver tests cover matched and fallback targets on single-role and multi-role discs. Focused verification: `dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName~CatalogDiscAudioTargetResolverTests" /nodeReuse:false -p:UseSharedCompilation=false` — 10/10 passed before the final multi-role assertion was added; the suite will be rerun with Stage 2 focused verification. No deviations or new open questions. No blocking user action; continue to Stage 2.
- 2026-08-03 — Stage 2 completed. `MainWindowViewModel` now uses resolver metadata for limiting-tier scattered-disc selection guidance and for successful first-file-fallback playback status. It re-evaluates the selected entry after scope and filepath-snapshot changes. Focused ViewModel/resolver verification passed 13/13, covering credible match, fallback, single-role silence, multi-role warning, `ALL` silence, matched playback, and fallback playback. An initial test run exposed that scoped row publication can leave no selected row until the UI selects one; tests now perform an explicit selection, matching production interaction. No product behavior deviation or open question. No blocking user action; continue to Stage 3.
- 2026-08-03 — Stage 3 completed. Review added the scattered-disc/no-selected-tier-file case and replaced potentially overclaiming `used` wording with `selected` before the preserved Windows handoff result. Final focused verification passes 14/14. `dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false` succeeds with 0 warnings/errors. The complete non-UI suite passes 650/650. No Phase 2/Phase 3 desktop automation was run because this plan did not receive a new computer-free confirmation. Process audit found no `MusicLibrary.exe`; pre-existing Visual Studio/MSBuild compiler processes were left untouched. Code/UI review found no remaining material issue. No blocking user action; continue to Stage 4.
- 2026-08-03 — Stage 4 completed. Business rules, UI behavior, user guide, project guide, architecture, durable decisions, progress, and handoff now describe the implemented informational status behavior and preserve the disc-owned/no-persisted-mapping boundary. The plan is archived as completed pending mandatory owner acceptance. The 2.4.1 installer was not rebuilt or modified by explicit owner instruction; any accepted release will version-bump first.
- 2026-08-03 — Owner acceptance passed and the behavior was released in the official 2.4.2
  installer. Final release verification is recorded in `.agents/context/progress.md`; the installer
  was built but not launched.
