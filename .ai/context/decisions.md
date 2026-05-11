# Decisions

## Layer Boundaries

- Domain stays dependency-free and contains entities/enums only.
- Application owns use-case abstractions, validation, DTOs/edit models, and `LibraryViewProjector`.
- Infrastructure owns EF Core, SQL Server, migrations, CSV import, repositories, and database migration.
- Presentation owns MVVM view models, commands, navigation catalog, grid layout policy, and UI settings storage.
- WPF executable owns composition and WPF-only mechanics.

Rationale: keeps business/application rules testable and prevents persistence/UI details from leaking inward.

## View Projection Belongs In Application

`LibraryViewProjector` owns the rules that turn persisted domain data into `LibraryViewRow` records.

Rationale: view projection rules are application behavior, not repository/persistence behavior.

## Result Grid Columns Are Rebuilt Per View

The result grid rebuilds its columns for each selected view instead of mutating one long-lived column set.

Rationale: WPF `DataGridColumn` objects retain visual/state details across visibility/order/width changes. Rebuilding avoids stale column state leaking between views.

Tradeoff: column creation is WPF code-behind mechanics. Layout policy still lives in Presentation through `LibraryColumnLayoutViewModel` and `LibraryGridLayout`.

## Column Width Persistence

Result-grid widths are persisted per view in `%APPDATA%\MusicLibrary\column-widths.json`.

Rules:

- Save usable absolute widths only.
- Ignore widths below `LibraryGridLayout.MinimumStoredColumnWidth`.
- Do not reapply persisted widths during every layout property change.

Rationale: broad reapplication fights WPF resize gestures and can prevent shrinking columns.

## Header Sorting Disabled

Result-grid header-click sorting is disabled.

Rationale: accidental header clicks during column resize changed ordering inside categories. View ordering belongs to `LibraryBrowserViewModel`.

## Result Grid Is Row-Oriented

The grid uses full-row selection, no row headers, and no cell focus rectangle.

Rationale: the app is a browsing/editing selector, not a spreadsheet. Cell focus was visually confusing and left stale focus rectangles.

## Navigation Category Opens Default Index View

Clicking a navigation category selects and opens that category's `index` child view.

Rationale: category nodes are meaningful navigation targets, and `index` is the default view.

## Typed Jump Navigation

Typed jump is handled at the window level, except in text-entry controls.

Rules:

- Buffer letters/digits.
- Jump only after `max(500ms, Windows keyboard repeat delay)`.
- Grouped views match `LibraryViewRow.Category`.
- Flat views match the first visible column.
- Grouped positioning uses measured previous-row anchoring so group headers remain visible.

Rationale: keyboard browsing should work after startup or after selecting a view without requiring an extra click in the result grid.

## WPF Scroll Positioning Must Be Measured

Do not rely on `ScrollIntoView` placement. It guarantees visibility, not top alignment.

Use measured realized visuals where possible:

- row viewport top
- realized anchor row position
- realized anchor row height

Downward jumps may require a delayed dispatcher pass because virtualization/realization may not have completed.

## Build Verification With Running App

When the running WPF app locks output DLLs, compile to a temporary output path:

```powershell
dotnet build MusicLibrary.csproj -p:OutDir=C:\Tmp\MusicLibraryBuild\
```

Rationale: this verifies compilation without requiring the user to close the running app.
