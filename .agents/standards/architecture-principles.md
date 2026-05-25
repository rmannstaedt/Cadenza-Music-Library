# Architecture Principles

MVVM, Clean/Layered Architecture, and SOLID are hard requirements.

Favor simple, explicit ownership over clever abstractions.

This file defines stable architectural rules for MusicLibrary. Use it when making or reviewing changes that affect project structure, layer boundaries, ownership, dependencies, or long-term maintainability.

## Core Principles

* Preserve current user-visible behavior unless the user explicitly asks for behavior change.
* Keep ownership explicit.
* Keep dependencies flowing inward.
* Keep business/application behavior out of WPF mechanics.
* Prefer small, understandable classes over large clever abstractions.
* Prefer composition over inheritance.
* Add abstractions only when they clarify ownership, isolate dependencies, or remove real duplication.
* Do not introduce speculative architecture for hypothetical future requirements.
* Optimize for safe future change, not architectural ornamentation.

## SOLID In Practice

* Single Responsibility: each class has one clear reason to change.
* Open/Closed: add focused collaborators rather than editing unrelated behavior.
* Liskov Substitution: avoid inheritance unless substitution is valid.
* Interface Segregation: keep interfaces narrow and use-case oriented.
* Dependency Inversion: inner layers define contracts; outer layers implement details.

SOLID is a design tool, not a ceremony requirement.

Do not add interfaces, base classes, factories, or indirection unless they improve ownership, testability, dependency direction, or real duplication.

## Layering

Preserve dependency direction.

* `MusicLibrary.Domain` depends on nothing else in the solution.
* `MusicLibrary.Application` depends on Domain only.
* `MusicLibrary.Infrastructure` depends on Application and Domain.
* `MusicLibrary.Presentation` depends on Application and Domain.
* `MusicLibrary` is the WPF executable and composition root. It may reference all layers to wire the application together.

Do not introduce:

* Domain dependencies on other solution projects.
* Application dependencies on Infrastructure or Presentation.
* EF concerns into Domain or Application.
* SQL Server, migration, repository implementation, or CSV import details into Domain or Presentation.
* WPF/UI types into Domain or Application.
* Business logic into `MainWindow.xaml.cs`.

## Layer Responsibilities

### Domain

Domain owns:

* entities
* enums
* domain-level identity concepts

Domain should not own:

* persistence concerns
* EF annotations or SQL-specific behaviour unless explicitly reviewed
* WPF/UI concerns
* import mechanics
* view projection
* UI state

### Application

Application owns:

* use-case services
* abstractions/interfaces used by inner layers
* validation
* DTOs and edit models
* options
* view row projection rules via `LibraryViewProjector`

Application should not own:

* EF Core implementation details
* SQL Server details
* WPF controls or UI mechanics
* file-system-specific UI state storage

### Infrastructure

Infrastructure owns:

* EF Core SQL Server persistence
* migrations
* database migration
* repository implementations
* CSV import
* external persistence details

Infrastructure should keep repositories persistence-focused.

Do not move UI grouping, display, column layout, or WPF mechanics into repositories.

### Presentation

Presentation owns:

* MVVM view models
* commands
* navigation catalog
* layout policy
* UI state services
* presentation state

Presentation should not own:

* EF Core details
* SQL Server details
* WPF control mechanics that belong in the View/code-behind
* domain persistence implementation

### WPF Executable / Composition Root

The WPF executable owns:

* `App.xaml`
* `MainWindow.xaml`
* composition/root wiring
* WPF-only view mechanics in code-behind

`MainWindow.xaml.cs` may contain WPF-specific mechanics such as:

* keyboard routing
* hit testing
* DataGrid column plumbing
* scroll positioning
* dispatcher timing
* double-click and Enter routing
* visual tree measurement

`MainWindow.xaml.cs` must not contain:

* business rules
* persistence logic
* domain rules
* view projection rules
* repository logic
* import logic

## MusicLibrary Invariants

Preserve these unless the user explicitly approves a model change:

* `Disc.Id` is the internal database primary key.
* `Disc.DiscIndex` is the required unique user-visible catalog number shown as `CD`.
* `Disc.FiledUnder` is disc-level catalog metadata.
* `Disc.Media` and file-audio metadata are disc-level catalog metadata.
* Tracks reference `Disc.Id`, not `Disc.DiscIndex`.
* CSV import is seed/import input only.
* SQL Server is the persistence store.
* CSV source encoding is Windows-1252.
* CSV rows are semicolon-delimited and quoted.
* Unknown enum values are internal-only; UI should display blank instead of `Unknown` where appropriate.
* View/category names are persisted in UI state and column-width settings; rename carefully.

## View And Projection Ownership

* `LibraryViewProjector` owns persisted-domain to `LibraryViewRow` projection and user-visible view/filtering rules.
* `DiscRepository` owns persistence access, not display decisions.
* ViewModels own presentation state, commands, selected view state, row loading, grouping, sorting, and selected rows.
* `LibraryColumnLayoutViewModel` and related layout policy own result-grid column visibility, order, widths, indentation, and title header behavior.
* WPF code-behind may implement framework mechanics required to make the view behave correctly.

If a change feels like it belongs in more than one place, stop and identify the ownership before editing.

## Simplicity Rules

* Prefer small classes with explicit names.
* Prefer explicit orchestration over hidden magic.
* Prefer composition over inheritance.
* Prefer focused collaborators over broad base classes.
* Keep helper methods close to the behavior they support until repetition or ownership pressure justifies extraction.
* Review every new dependency for layer direction and responsibility drift.
* Do not introduce abstractions unless they clarify ownership, isolate dependencies, or remove real duplication.
* Do not split code only because a file is long; split when responsibilities or reasons to change diverge.
* Do not centralize unrelated behavior merely to reduce file count.
* Do not over-normalize architecture at the cost of understandability.

## Architectural Warning Signs

Watch for:

* a ViewModel gaining persistence knowledge
* a repository gaining display or grouping rules
* Application services referencing WPF types
* Domain types depending on infrastructure or presentation details
* `MainWindow.xaml.cs` gaining business/application decisions
* `LibraryViewProjector` accumulating unrelated rules without clear structure
* repeated logic appearing in multiple layers
* a change requiring edits in many unrelated files
* a bug recurring because ownership is unclear

When these appear, consider using:

* `architecture-review` skill from the global SKILLS repository
* `refactor-planning` skill from the global SKILLS repository

## Review Questions

Before making architecture-relevant changes, ask:

* Which layer owns this responsibility?
* Which direction should this dependency point?
* Is this a domain rule, application rule, presentation rule, persistence detail, or WPF mechanic?
* Does this abstraction clarify ownership or merely add ceremony?
* Does this change preserve user-visible behavior?
* Could this change break persisted UI state, import assumptions, or catalog identifiers?
* What verification would prove this change is safe?

## Escalation

Use the `architecture-review` skill when:

* layer boundaries may be drifting
* ownership is unclear
* a change touches multiple subsystems
* a large class or service may have multiple responsibilities
* you need a design sanity check before continuing

Use the `refactor-planning` skill when:

* architecture review finds structural drift
* a persistent bug suggests unclear ownership
* the current structure makes the next change harder than it should be
* a refactor may be needed, but the smallest safe approach is not obvious
