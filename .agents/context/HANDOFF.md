# Handoff

We are continuing work on `D:\Visual Studio\MusicLibrary`.

This file should stay short. It is for restart context that is not already captured in formal docs.

## Current State

* No active implementation plan is underway.
* The durable architecture and ownership map live in `.agents/context/architecture.md`.
* Durable decisions live in `.agents/context/decisions.md`.
* Stable behaviour requirements live in `docs/business-rules.md`, `docs/ui-behaviour.md`, and `docs/quality-requirements.md`.
* The completed post-1.0 plans have been folded into durable docs and removed.
* User-deleted legacy screenshot assets are intentionally gone.

## Before Editing

Follow `AGENTS.md` for the read-first set and task-specific docs. Read `.agents/standards/ui-mechanics.md` before touching result-grid, navigation, typed-jump, keyboard routing, scrolling, column rebuilding, or column-width persistence.

## Current Watch Items

* Preserve MVVM and Clean/Layered Architecture boundaries.
* Keep repositories persistence-focused and keep browse-view projection rules out of Infrastructure.
* Keep WPF code-behind limited to WPF mechanics.
* Treat `Disc.Id`, `Disc.DiscIndex`, `Track.TrackIndex`, native backup identities, and view/category names as sharp-edged persistence/state concerns.
* Use focused review for the area touched by the next feature or bug fix.

## Verification Reminder

After meaningful code changes, run:

```powershell
dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
```

After behaviour or test changes, prefer:

```powershell
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj /nodeReuse:false -p:UseSharedCompilation=false
```

Documentation-only changes do not require a build unless source or project files changed.
