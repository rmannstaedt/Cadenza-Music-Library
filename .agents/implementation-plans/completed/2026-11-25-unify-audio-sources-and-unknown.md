# Manage source folders in one place and show Unknown in every tier

- **Status** Completed. Owner acceptance pending
- **Created** 2026-11-25
- **Last updated** 2026-11-26
- **Owner and context** Ruben requested removal of the Audio Storage Folders dialog and its inherited tier bulk editing. He proposed using Unknown for audio that Cadenza cannot match to a catalog disc in any tier.
- **Baseline** [Completed Manage Genres plan](../completed/2026-11-25-user-managed-genres.md) and its source changes in the current checkout.
- **Related guidance** [AGENTS.md](../../../AGENTS.md), [project guide](../../../docs/PROJECT_GUIDE.md), [business rules](../../../docs/business-rules.md), [UI behaviour](../../../docs/ui-behaviour.md), [quality requirements](../../../docs/quality-requirements.md), and [WPF mechanics](../../standards/ui-mechanics.md).

## Goal and scope

Make Manage Genres the settings surface for full-path audio sources, including sources assigned to a tier without a genre. Retire Audio Storage Folders and restart-time propagation of base folders. Use the normal Folder Tree scan and its published evidence to show unmatched audio in Unknown in PRIME, NEW, 2nd SORT, and the combined ALL scope.

The work covers source configuration and migration, physical scan observations, Folder Tree, and their backup compatibility. Use the existing catalog identity, genre validation, storage operation admission, and supported backups as compatibility contracts. Packaging follows the separate release workflow. Use disposable catalogs, profiles, and source folders in verification.

## Current behaviour and why it needs to change

- Startup reads workstation tier-base settings and uses the legacy provenance on some SQL bindings to reapply a path. The same setting displays the NEW intake base. Manage Genres already accepts full paths and tiers and writes explicit source bindings.
- Unknown is a separate session-local reader for the old NEW base's `-incoming-` directory. The regular scanner excludes that path and ignores FLACs outside a parsed candidate disc folder. SQL retains numbered folders that have no catalog match as stale observations. That status alone cannot distinguish a file seen in the latest successful scan from older inactive evidence.
- Cadenza stores known physical audio against the catalog disc. A known disc may have a different number of physical files and catalog tracks. Folder Tree uses one shared SQL snapshot for catalog locations, with startup scanning in a worker and explicit location refresh coordinated through a shared operation lease.

## Proposed behaviour for approval

| Topic | Proposed rule |
| --- | --- |
| Source configuration | Manage Genres lists genre sources and offers a section for folders without an assigned genre. Both use a full path and tier. Retain explicitly reviewed transfers, offline warnings, history, and most-specific ownership for nested sources. |
| Upgrade | Keep each verified SQL source's path, key, role, association, enabled state, and history. Adopt the currently effective `-incoming-` folder as a NEW source without a genre when the former intake was configured. `F:\CD-RIP\-incoming-` is the expected result for the configuration discussed. |
| Unknown | Include FLACs outside a recognized disc folder and numbered disc folders that have no matching catalog disc. Apply the existing verified disc identity rules to every source, including `-incoming-`. A disc matched there appears in FILES. |
| Folder Tree scope | Show the tier-wide Unknown list from every genre's Folder Tree, as the shared NEW intake works today. Show the source on each row. Music in ALL combines the enabled tiers without duplicating a file. Hide the tab when the scope has no unmatched observations to display. |
| Known discs | Files attached to a verified disc stay in FILES. The existing ERRORS workflow shows metadata and identity repairs. An intentionally Unassigned genre on a catalog track still belongs to a recognized catalog disc. |
| Recovery and refresh | Keep the last successful evidence when a scan fails or is cancelled. Show retained observations from an offline source with the existing unavailable state. Use the usual refresh to move an observation between Unknown and FILES when catalog or folder identity changes. |
| Backups | Keep native format 8 with the existing optional genre association on sources. Preserve source descriptors and safe local binding rules. Rebuild the unmatched observations from scans after restore. Keep reading versions 3–7. |

