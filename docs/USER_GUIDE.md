# Cadenza User Guide

This guide explains everyday use of Cadenza.

Cadenza was formerly Music Library. Existing catalogs and connections remain unchanged, and missing preferences are copied into the Cadenza settings folder on upgrade. Legacy .musiclibrary.json backups and MusicLibrary Notes.md files remain supported. New backups use Cadenza-...cadenza.json, and newly created notes use Cadenza Notes.md. Existing legacy notes are previewed and updated in place only after an explicit write.

## What Cadenza Does

Cadenza manages a personal music catalog with both classical and modern music.

The application stores the live catalog in SQL Server. Native JSON backups and CSV files are used for import or recovery, not as the live working file.

## Main Window

The main window has three main areas:

- the view selector on the left
- the search box and command buttons at the top
- the result view in the center

The status line at the bottom shows the current selection.

## Choosing Views

Use the view selector on the left to choose how the catalog is displayed.

Selecting a music category opens its default `index` view. Selecting a child view opens that exact view. The triangle beside a category only expands or collapses its children; it does not change the selected view.

Classical-style categories, such as Baroque, Classical, Gregorian, and Neoclassical, include extended grouped views. Modern-style categories use more compact views.

The result view shows the category and subcategory context above the selected music where the current view has grouping.

## Result View

The result view is row-based. Select whole rows, not individual cells.

Columns depend on the selected view. You can resize columns, and Cadenza remembers column widths per view.

The selected view determines the default grouping and sort order. Click a visible column header to sort rows by that column within the current category or subcategory; click the same header again to reverse the direction.

## Searching

Use the search box above the result view to search within the current view.

Search behavior:

- search updates while you type
- search is case-insensitive
- multiple words can be typed in any order
- all typed words must match somewhere in the searchable fields
- clearing the search restores the full current view

Use the `Clear` button, or press `Escape` while the search box has focus, to clear the search.

## Keyboard Browsing

When focus is in browsing mode, the result view supports:

- `Up` and `Down`: move one row
- `PageUp` and `PageDown`: move by one page
- `Home`: first row in the current view
- `End`: last row in the current view
- `Ctrl+Home`: first row and leftmost horizontal position
- `Ctrl+End`: last row and leftmost horizontal position
- `Left` and `Right`: horizontal scrolling
- `Ctrl+F`: focus the view Search box and select its current text
- `Ctrl+D`: start a new disc; no selected row is required
- `Ctrl+T`: start a new track from the selected row
- `Ctrl+E`: open the selected track for editing
- `Ctrl+P`: play the selected catalog disc, or the exact selected FLAC in Folder Tree
- media play/pause: while Cadenza's main window is active, perform the same contextual action as `Ctrl+P`
- `Ctrl+L`: list the selected catalog disc's physical files in Folder Tree
- `Ctrl+O`: open the selected disc/file location in the Windows file manager

Typing letters or digits performs a typed jump:

- in grouped views, typed jump matches category names
- in flat views, typed jump matches the first visible column
- each typed-jump sequence searches from the beginning of the current result set

Keyboard browsing does not apply while typing in editor fields, search fields, combo boxes, or other text-entry controls.

The wheel menu contains **Quick Reference...**, which opens an in-application summary of keyboard shortcuts and the principal browsing, editing, selection, deletion, backup, database, and update workflows.

## Opening The Editor

Open the editor by:

- selecting a row and pressing `Enter`
- using `Editor`
- choosing `Open in editor` under `Settings > Double-click action`, then double-clicking a row

The editor opens in a separate window so you can keep browsing the catalog while editing.

## Editing A Track Or Disc

The editor shows compact disc metadata first, then track fields below a divider. Music notes and Disc notes are shown together near the bottom so longer notes do not push the track fields down.

Disc-level fields include Disc title, Disc index, Media, Label, Sound quality, Filed under, and Disc notes. Track-level fields include Genre, Composed by, Title, Opus, Conductor, Orchestra, Performed by, and Music notes.

Media defaults to `CD`. If you choose `file` or `blu-ray`, the editor shows Format in a bordered table on the left. Format begins blank when it is unknown and can be cleared later. Choosing a format reveals a separate bordered table on the right: Bit depth for lossless media, or Bit rate for lossy media, appears above Sample rate. Lossy Codec appears beneath Format on the left. Clearing Format hides and clears all dependent fields. Switching between `file` and `blu-ray` preserves compatible values. Changing Media to `CD` clears all audio-format fields.

