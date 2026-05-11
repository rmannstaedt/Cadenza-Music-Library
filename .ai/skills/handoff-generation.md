# Skill: Handoff Generation

Use this skill to prepare concise continuation context for a later development session.

This skill creates or refreshes `.ai/context/HANDOFF.md`.

It should preserve the current working state, immediate next actions, and important warnings without copying long chat history or bloating the project documentation.

## When to Use

Use this skill:

* before ending a meaningful development session
* before switching tasks
* after a complex bug investigation
* after architecture, refactor, or feature work changes the immediate project state
* when another future Codex session should be able to continue without rediscovering the same context
* when current risks, pitfalls, or next steps need to be preserved clearly

Do not use this skill for every tiny edit.

For minor changes, updating `.ai/context/progress.md` may be enough.

## Read First

* `AGENTS.md`
* `README.md`
* `.ai/context/architecture.md`
* `.ai/context/decisions.md`
* `.ai/context/progress.md`
* `docs/PROJECT_GUIDE.md`

If relevant to the recent work, also read:

* `.ai/standards/architecture-principles.md`
* `.ai/standards/coding-standards.md`
* `.ai/standards/ui-mechanics.md`
* related skill files in `.ai/skills/`

## Include

The handoff should include:

* repository path
* files to read first
* current architecture summary
* current project state
* active work and status
* files/modules currently in focus
* important recent decisions
* known pitfalls
* unresolved questions
* current blockers, if any
* verification commands
* verification already performed, if known
* immediate next steps

## Keep It Practical

* Do not include long chat history.
* Do not repeat the entire architecture document.
* Preserve durable facts and current working state.
* Prefer concise, high-signal context.
* Keep paths current.
* Mark uncertainty clearly.
* Do not invent project facts, intentions, or requirements.
* Do not turn speculative ideas into accepted decisions.
* Highlight warnings that would prevent repeated mistakes.
* Keep the handoff useful as a starting prompt for a future Codex session.

## Handoff Style

Write the handoff so it can be used directly at the start of a future session.

Prefer:

* short sections
* concrete file paths
* direct instructions
* current-state facts
* immediate next actions

Avoid:

* narrative session transcripts
* vague progress descriptions
* duplicated architecture prose
* old resolved issues unless they remain important pitfalls
* generic AI-style filler

## Default Read List

Future sessions should normally read:

* `AGENTS.md`
* `README.md`
* `.ai/context/architecture.md`
* `.ai/context/decisions.md`
* `.ai/context/progress.md`
* `.ai/context/HANDOFF.md`
* `docs/PROJECT_GUIDE.md`

If the work touches WPF result-grid behavior, typed jump, scrolling, keyboard routing, or column widths, also read:

* `.ai/standards/ui-mechanics.md`

If the work touches code style, comments, refactoring, or verification expectations, also read:

* `.ai/standards/coding-standards.md`
* `.ai/standards/architecture-principles.md`

## Update Rules

* Update `.ai/context/HANDOFF.md`.
* Update `.ai/context/progress.md` if active status, blockers, or next steps changed.
* Do not update unrelated documentation unless the user explicitly asks for a broader documentation refresh.
* Do not change C# source code.
* Do not run a build unless source files or project files were changed.

## Output

Summarize:

* whether `.ai/context/HANDOFF.md` was created or updated
* whether `.ai/context/progress.md` was updated
* key continuation points preserved
* unresolved questions or blockers recorded
* verification performed or still recommended
