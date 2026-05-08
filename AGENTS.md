# AGENTS.md

This file is the working guide for Codex and other coding agents in this repository. Read it before making changes. For broader human-facing documentation, also see `documentation/PROJECT_GUIDE.md`.

## Project Purpose

MusicLibrary is a WPF .NET 10 desktop application for managing a personal music library. The app is built around a large imported music catalog with both classical and modern music. It must support overview-first browsing, precise classical/modern views, and safe editing of persisted music metadata.

The project is being actively cleaned up toward MVVM + Clean/Layered Architecture + SOLID. Favor clarity, bounded classes, and separable responsibilities over fast local hacks.

## Architecture

The solution is split into five projects:

- `MusicLibrary.Domain`: entities and enums only.
- `MusicLibrary.Application`: abstractions, use-case services, validation, options, DTOs, and view projection rules.
- `MusicLibrary.Infrastructure`: EF Core SQL Server persistence, migrations, CSV import, repository implementation.
- `MusicLibrary.Presentation`: WPF/MVVM view models, UI commands, UI settings storage, navigation/layout helpers.
- `MusicLibrary`: WPF executable and composition root. Owns `App.xaml`, `MainWindow.xaml`, and view-specific code-behind.

Dependency direction:

- Domain depends on nothing else in the solution.
- Application depends on Domain.
- Infrastructure depends on Application and Domain.
- Presentation depends on Application and Domain.
- The WPF executable may reference all layers because it wires the application together.

Never introduce dependencies from Application to Infrastructure or Presentation. Never introduce dependencies from Domain to anything else.

## Current Design Shape

Main MVVM split:

- `MainWindowViewModel`: small coordination shell.
- `LibraryBrowserViewModel`: navigation tree, selected view, search text, row loading, grouping/sorting, selected row.
- `LibraryColumnLayoutViewModel`: result-grid column visibility, order, widths, and indentation.
- `DiscEditorWorkspaceViewModel`: editor open/close, selected disc loading, edit/save/cancel commands.
- `DiscEditViewModel` and `TrackEditViewModel`: model-backed editor view models.

Accepted base classes:

- `ObservableObject`: property-change notification.
- `ModelBackedViewModel<TModel>`: narrow helper for editor view models wrapping Application edit models.

Do not add broad base classes like `WorkspaceViewModelBase` unless there is a concrete, repeated behavior and a true “is a” relationship. Prefer composition.

## Important Invariants

- `Disc.Id` is the internal database primary key.
- `Disc.DiscIndex` is the required unique catalog number shown as `CD`.
- Tracks reference `Disc.Id`, not `Disc.DiscIndex`.
- Unknown enum values are internal only; UI displays blank instead of `Unknown`.
- CSV import is seed/import input only. SQL Server is the persistence store.
- CSV source encoding is Windows-1252.
- CSV rows are semicolon-delimited and quoted.
- Modern music usually has one data row per CD.
- Classical music usually has track-level rows.
- Navigation tree is the source of selected views.
- Default UI is overview-first; the editor pane opens only via edit commands.
- View/category names are persisted in UI state and column-width settings; rename carefully.

## Current View Rules

General `Music` views:

- `index`
- `artist`
- `conductor`
- `orchestra`

Classical categories:

- `Music: Baroque`
- `Music: Classic`
- `Music: Classic Compilations`
- `Music: Gregorian`

Classical view order:

- `index`
- `composer`
- `conductor`
- `orchestra`
- `artist`
- `instrument`
- `composer - opus`
- `composer - disc title`
- `composer - track title`

Modern categories:

- `Music: Christmas`
- `Music: Compilations`
- `Music: Ethnic`
- `Music: Folk`
- `Music: Heavy Metal`
- `Music: Jazz & Neo`
- `Music: Modern`
- `Music: Musical & Plays`
- `Music: Neoclassical`
- `Music: New Age`
- `Music: Russian`
- `Music: Singer-Songwriter`
- `Music: Sounds & Other`
- `Music: Techno`

Modern views:

- `index`
- `artist`

Filtering/category rules:

- Artist views should exclude empty/effectively unknown artists such as `(various)`, `<various>`, `(traditional)`, and `<traditional>`.
- Conductor views require a conductor.
- Orchestra views require an orchestra.
- Instrument views group by instrument only, with composer as subcategory.
- Avoid empty category headings.

## Persistence And Import

Infrastructure owns:

