# AGENTS.md

Read this file before making changes.

## Core Documentation

Current architectural state:
- `.ai/context/architecture.md`

Current progress and active work:
- `.ai/context/progress.md`

Architecture and implementation decisions:
- `.ai/context/decisions.md`

Engineering standards:
- `.ai/standards/coding-standards.md`
- `.ai/standards/architecture-principles.md`
- `.ai/standards/ui-mechanics.md`

Operational skills:
- `.ai/skills/documentation-refresh.md`
- `.ai/skills/architecture-review.md`
- `.ai/skills/code-review.md`
- `.ai/skills/refactor-planning.md`

Human-facing documentation:
- `docs/PROJECT_GUIDE.md`

## Critical Architectural Rules

- Domain depends on nothing.
- Application depends only on Domain.
- Infrastructure and Presentation may depend on Application and Domain.
- WPF executable owns composition and WPF-specific mechanics.

Never introduce:
- Domain -> anything
- Application -> Infrastructure
- Application -> Presentation

## Critical Domain Invariants

- `Disc.Id` is the internal database PK.
- `Disc.DiscIndex` is the user-visible unique catalog identifier.
- Tracks reference `Disc.Id`, never `Disc.DiscIndex`.

## Critical UI Rules

- Navigation tree is the source of selected views.
- View ordering belongs to ViewModels, not WPF grid sorting.
- WPF mechanics may exist in `MainWindow.xaml.cs`.
- Business logic may not exist in WPF code-behind.

## Verification

Preferred verification after meaningful changes:

```powershell
dotnet build MusicLibrary.slnx
