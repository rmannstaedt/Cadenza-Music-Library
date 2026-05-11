# MusicLibrary Project Guide

## Architecture Overview

MusicLibrary is a WPF .NET 10 desktop application using MVVM with Clean/Layered Architecture and SOLID design principles.

These are project requirements. Keep the design simple, explicit, and resistant to drift. Classes should have clear responsibilities, dependencies should point inward, and WPF mechanics should not become business logic.

For the current architecture decision summary, see `.ai/context/architecture.md`.

Projects:

- `MusicLibrary.Domain`: domain entities and enums only.
- `MusicLibrary.Application`: use-case services, abstractions, validation, options, and application DTOs.
- `MusicLibrary.Infrastructure`: EF Core SQL Server persistence, migrations, CSV import, repository implementation.
- `MusicLibrary.Presentation`: WPF view models, commands, UI state persistence, layout helpers.
- `MusicLibrary`: WPF executable and composition root. It wires dependencies and owns `App.xaml`, `MainWindow.xaml`, and code-behind for view-specific behavior.

Dependency direction:

- Domain depends on nothing else in the solution.
- Application depends on Domain.
- Infrastructure depends on Application and Domain.
- Presentation depends on Application and Domain.
- The WPF executable may reference all layers because it is the composition root.

## Coding Conventions

- Keep Domain persistence-agnostic. Do not add EF attributes or WPF/UI dependencies to Domain entities.
- Keep Application independent from Infrastructure and Presentation.
- Put repository interfaces and service abstractions in Application.
- Put EF Core, SQL Server, CSV parsing, migrations, and external implementation details in Infrastructure.
- Put WPF-specific types and view behavior in Presentation or the WPF executable.
- Prefer small, bounded classes with one clear reason to change.
- Prefer composition over inheritance unless shared behavior is concrete and narrow.
- Keep interfaces narrow and use-case focused.
- Add abstractions only when they clarify ownership, isolate dependencies, or remove real duplication.
- Before adding or moving code, identify which layer owns the responsibility.
- Use base classes sparingly. Current accepted base classes:
  - `ObservableObject` for property change notification.
  - `ModelBackedViewModel<TModel>` for editor view models that wrap Application edit models.

## Design Drift Checks

Before accepting a change, check:

- Does each changed class still have one clear reason to change?
- Did any dependency start pointing outward across the intended layer boundary?
- Did WPF code-behind gain business, validation, persistence, or projection logic?
- Did repositories gain UI grouping/display behavior?
- Did Application gain EF, SQL Server, WPF, or file-system UI state details?
- Did a new abstraction make the code simpler, or only more indirect?

## Important Invariants

- `Disc.Id` is the internal database primary key.
- `Disc.DiscIndex` is the required unique catalog number shown as `CD`.
- `Track.DiscId` references `Disc.Id`, not `Disc.DiscIndex`.
- Unknown enum values are internal only; UI should display blank instead of `Unknown`.
- CSV import is seed/import input only. SQL Server is the persistence store.
- CSV source encoding is Windows-1252.
- Modern music usually has one data row per CD.
- Classical music usually has track-level rows.
- The navigation tree is the source of selected views.
- The default experience is overview-first; the editor pane opens only via edit commands.

## Subsystem Summaries

### Domain

Contains:

- `Disc`
- `Track`
- `DiscQuality`
- `TrackGenre`

Domain currently uses simple entities. Avoid adding persistence or UI behavior here.

### Application

Contains:

- Service abstractions: repositories, import, database migration, query/edit services.
- DTOs and edit models.
- Validation.
- Import options.
- `LibraryViewProjector`, which turns persisted domain data into view rows.

Application owns view projection rules because those rules are business/application behavior, not SQL behavior.

### Infrastructure

Contains:

- `MusicLibraryDbContext`
- EF Core migrations.
- `DiscRepository`
- `CsvMusicImportService`
- EF database migrator.

`DiscRepository` should stay persistence-focused. Avoid putting UI grouping, column, or display rules here.

### Presentation

Contains:

- MVVM view models.
- UI commands.
- UI settings persistence.
- Grid layout and navigation catalog helpers.

Current main view model split:

