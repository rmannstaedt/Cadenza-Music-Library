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

If Cadenza cannot confirm a new entry's save, the editor keeps the submitted values and shows a retry message. Save again to check the same entry. A confirmed save returns the original catalog entry.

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

A disc stored in several enabled roles belongs to every applicable data set. A limiting catalog view omits tracks confidently found only in a different tier. Tracks confidently found in the selected tier stay visible even when another tier also matches. Ambiguous or unmatched tracks stay visible. `ALL` includes the complete catalog. Cadenza remembers the selected data set across restarts and falls back to `ALL` if the saved tier is disabled.

The view selector always includes **Music**. Each limiting tier also lists genres with an enabled source folder assigned there, including offline folders. **ALL** lists every active genre. If the selected genre has no view in the chosen tier, Cadenza opens the corresponding Music view or **Music → index**.

Changing the data set uses the last-known SQL filepath snapshot. Search, result counts, typed jump, catalog selection, and Folder Tree follow the selected tier. A view that remains available keeps its search and ordering. Cadenza restores the selected track if the destination contains it, including every switch into `ALL`. If only the disc is present, Cadenza selects its first visible row. If the disc is absent, Cadenza clears the selection, shows the top of the view, and explains why in the status line. Folder Tree displays the panes and tabs for the selected tier. On startup, a scoped catalog view may briefly show `Loading filepath data in the background…` before publishing its complete rows. Startup scan completion can reload that view after a genre change or a change to the selected tier's visible tracks. Backup, import, settings, editing, editor lookup suggestions, and the editor's complete file-location list remain global.

## Folder Tree And Audio Filepaths

The `folder tree` view follows `index` under general `Music` and each visible genre. **FILES** lists the known disc folders and FLACs in the selected tier and genre. General `Music` includes every enabled source in the selected tier, including folders without a genre. Tracks from those folders keep their saved catalog genre. `ALL` combines enabled tiers and uses the storage role in folder headings to distinguish equal paths. Groups are ordered by numeric Disc ID and then by folder path. Clicking **CD track**, **File path**, or **Status** sorts within the groups.

**MISSING** lists confirmed missing files and last-known files from unavailable roots in the selected tier and genre. It closes when its last row is resolved, and the view returns to **FILES**. A restored `Unverified` path or a `Stale` path from a root remap becomes eligible for either tab once a local scan establishes its status.

**ERRORS** appears when the selected tier and genre have catalog or backup filepath issues. Select a row to read the full reason. Double-click a row with a catalog entry, or select it and press **Enter**, to open **Edit Music**. Unsafe restored paths are displayed as evidence and have no filesystem actions. Issues with an unknown genre are available under **ALL > Music > folder tree**.

**Unknown** appears when the selected tier has FLACs outside a recognized disc folder or numbered folders without a matching catalog disc. Every genre shows the same list for that tier. **ALL** combines the enabled tiers. Rows are grouped by source and folder, and an unavailable source retains its last-seen rows with an unavailable status. Select a file to play it or open its containing folder. A successful refresh moves newly recognized files to **FILES** and closes **Unknown** when its last row clears.

Cadenza does not assume that a physical CD track is the same thing as a catalog track. A composition may span several FLAC files, so physical files are linked only to their disc. The optional number at the beginning of a filename is shown only for ordering and reference.

Opening Folder Tree, switching panes, or opening the editor does not itself start a scan. If Folder Tree still needs to load its last-known filepath data, it shows an animated `Loading filepath data in the background…` indicator. Navigation stays available during loading. Once the main window has opened, Cadenza scans every enabled source once in an isolated low-priority background worker. While it scans, Folder Tree shows last-known SQL rows and reports how many sources are complete.

**Refresh selected** rescans the selected disc. **Refresh tab** scans the pane's configured sources. On **Unknown**, it scans the current tier or all enabled tiers under **ALL**. When **Unknown** is absent, use **Music → folder tree → FILES → Refresh tab** to check the sources in the selected tier. The editor has its own **Refresh filepaths** action. All manual refreshes become available after the startup scan finishes.

