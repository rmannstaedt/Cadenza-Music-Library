# Store the default Music index display positions

Status is completed. Created and updated 2026-11-25 for Ruben's catalog. All four stages passed their implementation verification. Normal user acceptance is pending.

## Goal

Let SQL return unsearched Music/index rows in the default display order, with the title and opus ordering calculated when the catalog changes. The same stored positions can serve ALL and the limiting tiers because filtering a sequence preserves the order of its remaining rows. Preserve the current tier and filename-confidence rules, group headings, row identities, selection, searches, and interactive column sorting.

The November 25 startup change limits the initial scoped read to eligible tracks and competing-tier filename evidence. The grid then groups by numeric Disc ID and composer or performer and applies its natural title and opus sorting. The catalog's existing unique index on `Tracks(DiscId, TrackIndex)` supplies the catalog sequence. Display position is derived data for this one view. Rebuilding positions must preserve catalog fields, timestamps, and native backup contents.

Relevant guidance includes `docs/PROJECT_GUIDE.md`, UI-07 through UI-09 and UI-39 in `docs/ui-behaviour.md`, QR-01 and QR-02 in `docs/quality-requirements.md`, the current schema model in Infrastructure, and the November 25 scoped-startup verification. Follow up with code-review and documentation-refresh.

## SQL definition

Store one row per track. Use an integer position within the disc. The primary key supports a track lookup and cleanup. The clustered key supports reading the positions consecutively for a disc.

```sql
CREATE TABLE dbo.MusicIndexTrackPositions
(
    TrackId int NOT NULL,
    DiscId int NOT NULL,
    DisplayPosition int NOT NULL,
    TrackLastModified datetime2(7) NOT NULL,
    OrderVersion binary(32) NOT NULL,
    CONSTRAINT PK_MusicIndexTrackPositions PRIMARY KEY NONCLUSTERED (TrackId),
    CONSTRAINT FK_MusicIndexTrackPositions_Tracks
        FOREIGN KEY (TrackId) REFERENCES dbo.Tracks (Id) ON DELETE CASCADE,
    CONSTRAINT CK_MusicIndexTrackPositions_Positive
        CHECK (DisplayPosition > 0)
);

CREATE UNIQUE CLUSTERED INDEX UX_MusicIndexTrackPositions_Disc_Position
ON dbo.MusicIndexTrackPositions (DiscId, DisplayPosition);
```

Application owns the ordering policy. Use the current Music/index composer or performer grouping, natural title key, and natural opus key. Use catalog track number and then Track ID to settle equal keys within the same group. Keep each group contiguous and verify actual grouped output when different group names compare equal under the current culture. The order version identifies the grouping and sorting policy, the view's effective comparison culture, and its comparison version.

Keep `DiscIndex` as the outer sort. Join on `TrackId` and verify `DiscId`, `TrackLastModified`, and the requested `OrderVersion`. A left join preserves tracks with stale or missing rows and marks the result for the existing sort. For a complete set, the query requests `ORDER BY DiscIndex, DisplayPosition`. The optimizer can still add a sort across the disc and track joins. Preserve the scoped matcher and the relative order of the retained rows.

## Tier membership and other SQL indexes

A disc can have several known folders across enabled roots. `DiscFolderLocations` joined to `AudioStorageRoots` already represents that membership. It yields one disc and role pair per active tier when deduplicated. NEW also includes discs with no active location. When a disc spans tiers, track visibility can still depend on filename evidence. An extra Tier value on the disc would speed up the initial membership lookup and would require refresh when folder status, path binding, or root availability for a role changes. The measurements below support retaining membership in the location tables.

The two additional index candidates help the existing query. The folder index serves active disc membership. The file index serves the known-file join and includes the two values read for matching.

```sql
CREATE INDEX IX_DiscFolderLocations_Known_Root_Disc
ON dbo.DiscFolderLocations (AudioStorageRootId, DiscId)
WHERE Status = N'Known' AND DiscId IS NOT NULL;

CREATE INDEX IX_AudioFileLocations_Known_Folder
ON dbo.AudioFileLocations (DiscFolderLocationId)
INCLUDE (PhysicalTrackIndex, RelativeFilePath)
WHERE Status = N'Known';
```

Treat each candidate as an independent migration change after checking the actual EF query plan and the cost of maintaining it during scans. The folder filter alone has a small elapsed-time benefit. The covering file index duplicates paths in index storage. Compare it with the smaller filtered index on the same key, using a representative scan as well as startup. Consider persisted track-to-tier confidence separately if later measurements support it. Disc membership and filename confidence have different inputs and update paths.

Ruben approved implementation of the display-position plan. Keep the known-file index as a candidate unless verification on real-life data shows a gain of about 100 ms or more. The measured gain on the configured catalog was about 14 ms. The working tree includes the documented November 24 and 25 startup changes, which form the baseline for this plan.