Tier-wide scope, normal matching inside `-incoming-`, and the source configuration location are the product defaults proposed for approval. A genre-specific Unknown filter is an alternative if each genre should show only its own sources. A permanent intake exception would keep already catalogued discs in Unknown even after they are matched. The proposed rule lets the same disc match behave consistently across all sources.

## Compatibility and safeguards

- Treat the committed SQL bindings as the source of current genre paths. Derive the outgoing intake path from the currently effective NEW setting using the verified bindings and independent-intake fallback already supported. Use the previously applied settings when preserving ownership during conversion. An exact path conflict or ambiguous old intake base needs a visible diagnosis and normal reviewed assignment. Keep the existing owner in use until that choice is made.
- Distinguish an upgraded setup from a new catalog containing historical migration seeds. Existing enabled bindings become explicit in place. Fresh catalogs use deliberately configured sources and retain the seeded genre definitions. Subsequent startup and restore use committed source bindings. Keep legacy profile keys readable for the one-time upgrade and prior-build recovery as needed.
- Store unmatched discovery by source and relative path, with an optional observed disc number. Preserve the existing identity, safe path, coverage, availability, cancellation, journal recovery, and retention contracts for recognized locations. A loose FLAC or a candidate disc folder can produce an Unknown row.
- Use a successful whole-root scan to confirm absence. Preserve unrelated unmatched rows during selected-disc scans and unsuccessful enumerations. Publish the Unknown-to-FILES transition with the same coherent snapshot so one physical file has one current destination. Preserve an ambiguous folder diagnostic and require a verified identity before linking its files to a disc.
- A source without a genre participates in tier-wide scans and Music. Require an explicitly assigned destination genre for physical evidence to initiate a catalog genre move. When a catalog disc is recognized there, keep its saved catalog genre and use that for any genre-specific display that needs it. Retain the configured physical source and tier for playback and opening its folder.
- Reuse exact path ownership and nested source exclusions to prevent duplicate scans. Preserve persisted Folder Tree pane keys, widths, and selection where a pane is available. Cover the fallback when the final Unknown row clears and a detached pane is open.

## Implementation stages

### Stage 0 — Confirm the rules and capture the upgrade baseline

**Type** Decision and verification. **Areas** Manage Genres, effective settings, SQL audio roots and genre associations, and Folder Tree snapshots.

- Confirm the proposed scope and path handling above before the plan runner changes source. Inspect the existing effective-intake selection and obsolete request states against a disposable v2.5.3 and Manage Genres catalog. Capture root IDs and keys, enabled and retired bindings, catalog identities, visible observations, and saved pane settings. Use copied audio in the fixture.
- Prove how to adopt an intake path when all NEW genre bindings are already explicit, when the intake was disabled, and when the exact path is already registered. Decide the smallest persistence model that can represent a successful observation with no disc candidate. Reuse normalized root and relative-path identity and keep the known-disc constraints intact.

**Exit** Agreed behaviour and reproducible baseline, including a pre-upgrade SQL copy and native backup. Review any conversion that would require changing an effective path or a supported backup contract. Continue automatically once the decisions are approved.

### Stage 1 — Convert source configuration safely

**Type** Implementation and migration. **Areas** `CadenzaInitializer`, `GenreStore`, `GenreSourceRows`, root persistence and Manage Genres.

