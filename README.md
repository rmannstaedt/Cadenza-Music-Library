# MusicLibrary

MusicLibrary is a WPF .NET 10 desktop application for managing a large personal music catalog, including both classical and modern music collections.

The project is being developed toward MVVM + Clean/Layered Architecture with strong separation between:
- domain logic
- application/use-case logic
- infrastructure/persistence
- WPF presentation mechanics

## Repository Structure

- `MusicLibrary.Domain` — entities and enums
- `MusicLibrary.Application` — use cases, validation, projections, abstractions
- `MusicLibrary.Infrastructure` — EF Core persistence, import, repositories
- `MusicLibrary.Presentation` — MVVM view models and UI state
- `MusicLibrary` — WPF executable/composition root

## Documentation

Human-facing:
- `docs/PROJECT_GUIDE.md`

AI/project operational:
- `AGENTS.md`
- `.ai/context/architecture.md`
- `.ai/context/decisions.md`
- `.ai/context/progress.md`

## Build

```powershell
dotnet build MusicLibrary.slnx