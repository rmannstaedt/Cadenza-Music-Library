# Optional Audio Storage Tiers

Status: Completed

Created: 2026-08-04  
Last updated: 2026-08-04

Owner/context: MusicLibrary owner production testing after the 2.4.2 release.

Related guidance:

- `AGENTS.md`
- `.agents/standards/architecture-principles.md`
- `.agents/standards/coding-standards.md`
- `.agents/standards/ui-mechanics.md`
- `docs/business-rules.md`
- `docs/ui-behaviour.md`
- `.agents/skills/implementation-plan/SKILL.md`
- `.agents/skills/plan-runner/SKILL.md`

## Goal

Let workstation settings enable or disable the physical `PRIME`, `NEW`, and `2nd SORT` tiers by
providing or leaving blank their base paths. Use tier names consistently in the settings window.
Hide disabled tier selectors and exclude their roots from scanning, the shared UI snapshot, Folder
Tree, matching, playback, and other physical-file actions. Keep `ALL` as the complete catalog.
Remove the manual `Check for updates` settings entry and its now-unreachable implementation.

## Non-goals

- Do not delete SQL root rows, retained observations, catalog data, or physical files.
- Do not change filename matching, tier confidence rules, or catalog persistence.
- Do not change native backup format or migrations.
- Do not bump the version or rebuild the installer during acceptance work.

## Confirmed behavior and assumptions

- Settings rows are labelled `PRIME`, `2nd SORT`, and `NEW`.
- A nonblank path enables that tier; a blank path disables it after restart.
- Only nonblank paths must be absolute and mutually distinct.
- Disabled roots retain their SQL paths and observations and can be re-enabled by restoring a path.
- Disabled roles do not appear within `ALL` physical inventory or actions; `ALL` catalog rows remain
  complete.
- `ALL` is always visible. Each enabled limiting tier is visible; disabled tier buttons are absent.
- A remembered disabled tier safely resolves to `ALL` on restart.
- Saving still creates and scans nothing and requires restart.
- The manual update-check action has no automatic counterpart; removing it includes its unused
  command, action service, composition, quick-reference text, and installation documentation.

## Ownership and design

- Application `AudioStorageOptions` and `AudioGenreStorageCatalog` own optional-path validation and
  configured-root selection.
- Infrastructure `AudioStorageRootSynchronizer` maps configured roots onto the existing durable
  `IsEnabled` field without deleting state. `AudioFileLocationRepository` publishes only enabled
  roots and observations into the shared UI snapshot.
- Presentation receives the enabled data-scope set at composition, normalizes persisted selection,
  exposes selector visibility, and rejects disabled-scope commands.
- WPF owns row labels, tooltips, disabled-field presentation, and dynamic selector layout only.

## Risks and mitigations

- **Accidental evidence loss:** disable rows in place; never delete locations or physical content.
- **Unavailable disabled data leaking into `ALL`:** filter roots and observations together while
  loading the UI snapshot.
- **Invalid remembered scope:** normalize to `ALL` before browser/workspace construction.
- **First-run defaults becoming disabled:** distinguish missing configuration keys from explicit
  blank values when binding defaults.
- **Selector gaps/layout:** collapse disabled buttons and size the selector to visible items.
- **Worker disagreement:** main and startup-worker hosts use the same bound options and synchronized
  enabled roots.

## Stage 1 — Optional configuration and durable root enablement

Type: implementation/test

Status: Completed

Steps:

1. Bind default paths only when a configuration key is absent; preserve explicitly saved blanks.
2. Make configured-root creation omit blank roles and validate only active paths.
3. Synchronize `IsEnabled` for every stable root key while preserving IDs, paths, scan timestamps,
   and observations.
4. Publish only enabled roots and their observations to the shared UI snapshot.
5. Add focused configuration, synchronizer, and repository tests, including all paths blank and
   re-enable behavior.

Rollback point: restore mandatory paths and prior synchronizer/snapshot behavior; no data migration.

Automatic continuation: yes.

## Stage 2 — Settings and selector UI

Type: implementation/test

Status: Completed

Steps:

1. Relabel settings rows and add accessible tooltips explaining blank-path behavior.
2. Permit blank values and save them unchanged.
3. Pass enabled scopes into `MainWindowViewModel`, normalize a disabled remembered scope to `ALL`,
   expose scope visibility, and prevent disabled-scope selection.
4. Collapse disabled selector buttons and keep a compact contiguous layout.
5. Add focused view-model/XAML/settings tests.

Rollback point: restore four fixed selectors and mandatory settings paths.

Automatic continuation: yes.

## Stage 3 — Remove manual update checking

Type: implementation/documentation/test

Status: Completed

Steps:

1. Remove the Settings menu item and quick-reference claim.
2. Remove its unused Presentation contract/command and WPF action/composition.
3. Remove end-user documentation for the command and verify no references remain.

Rollback point: restore the isolated command, action, composition, and menu item.

Automatic continuation: yes.

## Stage 4 — Verification, review, and durable documentation

Type: verification/review/documentation

Status: Completed

Steps:

1. Run focused tests, `git diff --check`, the required solution build, and complete non-UI suite.
2. Review dependency direction, settings truthfulness, disabled-root data safety, and WPF state.
3. Refresh README, user guide, business/UI rules, decisions, progress, and handoff as warranted.
4. Move this plan to `completed` with results.

UI automation is not run without the owner's explicit desktop-free confirmation; focused
non-automation XAML/view-model tests cover the mechanics in this run.

Automatic continuation: yes when verification remains green.

## Decision points / open questions

None. The owner explicitly chose blank path as the enable/disable control and requested tier labels
plus removal of the update-check settings entry.

## Final User Test Instructions

Prerequisite: run the newly built application (not the existing 2.4.2 installer) with the current
database and close any other Music Library instance before restarting.

1. Open `Settings > Audio storage folders...`; confirm labels are `PRIME`, `2nd SORT`, and `NEW`,
   and the tooltip explains that blank disables a tier in the UI.
2. Clear `2nd SORT`, save, and restart. Confirm its selector is absent, startup scanning excludes
   its roots, and `ALL` Folder Tree/playback does not use retained `LESS GOOD` evidence.
3. Confirm `ALL`, `PRIME`, and `NEW` retain their expected catalog and physical behavior.
4. Re-enter the former `2nd SORT` path, save, and restart. Confirm the selector and retained files
   return without reimporting catalog data.
5. Repeat with another tier if desired; if all three paths are blank, confirm only `ALL` remains and
   catalog browsing still works while physical-file actions have no target.
6. Confirm Settings no longer contains `Check for updates`.
7. Restore the preferred paths when finished.

Expected safety result: disabling a tier never deletes files, catalog rows, SQL roots, or retained
observations; re-enabling the same root makes its retained state available again and startup scan
reconciles current disk contents.

Post-completion user test: mandatory.

## Completion log

- 2026-08-04: Plan created from owner decisions.
- 2026-08-04: Stages 1-3 implemented. Focused configuration, persistence, presentation, and XAML
  verification initially passed 154/154; an additional all-paths-disabled persistence assertion was
  then added before final verification.
- 2026-08-04: Final focused verification passes 154/154, the required solution build succeeds with
  0 warnings/errors, the complete non-UI suite passes 681/681, and `git diff --check` is clean.
  Architecture/code/UI review found no unresolved issue. UI automation was not run without a
  separately confirmed desktop-free window. Version and installer remain 2.4.2 as requested.