- Implement a retry-safe adoption under existing catalog and filepath operation admission. Freeze inherited bindings at their committed paths. Register the effective old intake path as a normal tier-only source in the same durable conversion, preserving its full path and making repeat startup idempotent. Preserve original source provenance where recovery or the old optional-directory rule needs it. Handle fresh catalogs and interrupted conversions with explicit tests.
- Extend Manage Genres to review a full path plus tier for sources without a genre. Reuse path validation, verified handovers, retained inactive binding history, and offline reporting. Exercise the new source path through Add, Edit, review, confirm, cancel, and reopen. Verify conflicts and avoid an audio move when migrating or editing these settings.
- Exercise the adoption as a discrete migration before wiring it into interactive startup in Stage 3. Check it on disposable catalogs with active, retired, nested, disabled, conflicting, and offline sources. Assert SQL paths and identities before and after. Preserve a rollback copy paired with the earlier application. Update the source setup and installation guidance as the new route is wired.

**Exit** Source conversion, fresh catalog, retry and settings lifecycle checks pass. Stop for a changed active path, resurrected source, or ambiguous transfer. Continue automatically.

### Stage 2 — Capture unmatched audio in the normal scan

**Type** Implementation and verification. **Areas** `WindowsAudioFilesystemReader`, scan result contracts, SQL reconciliation, worker and snapshot reads.

- Capture loose FLACs as their own observed paths and retain existing parsed candidates for catalog matching. Reconcile currently seen unmatched paths in the same scan transaction as known locations. Reuse verified paths and observations for numbered candidates once their disc is recognized. Preserve availability and partial coverage semantics.
- Include every committed source in the normal startup and manual scan, including the adopted intake and tier-only paths. Replace the `-incoming-` name/path exclusion with the existing nested ownership policy. Ensure the worker and desktop share completion evidence and publish once after reconciliation.
- Test loose and unnamed FLACs, unmatched numbers, nested ownership, matching an existing disc, ambiguous identities, offlining and reconnecting, and cancellation or partial scans. Verify that unrelated known paths, playback resolution, repairs and pending transformations keep their existing catalog ownership.

**Exit** Scanner, worker, snapshot, and SQL tests pass. Stop for lost evidence, wrong disc attachment, or duplicate file ownership. A rollback restores the previous application and its paired pre-upgrade database copy. Continue automatically.

### Stage 3 — Switch Folder Tree and retire the old controls

**Type** UI implementation and cleanup. **Areas** `FolderTreeWorkspaceViewModel`, `FolderTreeProjector`, pane commands and state, WPF settings and host composition.

- Build the conditional Unknown tab from the published snapshot and selected tier. Group by source and folder. ALL combines enabled tiers. Preserve exact-file Play and Open folder and use normal refresh and startup progress. Source refresh remains reachable from FILES when Unknown is empty. Keep catalog-only editor and rename commands tied to verified catalog identity. Preserve the pane's keyboard, detach and reattach mechanics through scope changes and live updates.
- Remove the Audio Storage Folders menu command and dialog, ongoing inherited bulk synchronisation, and old `AudioIntakeSnapshot` reader and refresh path. Wire startup and the worker to committed sources. Keep compatibility reading limited to one-time migration and safe older backup handling. Retain valid genre-less source descriptors as inactive when restoring foreign paths.
- Verify source configuration, conditional tab, FILES and Unknown transitions, offline status, restart, cancelled drafts, and saved pane state. Test v7 and v8 replacement and incremental imports, a source without a genre, and a foreign path that requires local review. Refresh README, user guide, installation, rules, UI guidance and project context.

**Exit** Build, focused UI and backup tests pass. Stop for lost settings, stale async results, unreviewed activation of foreign paths, or an obstructed primary flow. Continue automatically.

### Stage 4 — Integration review and acceptance

**Type** Review, documentation and verification. **Areas** Full solution, disposable upgrade, Desktop UI and performance.

- Apply code-review, architecture-review, ui-review and documentation-refresh. Run the standard solution build and all non-desktop tests, verify EF migrations and compare the upgraded SQL state to the v2.5.3 and Manage Genres fixtures. Retain the pre-upgrade recovery point.
- After the owner confirms the desktop is free, run Phase 2 WPF automation, Phase 3 performance smoke tests, and matched Music/index startup in ALL and PRIME. Verify that startup reads last-known SQL data and schedules one background inventory scan. Verify responsiveness with an unmatched-heavy fixture.
- Record automated verification and owner acceptance separately. Stop for a failed upgrade or unresolved timing regression attributable to the change. Desktop confirmation is a gate for desktop tests. Final owner testing follows implementation completion.

