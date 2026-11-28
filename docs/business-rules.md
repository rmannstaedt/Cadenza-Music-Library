# Cadenza Business Rules

This document describes stable application rules that should remain true even if the internal implementation changes.

## BR-01 — SQL Server is the live source of truth

- BR-01.1 The live music library is stored in SQL Server.
- BR-01.2 CSV files are not the live source of truth. They may be used for import, migration, seed data, or recovery, but normal application behaviour uses the SQL database.

## BR-02 — Disc identity and disc number are different concepts

- BR-02.1 Each disc has an internal database identity and a user-visible disc number.
- BR-02.2 The internal database identity is used for persistence and relationships and is never shown to the user. It is immutable and does not change when the disc is edited or saved.
- BR-02.3 There is a direct 1-to-1 relationship between the internal disc identity and the user-visible disc number.
- BR-02.4 The disc number is a user-friendly identifier that may be edited, while the internal identity is a stable reference used for data integrity.
- BR-02.5 Tracks belong to a disc through the internal disc identity, not through the visible disc number.
- BR-02.6 Every disc and catalog track has an immutable portable identity. Native formats 7 and newer preserve it across exports and restores while generating the receiving database's internal keys normally.

## BR-03 — User-visible disc numbers must be positive and unique numerics

- BR-03.1 A disc number is a positive integer.
- BR-03.2 Two saved discs may not use the same disc number.
- BR-03.3 During normal application use, a newly saved disc receives the next number from a persisted high-water mark.
- BR-03.4 Normal deletes do not make deleted disc numbers available for reuse.
- BR-03.5 Complete replacement import recreates the catalog from a native JSON backup or supported CSV file and resets catalog numbering from the imported data.

## BR-04 — A disc must have a title

- BR-04.1 The disc title is a required field for saving a disc record. It cannot be empty.

## BR-05 — A disc must contain at least one track

- BR-05.1 A disc cannot be saved without at least one track associated with it.

## BR-06 — A track must belong to a disc

- BR-06.1 A track cannot be saved without being associated with a disc.

## BR-07 — A track must have a title and genre to be saved

- BR-07.1 A track cannot be saved without a track title, which cannot be blank.
- BR-07.2 A track must have a valid genre before it can be saved.
- BR-07.3 The active catalog definitions supply the user-selectable genres. A new or upgraded catalog starts with `Baroque`, `Christmas`, `Classical`, `Classical Compilations`, `Ethnic`, `Folk`, `Gregorian`, `Heavy Metal`, `Jazz & Neo`, `Modern`, `Modern Compilations`, `Musical & Plays`, `Neoclassical`, `New Age`, `Russian`, `Singer-Songwriter`, `Sounds & Other`, and `Techno`. Music is the combined catalog view.
- BR-07.4 The editor genre list and library navigation genre selectors must use matching user-facing genre names.
- BR-07.5 Each genre has a stable key, display name, Composition or Disc type, and a credit rule. The default requires a composer or performer, including for Sounds & Other. A genre can expressly allow both fields to be blank.
- BR-07.6 Deleting a genre retires its definition and active sources and reassigns only its tracks to the confirmed destination. Unassigned tracks remain in Music/index and Music Folder Tree ERRORS until assigned to an active genre.
- BR-07.7 Tier names apply across the catalog and keep their stable storage roles. ALL lists every active genre once. A limiting tier lists each genre with an enabled source in that tier, including configured offline sources. The order keeps Music first and preserves saved spacer identities.
- BR-07.8 The configuration CSV supplies the complete list of active source folders, identified by tier, optional existing genre, and full path. An omitted path becomes a reviewed deactivation. The Genres list in Manage Genres controls menu order and spacers. Applying the review commits folder changes in one transaction.
- BR-07.9 Reset uses the original genre definitions, order, tier labels, and paths under `F:\MUSIC`, `F:\MUSIC - LESS GOOD`, and `F:\CD-RIP`. The NEW intake is a source without a genre. Reset reviews all changes and requires a track destination for each retiring genre with tracks.

## BR-08 — Compound editor saves persist as one operation

