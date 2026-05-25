# AGENTS.md

Read this file before making changes.

This repository uses documentation under `docs/` as the baseline source of truth. The `.agents/` directory, when present,
provides additional context, standards, prompts, and handoff material for AI-assisted work.

Reusable skills are not stored in this repository. Use the matching skills from the global SKILLS repository when a task calls for them.

Do not edit files before reading the relevant context.

## Read First

Always read:

* `README.md`
* `.agents/context/architecture.md`
* `.agents/context/decisions.md`
* `.agents/context/progress.md`
* `.agents/context/HANDOFF.md`
* `.agents/standards/architecture-principles.md`
* `.agents/standards/coding-standards.md`
* `docs/PROJECT_GUIDE.md`

If the task touches WPF result-grid behaviour, navigation tree behaviour, typed jump, keyboard routing, scrolling, column rebuilding, or column-width persistence, also read:

* `.agents/standards/ui-mechanics.md`

## Skills

Use the matching skill from the global SKILLS repository when the task matches:

* `documentation-refresh` — update project documentation and context files.
* `architecture-review` — assess architecture, layering, ownership, or design drift.
* `code-review` — review changed code for bugs, regressions, edge cases, and verification gaps.
* `refactor-planning` — evaluate and plan a refactor before editing.
* `handoff-generation` — prepare continuation context for a later session.

## Guardrails

* Preserve MVVM + Clean/Layered Architecture and SOLID design principles as hard requirements.
* Preserve existing user-visible behaviour unless the user explicitly asks to change it.
* Prefer simple, small classes with one clear reason to change.
* Keep responsibilities explicit; do not let convenience code blur layer boundaries.
* Do not add abstractions for ceremony. Add them only when they clarify ownership, isolate dependencies, or remove real duplication.
* Prefer composition over inheritance.
* Keep comments selective and useful; explain non-obvious intent, framework pitfalls, invariants, and boundaries rather than obvious code.

## Layer Rules

* Domain depends on nothing.
* Application depends only on Domain.
* Infrastructure and Presentation may depend on Application and Domain.
* The WPF executable owns composition and WPF-specific mechanics.
* Do not put business logic or persistence logic in `MainWindow.xaml.cs`.
* Do not move EF, SQL Server, CSV import, or migrations out of Infrastructure.
* Do not move WPF/UI types into Domain or Application.
* Keep repositories persistence-focused.
* Keep view projection rules out of repositories.

## Critical Invariants

* `Disc.Id` is the internal database primary key.
* `Disc.DiscIndex` is the required unique user-visible catalog identifier.
* `Disc.FiledUnder` is disc-level catalog metadata.
* `Disc.Media` and file-audio metadata are disc-level catalog metadata.
* Tracks reference `Disc.Id`, never `Disc.DiscIndex`.
* CSV import is seed/import input only; SQL Server is the persistence store.
* CSV source encoding is Windows-1252.
* CSV rows are semicolon-delimited and quoted.
* Unknown enum values are internal-only; UI should display blank instead of `Unknown` where appropriate.
* View/category names are persisted keys for UI state and column widths; rename only with explicit approval.

## Workflow

* Inspect current files before editing.
* Keep changes scoped.
* Prefer existing patterns over new abstractions.
* If application development work is blocked or constrained by sandboxing, NuGet/network access, file permissions, process access, or similar restrictions, ask for the needed access when there is a valid project reason rather than silently skipping, weakening, or working around the task. The project owner will usually grant reasonable access requests.
* Before adding or moving code, identify which layer owns the responsibility.
* After changing code, check for design drift: dependency direction, class responsibility, MVVM boundaries, and business logic in WPF mechanics.
* Use `rg` for searching.
* Do not modify generated build output.
* Do not change C# source code during documentation-only tasks unless explicitly asked.
* Run `dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false` after meaningful code changes.
* When running tests, prefer `dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj /nodeReuse:false -p:UseSharedCompilation=false` to avoid lingering MSBuild/Roslyn processes.
* After full or UI test runs, check for leftover `dotnet`, `MusicLibrary`, and `VBCSCompiler` processes; stop only processes clearly created by the build/test run.
* Documentation-only changes do not require a build unless source files or project files were changed.

If the app is running and locks output DLLs, use:

```powershell
dotnet build MusicLibrary.csproj -p:OutDir=C:\Tmp\MusicLibraryBuild\ /nodeReuse:false -p:UseSharedCompilation=false
```

## Output Expectations

When completing work, summarize:

* what changed
* why it changed
* verification performed or skipped
* risks or follow-up work, if any
