# Skill: Code Review

Use this skill to review code changes for bugs, regressions, risky edge cases, missing verification, and local design problems.

This skill is diagnostic. It should review and report findings, not edit code, unless the user explicitly asks for fixes.

## When to Use

Use this skill after meaningful code changes, especially before committing.

Good triggers:

* Codex has changed one or more source files.
* A bug fix needs a sanity check.
* A feature touches multiple files.
* A change affects WPF interaction mechanics.
* A change affects persistence, import, validation, or view projection.
* A change affects user-visible behaviour.
* A risky area was modified, such as result-grid behaviour, typed jump, column widths, navigation, editor save/load, or EF/import logic.

For small documentation edits, trivial renames, or harmless formatting changes, this skill is usually unnecessary.

## Read First

* `AGENTS.md`
* `.ai/context/architecture.md`
* `.ai/context/decisions.md`
* `.ai/context/progress.md`
* `.ai/standards/architecture-principles.md`

If the change touches WPF result-grid mechanics, typed jump, keyboard routing, scrolling, or column widths, also read:

* `.ai/standards/ui-mechanics.md`

## Review Stance

Prioritize:

* bugs
* behavioral regressions
* risky edge cases
* missing verification
* architectural drift
* unclear ownership
* accidental behavior changes
* broken assumptions or invariants

Do not lead with a summary. Findings come first.

Avoid nitpicks unless they materially affect correctness, maintainability, or project conventions.

If no important issues are found, say so clearly and mention remaining verification gaps.

## MusicLibrary-Specific Checks

Check that:

* SOLID remains intact: small responsibilities, narrow interfaces, composition over unjustified inheritance.
* Layer dependencies remain valid.
* Domain remains dependency-free.
* Application does not depend on Infrastructure or Presentation.
* WPF code-behind contains mechanics only.
* SQL, EF, migration, repository, and import concerns remain in Infrastructure.
* View/category names are not renamed casually.
* `Disc.Id` remains the internal database primary key.
* `Disc.DiscIndex` remains the unique user-visible catalog number.
* Tracks reference `Disc.Id`, not `Disc.DiscIndex`.
* Unknown enum values remain internal-only and display as blank in the UI where appropriate.
* `LibraryViewProjector` changes preserve filtering, grouping, sorting, and display rules.
* Result-grid changes are checked across grouped and flat views.
* Typed jump changes are checked upward, downward, first-category, nested grouped, and flat cases.
* Column width changes do not fight user resize or persisted widths.
* UI state persistence remains safe across window/layout changes.
* New abstractions make ownership clearer or remove real duplication.
* New code does not introduce broad base classes without a concrete repeated behavior and valid “is a” relationship.

## Severity Levels

Classify findings as:

* **Critical** — likely bug, data loss/corruption risk, broken build, or serious architecture violation.
* **High** — probable behavioral regression, significant edge-case failure, or important boundary drift.
* **Medium** — maintainability problem, unclear ownership, missing verification, or plausible bug risk.
* **Low** — minor cleanup or convention issue worth fixing only if nearby.

Do not inflate severity.
Do not report purely subjective style preferences as findings.

## Review Rules

* Review the current diff by default unless the user specifies files or scope.
* Use concrete file and line references where possible.
* Distinguish confirmed problems from plausible risks.
* Preserve current user-visible behavior unless a behavior change was explicitly requested.
* Check whether verification was run or should be run.
* Prefer small targeted fixes over broad rewrites.
* If the issue is architectural rather than local, recommend running the architecture-review skill.
* If the issue suggests structural friction, recommend running the refactor-planning skill before editing.
* Do not propose speculative abstractions.

## Output

For each finding include:

* severity
* file and line
* problem
* likely impact
* suggested fix

Then include:

* verification status
* remaining test gaps
* whether architecture review or refactor planning is warranted

If no important issues are found, say so and mention any remaining test gaps.
