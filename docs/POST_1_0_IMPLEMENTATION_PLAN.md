# Post-1.0 Implementation Plan

This plan records the agreed direction after Music Library v1.0. It should guide future implementation work without replacing normal design review before each change.

## Goals

- Make the SQL-based Music Library self-sufficient, with a native backup/export path independent of the legacy Lotus Notes CSV.
- Improve the editor so disc-level and track-level data are visually and conceptually separated.
- Add disc-level media metadata for CD, blu-ray, and file-based music.
- Preserve data safety before making larger schema changes.

## Guiding Decisions

- Implement Settings and native export/import before the deeper editor/data-model changes.
- Move away from the legacy CSV shape for full-library backup and restore.
- Treat export/import as a versioned Music Library native JSON format.
- Use `.musiclibrary.json` as the native backup file extension.
- Export catalog data only. Do not include window positions, selected view, column widths, or other transient UI settings.
- Validate native backup files fully before clearing or replacing SQL data.
- Keep SQL Server as the live source of truth.
- Keep destructive import explicit and strongly confirmed.
- Preserve Clean/Layered Architecture boundaries:
  - Application owns import/export contracts and replacement use cases.
  - Infrastructure owns serialization and persistence replacement mechanics.
  - Presentation owns Settings commands and dialog state.
  - WPF executable owns file pickers, menu mechanics, and the database setup window.

## Phase 1 - Settings Wheel

Status: implemented.

Add a settings button at the bottom of the view selector pane.

Initial actions:

- `Export library backup...` (implemented)
- `Replace library from file...` (implemented)
- `Import new or modified library data...` (implemented)
- `Select SQL server...` (implemented)

Notes:

- `Select SQL server` should reuse the existing Database Setup dialog.
- After selecting a different SQL server, prompt the user to restart Music Library. Do not hot-swap the active database connection in the running application.
- The settings button is application-level UI, not part of the library view hierarchy.
- The button should not interfere with persisted selected view state.

## Phase 2 - Native Full-Library Export

Status: implemented.

Create a Music Library native export format for complete backups.

Preferred format:

- JSON
- versioned
- file extension: `.musiclibrary.json`
- structured as discs with tracks
- independent of the legacy Lotus Notes CSV shape

The export should include:

- export format version
- export timestamp
- application/version metadata where useful
- discs
- tracks
- disc user-visible identifiers
- catalog state needed to preserve next disc-number allocation
- stable `DiscIndex` and per-disc `TrackIndex` identities for later incremental import
- `LastModified` timestamps for later incremental import

The export should not include:

- window size or position
- selected view
- column widths
- search text
- other local UI/user preferences

Expected behavior:

- user chooses target file
- export writes the complete current SQL catalog
- export does not mutate the database
- failures are reported clearly

## Phase 3 - Native Full-Library Import

Status: implemented.

Add full-library import from the native export format.

Expected behavior:

- user chooses an exported Music Library file
- application shows strong destructive confirmation
- application validates the file before clearing or replacing existing SQL data
- current SQL catalog is cleared and replaced
- imported disc numbers are preserved
- next disc-number high-water mark is restored correctly
- UI reloads after import

Important constraints:

- replacement import also accepts Lotus Notes-compatible CSV files by file type, using the existing CSV parser and replacement rules
- legacy CSV import remains seed/recovery input for old data, but should not be treated as the future full-library backup format
- replacement import should be atomic where practical
- invalid or unsupported export versions should fail safely before clearing existing data
- user-facing wording should make the destructive nature clear; the implemented action uses `Replace library from file...` because it accepts both native JSON backups and legacy CSV files

## Phase 3a - Incremental Native Import

Status: implemented.

Add non-destructive import of new or modified catalog data from the native JSON backup format.

Expected behavior:

- user chooses any native JSON backup file by file type
- imported rows must have stable `DiscIndex` and per-disc `TrackIndex` identities
- rows without `LastModified` are ignored before validation
- remaining selected rows are validated normally
- rows are applied only when new or newer than matching SQL data
- supplied `LastModified` values are preserved
- UI reloads after import

## Phase 4 - Editor Visual Rework

Status: implemented.

Rework the editor layout to clearly separate disc-level fields from track/music fields.

Disc section:

- Media
- Disc title
- Disc index
- Label
- Sound quality
- Filed under
- Disc notes

Track/music section:

- Composed by
- Title
- Opus
- Conductor
- Orchestra
- Performed by
- Music notes

Notes:

- This phase may start as a visual rework, but should be coordinated with the following data-model changes.
- Keep validation feedback clear: failing fields should keep their red border behavior.
- Implemented first as a visual/layout rework; Phase 5 now moves `Filed under` to disc ownership.
- The implemented layout keeps compact disc metadata above the track fields, while Music Notes and Disc notes are adjacent near the bottom because both can contain longer text.

## Phase 5 - Move Filed Under To Disc

Status: implemented.

Move `Filed under` from track ownership to disc ownership.

Required areas:

- Domain model
- EF migration
- repository persistence
- editor models and view models
- selection edit behavior
- search/projection rules
- native export/import
- legacy CSV import mapping
- tests and documentation

Migration rule:

- Existing track `Filed under` values should move to the containing disc.
- Most existing values are expected to be disc-level values.
- Tracks on the same disc are not expected to disagree.
- If multiple tracks on a disc do disagree, choose one value deterministically, preferring a non-empty value over an empty value.

Implemented notes:

- `Disc.FiledUnder` is now the domain/persistence/editing owner.
- The SQL migration copies the first non-empty track value per disc ordered by `TrackIndex` and `Id`, then removes the track column.
- Native backup format version 4 writes `FiledUnder` on each disc.
- Native replacement import still accepts version 3 backups and converts legacy track-level `FiledUnder` values to the disc.
- Lotus Notes-compatible CSV replacement import maps `FiledAs` to disc `FiledUnder`.

## Phase 6 - Add Media And File Audio Metadata

Status: implemented.

Add disc-level media metadata.

Media enum as a drop-down box:

- `CD`
- `BluRay`
- `File`

Display text:

- `CD`
- `blu-ray`
- `file`

Default:

- new discs default to `CD`

When `Media` is `File`, show an additional editor section to the right of the Media/Label/Sound quality/Filed under section.

File format:

- `Lossless`
- `Lossy`

Default when switching to file:

- `Lossless`

Lossless fields:

- Sample rate: `44.1 kHz`, `48 kHz`, `88.2 kHz`, `96 kHz`, `176.4 kHz`, `192 kHz`, `300+ kHz`
- Bit depth: `16 bit`, `24 bit`, `32 bit`

Lossy fields:

- Codec: `MP3`, `AAC`, `M4A`, `Ogg Vorbis`, `Opus`, `WMA`, `<other>`
- Sample rate: `44.1 kHz`, `48 kHz`, `88.2 kHz`, `96 kHz`, `176.4 kHz`, `192 kHz`, `300+ kHz`
- Bit rate: `128 kbps`, `160 kbps`, `192 kbps`, `224 kbps`, `256 kbps`, `320 kbps`, `384 kbps`, `500+ kbps`

Rules:

- If `Media` changes from `File` back to `CD` or `BluRay`, clear file-only fields.
- If `Media` changes to `File`, set `Format` to `Lossless` by default and leave the other file fields blank.

Migration inference:

- Existing discs whose notes indicate `download` or `FLAC` should be marked as `File`.
- Those inferred file entries should default to `Lossless`.
- Scan both Disc notes and Music notes for inference.

Implemented notes:

- `Disc.Media` and file-audio metadata are now disc-level domain, persistence, editor, validation, query, and backup fields.
- Native backup format version 5 writes media and file metadata on discs.
- Native JSON replacement/import honors explicit `Media` values from the file. Missing or blank `Media` is the only case where `download`/`FLAC` notes inference can mark a disc as `File` + `Lossless`.
- Lotus Notes-compatible CSV replacement import supports an optional `media` column. If present and non-blank, the value wins over notes inference; if absent or blank, legacy inference may still apply.
- Export omits file-audio fields for non-file discs and omits lossy/lossless-specific fields that do not apply.

## Phase 7 - Rename Classic To Classical

Status: implemented.

Rename the existing `Classic` category to `Classical` in both UI and data.

This is intentionally later in the plan because view/category names are persisted keys and the native export/import path should exist first.

Required areas:

- data enum/value migration
- navigation catalog
- view projection
- view names and persisted UI state compatibility
- documentation
- tests

Important caution:

- Renaming categories can affect persisted selected view and column width keys. Plan a compatibility/migration approach before implementation.

Implemented notes:

- `TrackGenre.Classic` is renamed to `TrackGenre.Classical`; new saves and native exports write `Classical`.
- Native JSON, CSV, editor input, and EF materialization accept both `Classic` and `Classical`, converting them to `Classical`.
- No SQL migration converts existing rows in place; full replacement import is the intended data refresh path for this change.
- Existing selected-view and column-width settings for `Music: Classic` are mapped to `Music: Classical` when read.

## Verification Expectations

For each implementation phase:

- run `dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false`
- add or update focused tests for Application/Infrastructure behavior
- run relevant focused tests
- consider manual WPF checks for editor layout and Settings menu behavior

For export/import specifically:

- test export of a populated catalog
- test import into an empty database
- test replacement import over existing data
- test unsupported or malformed export file handling
- test preservation of disc numbers and next disc-number allocation

## Phase 8 - Remove inactive drop-down buttons and fix field traversal

Status: implemented.

When the Editor is in track-edit mode, a number of fields are inactive (because they are disc-level fields) but still show the drop-down button
in the UI. This is noisy and may even be confusing, so they should be removed.

Fields should be traversed in order, depending on the editor mode.

On "New disc" or "Edit disc":
* cursor starts in "Disc title". The "Disc title" is *not* pre-selected.
* traversal: Disc title -> Disc index -> Media -> "Filed under" -> Label -> Sound quality -> Genre -> Composed by -> Title -> Opus -> Conductor -> Orchestra -> Performed by -> Music notes -> Disc notes -> back to Disc title

On "New track" or when opening a track in track-edit mode:
* disc-level fields are skipped entirely and cannot be selected or traversed.
* the cursor starts in "Title" and the entire field is pre-selected.
* traversal: Title -> Opus -> Conductor -> Orchestra -> Performed by -> Music notes -> Disc notes -> Genre -> Composed by -> back to Title

For both modes, <shift-tab> should reverse the traversal order.

Implemented notes:

- Disabled combo boxes now hide their drop-down button in the shared editor combo template, so inactive disc-level selectors no longer look clickable in track-edit mode.
- The editor tab order now follows the phase traversal order from the focused starting field: disc fields first for disc-edit workflows, and title-forward track fields for track-edit workflows.
- Existing disabled disc-level editability rules are preserved; the change is visual/traversal polish rather than a persistence or ownership change.
