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
- BR-03.3 When a new disc is saved, it receives a new positive disc number which is an increment of the highest existing disc number in the database.

## BR-04 — A disc must have a title

- BR-04.1 The disc title is a required field for saving a disc record. It cannot be empty.

## BR-05 — A disc must contain at least one track

- BR-05.1 A disc cannot be saved without at least one track associated with it.

## BR-06 — A track must belong to a disc

- BR-06.1 A track cannot be saved without being associated with a disc.

## BR-07 — A track must have a title and genre to be saved

- BR-07.1 A track cannot be saved without a track title, which cannot be blank.
- BR-07.2 A track must have a valid genre before it can be saved.

## BR-08 — Selection edits save as one operation

- BR-08.1 When multiple selected tracks are edited together, the selected track updates, related disc metadata updates, and any newly-created destination disc are persisted as a single operation.
- BR-08.2 If any part of a selection edit save fails, no partial selection edit changes should remain saved.
