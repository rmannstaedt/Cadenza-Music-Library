# Progress

## Current State

The central result-view mechanics are in place and currently reported working:

- Category selection opens the default `index` child view.
- Navigation rows support full-row click selection.
- Selected navigation row remains visibly selected when focus moves away.
- Result-grid columns resize and persist widths.
- Result-grid columns are rebuilt per view.
- Header-click sorting is disabled.
- Row selection is full-row; cell focus rectangles and row headers are suppressed.
- Keyboard row/view navigation is implemented.
- Typed jump works after startup or after selecting a view without focusing the result grid.
- Typed jump works for grouped and flat views, with grouped positioning using measured previous-row anchoring.

## Recent UI Lessons

- WPF `DataGridColumn` state can leak between views if columns are mutated in place.
- Column width bindings/property-change reapplication can fight user resizing.
- `ScrollIntoView` does not control final placement.
- Grouped DataGrid views need careful scroll positioning because group headers are not data rows.
- Nested grouped views such as `Music: Baroque > instrument` are important regression tests.
- Downward typed jumps are more fragile than upward jumps because virtualization may not have completed.

## Current Documentation State

- Root agent entry: `AGENTS.md`
- Human guide: `docs/PROJECT_GUIDE.md`
- AI context: `.ai/context/`
- AI skills: `.ai/skills/`
- AI onboarding prompt: `.ai/prompts/onboarding.md`
- UI mechanics standard: `.ai/standards/ui-mechanics.md`

## Verification Notes

Use:

```powershell
dotnet build MusicLibrary.slnx
```

If the app is running and locks output DLLs:

```powershell
dotnet build MusicLibrary.csproj -p:OutDir=C:\Tmp\MusicLibraryBuild\
```

## Open Items

- No dedicated test project exists yet.
- Good first test targets remain:
  - `CsvMusicImportService`
  - `LibraryViewProjector`
  - `MusicLibraryValidation`
  - `JsonUserSettingsStore`
- Continue watching `MainWindow.xaml.cs` size. It is allowed to hold WPF mechanics, but mechanics should remain bounded and not turn into business logic.
