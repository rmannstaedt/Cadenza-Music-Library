# AGENTS.md

Read this file before making changes.

This repository uses documentation under `docs/` as the baseline source of truth. The `.agents/` directory, when present,
provides additional context, standards, prompts, and handoff material for AI-assisted work.

Reusable project skills are currently stored under `.agents/skills/`. Use the matching local skill when a task calls for it.

Do not edit files before reading the relevant context.

## Read First

Always read:

* `README.md`
* `.agents/context/architecture.md`
* `.agents/standards/architecture-principles.md`
* `.agents/standards/coding-standards.md`
* `docs/PROJECT_GUIDE.md`

Also read as needed:

* `.agents/context/decisions.md` when changing architecture, persistence, import/export, UI mechanics, business rules, or durable project direction.
* `.agents/context/progress.md` and `.agents/context/HANDOFF.md` when resuming interrupted work or when the current active state is unclear.
* `docs/business-rules.md`, `docs/ui-behaviour.md`, or `docs/quality-requirements.md` when changing related behaviour.

If the task touches WPF result-grid behaviour, navigation tree behaviour, typed jump, keyboard routing, scrolling, column rebuilding, column-width persistence, editor bindings, editable selector state, or record-to-record editor transitions, also read:

* `.agents/standards/ui-mechanics.md`

## Repository Layout

Open Cadenza Music Library.slnx at the root. Production projects are under src; the executable is src/Cadenza/Cadenza.csproj and the other layers are src/Domain, src/Application, src/Infrastructure, and src/Presentation. Tests live under tests/Cadenza.Tests. Shared Directory.Build.props and tool configuration stay at the root; publish/install artifacts stay under artifacts.

Executable views are in Windows and Controls; framework helpers are in Mechanics, Services, Configuration, and Startup. Keep App.xaml at its project root, preserve Cadenza namespaces and dependency direction, and use assembly-qualified icon resource paths from nested XAML.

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
* Run `dotnet build "Cadenza Music Library.slnx" /nodeReuse:false -p:UseSharedCompilation=false` after meaningful code changes.
* For the complete non-UI suite, use `dotnet test tests\Cadenza.Tests\Cadenza.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false` to avoid desktop interference and lingering MSBuild/Roslyn processes.
* Before running `Phase2WpfUiAutomationTests`, `Phase3PerformanceSmokeTests`, or an unfiltered test command that includes either collection, warn the project owner and wait until they confirm the computer is free. Desktop use can interfere with FlaUI input and focus.
* After full or UI test runs, check for leftover `dotnet`, `Cadenza`, and `VBCSCompiler` processes; stop only processes clearly created by the build/test run.
* Documentation-only changes do not require a build unless source files or project files were changed.

If the app is running and locks output DLLs, use:

```powershell
dotnet build src\Cadenza\Cadenza.csproj -p:OutDir=C:\Tmp\CadenzaBuild\ /nodeReuse:false -p:UseSharedCompilation=false
```

## Output Expectations

When completing work, summarize:

* what changed
* why it changed
* verification performed or skipped
* risks or follow-up work, if any