- BR-08.1 When multiple selected tracks are edited together, the selected track updates, related disc metadata updates, and any newly-created destination disc are persisted as a single operation.
- BR-08.2 If any part of a selection edit save fails, no partial selection edit changes should remain saved.
- BR-08.3 When a new track is saved together with edited disc metadata, the disc update and track insert are persisted as a single operation.
- BR-08.4 If either part of that disc-and-new-track save fails, neither part remains saved.
- BR-08.5 When `Edit disc ID` moves existing tracks, the destination move, simultaneous track or disc-field edits, and deletion of any source disc left without tracks are persisted as one selection batch.
- BR-08.6 A pending new entry uses its own portable identity. When a save acknowledgement is lost, Cadenza checks for the original committed entry before retrying. A new disc's number is allocated in the insert transaction. An unconfirmed save keeps its submitted values and does not trigger saved-row navigation.

## BR-09 — Deletes are explicit and confirmed

- BR-09.1 Track deletes require explicit user confirmation.
- BR-09.2 Disc deletes require explicit user confirmation and delete all tracks on the disc.
- BR-09.3 If deleting selected tracks would leave a disc with no tracks, the confirmation must explicitly warn that the disc will also be deleted.
- BR-09.4 A normal application delete is permanent inside Cadenza; deleted discs and tracks are not recoverable through the application UI.

## BR-10 — Disc-level catalog metadata stays on the disc

- BR-10.1 `Filed under` describes the catalog placement of a disc and is stored at disc level.
- BR-10.2 Media type is disc-level catalog metadata.
- BR-10.3 Audio-format metadata applies when the disc media type is `File` or `BluRay`. Format may remain unknown; in that state, sample rate, bit depth, codec, and bit rate are cleared. Lossless media may retain format, sample rate, and bit depth; lossy media may retain format, sample rate, codec, and bit rate. `CD` clears all five audio-format values.
- BR-10.4 Selection edits may update disc-level metadata, but those updates are part of the same atomic save described in BR-08.

## BR-11 — Native backup is the preferred complete library interchange format

- BR-11.1 Native format 8 adds genre definitions, source associations, and Unassigned track assignments to the catalog, portable identities, and filepath index. Its optional presentation settings carry catalog-wide tier names and navigation order. Older or unusable presentation settings preserve the receiving catalog's choices, fitted to the restored genres. Supported versions 3–7 can still be restored. Native backups exclude local UI and SQL sign-in settings.
- BR-11.2 Native backups preserve `DiscIndex`, per-disc `TrackIndex`, disc and track timestamps, disc-level metadata, catalog numbering state, configured audio roots, and supported SQL filepath observations.
- BR-11.3 Complete replacement import may use a native JSON backup or supported legacy CSV file and replaces the SQL catalog as one deliberate operation.
- BR-11.4 Incremental import is native JSON only. Formats 7 and newer match by portable identity. A changed Disc ID, a track reassigned to another disc, or an occupied number belonging to a different identity requires manual handling. Earlier formats may add unambiguous new data, while matches to existing records require explicit confirmation and a fresh review.
- BR-11.5 Backup export completes a staged file before replacing the chosen destination, so a failed final write does not truncate an existing backup.
- BR-11.6 Incremental import requires approval of the exact preview. Changes to the backup or relevant SQL baseline invalidate approval before writes. Changes and an operation receipt commit together. Confirmed retries return the receipt and its original counts.
- BR-11.7 Complete replacement prepares the exact payload before approval or writes. An unreadable native backup, unsafe catalog identities, or a CSV with no records causes no replacement. The apply checks the file and relevant SQL root bindings before writing.
- BR-11.8 Native restore preserves identifiable records with recoverable catalog issues, including invalid or incomplete genre metadata. Original values that cannot fit the catalog and isolated filepath observations are retained as repair evidence in the same transaction. Re-export carries them in the native payload. Unsafe paths stay inert.
- BR-11.9 Format 8 replacement restores genre definitions and keeps reviewed local bindings in control. Importing foreign genre sources records inactive history. Incremental import can add definitions and previews conflicts with existing definitions before applying.

## BR-12 — Modification timestamps are persistence metadata

- BR-12.1 Discs and tracks have `LastModified` values stamped by persistence during normal saves.
- BR-12.2 Native backup restore and incremental import may preserve supplied `LastModified` values.
- BR-12.3 Incremental import applies only native backup rows that are new or newer than the matching SQL row.
- BR-12.4 Incremental import skips rows without `LastModified` before validation.

## BR-13 — Legacy import spellings are normalized

- BR-13.1 The default display name for the `Classical` genre key is `Classical`.
- BR-13.2 Import, editor input, and EF materialization accept legacy `Classic` values and normalize them to `Classical`.

## BR-14 — Physical audio files belong to discs, not catalog tracks

