# Skill: Refactor Planning

Use this skill to evaluate and plan structural refactoring work before editing.

This skill is for diagnosis and planning. It should not edit code unless the user explicitly asks for implementation after the plan.

## When to Use

Use this skill when the code still works, but the current structure is making correct change harder than it should be.

Good triggers:

* A bug is obstinately persistent or keeps returning.
* A code review or architecture review indicates structural drift.
* Adding a feature requires changes in too many unrelated places.
* Ownership is unclear between layers, services, ViewModels, repositories, or WPF code-behind.
* Logic is duplicated in multiple places.
* A class or method has become a junk drawer for unrelated responsibilities.
* The obvious place to add new behavior feels wrong.
* Changing the code feels unusually risky because side effects are unclear.

Do not refactor merely because code is imperfect, long, or inelegant.

The goal is controlled structural debt reduction, not beautification.
Prefer the smallest safe refactor that restores clarity, ownership, or changeability.

## Read First

* `AGENTS.md`
* `.ai/context/architecture.md`
* `.ai/context/decisions.md`
* `.ai/context/progress.md`
* `.ai/standards/architecture-principles.md`
* `.ai/standards/coding-standards.md`

If the refactor touches WPF result-grid behavior, typed jump, scrolling, keyboard routing, tree hit testing, or column widths, also read:

* `.ai/standards/ui-mechanics.md`

## Planning Rules

* Preserve behavior unless the user explicitly asks for behavior change.
* First decide whether a refactor is actually justified; if not, recommend a normal fix or small cleanup instead.
* Identify current ownership before proposing moves.
* Prefer small, reversible steps.
* Keep layer boundaries intact.
* Add abstractions only when they clarify ownership or remove real duplication.
* State which SOLID pressure the refactor addresses, if any.
* Prefer composition and focused collaborators over broad inheritance.
* Keep ViewModels, Application services, Infrastructure services, and WPF mechanics separate.
* Identify verification after each step.
* Prefer incremental migration over large rewrites.
* Preserve existing user-visible behavior unless explicitly changing requirements.
* Call out architectural risks, uncertainty, and tradeoffs explicitly.
* Do not propose speculative abstractions.
* Do not turn temporary discomfort into a large redesign.
* Prefer refactors that make the next intended change safer or simpler.

## Output

Include:

* current problem
* why the current structure is causing friction
* whether refactoring is actually justified
* files/modules involved
* relevant ownership or layer-boundary concerns
* proposed refactor approach
* smallest safe refactor option
* steps in recommended order
* risks
* verification plan
* rollback considerations if relevant
* decisions needed from the user, if any

## If Refactoring Is Not Justified

Say so clearly.

Recommend one of:

* a normal bug fix
* a small local cleanup
* additional investigation
* code review
* architecture review
* no action
