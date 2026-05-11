# Handoff

We are continuing work on `D:\Visual Studio\MusicLibrary`.

This file is a concise continuation context for future Codex sessions. It should preserve current working state, important warnings, and immediate next actions without duplicating the full architecture or standards documentation.

## Read First

Read these before editing:

* `AGENTS.md`
* `README.md`
* `.ai/context/architecture.md`
* `.ai/context/decisions.md`
* `.ai/context/progress.md`
* `.ai/standards/architecture-principles.md`
* `.ai/standards/coding-standards.md`
* `docs/PROJECT_GUIDE.md`

If the task touches WPF result-grid behavior, navigation tree behavior, typed jump, keyboard routing, scrolling, column rebuilding, or column-width persistence, also read:

* `.ai/standards/ui-mechanics.md`

## Project Context

MusicLibrary is a WPF .NET 10 desktop application for managing a personal music catalog with both classical and modern music.

The app uses:

* MVVM
* Clean/Layered Architecture
* SOLID design principles
* SQL Server persistence through EF Core
* WPF-specific mechanics in the composition-root executable

The solution is split into:

* `MusicLibrary.Domain`
* `MusicLibrary.Application`
* `MusicLibrary.Infrastructure`
* `MusicLibrary.Presentation`
* `MusicLibrary`

Preserve dependency direction and ownership:

* Domain contains entities/enums only.
* Application owns abstractions, validation, DTOs/edit models, use-case services, and `LibraryViewProjector`.
* Infrastructure owns EF Core SQL Server persistence, migrations, CSV import, repository implementations, and database migration.
* Presentation owns WPF/MVVM view models, navigation catalog, result-grid layout policy, commands, and UI settings storage.
* The WPF executable owns composition and WPF-only mechanics in `App.xaml`, `MainWindow.xaml`, and `MainWindow.xaml.cs`.

## Current Working State

The project has been reorganized to use a clearer AI-support structure:

* `.ai/context/` contains architecture memory, decisions, progress, and handoff context.
* `.ai/skills/` contains reusable operational workflows.
* `.ai/standards/` contains architecture, coding, and UI mechanics standards.
* `.ai/prompts/` contains onboarding prompts.
* `docs/` contains human-facing project documentation.
* `AGENTS.md` remains the concise agent entry point.
* `README.md` remains the human-facing repository entry point.

Current important context files:

* `.ai/context/architecture.md`
* `.ai/context/decisions.md`
* `.ai/context/progress.md`
* `.ai/context/HANDOFF.md`

Current important standards:

* `.ai/standards/architecture-principles.md`
* `.ai/standards/coding-standards.md`
* `.ai/standards/ui-mechanics.md`

Current skills:

* `.ai/skills/documentation-refresh.md`
* `.ai/skills/architecture-review.md`
* `.ai/skills/code-review.md`
* `.ai/skills/refactor-planning.md`
* `.ai/skills/handoff-generation.md`

## Current View-Handling State

The current WPF result-view behavior is intentional and should not be casually simplified.

Important points:

* Selecting a navigation category opens its default `index` child view.
* Navigation rows have full-row click selection and remain visibly selected when focus moves away.
* Result-grid columns are rebuilt per selected view to avoid stale WPF `DataGridColumn` state.
* Result-grid column widths persist per view in `%APPDATA%\MusicLibrary\column-widths.json`.
* Header-click sorting is disabled; ViewModel sorting/grouping is authoritative.
* Result grid is row-selection oriented: full-row selection, no cell focus rectangle, no row headers.
* Keyboard navigation and typed jump are WPF mechanics in `MainWindow.xaml.cs`.
* Typed jump is handled at window level, except in text-entry controls.
* Typed jump buffers letters/digits and jumps after `max(500ms, Windows keyboard repeat delay)`.
* Grouped typed jump matches `LibraryViewRow.Category`.
* Flat typed jump matches the first visible column.
* Grouped jump positioning uses measured previous-row anchoring so category/subcategory headers remain visible.

For detailed WPF rules, pitfalls, and manual test cases, read:

* `.ai/standards/ui-mechanics.md`

## Known Pitfalls

Preserve these lessons:

* Do not reapply column widths on every `ColumnLayout` property change; it fights user resize.
* Do not rely on `ScrollIntoView` placement; it only guarantees visibility.
* Downward jumps may need a delayed dispatcher pass because virtualization/realization may not have completed.
* Avoid hardcoded header heights; measure realized WPF visuals where possible.
* Treat view/category names as persisted keys.
* Do not move business rules, filtering, projection, persistence, import, or validation into WPF code-behind.

## Immediate Next Actions

Before editing:

1. Read the files listed in this handoff.
2. Inspect the current repository state; this repo has moved quickly.
3. Confirm whether the requested task is documentation, review, refactor planning, code review, or implementation.
4. Use the matching skill file from `.ai/skills/` when appropriate.

If continuing documentation cleanup, likely next checks are:

* ensure `AGENTS.md`, `README.md`, and `docs/PROJECT_GUIDE.md` reference the new `.ai/` structure consistently
* ensure stale references to `documentation/` or old handoff paths are removed
* ensure `.ai/context/progress.md` reflects current state
* ensure `.ai/context/HANDOFF.md` remains concise and does not become a history dump

## Verification

After meaningful code changes, run:

```powershell
dotnet build MusicLibrary.slnx
```

If the app is running and locks output DLLs, use:

```powershell
dotnet build MusicLibrary.csproj -p:OutDir=C:\Tmp\MusicLibraryBuild\
```

Documentation-only changes do not require a build unless source files or project files were changed.

## Session Start Instruction

At the start of a future session, summarize what you understand before editing anything.
