# MusicLibrary

MusicLibrary is a WPF .NET 10 desktop application for managing a large personal music catalog, including classical and modern music.

The project is being developed toward MVVM + Clean/Layered Architecture with clear separation between domain entities, application/use-case logic, infrastructure/persistence, presentation view models, and WPF composition.

## Repository Structure

- `Domain/` / `MusicLibrary.Domain`: entities and enums.
- `Application/` / `MusicLibrary.Application`: abstractions, use cases, validation, DTOs, edit models, and view projection.
- `Infrastructure/` / `MusicLibrary.Infrastructure`: EF Core SQL Server persistence, migrations, CSV import, and repositories.
- `Presentation/` / `MusicLibrary.Presentation`: MVVM view models, commands, navigation/layout helpers, and UI settings storage.
- Root WPF executable / `MusicLibrary`: `App.xaml`, `MainWindow.xaml`, composition root, and WPF-only mechanics.
- `.ai/`: agent support context, decisions, progress, skills, prompts, and standards.
- `docs/`: human-facing project documentation.

## Documentation

- `docs/PROJECT_GUIDE.md`: human-facing project guide.
- `AGENTS.md`: concise agent entry point.
- `.ai/context/architecture.md`: architecture summary.
- `.ai/context/decisions.md`: decision notes.
- `.ai/context/progress.md`: current progress.
- `.ai/context/HANDOFF.md`: continuation handoff.

## Build

```powershell
dotnet build MusicLibrary.slnx
```
