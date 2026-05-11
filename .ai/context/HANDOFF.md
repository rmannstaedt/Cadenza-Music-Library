# Handoff

We are continuing work on `D:\Visual Studio\MusicLibrary`.

Read first:

- `AGENTS.md`
- `.ai/context/architecture.md`
- `.ai/context/decisions.md`
- `.ai/context/progress.md`
- `docs/PROJECT_GUIDE.md`

## Project Context

MusicLibrary is a WPF .NET 10 music library app using MVVM + Clean/Layered Architecture + SOLID.
The solution is split into Domain, Application, Infrastructure, Presentation, and WPF composition-root projects.

Preserve the architecture:

- Domain contains entities/enums only.
- Application owns abstractions, validation, DTOs/edit models, use-case services, and `LibraryViewProjector`.
- Infrastructure owns EF Core SQL Server persistence, migrations, CSV import, repository implementations, and database migration.
- Presentation owns WPF/MVVM view models, navigation catalog, result-grid layout policy, commands, and UI settings storage.
- The WPF executable owns composition and WPF-only mechanics in `App.xaml`, `MainWindow.xaml`, and `MainWindow.xaml.cs`.

## Current View-Handling State

- Selecting a navigation category opens its default `index` child view.
- Navigation rows have full-row click selection and remain visibly selected when focus moves away.
- Result-grid columns are rebuilt per selected view to avoid stale WPF `DataGridColumn` state.
- Result-grid column widths persist per view in `%APPDATA%\MusicLibrary\column-widths.json`.
- Header-click sorting is disabled; ViewModel sorting/grouping is authoritative.
- Result grid is row-selection oriented: full-row selection, no cell focus rectangle, no row headers.
- Keyboard navigation and typed jump are WPF mechanics in `MainWindow.xaml.cs`.
- Typed jump is handled at window level, except in text-entry controls.
- Typed jump buffers letters/digits and jumps after `max(500ms, Windows keyboard repeat delay)`.
- Grouped typed jump matches `LibraryViewRow.Category` from the top of displayed rows.
- Flat typed jump matches the first visible column from the top of displayed rows.
- Grouped jump positioning uses the measured previous-row algorithm so category/subcategory headers remain visible.

## WPF Pitfalls

- Do not reapply column widths on every `ColumnLayout` property change; it fights user resize.
- Do not rely on `ScrollIntoView` placement; it only guarantees visibility.
- Downward jumps may need a delayed dispatcher pass because virtualization/realization may not have completed.
- Avoid hardcoded header heights; measure realized WPF visuals where possible.
- Test both upward and downward typed jumps, first-category jumps, nested grouped views like `Music: Baroque > instrument`, and flat views like `Music: Modern > index`.

## Verification

After meaningful code changes, run:

```powershell
dotnet build MusicLibrary.slnx
```

If the app is running and locks output DLLs, use:

```powershell
dotnet build MusicLibrary.csproj -p:OutDir=C:\Tmp\MusicLibraryBuild\
```

Before editing, inspect current files because this repo has moved quickly.