- **Move a folder.** Keep the Disc ID intact and choose **Refresh tab** in the source genre's Folder Tree. When a known disc folder disappears, Cadenza looks for that Disc ID across the other enabled roots. Moving a folder from `BAROQUE` to `CLASSICAL` puts it in Classical Folder Tree under the same catalog title once the scan finds it.
- **Split a folder.** Give the parts distinct suffixes such as `0123a` and `0123b`, keeping their shared Disc ID. Refresh the affected views to show both folder occurrences of the same disc.
- **Copy a folder.** Create a new disc in Cadenza and name the copied folder with its new Disc ID before refreshing. Two distinct discs require distinct Disc IDs.

Folder Tree, the startup scan, and **Refresh filepaths** in the editor check for genre changes. When a complete scan finds the entire disc in a single genre, Cadenza checks the destination's requirements before changing the saved genre. Move every split part to the same genre. An unavailable root, an ambiguous Disc ID, a missing split part, placements in multiple genres, or mixed saved genres prevent verification.

If the placement is verified but a track lacks a required credit, Cadenza keeps the saved genre and the original genre views. The disc also appears in the destination **Index** and **FILES**, and **ERRORS** explains what to repair. A track without a composer still appears in Index and can appear in a conductor view when it has a conductor. Enter the missing credit and refresh the folders to apply the move and clear the issue.

The red error panel beside Settings shows a line such as `File errors in PRIME Baroque.` for each affected tier and genre. It stays visible as you switch views, search, or browse another tier. Open the named tier and genre's Folder Tree **ERRORS** tab for details. Select **ALL** when the line names ALL. Use the general **Music** Folder Tree if the line names Music or the genre has no view in that tier. The line clears when Cadenza refreshes its catalog state and the last repair in that scope is resolved.

You can change the filenames during a move. Keep the Disc ID and each FLAC's physical track number, such as `01 -`, and refresh the affected roots. Cadenza compares the complete set of track numbers across the old and new folders, including split parts. If the old folders are confirmed missing and the numbers match one to one, the old paths clear from **MISSING**. This also works when you split or regroup the files as part of the move.

When you reorganize files into different subfolders within the same disc folder, the track numbers can change. After refresh, the old paths clear from **MISSING** if every missing FLAC has a distinct current match by work and movement, with compatible performer credits. Recognized abbreviations such as `Gm` for `G minor` are accepted. Incomplete or ambiguous title matches stay available for review.

An inherited genre folder with a reachable parent can be absent and count as an empty category. Explicit sources use their full configured paths. An unavailable source with saved audio-file paths is reported in **FILES** and in the red error panel beside Settings. Select any part of the panel text and press **Ctrl+C** to copy it. **MISSING** lists previously recognized files as `missing (root unavailable)`. When the source is accessible again, choose **Refresh tab** to check it and clear the warning.

In **MISSING**, use **Forget selected...** to remove selected confirmed-missing observations from SQL. The confirmation lists the affected paths. A missing folder's observations are removed together with its children, while a missing file beneath an active folder can be removed by itself.

**Forget selected...** leaves the catalog and audio files intact. A later scan can rediscover a location that physically exists.

Under **NEW**, double-click the **FILES** or **Unknown** tab header to detach that pane. To return it, drag the window over the main tab strip, close it, or choose **Reattach**.

Select one folder or physical FLAC and choose `Open folder`. For a FLAC, Cadenza opens its containing folder. Windows chooses the registered or replacement file manager, so alternatives such as Directory Opus may handle the request when configured to replace Explorer. Cadenza checks the path when you open it. If a listed file has since moved, refresh the tab to update the inventory.

To play a physical FLAC, select exactly one physical-file row and choose `Play`. Cadenza asks Windows to open that exact file with the default app associated with FLAC files; there is no player executable to configure in Cadenza. A successful status means Windows accepted the handoff, not that Cadenza verified playback inside the external player. If Windows cannot open the file, check the Windows default app for `.flac`. Cadenza does not own the external player's queue or playback state.

