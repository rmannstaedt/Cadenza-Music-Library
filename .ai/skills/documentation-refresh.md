Please review the current project state and carefully update our project documentation.

Documentation structure:

* Root-level files:

  * README.md
  * AGENTS.md

* Documentation folder:

  * docs/

Tasks:

1. Review the entire current codebase and session context
   Identify:

* important architectural decisions
* subsystem responsibilities
* domain model structure
* important workflows
* constraints and invariants
* implementation progress
* unresolved questions
* technical debt
* important discoveries from this session

2. Update existing markdown files where appropriate

* Preserve valuable existing human-written content
* Avoid unnecessary rewrites
* Remove obsolete or misleading information
* Prefer concise, high-signal technical summaries
* Avoid generic AI-style filler text
* Keep documentation practical and engineering-focused

3. Update docs/architecture.md
   Include:

* high-level system overview
* subsystem responsibilities
* data flow and object hierarchy
* architectural patterns in use
* important abstractions and boundaries
* integration points
* persistence strategy
* concurrency/state considerations if relevant
* constraints and invariants
* known risks and future refactor candidates
* unresolved architectural questions

4. Update AGENTS.md
   Include:

* references to important documentation files
* coding conventions
* project workflow expectations
* architectural guardrails
* important project-specific rules
* preferred development patterns
* build/test/lint commands where relevant
* guidance for future agent sessions

5. Create or update docs/progress.md
   Include:

* work completed during this session
* current implementation status
* important discoveries
* blockers or open questions
* recommended next steps
* files or modules currently in focus

6. Create or update docs/decisions.md
   Record important architectural and implementation decisions.
   For each decision include:

* decision summary
* rationale
* tradeoffs
* alternatives considered if relevant
* implications for future development

7. Create or update docs/HANDOFF.md
   Write a concise but information-dense handoff for future Codex sessions.

Include:

* current project state
* active goals
* important architectural context
* files/modules that matter most right now
* unresolved issues
* recommended immediate next actions
* warnings or pitfalls future sessions should know about

Important guidelines:

* Be concrete and technically precise
* Prefer durable architectural knowledge over transient conversational details
* Do not invent requirements, features, or intentions unsupported by the project
* Keep documentation structured and easy to scan
* Use stable terminology consistently
* Favor clarity over verbosity
* When uncertain, explicitly mark uncertainty instead of guessing
* Maintain alignment with the actual codebase and current implementation reality