- `MusicLibraryDbContext`
- EF migrations
- `DiscRepository`
- `CsvMusicImportService`
- EF database migrator

`DiscRepository` should remain persistence-focused. Do not put UI grouping, column, or display rules there.

Application owns:

- view row projection via `LibraryViewProjector`
- validation
- use-case service orchestration
- repository and import abstractions

CSV supported fields include:

- `CDkey`
- `CDtitle`
- `composer`
- `opus`
- `title`
- `conductor`
- `orchestra`
- `artist`
- `genre`
- `FiledAs`
- `SoundQuality`
- `label`
- `media` ignored
- `owner` ignored
- `CDnotes`
- `notes`

## UI State

UI state is persisted in `%APPDATA%\MusicLibrary`.

Current persisted state:

- window size and position
- last selected view
- result-grid column widths

Window bounds must only be restored if the saved window rectangle is fully visible on the current virtual screen and meets minimum size requirements.

The result grid’s last visible column stretches to remaining width. Manually saved widths below the configured minimum are ignored.

## Build Commands

Build full solution:

```powershell
dotnet build MusicLibrary.slnx
```

Build executable project:

```powershell
dotnet build MusicLibrary.csproj
```

Run CSV replacement import:

```powershell
dotnet run --project MusicLibrary.csproj -- --replace-from-csv
```

Verify import encoding:

```powershell
dotnet run --project MusicLibrary.csproj -- --verify-import-encoding
```

EF migration example:

```powershell
dotnet tool run dotnet-ef migrations add MigrationName --project Infrastructure\MusicLibrary.Infrastructure.csproj --startup-project MusicLibrary.csproj --context MusicLibraryDbContext --output-dir Persistence\Migrations
```

EF database update:

```powershell
dotnet tool run dotnet-ef database update --project Infrastructure\MusicLibrary.Infrastructure.csproj --startup-project MusicLibrary.csproj --context MusicLibraryDbContext
```

## Dangerous Areas

- Do not delete layer `.csproj` files.
- Do not let root `MusicLibrary.csproj` compile layer source folders directly. It must exclude `Application`, `Domain`, `Infrastructure`, and `Presentation` from root item globs.
- Do not move EF logic into Application or Presentation.
- Do not move WPF/UI types into Domain or Application unless there is an explicit, reviewed reason.
- Be careful deleting `bin` and `obj`; generated folders are safe, but source/project files in layer folders are not.
- `BuildHost-net472` and `BuildHost-netcore` folders are generated from design-time content files and should not appear in source or output.
- Be careful changing view/category names because persisted UI state uses them.
- Be careful changing `DiscIndex`; it is unique, user-visible, and important to the catalog.
- `LibraryViewProjector` contains many user-visible filtering/grouping rules. Changes there require careful view checks.
- `MainWindow.xaml.cs` may contain WPF-only mechanics, but not business/application logic.

## Coding Practice

- Inspect current files before changing code. This project has moved quickly.
- Keep changes scoped.
- Preserve current behavior unless the user explicitly asks to change it.
- Prefer existing patterns and names.
- Keep classes small and bounded.
- Add abstractions only when they remove real duplication or clarify ownership.
- Use Application abstractions for cross-layer contracts.
- Keep repository interfaces persistence-neutral.
- Use structured parsing/APIs instead of ad hoc string manipulation where reasonable.
- Use `rg` for searching.
- Run `dotnet build MusicLibrary.slnx` after meaningful code changes.

## Testing Status

There is no dedicated test project yet.

Good first test targets:

- `CsvMusicImportService`
- `LibraryViewProjector`
- `MusicLibraryValidation`
- `JsonUserSettingsStore`

When adding tests, prefer a separate test project rather than embedding test helpers into production projects.

## Likely Next Work

Near-term likely product work:

- continue polishing result views and column behavior
- add create workflows for new CD/music
- improve editing UX and validation feedback
- add test coverage around import and view projection

Near-term architecture work:

- consider strategy classes for `LibraryViewProjector` if view rules keep expanding
- keep an eye on whether editor save/load should move from DTO-mapping repository methods toward aggregate-oriented repository methods
- centralize more grid sizing policy in `LibraryGridLayout` if column behavior grows more complex

## Tone And Collaboration

The user values careful, honest engineering judgment, clean architecture, and small understandable classes. Be direct about design concerns. Do not pretend something is SOLID if it is merely acceptable. Prefer fixing structural drift early rather than piling features onto a weakening design.