- BR-14.1 A recognized audio folder is associated with a catalog disc only through its unique user-visible `DiscIndex`.
- BR-14.2 Every FLAC file beneath the nearest recognized disc folder, including files in subfolders, belongs to that disc-folder occurrence.
- BR-14.3 The scanner records a recognized filename track number on the physical file observation. It is used for display, ordering, and the complete disc relocation rule in BR-14.15. Catalog `TrackIndex` represents catalog order independently. Ordinary catalog playback strips the verified physical prefix and may transiently compare the filename with the selected catalog composer, title, and opus to choose a starting candidate under BR-17.4.
- BR-14.4 Several physical files may represent one catalog work, and one catalog disc may have several retained folder occurrences. Neither condition is a catalog-track conflict.
- BR-14.5 Filepath observations are last-known SQL data. A once-per-process startup scan or an explicit refresh may enumerate the filesystem; opening Folder Tree, switching its panes, or opening an editor does not itself verify paths.
- BR-14.6 Backup replacement and incremental import update SQL data only. They never enumerate, verify, move, rename, create, overwrite, or delete audio folders or files.
- BR-14.7 Incremental import applies reviewed filepath inventory in the same transaction as its participating catalog changes. A conflict or unresolved identity affecting that inventory withholds the inventory changes for the disc.
- BR-14.8 If a legacy genre directory is absent while its parent storage directory is reachable, an explicit refresh treats that category as an empty successful scan. An explicitly configured source is unavailable when its full path cannot be reached or enumerated. Scanning leaves directory creation to the user.
- BR-14.9 SQL stores each enabled full source path and its tier. A physical path change keeps the prior binding and its observation history. Native backup observations require a compatible local binding.
- BR-14.10 Only `Known` disc-folder observations are active filepath inventory. `Unverified` is imported-but-not-locally-confirmed evidence; `Unverified`, `Stale`, and `Missing` folder/file observations are unresolved retained evidence and do not count as active inventory.
- BR-14.11 A user may explicitly forget selected `Stale` or `Missing` SQL observations after confirmation. Forgetting a folder observation also removes its child file observations; forgetting a stale/missing child beneath an active folder removes only that file observation.
- BR-14.12 Forgetting observations is one transactional database-only operation that revalidates every selected target. If any target is missing, changed, or no longer stale/missing, the complete batch fails without partial deletion.
- BR-14.13 Forgetting observations never deletes catalog discs/tracks and never reads, changes, or deletes physical folders/files. A later startup scan or explicit refresh may rediscover a forgotten location that still exists.
- BR-14.14 After the main window is shown, normal interactive startup scans every configured genre root once in an isolated low-priority background worker through the same read-only scan and SQL-reconciliation policy as manual refresh. It is not a watcher or continuous scan, does not delay application opening, and does not remove the manual refresh actions. Manual filepath refresh remains unavailable until the startup scan is terminal so scan batches cannot overlap.
- BR-14.15 After a successful scan confirms an old folder group is missing, reconciliation compares its complete retained inventory with the known group for the same catalog disc and observed Disc ID. The groups may contain intact or split folders. Across enabled and available roots, a one-to-one match of all physical track numbers retires the old observations. Exact basename retirement also requires a verified known file with the same catalog identity, observed Disc ID, segment, and physical track number, under an enabled and available root. An unavailable or failed scan supplies no missing evidence. This cleanup affects SQL observations only.
- BR-14.16 Moving an intact disc folder preserves its Disc ID and contents, and its new parent determines the physical Folder Tree location. Splitting a disc folder uses distinct suffixes under the same Disc ID. Copying a folder to represent another disc requires assigning that copy a new catalog Disc ID before scanning.
- BR-14.17 When a successful scan finds a disc folder again, it can retire its confirmed missing file observations as a group after a reorganization. Every previously observed missing file must have exactly one compatible current FLAC within that folder, and the matching current paths must be distinct. Match exact work and movement text after recognizing the track-number prefix and normalizing filename case, spacing, minor-key abbreviations such as `Gm`, and the instrumentation abbreviation `Vn & Orch`. Require explicit performer credits that agree. One credit can append names with ` & ` after the complete matching credit. The physical track numbers and subfolders can change. An incomplete or ambiguous group stays eligible for the individual exact filename rule in BR-14.15.
- BR-14.18 A successful scan of every enabled root can verify a genre move when a recognized Disc ID resolves to a single genre with FLACs in every found folder and the complete split disc accounted for. Before changing the genre, Cadenza validates the destination's requirements against the current catalog tracks. A verified move with deficient metadata keeps the saved genre and records its destination and repair issue. A later verified scan can apply the move after repair. Conflicting IDs, incomplete coverage, missing split parts, and mixed saved genres preserve the saved genre.
- BR-14.19 A scoped refresh can complete genre verification for an affected Disc ID when a tracked folder part is absent or the scan finds the disc in a different genre. It checks that Disc ID in the remaining enabled roots within the same batch. A retained missing folder part can trigger another check on retry. Selected scans use the nearest recognized disc folder to assign physical files, including when a different recognized disc is nested inside a selected folder.
- BR-14.20 Enabled bindings have unique normalized paths. A disabled binding retains its key and last-known observations and can share its former path with an enabled tier. Rebinding applies in one SQL transaction. Startup uses verified committed bindings for storage scopes, scans, and filepath actions.
- BR-14.21 Each genre may have multiple full-path source bindings per tier. Sources without a genre also have an explicit path and tier. A path or tier handover gets a new binding and retains the previous observations. The most specific enabled source owns each nested path. A genre-less source keeps a recognized disc's saved catalog genre. Existing SQL bindings carry forward, and startup adopts the effective former intake as a NEW source when ownership is clear.