## Stages

1. **Migration and lifecycle tests.** Add the derived table, indexes, and foreign key in Infrastructure. Use a disposable database to verify upgrade, downgrade, an existing catalog with an empty position table, uniqueness, and cascade deletion. Roll back by dropping the derived table. The migration needs no data backfill on the first-frame path.
2. **Position calculation and maintenance.** Reuse the natural keys and grouping policy in Application. Refresh affected discs after track creation, edits, moves, and deletes through the existing catalog write paths. Inventory incremental import, replacement, and restore separately. Replace a disc's ranks as a unit in a coherent transaction and use a background batch for the initial or culture-change rebuild. Validate the source versions before publishing ranks calculated outside the write transaction. Test an edit that changes sibling order, rollback or retry, and a native restore with its original catalog timestamps. The existing browser sort provides fallback while positions are stale or missing.
3. **Use the ordered result.** Extend the Music/index row source and complete-result cache to carry whether the positions cover the requested rows and match the requested sort version. On the default unsearched view, bind the complete preordered rows and build the existing groups. Apply the normal ViewModel sort for header clicks, searched views, stale positions, and culture changes. Verify grouping, stable track selection, superseded load cancellation, and viewport behavior. Reverting this wiring restores the current view path even with the derived table present.
4. **Check the location indexes and end-to-end cost.** Test the filtered folder and file indexes independently with the production query shape in a disposable SQL catalog. Time startup for ALL and PRIME. Compare scan maintenance cost for a location index if it clears its read-benefit threshold. Build the solution, run the non-desktop suite, review the DB and WPF changes, and refresh the documentation. Use the project desktop-test confirmation workflow for the FlaUI suites. Keep an additional location index only if the benefit justifies its read, write, and storage costs.

## Decisions and verification

The display position applies to the default Music/index order and sets a deterministic sequence for ties. The current view does not specify a final tie-breaker. The SQL proof found tied positions that differ between the all-catalog and scoped sorts. Compare the actual group and row sequence on ALL and PRIME before enabling the ordered path. If equal-key rows must retain their current tier-dependent order, preserve the existing sort for those cases.

Before accepting the change, verify the saving from process launch to the first complete WPF frame. The earlier isolated grouping comparison suggests around 30–40 ms of grid work is available to eliminate. The join to read positions adds a cost of its own, and the SQL proof alone cannot establish an end-to-end improvement. Verify save-to-reopen behavior, fallback to WPF sorting with missing or stale ranks, and startup after a locale change. Compare the native backup and catalog timestamps before and after a rank-only rebuild.

## Final User Test Instructions

Use `src/Cadenza/bin/Release/net11.0-windows/Cadenza.exe` with a disposable SQL catalog containing known PRIME locations. Open Music/index in ALL and PRIME. On the first launch after migration, check that the complete result is already available while Cadenza fills positions in the background. Close and reopen Cadenza in each tier. Include a disc split across tiers and tracks with natural title or opus numbers, blank composers, and identical sort keys. Edit and save a title or opus so that its row changes position, then reopen the view and verify the new order. Switch tiers, sort by a column header, and return to the view's default ordering. Confirm the expected groups and stable selection. Use the same catalog and window layout for any launch timing comparison. Restore the preferred connection, startup view, and tier after the check.

Post-completion user test: mandatory.

## Completion log