Use `OK` to save valid changes and close the editor. Use `Close` to leave the editor, with a save/discard/cancel prompt when changes are unsaved.

When you open the editor for a disc that is currently visible in the main result view, Cadenza keeps that disc in context while you edit. Small navigation changes do not disable this behavior while at least one row from the disc remains visible. Saving selects the saved track and shows as much of its disc as practical. If you deliberately navigate until the disc is no longer visible, later saves do not pull you back. Search, sorting, view, and data-scope choices are never changed merely to reveal an edited disc.

Editor keyboard controls:

- `Ctrl+N`: save the current valid edit and start another track on the same disc
- `Ctrl+D`: save the current valid edit and start a new disc
- `Ctrl+E`: enable disc-field editing where available
- `Ctrl+Enter`: save valid changes and close the editor
- `Escape`: close the editor, prompting when unsaved changes exist
- `Enter` or `Tab` in an open dropdown: accept the current suggestion

If a required field is missing or invalid, Cadenza marks the failing field border in red. Correct the marked fields and save again.

Required save rules include:

- disc title is required
- every saved track needs a title
- every saved track needs a valid genre
- disc numbers must be positive and unique

## New Track

Use `New track` from the main window, `Ctrl+T` in the main window, or `Ctrl+N` in the editor.

New track starts from the selected music as a template. The track title is focused and selected so it can be replaced quickly.

## New Disc

Use `New disc` from the main window or `Ctrl+D` in either the main window or editor.

New disc starts from the selected music as a template where useful, but Disc title, Opus, Filed under, Label, Sound quality, Music notes, and Disc notes begin blank. New disc numbers are allocated from the next available catalog number and normal deletes do not reuse old disc numbers.

## Edit Selection

Select multiple result rows and use `Edit selection...`.

Selection editing is useful when several tracks should receive the same metadata change. Track Title and Opus are excluded from selection editing, while ordinary disc fields are editable.

The disc index is always read-only at first. Use `Edit disc ID` when you deliberately want to change it for a saved track or selection. This action enables only the compact disc-index field; `Edit disc` does not enable the disc index, and Disc ID editing is unavailable while entering an unsaved New track.

Selection edits save as one operation. If saving fails, Cadenza does not keep a partial selection edit.

If you change the disc index for either one saved track or a selection:

- selected tracks move to the existing disc with that number, or
- Cadenza creates a new destination disc when allowed by the selected source data

The move and any other edits made at the same time are saved as one operation.

## Performed By Field

The `Performed by` field can contain multiple performers. In the editor, performers are shown one per line for easier editing.

When saved, Cadenza stores the performers in its normal semicolon-separated format.

## Deleting

`Delete track...` is available from the editor. There is no separate delete-disc action.

Deleting tracks always requires confirmation. If the selected tracks are every remaining track on a disc, Cadenza warns that the disc will also be deleted and removes it automatically after confirmation.

Deletes cannot be undone inside Cadenza.

After a confirmed delete, the editor closes and the result view reloads near the deleted music where possible.

## Unsaved Changes

If the editor contains unsaved changes and you select another disc, close the editor, or close the application, Cadenza prompts you to save, discard, or cancel.

If save validation fails, the editor stays open and marks the fields that need attention.

## Startup CSV Import

If the configured SQL database has no discs, Cadenza prompts for an initial import file at startup.

Choose a native JSON backup or CSV file to import the catalog. If you cancel, Cadenza opens empty and asks again next startup if the catalog remains empty.

After import, continue editing in Cadenza. The SQL database is now the live catalog.

## Choosing The Library Data Set

The buttons above the navigation tree always begin with `ALL`, followed by the enabled limiting tiers in the order `PRIME`, `NEW`, `2nd SORT`. They select the data shown by every ordinary catalog and Folder Tree view:

- `ALL` shows the complete catalog, including discs without filepath information.
- `PRIME` shows discs with an active `Known` location under `MUSIC`.
- `NEW` shows discs with an active location under `INCOMING`, plus catalog discs that have no active location anywhere. Discs with only stale/missing evidence and discs without filepath evidence therefore appear here.
- `2nd SORT` shows discs with an active location under `LESS GOOD`.