- `MainWindowViewModel`: coordination shell.
- `LibraryBrowserViewModel`: navigation, selected view, search, rows, grouping.
- `LibraryColumnLayoutViewModel`: result grid column visibility, order, width, indentation.
- `DiscEditorWorkspaceViewModel`: editor open/close, selected disc loading, save/cancel/edit commands.

### WPF Executable

Contains:

- `App.xaml.cs`: dependency injection, configuration, startup import/migration flow.
- `MainWindow.xaml`: WPF view.
- `MainWindow.xaml.cs`: view-specific behavior such as window bounds, DataGrid column resize plumbing, double-click/Enter edit command routing.

Code-behind is acceptable for WPF-only view mechanics. It should not contain application logic.

## Current Result View Behavior

The left navigation tree is the source of selected views. Selecting a category opens its default `index` child view. The selected tree row remains visibly selected when focus moves away, and clicking the blank area of a tree row selects that row.

The result grid is row-oriented:

- Selection unit is full row.
- Cell focus rectangles and row headers are suppressed.
- Header-click sorting is disabled; sorting/grouping belongs to `LibraryBrowserViewModel`.
- Keyboard navigation scrolls or moves row selection depending on whether row-selection mode has started.
- Typed category jump is available at the window level unless focus is in a text-entry control.

Typed jump rules:

- Typed letters/digits are buffered until the user pauses for `max(500ms, Windows keyboard repeat delay)`.
- Grouped views match against `LibraryViewRow.Category`.
- Flat views match against the first visible column according to `LibraryColumnLayoutViewModel`.
- Grouped views position by anchoring the previous displayed data row, aligning it to the top through measured WPF visuals, then scrolling down by that row's measured height. This keeps category and subcategory headers visible.
- Flat views align the matched row itself.

Column behavior:

- Result grid columns are rebuilt for each selected view instead of mutating one long-lived set of WPF columns.
- Column order, visibility, default widths, row indentation, and title header text are Presentation concerns.
- Column width persistence uses `%APPDATA%\MusicLibrary\column-widths.json`.
- Saved widths below `LibraryGridLayout.MinimumStoredColumnWidth` are ignored.
- Column virtualization is disabled for the result grid because dynamically rebuilt view-specific columns are few and stale virtualized column visuals caused blank-grid bugs.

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

## Naming Rules

- Project names use `MusicLibrary.LayerName`.
- Application abstractions use interface names such as `IDiscRepository`, `IMusicLibraryQueryService`.
- WPF view models end in `ViewModel`.
- Application edit DTOs end in `Model`.
- View row DTOs should describe their view purpose, for example `LibraryViewRow`.
- Keep display/view names stable because UI state persistence uses category and view names.

## Dangerous Areas

- Do not delete layer `.csproj` files. Visual Studio and `MusicLibrary.slnx` depend on them.
- Do not let the root `MusicLibrary.csproj` compile layer source folders directly. It must exclude `Application`, `Domain`, `Infrastructure`, and `Presentation` from item globs.
- Be careful with `bin` and `obj` folders. They are generated and can be deleted, but source/project files in layer folders must remain.
- Be careful changing `DiscIndex`; it is user-visible and unique.
- Be careful changing CSV parsing; the source file uses Windows-1252 and semicolon-delimited quoted fields.
- Be careful changing view/category names; saved UI state and column widths use view keys.
- `LibraryViewProjector` contains important filtering/grouping rules for classical and modern views.

## Dependency Explanations

- EF Core and SQL Server packages belong in Infrastructure and the WPF executable composition root.
- Configuration and hosting packages are used by the WPF executable for startup wiring.
- Presentation uses WPF types and should not leak them into Application or Domain.
- `Microsoft.EntityFrameworkCore.Design` should not copy build host content files into the app output. The root project excludes `contentfiles` from its `IncludeAssets` to avoid `BuildHost-net472` and `BuildHost-netcore` folders appearing in output.

## Current Test Coverage

There are no dedicated test projects yet.

Good first test targets:

- `CsvMusicImportService`
- `LibraryViewProjector`
- `MusicLibraryValidation`
- UI state persistence in `JsonUserSettingsStore`
