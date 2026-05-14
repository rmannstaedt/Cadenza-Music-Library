# MusicLibrary

MusicLibrary is a WPF .NET 10 desktop application for managing a large personal music catalog, including classical and modern music.

The project is being developed toward MVVM + Clean/Layered Architecture with clear separation between domain entities, application/use-case logic, infrastructure/persistence, presentation view models, and WPF composition.

## Repository Structure

* `Domain/` / `MusicLibrary.Domain`: entities and enums.
* `Application/` / `MusicLibrary.Application`: abstractions, use cases, validation, DTOs, edit models, and view projection.
* `Infrastructure/` / `MusicLibrary.Infrastructure`: EF Core SQL Server persistence, migrations, CSV import, and repositories.
* `Presentation/` / `MusicLibrary.Presentation`: MVVM view models, commands, navigation/layout helpers, and UI settings storage.
* Root WPF executable / `MusicLibrary`: `App.xaml`, `MainWindow.xaml`, composition root, and WPF-only mechanics.
* `MusicLibrary.Tests/`: xUnit, FluentAssertions, FlaUI UI automation, and performance smoke tests.
* `.ai/`: AI-assisted development context, decisions, progress, skills, prompts, and standards.
* `docs/`: human-facing project documentation.

## Documentation

Human-facing documentation:

* `docs/PROJECT_GUIDE.md`: project guide.

AI-assisted development documentation:

* `AGENTS.md`: concise agent entry point.
* `.ai/context/architecture.md`: current architecture summary.
* `.ai/context/decisions.md`: decision notes.
* `.ai/context/progress.md`: current progress.
* `.ai/context/HANDOFF.md`: continuation handoff.
* `.ai/standards/`: architecture, coding, and UI mechanics standards.
* `.ai/skills/`: reusable operational workflows.

Agents and AI coding tools should read `AGENTS.md` before making changes.

## Build

```powershell
dotnet build MusicLibrary.slnx
```

## Test

```powershell
dotnet test MusicLibrary.slnx
```

## Run

```powershell
dotnet run --project MusicLibrary.csproj
```

## Import

Run CSV replacement import:

```powershell
dotnet run --project MusicLibrary.csproj -- --replace-from-csv
```

Verify CSV import encoding:

```powershell
dotnet run --project MusicLibrary.csproj -- --verify-import-encoding
```