A disc stored in several enabled known roles belongs to every applicable data set. Ordinary catalog rows then use the same confidence test as playback: if a track has no confident match in the selected limiting tier but does have one in another enabled tier, that row is omitted from the selected tier. A track confidently matched in the selected tier remains visible even if another tier also matches. A track with no confident match anywhere remains visible as uncertain rather than being hidden by a guess. `ALL` always shows every catalog row. Folder Tree remains disc-based: it shows one direct `MUSIC` tree in `PRIME`, one direct `LESS GOOD` tree in `2nd SORT`, and one combined enabled-role tree in `ALL`; `NEW` alone has `INCOMING` and `Unknown` tabs. Additional stale, missing, or unverified evidence does not make a known-elsewhere disc a fallback `NEW` catalog disc, but that evidence remains visible under `NEW > Unknown`. The selection is remembered across restarts; a saved selection for a now-disabled tier safely opens in `ALL`.

Changing the data set uses the last-known SQL filepath snapshot and never scans the filesystem. Search, result counts, typed jump, catalog selection, and Folder Tree all follow the current selection. In an ordinary catalog view, the same view, search, and ordering remain active; Cadenza restores and visibly selects the exact selected track when it exists in the destination, including every switch into `ALL`. If confidence filtering removes that track but the disc still has another visible row, it selects the first visible entry for that disc. If the disc is absent, it clears the selection, shows the top of the destination view, and explains this in the bottom status line. Folder Tree retains its tier-shaped panes and tabs. On startup, a scoped catalog view may briefly show `Loading filepath data in the background…`; it then publishes the complete result directly rather than flashing preview or partially loaded rows. Completion of the separate startup scan redraws that catalog view only if the scan actually changed disc membership or the confidence-derived visible tracks in the selected data set. Backup, import, settings, editing, editor lookup suggestions, and the editor's complete file-location list remain global.

## Folder Tree And Audio Filepaths

The `folder tree` view is available immediately after `index` under general `Music` and every music genre. In a genre view, the selected direct tree shows known disc folders and physical FLAC files for that genre. General `Music` combines all 18 genres; genre directories keep equal subpaths distinct. Under `ALL`, the storage role is also part of each folder heading so equal paths from different roots cannot merge. Entries are grouped by disc and folder path. Disc groups remain ordered by numeric Disc ID, followed by their folder paths. Clicking `CD track`, `File path`, or `Status` sorts rows within those stable groups without rearranging the disc categories.

`NEW > Unknown` combines catalog discs without known filepath inventory with retained `Unverified`, `Stale`, or `Missing` folder/file evidence. `Unverified` means imported backup evidence mapped to this workstation but not yet confirmed by a local scan; refresh promotes it to `Known` when found or marks it `Missing` when absent. Catalog-only rows say `No scanned folder`; unresolved rows retain their original root, path, matched disc or `Unmatched disc`, and status. `Forget selected...` remains limited to stale/missing rows.

Cadenza does not assume that a physical CD track is the same thing as a catalog track. A composition may span several FLAC files, so physical files are linked only to their disc. The optional number at the beginning of a filename is shown only for ordering and reference.

Opening Folder Tree, switching panes, or opening the editor does not itself start a scan. If Folder Tree still needs to load its last-known filepath data, it shows an animated `Loading filepath data in the background…` indicator. This loading state is not modal: the navigation tree remains usable, you may switch to any other view immediately, and completion does not switch you back. Once the main window has opened, Cadenza separately scans every configured genre root once in an isolated low-priority background worker. This is a startup task, not continuous monitoring. If Folder Tree is opened before that scan finishes, the status line warns that startup scanning is in progress and reports how many roots are complete while showing last-known SQL rows.

`Refresh selected`, `Refresh view` on direct trees, `Refresh tab` under `NEW`, and the editor's `Refresh filepaths` remain available for changes made while Cadenza is already running. They are temporarily unavailable during the startup scan so two scan batches cannot overlap, then return when it finishes, is cancelled, or fails. The status line reports progress, completion, cancellation, and issues. After an `Unknown` refresh, its completion status separately reports catalog discs without active inventory and unresolved SQL rows rather than the number of already-associated audio files scanned across the physical roots.