## BR-15 — Audio folder name conversion is planned before any mutation

- BR-15.1 A Folder Tree naming-conversion selection is aggregated into unique disc folders. Selecting several physical-file rows beneath one folder produces one plan entry.
- BR-15.2 Conversion changes only the anchored Disc ID token between leading `dddd[a] <title>` and trailing `<title> #dddd[a]`. Parenthetical numbers are title text and are never a supported Disc ID form.
- BR-15.3 Planning reads the selected folders and rejects ambiguous identity, ineligible SQL state, changed FLAC inventory, target collision, reparse points, nested selected folders, root-boundary escape, invalid Windows components, and paths beyond the Windows extended-length limit.
- BR-15.4 A preview identifies ready and blocked entries, explains why each blocked entry cannot proceed, and shows source and target paths, inventory fingerprint, path-length effects, and every affected physical file grouped by source folder. Preview creation never renames, moves, creates, overwrites, or deletes a folder or file.
- BR-15.5 Preview creation is read-only. Choosing `Perform rename` from the reviewed preview is the explicit execution action governed by BR-16.

## BR-16 — Audio folder name conversion is journaled, verified, and fail-fast

- BR-16.1 `Perform rename` submits every ready preview entry directly to the executor. Blocked entries can never enter the execution set, and no additional confirmation dialog is shown.
- BR-16.2 Before the first rename, the complete ready set is replanned from the current SQL snapshot and filesystem state. Any changed identity, inventory, collision, path, or eligibility blocks the batch before mutation.
- BR-16.3 Renames execute one at a time in deterministic order, never overwrite or merge a target, and stop immediately after the first failure. Later entries remain durably recorded as not started.
- BR-16.4 SQL records a unique operation and per-entry journal before mutation. A disc-folder location and its physical-file status are reconciled to the target only after the target inventory is verified.
- BR-16.5 Recovery may finalize a started entry only when the original root binding and catalog disc match, the exact source is absent, the exact target is present, and its inventory fingerprint matches. A verified unchanged source with an absent target can establish that no move happened. Unavailable or contradictory evidence leaves recovery pending. Recovery only reads physical evidence and reconciles SQL.
- BR-16.6 A reverse preview may be generated only from a fully verified completed journal. It restores the ordinary leading `dddd[a] <title>` form and must pass the same preview review, explicit execution, revalidation, journaling, and post-verification gates.
- BR-16.7 Startup/manual scans, rename, recovery, observation cleanup, root remaps, and catalog writes that can change location identity share one operation gate. An unresolved journal blocks conflicting writes until recovery can verify an outcome.

## BR-17 — External path and audio actions are explicit and physical-target scoped

