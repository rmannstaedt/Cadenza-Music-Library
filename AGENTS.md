# AGENTS.md

Read this file before making changes.

## Read First

- `.ai/context/architecture.md`
- `.ai/context/decisions.md`
- `.ai/context/progress.md`
- `.ai/context/HANDOFF.md`
- `docs/PROJECT_GUIDE.md`

## Skills

Use the skill files in `.ai/skills/` when the task matches:

- `.ai/skills/documentation-refresh.md`
- `.ai/skills/architecture-review.md`
- `.ai/skills/code-review.md`
- `.ai/skills/refactor-planning.md`
- `.ai/skills/handoff-generation.md`

## Guardrails

- Preserve MVVM + Clean/Layered Architecture and SOLID design principles as hard requirements.
- Prefer simple, small classes with one clear reason to change.
- Keep responsibilities explicit; do not let convenience code blur layer boundaries.
- Do not add abstractions for ceremony. Add them only when they clarify ownership, isolate dependencies, or remove real duplication.
- Domain depends on nothing.
- Application depends only on Domain.
- Infrastructure and Presentation may depend on Application and Domain.
- The WPF executable owns composition and WPF-specific mechanics.
- Do not put business logic or persistence logic in `MainWindow.xaml.cs`.
- Do not move EF, SQL Server, CSV import, or migrations out of Infrastructure.
- Do not move WPF/UI types into Domain or Application.
- Keep view/category names stable unless the user explicitly approves a rename; UI state and column widths use those names.

## Critical Invariants

- `Disc.Id` is the internal database primary key.
- `Disc.DiscIndex` is the required unique user-visible catalog identifier.
- Tracks reference `Disc.Id`, never `Disc.DiscIndex`.
- CSV import is seed/import input only; SQL Server is the persistence store.
- CSV source encoding is Windows-1252.

## Workflow

- Inspect current files before editing.
- Keep changes scoped.
- Prefer existing patterns over new abstractions.
- Before adding or moving code, identify which layer owns the responsibility.
- After changing code, check for design drift: dependency direction, class responsibility, MVVM boundaries, and business logic in WPF mechanics.
- Use `rg` for searching.
- Run `dotnet build MusicLibrary.slnx` after meaningful code changes.
- If the app is running and locks output DLLs, use:

```powershell
dotnet build MusicLibrary.csproj -p:OutDir=C:\Tmp\MusicLibraryBuild\
```

Documentation-only changes do not require a build.