- **Move a folder.** Keep the Disc ID and files intact. Refresh the source and destination categories. Moving a folder from `BAROQUE` to `CLASSICAL` moves its physical row to Classical Folder Tree under the same catalog title. Its catalog genre and tracks stay as saved. `Refresh selected` follows the disc from its new physical view.
- **Split a folder.** Give the parts distinct suffixes such as `0123a` and `0123b`, keeping their shared Disc ID. Refresh the affected views to show both folder occurrences of the same disc.
- **Copy a folder.** Create a new disc in Cadenza and name the copied folder with its new Disc ID before refreshing. Two distinct discs require distinct Disc IDs.

If a storage location is available but currently has no folder for the selected genre, refresh treats that category as empty and does not create the folder. A genuine storage or enumeration failure is shown only on the affected root tab; it is not repeated in `Unknown`.

To remove irrelevant stale/missing history, select one or more unresolved rows in `Unknown` and choose `Forget selected...`. The confirmation lists the database observations and explains the exact scope. A stale/missing folder selection removes that SQL folder observation and its child file observations; a stale/missing file beneath an otherwise active folder removes only that file observation. The complete selection is revalidated and changed in one transaction.

`Forget selected...` never deletes catalog discs/tracks and never reads, moves, changes, or deletes folders/files on disk. Cancelling changes nothing. After confirmation, catalog-only `No scanned folder` rows remain where applicable, and a later startup scan or explicit refresh can rediscover a forgotten location that still exists.

Under `NEW`, double-click an `INCOMING` or `Unknown` tab header to detach that pane into a separate window for comparison. Drag the detached window back over the main tab strip, close it, or use its Reattach command to return the same pane.

Select exactly one retained folder or physical FLAC and choose `Open folder`. A retained folder opens directly; for a physical FLAC, Cadenza opens its containing folder. Windows chooses the registered or replacement file manager, so alternatives such as Directory Opus may handle the request when configured to replace Explorer. The FLAC is not necessarily highlighted. Existence is checked only after this explicit command; an old SQL path remains visible if the target is missing.

To play a physical FLAC, select exactly one physical-file row and choose `Play`. Cadenza asks Windows to open that exact file with the default app associated with FLAC files; there is no player executable to configure in Cadenza. A successful status means Windows accepted the handoff, not that Cadenza verified playback inside the external player. If Windows cannot open the file, check the Windows default app for `.flac`. Cadenza does not own the external player's queue or playback state.

Ordinary catalog views provide `Play disc`, `List files`, and `Open folder` for one selected disc. Under `PRIME`, `NEW`, and `2nd SORT`, playable targeting uses only the selected role (`MUSIC`, `INCOMING`, or `LESS GOOD`) and never falls back to another role. A fallback `NEW` disc without an active `INCOMING` occurrence remains visible but has no catalog file/folder target. Under `ALL`, Cadenza compares filenames across every retained role and hands Windows the strongest credible candidate; `MUSIC`, `LESS GOOD`, then `INCOMING` priority breaks equal matches and determines the first-file fallback only. `Open folder` remains occurrence-oriented and opens the first preferred eligible folder. The optional initial physical track number is removed regardless of its following punctuation or spacing. Labeled and unambiguous bare work numbers are compared numerically, so catalog `Sonata no. 7` recognizes filename `Sonata No. 07`, while catalog `Sonata no. 20` recognizes `Sonata 20` and rejects `Sonata 15`; movement numbers are not treated as work numbers. Explicit letter-first identifiers such as `no. C1` and `no. f1` are recognized case-insensitively and conflict with a different numeric or alphanumeric work number. Catalogue-number identity may begin after whitespace following a scheme (`D 959` or `Hob. XV`), but whitespace after its numeric or Roman value ends it. Directly attached punctuation can join components (`10.1`, `20,6`, `12_2`, or `23-2`) and an attached letter remains a suffix (`D 959a`). Explicit `no`, `nr`, and `number` labels are case-insensitive, may be singular or plural, and do not require a period. For ordinary opus numbering, an explicit label also permits omission of the `op` word (`6 nr. 7`), while unlabeled `6 7` is not inferred. A plural range such as `Op 6 Nos 7-9` or `6 nos 7-9` includes 6.7, 6.8, and 6.9. The separated `I.` in `D 959 I. Allegro` or `Hob. XV - I.` remains a movement marker. A close work-title ending inside a longer compound, such as `sonata` in `Klaviersonate`, is accepted only with strong supporting work-number, opus, or key evidence. Explicitly conflicting work numbers, opus values, or definite musical keys are rejected; German `B-Dur` is understood as B-flat major and German `H` as B-natural. Missing key or number information is not treated as a conflict. If no candidate is credible, Cadenza uses the first eligible FLAC as before. This is only a best-effort starting point: it does not create or verify a catalog-work/file mapping, and it does not claim that the player will queue the rest. `List files` opens the matching genre Folder Tree/root pane and selects the same candidate. `Open folder` opens the resolved occurrence's folder.