- 2026-11-25 · **Stage 1 complete.** Added the `MusicIndexTrackPosition` model and migration `20261125004216_AddMusicIndexTrackPositions`. The solution built with zero warnings or errors. All nine `CadenzaMigrationTests` passed on disposable SQL Server LocalDB databases. The new test exercises upgrade with existing rows, an empty position table, key uniqueness, track-delete cascade, downgrade with surviving position data, and a clean re-upgrade. Catalog identity and timestamp survived. No blocking user action. Continue to Stage 2.
- 2026-11-25 · **Stage 2 complete.** `MusicIndexDisplayOrder` reuses the view's natural keys and exact group labels. `MusicIndexTrackPositionStore` replaces the affected discs' positions in the same retryable transaction as editor inserts, updates, moves, deletes, replacement, and incremental import. The verified scan-genre writer also refreshes the source revisions. The store can fill missing and culture-mismatched positions in bounded transactions. Startup scheduling is part of Stage 3. The solution build and 77 focused LocalDB tests passed, including the new edit, rollback, culture rebuild, and native restore tests. The rebuild preserved the native backup payload. No blocking user action. Continue to Stage 3.
- 2026-11-25 · **Stage 3 complete.** The row source verifies position versions and current track revisions in a coherent read. `CadenzaQueryService`, `LibraryRowsLoader`, and `LibraryBrowserViewModel` carry the verified order through publication and caching. The grouped collection uses SQL order for the default index, and existing sorts handle stale positions, comparer-equivalent group names, and column header changes. The WPF host starts missing-position maintenance after the initial workspace load and an idle turn. The solution build and 102 focused tests passed. All four position tests then passed with the additional comparer-equivalent heading case. The scoped SQL test matched ranked PRIME to the corresponding ALL subsequence. No blocking user action. Continue to Stage 4.
- 2026-11-25 · **Stage 4 query checks complete.** The disposable copy contained 8,640 tracks and 36,252 file observations from the configured catalog. With each additional index tested independently, the warm PRIME SQL read medians were 109.1 ms with existing indexes, 96.5 ms with the folder index, and 95.6 ms with the known-file covering index. The 13.5 ms covering-index gain falls below Ruben's 100 ms acceptance threshold. The folder index also showed a small gain. Both remain candidates, so there is no scan-maintenance comparison for them.
- 2026-11-25 · **Stage 4 WPF correction.** The real grid used an en-US comparer on a da-DK process. The first run successfully fell back for mismatched positions. Both Cadenza hosts now pass the grid's default comparison culture to their database contexts, including editor/restore saves and worker genre updates. The corrected build used indexed order in both tiers and matched group and row values. The initial comparison saved grid work but added startup query work, so the ranked track read was changed to a direct parameterized projection within the same transaction. Final timings and Release verification follow.
- 2026-11-25 · **Stage 4 complete.** The final Release solution build had zero warnings and errors. All 907 non-desktop tests passed, including ranked SQL parity in every limiting tier and fallback for stale or comparer-ambiguous positions. Code review checked transaction boundaries, retries, scope predicates, and stale publication. UI review checked grouping, versioned row publication, and header sorts with the new WPF collection test and fresh-process measurements. The project guide, architecture notes, and UI rules describe the implemented behavior. No blocking user action. The remaining user test is post-completion acceptance.

- 2026-11-25 · Checked proposed keys and execution plans in connection-local temporary SQL tables built from the configured catalog. The probe read the production catalog and wrote only temporary data. It ran on an open SQL connection. The timings include result transfer and reader materialization.
- 2026-11-25 · Stored positions reproduced all 8,640 ALL rows in the exact order. Filtering that sequence to the 7,104 PRIME rows shifted 14 positions. All 14 had equal disc, subgroup, natural title, and natural opus keys. A missing temporary position still preserved every track in the left join. The ranked query used the position index and retained one SQL Sort operator across all discs. The final pass took 41.6 ms for the ranked read and 32.7 ms for the current read.
- 2026-11-25 · Tier membership matched for all three roles on 54 roots and 1,946 retained folders. PRIME contained 1,692 discs, and 22 discs had active membership in more than one tier.

| PRIME disc lookup | Median elapsed | Logical page reads |
| --- | ---: | ---: |
| Existing root and folder join | 0.915 ms | 45 |
| Filtered folder index | 0.556 ms | 10 |
| Stored role and disc pairs | 0.242 ms | 9 |

- 2026-11-25 · With the filtered folder index in place, each file-index variant returned the same 1,599 competing-tier candidate files.

| Competing-tier filename query | Median elapsed | Logical page reads |
| --- | ---: | ---: |
| Existing file indexes | 24.104 ms | 2,978 |
| Filtered file index on folder | 16.685 ms | 1,605 |
| Filtered covering file index on folder | 9.819 ms | 1,652 |

## Final WPF startup comparison

The baseline used the previous startup read and WPF sort on the same schema. The updated build used the indexed track query with current saved positions. Both Release builds ran in alternating order against the same disposable copy of the configured SQL catalog. Each condition used five fresh processes. Both builds used the workstation's saved layout and measured from process launch to the first populated WPF frame. Startup maintenance and scanning were disabled for the comparison. Every sample matched the baseline row contents, group sequence, and natural sort keys. The updated samples used the indexed order in both tiers.

| Music/index | Baseline median | Indexed median | Median saving | Rows |
| --- | ---: | ---: | ---: | ---: |
| ALL | 1704.1 ms | 1631.6 ms | 72.5 ms | 8,640 |
| PRIME | 2654.4 ms | 2543.9 ms | 110.5 ms | 7,104 |

| Music/index | Build | Launch samples in ms | Rows ready to frame median |
| --- | --- | --- | ---: |
| ALL | Baseline | 1733.0, 1703.3, 1704.1, 1703.1, 1707.9 | 520.0 ms |
| ALL | Indexed | 1681.5, 1631.6, 1673.5, 1630.6, 1628.6 | 432.4 ms |
| PRIME | Baseline | 2727.3, 2591.4, 2654.4, 2676.7, 2627.0 | 564.7 ms |
| PRIME | Indexed | 2743.2, 2484.1, 2491.3, 2624.8, 2543.9 | 456.9 ms |
