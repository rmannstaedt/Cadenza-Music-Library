# Skill: Refactor Planning

Use when asked to plan a refactor before editing.

## Read First

- `.ai/context/architecture.md`
- `.ai/context/decisions.md`
- `.ai/context/progress.md`
- `.ai/standards/architecture-principles.md`

## Planning Rules

- Preserve behavior unless the user explicitly asks for behavior change.
- Identify current ownership before proposing moves.
- Prefer small, reversible steps.
- Keep layer boundaries intact.
- Add abstractions only when they clarify ownership or remove real duplication.
- State which SOLID pressure the refactor addresses, if any.
- Prefer composition and focused collaborators over broad inheritance.
- Keep ViewModels, Application services, Infrastructure services, and WPF mechanics separate.
- Identify verification after each step.

## Output

Include:

- current problem
- files/modules involved
- proposed steps
- risks
- verification plan
- decisions needed from the user, if any
