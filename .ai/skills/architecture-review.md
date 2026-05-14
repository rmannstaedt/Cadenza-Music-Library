# Skill: Architecture Review

Use this skill to assess architecture, boundaries, layering, ownership, dependency direction, and possible design drift.

This skill is diagnostic. It should identify architectural risks and recommend next steps, but it should not edit code unless the user explicitly asks for implementation work.

## When to Use

Use this skill when you want to know whether the current design is still sound.

Good triggers:

* A major feature has just been added.
* Several small changes have accumulated and may have caused design drift.
* A planned feature will touch multiple layers or subsystems.
* Ownership is unclear between Domain, Application, Infrastructure, Presentation, or the WPF executable.
* A ViewModel, service, repository, projector, or code-behind file is becoming large or difficult to reason about.
* Business logic may be leaking into WPF code-behind.
* Persistence or EF concerns may be leaking into Application or Domain.
* UI mechanics may be leaking into Application or Domain.
* A bug suggests unclear ownership, duplicated logic, or hidden coupling.
* Before deciding whether to run the refactor-planning skill.

Do not use this skill for every small edit.
For small local changes, use code review or normal verification instead.

## Read First

* `.ai/context/architecture.md`
* `.ai/context/decisions.md`
* `.ai/context/progress.md`
* `.ai/standards/architecture-principles.md`
* `docs/PROJECT_GUIDE.md`

## Review Focus

Assess:

* SOLID adherence:

  * single responsibility
  * narrow interfaces
  * valid inheritance/substitution
  * dependency inversion
  * abstractions that clarify rather than obscure

* Dependency direction between projects.
* Whether Domain remains free of external dependencies.
* Whether Application remains independent of Infrastructure and Presentation.
* Whether business logic is leaking into WPF code-behind.
* Whether persistence or EF concerns are leaking into Application or Domain.
* Whether UI mechanics are leaking into Application or Domain.
* Whether repository responsibilities are expanding beyond persistence.
* Whether ViewModels are accumulating application, persistence, or WPF mechanics responsibilities.
* Whether `LibraryViewProjector` is accumulating view rules that may need strategy extraction.
* Whether `MainWindow.xaml.cs` remains limited to WPF-specific mechanics.
* Whether abstractions reduce real duplication or only add ceremony.
* Whether naming and project structure still make ownership clear.
* Whether the design remains understandable, explicit, and changeable.

## Severity Levels

Classify findings as:

* **Critical** — violates architecture boundaries, risks data correctness, or strongly threatens future change.
* **High** — significant design drift or unclear ownership that should be addressed soon.
* **Medium** — maintainability concern, duplication, or growing responsibility that should be watched or planned.
* **Low** — minor cleanup, naming, documentation, or style concern.

Do not inflate severity.
If something is acceptable but worth monitoring, mark it as Medium or Low.

## Review Rules

* Lead with the most important risks.
* Use concrete file and symbol references.
* Distinguish confirmed issues from suspicions.
* Do not recommend broad rewrites unless clearly justified.
* Prefer small, incremental corrections.
* Preserve current user-visible behavior unless the user explicitly wants behavior changes.
* Call out tradeoffs and uncertainty.
* If a refactor appears justified, recommend running the refactor-planning skill before editing.
* If the architecture is acceptable, say so clearly.

## Output

Include:

* executive summary
* findings grouped by severity, with concrete file/symbol references where possible
* for each finding, identify whether it should be: documented only, tested, code-reviewed, refactor-planned, or fixed immediately
* concrete file/symbol references
* rationale
* recommended next changes
* whether refactor planning is warranted
* whether the architecture is currently acceptable
* open questions

Do not edit any files yet.