- BR-17.1 Opening a file manager or music player requires an explicit user command; opening a view/editor or changing selection never starts an external process.
- BR-17.2 File-manager reveal validates one retained disc folder or physical file, then asks Windows to open the disc folder or physical file's containing folder. It does not require or promise exact file highlighting.
- BR-17.3 Folder Tree playback accepts exactly one retained physical FLAC and delegates that exact path to the Windows default `.flac` application. Cadenza stores no player executable and does not claim ownership of player lifetime or playback state.
- BR-17.4 A catalog selection identifies a disc, never an individual catalog-work/FLAC mapping. Under `PRIME`, `NEW`, and `2nd SORT`, `Play disc` and `List files` use only active occurrences in the selected `MUSIC`, `INCOMING`, or `LESS GOOD` role without cross-role fallback. Under `ALL`, they compare candidates across every retained role; `MUSIC`, then `LESS GOOD`, then `INCOMING` priority breaks equal scores and determines the first-file fallback only. `Open folder` remains occurrence-oriented and uses the first preferred eligible folder. Within the playable scope, `Play disc` and `List files` use the earliest strongest credible filename match for the selected catalog composer, title, and opus. Structured numeric components ignore insignificant leading zeroes, so `No. 07` equals `no. 7`. Explicit work identifiers also recognize case-insensitive letter-first forms such as `no. C1` and `no. f1`. A bare filename number immediately after the catalog's numbered work type, such as `Sonata 20` for catalog `Sonata no. 20`, is structured work-number evidence; unrelated and movement numbers are not. A close catalog work-title suffix inside a longer filename compound, such as `sonata`/`Klaviersonate`, contributes credibility only when at least two of work number, opus, and key also match. Catalog-number identity may start after whitespace following its scheme (`D 959`, `Hob. XV`), but whitespace after a numeric or Roman value ends that identity. An attached letter or a directly attached punctuation separator such as `.`, `,`, `_`, `-`, `/`, or `:` may extend it. Case-insensitive `no`/`nr`/`number` labels, singular or plural and with an optional period, may explicitly introduce a subnumber. For the default opus scheme, the `op`/`opus` word may be omitted when such a label makes the relationship explicit, as in `6 nr. 7`; unlabeled `6 7` remains unrelated. A labeled range such as `Op. 6 Nos. 7-9` or `6 nos 7-9` contains catalog works 6.7 through 6.9 but conflicts with 6.10. Thus `op. 10.1`, `op.20,6`, `12_2`, and `D 959a` are structured identities, while `op.15 - 1. Allegro`, `D 959 I. Allegro`, and `Hob. XV - I.` end before their movement markers. Explicitly conflicting work numbers, opus values, or confidently extracted musical keys disqualify a candidate; German `B-Dur`/`B-Moll` normalize to English B-flat and German `H` normalizes to English B-natural before comparison. Missing structured evidence does not itself conflict. If no candidate is credible, they use the first eligible FLAC in deterministic role/folder/file order. The choice is transient, does not store or claim a catalog-work/file mapping, and does not claim that the player queues the remaining disc files. In a limiting tier, a still-visible uncertain entry on a disc with active locations in several storage roles reports status-line uncertainty when that tier has no credible match or no playable file. Single-role discs, credible selected-tier matches, and `ALL` selection remain quiet. After successful fallback playback, the status line explicitly says that the first available file was selected before reporting the Windows handoff.
- BR-17.5 Ordinary catalog row double-click follows the remembered local `Double-click action` setting. `Play disc` invokes scoped playback and is the compatibility default. `Open in editor` uses the same selected-row editor command as Enter. In Folder Tree, double-click opens Edit Music for the catalog disc associated with the clicked file row. Use the unique highest credible filename match on that disc, or its first catalog track when the filename is inconclusive. The choice is transient and catalog track order is independent of physical file numbering. Folder Tree `Play` and `Ctrl+P` use the exact selected file.
- BR-17.6 While the main browsing window is active, media play/pause invokes the same contextual playback command as `Ctrl+P`: the selected catalog disc in ordinary views or the exact selected physical FLAC in Folder Tree. Native Windows media commands are accepted in both modes and return the handled result only when playback executes; standard mode additionally accepts the WPF media-key event, while alternate mode is native-only.

## BR-18 — Managed notes are previewed disc-folder artifacts

- BR-18.1 The managed filename remains `Cadenza Notes.md` for compatibility. A versioned marker identifies content Cadenza may replace; a same-named file without that marker is never overwritten.
- BR-18.2 Generated content contains disc notes and ordered catalog-entry notes, and must state that catalog entries are not mappings to individual physical files.
- BR-18.3 Preparing a notes preview performs no write. `Write notes` is the explicit action and immediately revalidates the folder and prior-file evidence before same-directory atomic create or replacement.
- BR-18.4 A multi-folder write stops after the first failure and reports completed, failed, and not-started targets truthfully.
- BR-18.5 Managed notes are not audio-file observations, do not affect FLAC counts or rename fingerprints, are not written by import/scan/catalog save/startup/close, and are not included in native library backup data.

