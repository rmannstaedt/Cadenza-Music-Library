# Architecture

MusicLibrary is a WPF .NET 10 desktop application using MVVM with Clean/Layered Architecture. The current direction is to keep business/application behavior out of WPF code while still allowing WPF-only mechanics to live in the composition-root executable.

## Layers

- `MusicLibrary.Domain`: domain entities and enums only. It has no dependencies on other solution projects.
- `MusicLibrary.Application`: use-case services, abstractions, DTOs/edit models, validation, options, and view projection rules. It depends on Domain.
- `MusicLibrary.Infrastructure`: EF Core SQL Server persistence, migrations, CSV import, repository implementations, and database migration. It depends on Application and Domain.
- `MusicLibrary.Presentation`: WPF/MVVM view models, commands, navigation catalog, grid layout rules, and UI state persistence. It depends on Application and Domain.
- `MusicLibrary`: WPF executable and composition root. It wires all layers and owns `App.xaml`, `MainWindow.xaml`, and WPF-only view mechanics in code-behind.

Dependency direction must stay one-way: Domain -> nowhere; Application -> Domain; Infrastructure/Presentation -> Application and Domain; WPF executable -> all layers for composition.

## Ownership Decisions

- `LibraryViewProjector` in Application owns persisted-domain to `LibraryViewRow` projection and user-visible view/filtering rules.
- `DiscRepository` in Infrastructure remains persistence-focused. Do not move UI grouping, display, or column layout rules into repositories.
- `LibraryBrowserViewModel` owns selected view, navigation tree state, search text, row loading, grouping, sorting, and selected row.
- `LibraryColumnLayoutViewModel` owns result-grid column visibility, order, widths, row indentation, and title header text.
- `LibraryGridLayout` centralizes result-grid layout policy.
- `JsonUserSettingsStore` persists UI state and column widths under `%APPDATA%\MusicLibrary`.
- `MainWindow.xaml.cs` may contain WPF-specific mechanics such as DataGrid column resize plumbing, keyboard routing, hit testing, scroll positioning, and double-click/Enter command routing. It must not contain business or persistence logic.

## View Model Shape

The main view model split is:

- `MainWindowViewModel`: coordination shell.
- `LibraryBrowserViewModel`: navigation, selected view, search, rows, grouping/sorting, selected row.
- `LibraryColumnLayoutViewModel`: result-grid column layout and persisted widths.
- `DiscEditorWorkspaceViewModel`: editor open/close, selected disc loading, edit/save/cancel commands.
- `DiscEditViewModel` and `TrackEditViewModel`: model-backed editor view models.

Accepted base classes are `ObservableObject` and `ModelBackedViewModel<TModel>`. Prefer composition over new broad base classes.

## Result View Mechanics

Result-grid behavior is deliberately row-oriented:

- `SelectionUnit` is full row.
- Cell focus rectangles are suppressed.
- Row headers are hidden.
- Header-click sorting is disabled; ordering belongs to ViewModel sort descriptions.
- Columns are rebuilt per selected view to avoid stale WPF `DataGridColumn` state leaking between views.
- Column virtualization is disabled because the app has few visible columns and virtualization caused stale/blank visuals when columns were dynamically rebuilt.
- Pixel scrolling is enabled to allow measured scroll positioning.

Column widths:

- Widths are saved per view key in `%APPDATA%\MusicLibrary\column-widths.json`.
- The JSON uses view/category names, so renaming views or categories can invalidate user settings.
- Widths below `LibraryGridLayout.MinimumStoredColumnWidth` are ignored.
- Reapply column widths on view change/startup, not in response to every layout property change; otherwise WPF resize gestures can be overwritten.

## Navigation Tree Mechanics

- The navigation tree is the source of selected views.
- Selecting a category selects and opens its default `index` child view.
- The selected tree row remains visibly selected when focus moves away.
- Tree rows are selected by row-position hit testing so users do not need to click exactly on text.

## Typed Jump Navigation

Typed jump is handled at the window level so it works after startup or after selecting a view, without requiring focus inside the result grid. It ignores text-entry controls such as Search boxes, editor text boxes, and combo boxes.

Current rules:

- Accept letters and digits only.
- Buffer typed characters until the user pauses for `max(500ms, Windows keyboard repeat delay)`.
- Do not jump until the wait time has passed.
- In grouped views, match from the top of the displayed rows against `LibraryViewRow.Category`.
- In flat views, match from the top of the displayed rows against the first visible column.
- In grouped views, positioning uses the measured previous-row algorithm: select/realize the previous displayed row when one exists, align it to the row viewport top using measured WPF visuals, update layout, repeat measurement, scroll down by the previous row's actual height, then select the matched row.
- If the matched row is the first displayed row, scroll to top and select it.

Important test cases for typed jump:

- Jump upward and downward.
- Jump to the first displayed category.
- Jump in `Music: Classic > composer`.
- Jump in nested grouped views such as `Music: Baroque > instrument`.
- Jump in flat views such as `Music: Modern > index`.
- Verify category/subcategory headers remain visible after grouped jumps.

## Persistence And Import

SQL Server is the persistence store. CSV import is seed/import input only. CSV source files are Windows-1252 encoded, semicolon-delimited, and quoted.

`Disc.Id` is the internal primary key. `Disc.DiscIndex` is the unique user-visible catalog number shown as `CD`. Tracks reference `Disc.Id`, not `Disc.DiscIndex`.

## Build And Verification

Preferred verification after meaningful changes:

```powershell
dotnet build MusicLibrary.slnx
```

If the app is running and locks output DLLs, build to a temporary output directory for compile verification:

```powershell
dotnet build MusicLibrary.csproj -p:OutDir=C:\Tmp\MusicLibraryBuild\
```

