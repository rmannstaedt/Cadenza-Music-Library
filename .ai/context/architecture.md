# Architecture

MusicLibrary is a WPF .NET 10 desktop application using MVVM with Clean/Layered Architecture and SOLID design principles.

These are hard design requirements, not preferences. The project should stay simple, explicit, and resistant to design drift. Keep business/application behavior out of WPF code while allowing WPF-only mechanics in the composition-root executable.

## Design Principles

- Single Responsibility: each class should have one clear reason to change.
- Open/Closed: prefer adding focused behavior through existing extension points or small collaborators instead of editing unrelated responsibilities.
- Liskov Substitution: avoid broad base classes unless there is a true substitutable relationship.
- Interface Segregation: keep interfaces narrow and use-case focused.
- Dependency Inversion: inner layers define abstractions; outer layers implement details.
- MVVM: view models own presentation state and commands; views/code-behind own WPF mechanics only.
- Clean/Layered Architecture: dependencies point inward and ownership follows the layer boundaries.

Practical rule: before adding code, ask which layer owns the responsibility. If the answer is unclear, stop and clarify the design before implementing.

## Layers

- `MusicLibrary.Domain`: domain entities and enums only. No dependencies on other solution projects.
- `MusicLibrary.Application`: use-case services, abstractions, DTOs/edit models, validation, options, and view projection rules. Depends on Domain.
- `MusicLibrary.Infrastructure`: EF Core SQL Server persistence, migrations, CSV import, repository implementations, and database migration. Depends on Application and Domain.
- `MusicLibrary.Presentation`: WPF/MVVM view models, commands, navigation catalog, result-grid layout rules, and UI state persistence. Depends on Application and Domain.
- `MusicLibrary`: WPF executable and composition root. Wires all layers and owns `App.xaml`, `MainWindow.xaml`, and WPF-only view mechanics in code-behind.

Dependency direction:

- Domain -> nothing
- Application -> Domain
- Infrastructure -> Application, Domain
- Presentation -> Application, Domain
- WPF executable -> all layers for composition

## Ownership

- `LibraryViewProjector` in Application owns persisted-domain to `LibraryViewRow` projection and user-visible view/filtering rules.
- `DiscRepository` in Infrastructure remains persistence-focused. Do not put UI grouping, display, or column rules there.
- `LibraryBrowserViewModel` owns selected view, navigation tree state, search text, row loading, grouping, sorting, and selected row.
- `LibraryColumnLayoutViewModel` owns result-grid column visibility, order, widths, row indentation, and title header text.
- `LibraryGridLayout` centralizes result-grid layout policy.
- `JsonUserSettingsStore` persists UI state and column widths under `%APPDATA%\MusicLibrary`.
- `MainWindow.xaml.cs` may contain WPF-only mechanics such as DataGrid column resize plumbing, keyboard routing, hit testing, scroll positioning, and double-click/Enter command routing. It must not contain business or persistence logic.

## Anti-Drift Rules

- Do not use code-behind as a shortcut for business behavior.
- Do not put UI display rules in repositories.
- Do not put persistence details in Application.
- Do not put WPF types in Domain or Application.
- Do not create broad base view models for convenience.
- Do not split code into new services unless the service has a clear responsibility and stable boundary.
- Do not hide important behavior behind generic helpers when a small explicit class is clearer.

## View Model Shape

- `MainWindowViewModel`: coordination shell.
- `LibraryBrowserViewModel`: navigation, selected view, search, rows, grouping/sorting, selected row.
- `LibraryColumnLayoutViewModel`: result-grid column layout and persisted widths.
- `DiscEditorWorkspaceViewModel`: editor open/close, selected disc loading, edit/save/cancel commands.
- `DiscEditViewModel` and `TrackEditViewModel`: model-backed editor view models.

Accepted base classes:

- `ObservableObject`
- `ModelBackedViewModel<TModel>`

Prefer composition over broad base classes.

## Result View Mechanics

Result-grid behavior is row-oriented:

- Full-row selection.
- Cell focus rectangles suppressed.
- Row headers hidden.
- Header-click sorting disabled; ordering belongs to ViewModel sort descriptions.
- Columns rebuilt per selected view to avoid stale WPF `DataGridColumn` state leaking between views.
- Column virtualization disabled because dynamically rebuilt columns are few and stale virtualized visuals caused blank-grid bugs.
- Pixel scrolling enabled for measured scroll positioning.

Column widths:

- Stored per view key in `%APPDATA%\MusicLibrary\column-widths.json`.
- View/category names are part of persisted keys.
- Widths below `LibraryGridLayout.MinimumStoredColumnWidth` are ignored.
- Reapply widths on view change/startup only. Reapplying on every layout property change can overwrite user resize gestures.

## Navigation Tree Mechanics

- Navigation tree is the source of selected views.
- Selecting a category opens its default `index` child view.
- The selected tree row remains visibly selected when focus moves away.
- Tree rows are selected by row-position hit testing so users do not need to click exactly on text.

## Typed Jump Navigation

Typed jump is handled at window level so it works after startup or after selecting a view without focusing the result grid.
It ignores text-entry controls such as Search boxes, editor text boxes, and combo boxes.

Rules:

- Accept letters and digits only.
- Buffer typed characters until the user pauses for `max(500ms, Windows keyboard repeat delay)`.
- Do not jump until the wait time has passed.
- In grouped views, match from the top of displayed rows against `LibraryViewRow.Category`.
- In flat views, match from the top of displayed rows against the first visible column.
- In grouped views, positioning uses the measured previous-row algorithm:
  - select/realize the previous displayed row when one exists
  - align it to the row viewport top using measured WPF visuals
  - update layout
  - repeat measurement
  - scroll down by the previous row's actual height
  - select the matched row
- If the matched row is the first displayed row, scroll to top and select it.

Test typed jump with:

- upward and downward jumps
- first displayed category
- `Music: Classic > composer`
- nested grouped views such as `Music: Baroque > instrument`
- flat views such as `Music: Modern > index`
- category/subcategory header visibility after grouped jumps

## Persistence And Import

SQL Server is the persistence store. CSV import is seed/import input only. CSV source files are Windows-1252 encoded, semicolon-delimited, and quoted.

`Disc.Id` is the internal primary key. `Disc.DiscIndex` is the unique user-visible catalog number shown as `CD`. Tracks reference `Disc.Id`, not `Disc.DiscIndex`.

## Verification

Preferred build:

```powershell
dotnet build MusicLibrary.slnx
```

If the running app locks output DLLs:

```powershell
dotnet build MusicLibrary.csproj -p:OutDir=C:\Tmp\MusicLibraryBuild\
```
