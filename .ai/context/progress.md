# Progress

This file records current working state, recent discoveries, open items, and near-term follow-up work.

It should stay current and concise. Do not let it become a historical dump or a duplicate architecture document.

For stable architecture, see:

* `.ai/context/architecture.md`
* `.ai/standards/architecture-principles.md`

For detailed WPF mechanics and regression tests, see:

* `.ai/standards/ui-mechanics.md`

## Current State

The central result-view mechanics are in place and currently reported working:

* Category selection opens the default `index` child view.
* Navigation rows support full-row click selection.
* Selected navigation row remains visibly selected when focus moves away.
* Result-grid columns resize and persist widths.
* Result-grid columns are rebuilt per view.
* Header-click sorting is disabled.
* Row selection is full-row; cell focus rectangles and row headers are suppressed.
* Keyboard row/view navigation is implemented.
* Typed jump works after startup or after selecting a view without focusing the result grid.
* Typed jump works for grouped and flat views, with grouped positioning using measured previous-row anchoring.

## Current Documentation State

The repository now uses this documentation structure:

* `README.md`: human-facing repository entry point.
* `AGENTS.md`: concise agent entry point.
* `docs/PROJECT_GUIDE.md`: human-facing project guide.
* `.ai/context/architecture.md`: current architecture and ownership map.
* `.ai/context/decisions.md`: durable architectural and implementation decisions.
* `.ai/context/progress.md`: current working state and near-term follow-up.
* `.ai/context/HANDOFF.md`: continuation context for later sessions.
* `.ai/skills/`: reusable operational workflows.
* `.ai/standards/`: stable architecture, coding, and UI mechanics standards.
* `.ai/prompts/onboarding.md`: startup prompt for new Codex sessions.

Current skill files:

* `.ai/skills/documentation-refresh.md`
* `.ai/skills/architecture-review.md`
* `.ai/skills/code-review.md`
* `.ai/skills/refactor-planning.md`
* `.ai/skills/handoff-generation.md`

Current standards files:

* `.ai/standards/architecture-principles.md`
* `.ai/standards/coding-standards.md`
* `.ai/standards/ui-mechanics.md`

## Recent UI Lessons

* WPF `DataGridColumn` state can leak between views if columns are mutated in place.
* Column width bindings/property-change reapplication can fight user resizing.
* `ScrollIntoView` does not control final placement.
* Grouped DataGrid views need careful scroll positioning because group headers are not data rows.
* Nested grouped views such as `Music: Baroque > instrument` are important regression tests.
* Downward typed jumps are more fragile than upward jumps because virtualization may not have completed.
* Detailed WPF result-view lessons now live in `.ai/standards/ui-mechanics.md`.

## Current Open Items

* No dedicated test project exists yet.
* Good first test targets remain:

  * `CsvMusicImportService`
  * `LibraryViewProjector`
  * `MusicLibraryValidation`
  * `JsonUserSettingsStore`
* Continue watching `MainWindow.xaml.cs` size. It is allowed to hold WPF mechanics, but mechanics should remain bounded and must not turn into business logic.
* Continue watching `LibraryViewProjector` complexity. It owns view projection rules, but strategy extraction may become appropriate if unrelated rule clusters keep accumulating.
* Ensure old documentation paths such as `documentation/` or old handoff filenames are removed or redirected if still present.
* Keep `AGENTS.md`, `README.md`, `docs/PROJECT_GUIDE.md`, and `.ai/context/*` aligned as the documentation structure changes.

## Likely Near-Term Work

Likely product work:

* Continue polishing result views and column behavior.
* Add create workflows for new CD/music.
* Improve editing UX and validation feedback.

Likely architecture/documentation work:

* Use `.ai/skills/documentation-refresh.md` after meaningful changes.
* Use `.ai/skills/code-review.md` after Codex changes code.
* Use `.ai/skills/architecture-review.md` if layer ownership or design drift becomes unclear.
* Use `.ai/skills/refactor-planning.md` before structural refactors.
* Use `.ai/skills/handoff-generation.md` before pausing work or switching tasks.

## Verification Notes

After meaningful code changes, run:

```powershell
dotnet build MusicLibrary.slnx
```

If the app is running and locks output DLLs, use:

```powershell
dotnet build MusicLibrary.csproj -p:OutDir=C:\Tmp\MusicLibraryBuild\
```

Documentation-only changes do not require a build unless source files or project files were changed.