## Final User Test Instructions

Use a disposable copy of the catalog and a disposable Windows profile. Run the [Cadenza 2.6.0 installer](../../../artifacts/installer/CadenzaSetup-2.6.0.exe) and open Cadenza from the Start Menu. Confirm Database Setup points to the disposable catalog. Populate test sources in PRIME, 2nd SORT, and NEW with copies of a known disc, a numbered folder with no catalog record, and loose FLACs. In the earlier version verify that NEW Unknown is supplied by the old intake. Save a pane selection and column width, and export a native backup before upgrading.

1. Start the new build against the copy. Inspect Settings and Manage Genres. Confirm all effective sources retain their full paths and tiers. Confirm the old `-incoming-` path appears as a NEW source without a genre. Restart once more and check that it appears exactly once.
2. After startup scanning, open Music → Folder Tree in each tier. Check that the known disc is in FILES and unmatched FLACs and unknown disc identities are in Unknown. In NEW verify the old intake entries. In ALL verify that each unmatched file appears once with its source. Check that the same tier-wide list is accessible from a genre's Folder Tree.
3. Add the catalog entry for one numbered test folder and refresh. Check that the file moves from Unknown to FILES. Open a second unmatched file through Play or Open folder and confirm the exact path. Confirm an existing metadata error remains visible in ERRORS with its repair action.
4. Disconnect one test source and refresh. Check the warning and retained evidence, then reconnect and refresh. Open the Unknown pane detached, change tier, and reconnect it. Check that the persisted selection and widths use the correct pane after restart and that clearing the final Unknown row selects a visible tab.
5. Export v8, restore it and the earlier backup in disposable catalogs, and review the resulting source paths. Inspect FILES and Unknown after scanning locally. Confirm a foreign source still needs local approval. Check the selected Music/index tier on restart.

Record results in the plan. Keep the reference database and backup, restore the normal profile when finished, and clean up only the disposable catalogs and copied fixtures.

Post-completion user test: mandatory.

## Completion log