When a disc has active folders in several tiers, selecting a still-visible uncertain entry in `PRIME`, `NEW`, or `2nd SORT` uses the bottom status line to warn when Cadenza cannot confidently locate it in the selected tier. Entries confidently found only elsewhere are normally omitted from that limiting tier instead. No warning appears for a disc known in only one tier, for a credible selected-tier match, or while using `ALL`. If Play must select the first available file because no candidate is credible, the status line says so before reporting the successful Windows handoff. This guidance changes neither the selected file nor tier membership.

Choose `Notes...` after selecting one or more retained disc-folder rows to prepare `Cadenza Notes.md`. The preview shows every target, whether it will be created, replaced, or blocked, and the complete generated Markdown document. The document contains disc notes and Cadenza catalog-entry notes in catalog order, and explicitly says that catalog entries are not mappings to individual physical files. `Write notes` revalidates every ready target and publishes each file atomically. An existing file without the Cadenza managed marker is never overwritten; a batch stops at the first failure and reports later targets as not started. Previewing, scanning, importing, saving catalog data, renaming folders, startup, and close never write this file.

To inspect a possible folder-name change, select one or more physical rows and choose `Convert selected to #dddd format...` or `Convert selected to leading dddd format...`. Cadenza recognizes only leading `dddd[a] <title>` and trailing `<title> #dddd[a]` identities; numbers in parentheses are ordinary title text. Several selected rows from the same disc folder become one preview entry. The preview initially shows every affected physical file grouped beneath its Disc ID and source folder, with a neutral instruction instead of empty per-folder status fields. Select a folder row to show only its details and files; a ready folder says that all planning checks passed and that execution has not yet been performed, while a blocked folder shows its actual explanation under `Blocked because`. Click that selected row again to clear the selection and restore the complete grouped list. The preview also shows the proposed source and target folder, warnings, and whether each folder is `Ready` or `Blocked`. Preparing or closing a preview changes nothing. Unknown, stale, ambiguous, unavailable, or already-target folders are blocked.

Review every ready entry, pause FreeFileSync, and close programs that may hold the folders open. The centered footer summarizes the safeguards. Choose `Perform rename` to begin directly from the preview; every ready entry is included and blocked entries are never submitted. Before the first rename, Cadenza rechecks the complete ready set. If anything changed, no rename starts. Otherwise it renames one folder at a time, never overwrites a target, verifies the target, updates the last-known SQL paths, and stops at the first failure.

Every attempt has a durable SQL journal. Restart Cadenza after an uncertain result so startup recovery can inspect the original root, the exact source and target, and the expected files. If the root was remapped or is unavailable, restore access to the original binding and use `Retry folder recovery` in Folder Tree when available. A folder at the replacement path cannot verify the entry. Recovery can finalize a verified rename that already happened. Only a separately approved rename moves a folder. After successful completion, `Preview reverse...` prepares a new reviewed operation.

A completed rename, refresh, or import can show a separate warning if Cadenza cannot reload display data. The last published paths remain visible. Retry the relevant filepath refresh or restart to load committed data.

For a saved disc, the editor's read-only `File locations` section lists every retained disc-folder path. It deliberately does not show a physical filepath for the selected catalog track. The refresh icon scans that disc across configured roots; it does not edit the catalog fields or mark the editor dirty.

## Library Backups

Use the settings button at the bottom of the view selector pane:

```text
Settings > Export library backup...
```

