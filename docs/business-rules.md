# MusicLibrary Business Rules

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
- BR-07.3 User-selectable track genres are fixed to this sorted list: `Baroque`, `Christmas`, `Classical`, `Classical Compilations`, `Ethnic`, `Folk`, `Gregorian`, `Heavy Metal`, `Jazz & Neo`, `Modern`, `Modern Compilations`, `Musical & Plays`, `Neoclassical`, `New Age`, `Russian`, `Singer-Songwriter`, `Sounds & Other`, and `Techno`.
- BR-07.4 The editor genre list and library navigation genre selectors must use matching user-facing genre names.

## BR-08 — Compound editor saves persist as one operation

- BR-08.1 When multiple selected tracks are edited together, the selected track updates, related disc metadata updates, and any newly-created destination disc are persisted as a single operation.
- BR-08.2 If any part of a selection edit save fails, no partial selection edit changes should remain saved.
- BR-08.3 When a new track is saved together with edited disc metadata, the disc update and track insert are persisted as a single operation.
- BR-08.4 If either part of that disc-and-new-track save fails, neither part remains saved.
- BR-08.5 When `Edit disc ID` moves existing tracks, the destination move, simultaneous track or disc-field edits, and deletion of any source disc left without tracks are persisted as one selection batch.

## BR-09 — Deletes are explicit and confirmed

- BR-09.1 Track deletes require explicit user confirmation.
- BR-09.2 Disc deletes require explicit user confirmation and delete all tracks on the disc.
- BR-09.3 If deleting selected tracks would leave a disc with no tracks, the confirmation must explicitly warn that the disc will also be deleted.
- BR-09.4 A normal application delete is permanent inside Music Library; deleted discs and tracks are not recoverable through the application UI.

## BR-10 — Disc-level catalog metadata stays on the disc

- BR-10.1 `Filed under` describes the catalog placement of a disc and is stored at disc level.
- BR-10.2 Media type is disc-level catalog metadata.
- BR-10.3 File-audio metadata such as format, sample rate, bit depth, codec, and bit rate applies only when the disc media type is `File`.
- BR-10.4 Selection edits may update disc-level metadata, but those updates are part of the same atomic save described in BR-08.

## BR-11 — Native backup is the preferred complete catalog interchange format

- BR-11.1 Native backups are versioned `.musiclibrary.json` files containing catalog data only, not local UI settings.
- BR-11.2 Native backups preserve `DiscIndex`, per-disc `TrackIndex`, disc and track timestamps, disc-level metadata, and catalog numbering state.
- BR-11.3 Complete replacement import may use a native JSON backup or supported legacy CSV file and replaces the SQL catalog as one deliberate operation.
- BR-11.4 Incremental import is native JSON only because it depends on stable `DiscIndex`, per-disc `TrackIndex`, and `LastModified` values.
- BR-11.5 Backup export completes a staged file before replacing the chosen destination, so a failed final write does not truncate an existing backup.

## BR-12 — Modification timestamps are persistence metadata

- BR-12.1 Discs and tracks have `LastModified` values stamped by persistence during normal saves.
- BR-12.2 Native backup restore and incremental import may preserve supplied `LastModified` values.
- BR-12.3 Incremental import applies only native backup rows that are new or newer than the matching SQL row.
- BR-12.4 Incremental import skips rows without `LastModified` before validation.

## BR-13 — Legacy import spellings are normalized

- BR-13.1 The user-facing and newly written genre name is `Classical`.
- BR-13.2 Import, editor input, and EF materialization accept legacy `Classic` values and normalize them to `Classical`.