- 2026-11-25. Drafted the follow-up proposal after examining the previous Manage Genres plan, startup binding readback, old intake reader, scanner, SQL reconciliation, and Folder Tree projection. Pending product review before implementation.
- 2026-11-25. Stage 0 completed. Ruben approved the proposed source and Unknown rules and requested plan-runner execution. Adopt the current committed root identities, resolve legacy NEW using a unique committed staging base or the existing independent intake setting, and keep conflicting owners until a reviewed assignment. Record whether the catalog existed before the schema upgrade so fresh roots can be distinguished from real legacy sources across a retry. Capture current unmatched evidence by source and relative path, with an optional observed disc number. Keep format 8 and rebuild that evidence after restore. The baseline Debug build passed without warnings or errors and all 68 focused tests passed. Captured retained SQL and native v7/v8 rollback copies, root and catalog snapshots, copied fixture audio, and a saved pane selection under `artifacts/validation/unified-audio-sources`. Preserve the preceding Manage Genres changes in this checkout. No blocking user action. Continue with Stage 1 source adoption and source editing.
- 2026-11-25. Stage 1 completed. Existing committed source IDs, tiers, paths, and enabled states survive a disposable v2.5.3 upgrade. Five adoption cases cover held settings, retries, genuine fresh catalog, and a reviewed conflict resolution. Manage Genres exercises a genre-less draft, cancel, review, apply, and reopen. Build passed with zero warnings and errors, 41 focused tests passed, and EF has no pending model changes. No blocking user action.
- 2026-11-25. Stage 2 completed. Normal scans use committed nested ownership, keep loose FLACs and unmatched numbered files or empty folders in a rebuildable SQL inventory, and update it with known observations in one transaction. Disposable tests cover no attachment under ambiguous folders, scan failure retention, partial scope, and a verified Unknown-to-known transition for an Unassigned catalog track. Build passed with zero warnings and errors, 92 focused scanner, SQL, snapshot, worker, and journal tests passed, and EF has no pending model changes. No blocking user action.
- 2026-11-26. Stage 3 completed. Interactive startup uses only committed sources. The former storage dialog, bulk startup editing, and second intake reader are retired. The conditional tier-wide Unknown tab uses the same snapshot, refresh, and startup scan as FILES. Reviewed foreign sources with or without a genre remain inactive through native replacement, incremental import, and re-export. Updated the user, setup, architecture, and behavior guides. Build passed with zero warnings and errors. All 231 focused startup, Folder Tree, Manage Genres, backup, and worker tests passed, including the real fresh interactive migration through the application initializer. No blocking user action.
- 2026-11-26. Stage 4 passed code, architecture, UI source, and documentation review and all desktop-independent verification. Debug and Release builds were clean. All 934 non-desktop tests passed, EF reports no pending changes, and the whitespace check is clean. SQL rollback verification restored disposable v2.5.3 and Manage Genres copies. Each preserved 54 original root IDs, tiers, paths, and enablement flags. The interactive initializer added exactly one NEW source, retained the saved pane selection, and was idempotent on retry. The private worker scanned 37 enabled sources once in each copy and published the pre-existing loose FLAC to Unknown. Both v7 and v8 native replacements passed and a normal rescan rebuilt Unknown. Both rollback backups retain their original hashes. See `artifacts/validation/unified-audio-sources/upgrade-verification.json`. The matched Release probe builds. WPF automation, performance smoke, and matched ALL/PRIME measurements require the owner's current desktop confirmation. Stage 4 is open. User action required.
- 2026-11-26. Stage 4 completed after Ruben confirmed desktop availability. All 55 Phase 2 WPF tests and all 7 Phase 3 Release performance smoke tests passed. The Unknown tab reopened in 271.19 ms with 8,209 entries. The earlier 934 non-desktop tests, EF verification, and disposable upgrade and restore checks remain current for the same source. The matched startup comparison used five alternating launches per build and tier on the same disposable SQL catalog. Both builds displayed the same row counts. The current medians were 26.77 ms faster in ALL and 33.34 ms faster in PRIME on this fixture. The disposable timing catalog and profile were removed and all test processes exited. No blocking user action. Mandatory post-completion user acceptance is pending.

- 2026-11-26. Built and verified the Cadenza 2.6.0 Windows x64 installer for owner acceptance. The Release build and all 934 non-desktop tests passed. Verified the setup and published app versions, x64 payload, and standalone worker exit. Owner installation and feature acceptance are pending.

### Stage 4 Music/index startup measurements

Timings run from process launch until the first populated WPF frame. All times in the table are medians in milliseconds from five launches per build and tier. The SQL fixture contained 8,640 tracks, and both builds used the indexed Music/index path.

| Tier | Build | Rows | SQL read | In-memory processing | WPF display | Total |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| ALL | Manage Genres | 8,640 | 72.88 | 5.64 | 195.50 | 2140.20 |
| ALL | Unified sources | 8,640 | 69.72 | 5.81 | 193.44 | 2113.43 |
| PRIME | Manage Genres | 5,280 | 174.24 | 127.38 | 148.74 | 2318.56 |
| PRIME | Unified sources | 5,280 | 170.77 | 124.20 | 147.94 | 2285.22 |

[Raw matched startup timings](../../../artifacts/validation/unified-audio-sources/stage4-matched-startup.json) · [WPF test results](../../../artifacts/validation/unified-audio-sources/stage4-wpf.trx) · [Release performance smoke results](../../../artifacts/validation/unified-audio-sources/stage4-performance.trx) · [SQL upgrade and restore verification](../../../artifacts/validation/unified-audio-sources/upgrade-verification.json)
