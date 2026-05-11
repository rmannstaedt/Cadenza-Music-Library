# Architecture Principles

MVVM, Clean/Layered Architecture, and SOLID are hard requirements. Favor simple, explicit ownership over clever abstractions.

## SOLID In Practice

- Single Responsibility: each class has one clear reason to change.
- Open/Closed: add focused collaborators rather than editing unrelated behavior.
- Liskov Substitution: avoid inheritance unless substitution is valid.
- Interface Segregation: keep interfaces narrow and use-case oriented.
- Dependency Inversion: inner layers define contracts; outer layers implement details.

## Layering

- Preserve dependency direction.
- Keep Domain dependency-free.
- Keep Application independent from Infrastructure and Presentation.
- Keep Infrastructure responsible for EF Core, SQL Server, migrations, CSV import, repositories, and database migration.
- Keep Presentation responsible for MVVM view models, commands, navigation/layout helpers, and UI settings persistence.
- Keep WPF code-behind limited to WPF mechanics.
- Keep repository interfaces persistence-neutral.
- Keep `DiscRepository` persistence-focused.
- Keep `LibraryViewProjector` as the owner of view row projection rules.
- Treat view/category names as persisted keys.
- Keep ViewModels responsible for presentation state and commands.
- Keep Views/code-behind responsible for WPF mechanics only.

## Simplicity Rules

- Prefer small classes with explicit names.
- Prefer composition over inheritance.
- Do not introduce abstractions unless they clarify ownership, isolate dependencies, or remove real duplication.
- Keep helper methods close to the behavior they support until repetition or ownership pressure justifies extraction.
- Review every new dependency for layer direction and responsibility drift.

Do not introduce:

- Domain dependencies on other solution projects.
- Application dependencies on Infrastructure or Presentation.
- EF concerns into Domain or Application.
- WPF/UI types into Domain or Application.
- Business logic into `MainWindow.xaml.cs`.