Ordinary catalog views provide `Play disc`, `List files`, and `Open folder` for one selected disc. Under `PRIME`, `NEW`, and `2nd SORT`, playable targeting uses only the selected role (`MUSIC`, `INCOMING`, or `LESS GOOD`) and never falls back to another role. A fallback `NEW` disc without an active `INCOMING` occurrence remains visible but has no catalog file/folder target. Under `ALL`, Cadenza compares filenames across every retained role and hands Windows the strongest credible candidate; `MUSIC`, `LESS GOOD`, then `INCOMING` priority breaks equal matches and determines the first-file fallback only. `Open folder` remains occurrence-oriented and opens the first preferred eligible folder. The optional initial physical track number is removed regardless of its following punctuation or spacing. Labeled and unambiguous bare work numbers are compared numerically, so catalog `Sonata no. 7` recognizes filename `Sonata No. 07`, while catalog `Sonata no. 20` recognizes `Sonata 20` and rejects `Sonata 15`; movement numbers are not treated as work numbers. Explicit letter-first identifiers such as `no. C1` and `no. f1` are recognized case-insensitively and conflict with a different numeric or alphanumeric work number. Catalogue-number identity may begin after whitespace following a scheme (`D 959` or `Hob. XV`), but whitespace after its numeric or Roman value ends it. Directly attached punctuation can join components (`10.1`, `20,6`, `12_2`, or `23-2`) and an attached letter remains a suffix (`D 959a`). Explicit `no`, `nr`, and `number` labels are case-insensitive, may be singular or plural, and do not require a period. For ordinary opus numbering, an explicit label also permits omission of the `op` word (`6 nr. 7`), while unlabeled `6 7` is not inferred. A plural range such as `Op 6 Nos 7-9` or `6 nos 7-9` includes 6.7, 6.8, and 6.9. The separated `I.` in `D 959 I. Allegro` or `Hob. XV - I.` remains a movement marker. A close work-title ending inside a longer compound, such as `sonata` in `Klaviersonate`, is accepted only with strong supporting work-number, opus, or key evidence. Explicitly conflicting work numbers, opus values, or definite musical keys are rejected; German `B-Dur` is understood as B-flat major and German `H` as B-natural. Missing key or number information is not treated as a conflict. If no candidate is credible, Cadenza uses the first eligible FLAC as before. This is only a best-effort starting point: it does not create or verify a catalog-work/file mapping, and it does not claim that the player will queue the rest. `List files` opens the matching genre Folder Tree/root pane and selects the same candidate. `Open folder` opens the resolved occurrence's folder.

When a disc has active folders in several tiers, selecting a still-visible uncertain entry in `PRIME`, `NEW`, or `2nd SORT` uses the bottom status line to warn when Cadenza cannot confidently locate it in the selected tier. Entries confidently found only elsewhere are normally omitted from that limiting tier instead. No warning appears for a disc known in only one tier, for a credible selected-tier match, or while using `ALL`. If Play must select the first available file because no candidate is credible, the status line says so before reporting the successful Windows handoff. This guidance changes neither the selected file nor tier membership.

Choose `Notes...` after selecting one or more retained disc-folder rows to prepare `Cadenza Notes.md`. The preview shows every target, whether it will be created, replaced, or blocked, and the complete generated Markdown document. The document contains disc notes and Cadenza catalog-entry notes in catalog order, and explicitly says that catalog entries are not mappings to individual physical files. `Write notes` revalidates every ready target and publishes each file atomically. An existing file without the Cadenza managed marker is never overwritten; a batch stops at the first failure and reports later targets as not started. Previewing, scanning, importing, saving catalog data, renaming folders, startup, and close never write this file.

To inspect a possible folder-name change, select one or more physical rows and choose `Convert selected to #dddd format...` or `Convert selected to leading dddd format...`. Cadenza recognizes only leading `dddd[a] <title>` and trailing `<title> #dddd[a]` identities; numbers in parentheses are ordinary title text. Several selected rows from the same disc folder become one preview entry. The preview initially shows every affected physical file grouped beneath its Disc ID and source folder, with a neutral instruction instead of empty per-folder status fields. Select a folder row to show only its details and files; a ready folder says that all planning checks passed and that execution has not yet been performed, while a blocked folder shows its actual explanation under `Blocked because`. Click that selected row again to clear the selection and restore the complete grouped list. The preview also shows the proposed source and target folder, warnings, and whether each folder is `Ready` or `Blocked`. Preparing or closing a preview changes nothing. Unknown, stale, ambiguous, unavailable, or already-target folders are blocked.

Review every ready entry, pause FreeFileSync, and close programs that may hold the folders open. The centered footer summarizes the safeguards. Choose `Perform rename` to begin directly from the preview; every ready entry is included and blocked entries are never submitted. Before the first rename, Cadenza rechecks the complete ready set. If anything changed, no rename starts. Otherwise it renames one folder at a time, never overwrites a target, verifies the target, updates the last-known SQL paths, and stops at the first failure.