Cadenza writes a native format-7 `.cadenza.json` backup from one consistent SQL state. The backup includes the catalog, stable disc and track identities, catalog numbering state, audio root keys, disc folders, and physical audio-file paths. Back up FLAC files and local settings separately.

To replace the library from a file, use:

```text
Settings > Replace library from file...
```

This is a destructive SQL replacement. Cadenza accepts native versions 3–7, Lotus Notes-compatible CSV, and headerless legacy v1 SQL export CSV. Native restore preserves supplied catalog numbers, timestamps, media, and audio metadata. Format 7 also preserves stable identities. Versions 6 and 7 restore supported filepath observations as unverified SQL data. Older backups receive stable identities when imported. CSV replacement assigns fresh track indexes and timestamps. It reads an explicit `media` column or may infer `file` and `Lossless` from `download` or `FLAC` notes when media is absent. Import operates on SQL only.

To import only newer data from a native backup, use:

```text
Settings > Import new or modified library data...
```

Incremental import uses the native backup's stable identities and timestamps to preview additions and newer edits. Disc ID changes, track moves to another disc, and track numbers already used by a different track are listed for manual handling. Eligible independent changes can still be applied. Cadenza keeps the affected catalog rows and withholds any inventory that depends on a conflict. It skips rows without a modification timestamp.

When a legacy backup lacks stable identities, Cadenza asks you to confirm any match that relies on existing catalog numbers. Confirm a match only if you can identify the original record. You then review the exact resulting changes before applying them. If the backup or relevant catalog data changes after review, open a fresh preview. Imports persist the approved changes and the completion receipt together, so a verified retry reports the original outcome without repeating it.

## Database Setup

If Cadenza cannot connect to SQL Server at startup, it opens the Database Setup dialog.

You can also open it from the settings button at the bottom of the view selector pane:

```text
Settings > Select SQL server...
```

Or from the Start Menu:

```text
Start Menu > Cadenza > Database Setup
```

Use it to change the SQL Server instance, database name, or authentication settings.

Windows Authentication is the default. SQL Authentication passwords are saved with Windows protection and are reused automatically on restart for the same Windows user. Cadenza upgrades an existing saved password automatically on startup. If Windows cannot open the saved password, enter it again in Database Setup.

New remote connections validate the server certificate. Select `Trust a self-signed server certificate` only for a known server that requires that compatibility option. Restart Cadenza after saving new connection settings. Each catalog has one writable workstation profile. [Setup and workstation transfer](INSTALLATION.md#reconfiguring-the-database)

## Text Size And User Settings

Use `Settings > Text size` to decrease, reset, or increase application text by a shared additive step. Text changes apply immediately to application text and button labels while fixed icon glyphs retain their designed size. The chosen offset is limited to `-2` through `+4` and is remembered across restarts.

Use `Settings > Double-click action` to choose whether an ordinary catalog row double-click opens the editor or plays the selected disc. `Play disc` is the default for existing installations. Folder Tree double-click remains exact-file playback.

The media play/pause key performs the same contextual playback as `Ctrl+P` while the main Cadenza window is active. Cadenza consumes a successfully handled Windows media command so it is not also forwarded to YouTube or another media application. Standard mode additionally accepts the normal WPF media-key event. If your keyboard or media-key software does not deliver that event reliably, enable `Settings > Alternate media key handling` to use the native-only route.

Use `Settings > Audio storage folders...` to view or change this workstation's optional `PRIME`, `2nd SORT`, and `NEW` base folders. The configured physical staging folder may retain an existing name such as `CD-RIP`; the settings label follows the tier name. Leave a path blank to omit that tier from the interface and all filesystem scanning after restart. Cadenza adds the genre directory beneath every nonblank base path. Nonblank paths must be absolute and mutually distinct. Saving does not create, scan, or delete folders; disabling a tier retains its stable SQL root identities and observations so restoring the path can re-enable it. This is one local configuration, not a set of transferable workstation profiles.

Cadenza also remembers window position, selected view, selected library data set, double-click action, media-key handling mode, Folder Tree pane state, and column widths. Music-player choice is owned by the Windows `.flac` association and is not stored by Cadenza.

User settings are stored under `%APPDATA%\visualtech.dk\Cadenza`. Uninstalling the application does not automatically remove these settings or the SQL database.
