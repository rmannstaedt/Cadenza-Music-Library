# Skill: Documentation Refresh

Use this skill to update project documentation and keep the repository’s written project memory aligned with the current implementation.

This skill is for documentation and project-context maintenance. It should not change C# source code unless the user explicitly asks for code changes.

## When to Use

Use this skill:

* at the end of a meaningful development session
* after architectural decisions have changed
* after important implementation discoveries
* after files, folders, or project structure have moved
* after a feature or refactor changes how the system works
* before handing work over to a future session
* when documentation paths, names, or references may have become stale

Do not use this skill for every tiny edit.
For small local changes, a short progress note may be enough.

## Read First

* `AGENTS.md`
* `README.md`
* `.ai/context/architecture.md`
* `.ai/context/decisions.md`
* `.ai/context/progress.md`
* `docs/PROJECT_GUIDE.md`

If present, also inspect:

* `.ai/context/HANDOFF.md`
* `.ai/standards/architecture-principles.md`
* `.ai/standards/coding-standards.md`
* `.ai/standards/ui-mechanics.md`

## Documentation Responsibilities

Keep documentation responsibilities separated:

* Root-level `README.md` is the human-facing repository entry point.
* Root-level `AGENTS.md` is the agent entry point and navigation hub.
* `docs/` contains human-facing project documentation.
* `.ai/context/` contains current project state, architecture memory, decisions, progress, and handoff context.
* `.ai/skills/` contains reusable operational workflows.
* `.ai/standards/` contains stable engineering standards and project rules.
* `.ai/prompts/` contains reusable prompts and onboarding instructions.

Do not mix these responsibilities unnecessarily.

## Workflow

1. Inspect existing markdown files before editing.
2. Search for stale paths, folder names, filenames, and references.
3. Preserve useful existing human-written content.
4. Remove or update obsolete, misleading, or duplicated references.
5. Keep human-facing documentation in `docs/`.
6. Keep AI support documentation in `.ai/`.
7. Keep `AGENTS.md` concise and navigational.
8. Keep `README.md` human-facing and practical.
9. Update related context files together when architecture, decisions, or progress changed.
10. If Markdown docs describe code behavior that has changed, check whether nearby code comments or XML docs also need updates.
11. Avoid bloated prose, generic filler, and unsupported project claims.
12. Explicitly mark uncertainty instead of guessing.
13. Do not invent requirements, features, or intentions unsupported by the codebase or prior project context.
14. Do not change C# source code during documentation-only tasks unless explicitly asked.

## Refresh Targets

When relevant, update:

* `README.md`
* `AGENTS.md`
* `docs/PROJECT_GUIDE.md`
* `.ai/context/architecture.md`
* `.ai/context/decisions.md`
* `.ai/context/progress.md`
* `.ai/context/HANDOFF.md`
* `.ai/prompts/onboarding.md`
* `.ai/standards/architecture-principles.md`
* `.ai/standards/coding-standards.md`
* `.ai/standards/ui-mechanics.md`

Do not update every file mechanically.
Only update files affected by the current project changes.

## Content Guidelines

Prefer documentation that is:

* concrete
* technically precise
* easy to scan
* useful to future sessions
* aligned with the actual codebase
* concise without losing important constraints

Preserve:

* architectural boundaries
* domain invariants
* WPF/DataGrid/typed-jump lessons
* persistence/import rules
* known pitfalls
* verification commands
* current progress and open questions

Avoid:

* long narrative summaries
* repeated explanations across many files
* speculative future architecture presented as accepted design
* outdated path references
* stale project names or folder names
* generic AI-style prose

## Handoff Updates

When updating `.ai/context/HANDOFF.md`, include:

* current project state
* active goals
* important architectural context
* files/modules that matter most right now
* unresolved issues
* recommended immediate next actions
* warnings or pitfalls future sessions should know about

Keep handoff content concise and information-dense.

## Decisions Updates

When updating `.ai/context/decisions.md`, record durable decisions.

For each important decision, include:

* decision summary
* rationale
* tradeoffs
* alternatives considered, if relevant
* implications for future development

Do not record every tiny implementation detail as an architectural decision.

## Progress Updates

When updating `.ai/context/progress.md`, include:

* work completed during the current or recent session
* current implementation status
* important discoveries
* blockers or open questions
* recommended next steps
* files or modules currently in focus

Progress should reflect current working state, not become a historical dump.

## Code Comments And XML Docs

Documentation refresh should not become a general code-commenting pass.

However, if documentation changes reveal that nearby code comments or XML documentation are now stale, incomplete, or misleading, call that out.

Only update code comments or XML documentation if the user explicitly allowed documentation-adjacent code-comment changes.

When comments are updated, follow `.ai/standards/coding-standards.md`:

* explain why, not the obvious what
* preserve comments about non-obvious WPF mechanics and architectural boundaries
* keep comments short
* remove or correct stale comments
* do not add decorative or line-by-line narration

## Verification

For documentation-only changes:

* Do not run a build unless source code or project files were changed.
* Check for stale references to moved documentation paths.
* Check that links and file paths still point to existing files where practical.
* Confirm that `AGENTS.md`, `README.md`, and `.ai/context/*` do not contradict each other.

If source files or project files were unexpectedly changed, run:

```powershell
dotnet build MusicLibrary.slnx
```

If the app is running and locks output DLLs, use:

```powershell
dotnet build MusicLibrary.csproj -p:OutDir=C:\Tmp\MusicLibraryBuild\
```

## Output

Summarize:

* files changed
* stale references removed or updated
* important content moved
* architecture/context/decision/progress updates made
* related code comments or XML docs updated, if any
* anything intentionally left unchanged
* verification performed or still recommended