Every attempt has a durable SQL journal. Restart Cadenza after an uncertain result so startup recovery can inspect the original root, the exact source and target, and the expected files. If the root was remapped or is unavailable, restore access to the original binding and use `Retry folder recovery` in Folder Tree when available. A folder at the replacement path cannot verify the entry. Recovery can finalize a verified rename that already happened. Only a separately approved rename moves a folder. After successful completion, `Preview reverse...` prepares a new reviewed operation.

A completed rename, refresh, or import can show a separate warning if Cadenza cannot reload display data. The last published paths remain visible. Retry the relevant filepath refresh or restart to load committed data.

For a saved disc, the editor's **Disc filepaths** section lists every retained disc-folder path. The read-only field spans the space beside **Open folder**. The refresh icon scans the disc across configured roots and can update its genre when the scan verifies a move.

## Manage Genres

Open **Settings → Manage Genres**. The dialog opens on **Genres**. Use **Add**, **Edit**, or **Delete** to manage a genre. For each genre, choose its name, type, and whether a track requires a composer or performer.

- **Composition** shows index, folder tree, composer, conductor, orchestra, performed by, instrument, composer - opus, composer - disc title, and composer - work title.
- **Disc** shows index, folder tree, and performed by. **Sounds & Other** uses this type and the same validation options as other genres.

Add any number of source folders using their full paths and a tier. A genre can use multiple folders in the same tier. Review shows unavailable folders and other effects before you apply. Moving a path to a different genre or tier deactivates the prior binding. **Inactive source history** shows each saved tier and path combination once for the selected genre or for folders without a genre. When folders are nested, each file belongs to the most specific configured source.

Select a genre to see its saved type, credit rule, tier assignments, and full paths. Apply or discard the current edit to switch tabs or start another change. Applying reloads the saved values in the same tab. The view selector refreshes when you close the manager. Cadenza remembers the window size on this workstation.

Use **Folders without genre** to add, edit, or remove source paths and choose their tiers. Recognized discs keep their catalog genre. On upgrade, Cadenza keeps existing SQL source paths and adopts the former intake, such as `F:\CD-RIP\-incoming-`, as a NEW source when its ownership is clear. The red error panel beside Settings reports a path that needs adoption review. A fresh catalog starts with no enabled audio sources.

Renaming keeps the existing catalog assignments and saved view settings. Changing type updates the menu. If the current view is unavailable for the new type, Cadenza opens that genre's Index.

When deleting a genre, choose another genre for its tracks or **Leave tracks Unassigned**. The review shows affected track and disc counts and the source folders that will become inactive. Find Unassigned tracks in **Music → index** and **Music → folder tree → ERRORS**, then assign each track in Edit Music. Use **Discard draft** to return to the saved genre list before applying a change.

Use **Tiers** to edit the three storage tier names throughout this catalog. Each name must be distinct. Choose **Review names** and then **Apply names**. **ALL** remains the complete-catalog selector.

In **Genres**, drag a genre or spacer above or below another item in the list. **Move up** and **Move down** also work with **Alt+Up** and **Alt+Down**. Add or remove `*` spacers, then choose **Apply order**. **Music** stays at the top.

### Configuration CSV

Under the **Genres** list, **Export CSV** writes all active source folders with the columns **TierName**, **GenreName**, and **SourcePath**. Open the export as UTF-8 with a semicolon delimiter. Import accepts semicolon- or comma-delimited files.

- Use one row per source folder. Enter an existing genre name or leave **GenreName** blank for a folder without a genre. Blank rows are ignored.
- Sort the CSV rows as needed. Use the **Genres** list to set menu order and place spacers.
- During import, Cadenza asks you to match unfamiliar tier names to existing tiers. Use **Tiers** to edit the catalog's tier names.

**Import CSV** treats the file as the complete source folder list. The review lists additions, reassignments, and deactivations for omitted paths. A file with just the header lists every active folder for deactivation. Apply after checking the review.

**Reset to default** reviews the original genre names, tier names, and menu order along with the folders under `F:\MUSIC`, `F:\MUSIC - LESS GOOD`, and `F:\CD-RIP`. The preset includes `F:\CD-RIP\-incoming-` in **NEW**. You can export the current source folders from the review before applying. Cadenza retains catalog records and displaced source history, and asks where to assign tracks in retiring genres.

## Library Backups

Use the settings button at the bottom of the view selector pane:

```text
Settings > Export library backup...
```

Cadenza writes a native format-8 `.cadenza.json` backup from one consistent SQL state. It includes the catalog, stable disc and track identities, catalog numbering state, genre definitions, tier names, navigation order, source associations, disc folders, and physical audio-file paths. Back up FLAC files and local settings separately.

To replace the library from a file, use:

```text
Settings > Replace library from file...
```

Before asking you to confirm replacement, Cadenza checks the selected file and shows its disc and track counts and any repair issues. An unreadable file or a backup with unusable catalog identities leaves the current catalog in place. A change to the file or relevant SQL storage paths requires a fresh review. An empty or header-only CSV also leaves the current catalog in place.

Cadenza accepts native versions 3–8, Lotus Notes-compatible CSV, and headerless legacy v1 SQL export CSV. Native restore preserves catalog numbers and supplied timestamps. Formats 7 and 8 also preserve portable identities. Format 8 preserves custom genres, their credit rules, Unassigned tracks, and source paths with or without a genre. A full restore applies usable tier names and navigation order from a backup that carries them. Older backups retain the receiving catalog's settings and fit the order to the restored genres. Foreign sources stay inactive and can be reviewed in Manage Genres. Missing credits, an unfamiliar genre, and other repairable values appear in Folder Tree **ERRORS** after a successful restore. Re-export preserves original values that could not be stored in the catalog and isolated filepath evidence. Formats 6 and newer restore usable filepath observations as unverified SQL data. Refresh the folders to establish local evidence and rebuild **Unknown** after replacement. CSV replacement assigns fresh track indexes and timestamps.

To import only newer data from a native backup, use:

```text
Settings > Import new or modified library data...
```

Incremental import uses the native backup's stable identities and timestamps to preview additions and newer edits. Select a change to see the full current and proposed values, including notes. Inventory rows list exact local folders and files and show which observations will be added, kept, or marked stale. Disc ID changes, track moves to another disc, and track numbers already used by a different track are listed for manual handling. Cadenza withholds inventory that depends on a conflict and skips rows without a modification timestamp.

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

**Cancel**, **Escape**, and closing the dialog cancel a pending connection test or database list request. Only a verified Save writes new settings.

Windows Authentication is the default. SQL Authentication passwords are saved with Windows protection and are reused automatically on restart for the same Windows user. Cadenza upgrades an existing saved password automatically on startup. If Windows cannot open the saved password, enter it again in Database Setup.

New remote connections validate the server certificate. Select `Trust a self-signed server certificate` only for a known server that requires that compatibility option. Restart Cadenza after saving new connection settings. Each catalog has one writable workstation profile. [Setup and workstation transfer](INSTALLATION.md#reconfiguring-the-database)

## Text Size And User Settings

Use `Settings > Text size` to decrease, reset, or increase application text by a shared additive step. Text changes apply immediately to application text and button labels while fixed icon glyphs retain their designed size. The chosen offset is limited to `-2` through `+4` and is remembered across restarts.

Use `Settings > Double-click action` to choose whether an ordinary catalog row double-click opens the editor or plays the selected disc. `Play disc` is the default for existing installations. In Folder Tree, double-click a catalog-linked file or select it and press **Enter** to open Edit Music. Cadenza opens the matching catalog track when the filename gives a clear match and opens the first catalog track when the filename is inconclusive. Use **Play** or **Ctrl+P** to play the selected file.

The media play/pause key performs the same contextual playback as `Ctrl+P` while the main Cadenza window is active. Cadenza consumes a successfully handled Windows media command so it is not also forwarded to YouTube or another media application. Standard mode additionally accepts the normal WPF media-key event. If your keyboard or media-key software does not deliver that event reliably, enable `Settings > Alternate media key handling` to use the native-only route.

Source changes take effect when you apply them in **Manage Genres**. A tier appears in the selector while it has an enabled source. Resolve source and catalog warnings in the red error panel beside Settings. The panel grows upward as messages are added, scrolls when full, and disappears when it has no errors.

Cadenza also remembers window position, selected view, selected library data set, double-click action, media-key handling mode, Folder Tree pane state, and column widths. Music-player choice is owned by the Windows `.flac` association and is not stored by Cadenza.

User settings are stored under `%APPDATA%\visualtech.dk\Cadenza`. Uninstalling the application does not automatically remove these settings or the SQL database.