## BR-19 — Library data scope is derived from last-known SQL locations

- BR-19.1 `PRIME` includes catalog discs with an active `Known` location in the curated `MUSIC` role. `2nd SORT` includes those with an active `Known` location in the secondary `LESS GOOD` role.
- BR-19.2 `NEW` includes catalog discs with an active location in the staging role displayed as `INCOMING`, plus catalog discs with no active location in any role. Stale-only, missing-only, and no-location catalog discs therefore use this fallback.
- BR-19.3 A disc with active locations in several roles belongs to every applicable scope. Stale or missing evidence does not create fallback `NEW` membership when the disc has any active location.
- BR-19.4 `ALL` includes every catalog disc, including discs without filepath data. Membership relationships use `Disc.Id`, never the user-visible `DiscIndex`.
- BR-19.5 MISSING shows confirmed `Missing` observations in their physical tier and genre. It also displays `Known` files in `Known` folders under an unavailable root, using the retained observations and the current root status. BR-14.15 and BR-14.17 govern retirement of relocated observations. `Stale` and `Unverified` observations remain available for later reconciliation.
- BR-19.6 Scope changes classify the shared last-known SQL snapshot and never enumerate the filesystem. Startup scan and explicit refresh remain the only reconciliation mechanisms.
- BR-19.7 Ordinary browsing and Folder Tree are scoped. Backup/restore, import, settings, editing, editor lookup suggestions, and editor file-location details remain global.
- BR-19.8 Every Folder Tree scope has FILES. MISSING appears when BR-19.5 yields entries for that tier and genre. `ALL` combines enabled tiers. An unavailable source keeps its SQL observations. Automatic warnings for absent roots require a retained matched audio file or an unmatched file under the source.
- BR-19.9 Changing data scope in an ordinary catalog view preserves that view and carries the selected catalog identity across scopes. Exact `Disc.Id`/track identity wins; switching from any limiting tier to `ALL` therefore restores the exact row. If the exact track is absent but the same `Disc.Id` is present, the destination selects the first visible entry for that disc. If the `Disc.Id` is absent, the destination clears selection, shows the top of the view, and reports that the selected entry is not present there. Folder Tree retains its scope-shaped pane behavior.
- BR-19.10 `ALL` always retains the complete catalog. Its physical evidence comes from enabled sources. The enabled sources also determine the available tiers, Folder Tree rows, filename confidence, playback and folder actions, and scan targets.
- BR-19.10 Disc membership remains the first boundary for limiting ordinary views. Within an included disc, a track is omitted only when the shared snapshot produces no confident filename match in the selected tier and at least one confident match in another limiting tier. A confident selected-tier match keeps the row even when another tier also matches. No confident match anywhere keeps the row as genuinely uncertain. `ALL` always includes every catalog row. This refinement is transient, uses active `Known` snapshot evidence and the same Application matcher as playback, performs no filesystem I/O, and does not apply to Folder Tree.
- BR-19.11 **Unknown** lists loose FLACs and numbered folders or their files when a scan finds no matching catalog disc. The last successful scan supplies a tier-wide list shared by all genres. **ALL** includes the enabled tiers with a single owner per path. A successful scan can move a verified path to **FILES**. Failed scans and unrelated selected-disc scans retain prior evidence.

## BR-20 — Modern performer fallback is a browsing projection

- BR-20.1 In ordinary `index` and `performed by` views for Disc genres, a blank or whitespace-only `PerformedBy` is displayed and grouped using that track's `Composer`.
- BR-20.2 A nonblank explicit `PerformedBy` always wins. Explicit `Various` and `Traditional` retain their existing meaning and grouped-view exclusion; if both fields are blank, the performer remains blank and the disc remains absent from `performed by`.
- BR-20.3 This fallback is a display projection for Disc genres. Music and Composition views display the recorded credits.

## BR-21 — Each SQL catalog has one writable workstation profile

- BR-21.1 The first admitted workstation profile claims the SQL catalog. Subsequent writers must present that profile identity before changing the catalog or its filesystem index.
- BR-21.2 The scan worker uses the parent application's admitted profile and an existing SQL claim. Windows and SQL sign-in identity are independent of the Cadenza profile claim.
- BR-21.3 A workstation transfer can use a native backup restored into a new empty catalog under the receiving profile after the original profile resolves pending folder operations.
