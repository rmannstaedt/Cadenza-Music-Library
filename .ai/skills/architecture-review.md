# Skill: Architecture Review

Use when asked to assess architecture, boundaries, layering, or design drift.

## Read First

- `.ai/context/architecture.md`
- `.ai/context/decisions.md`
- `.ai/standards/architecture-principles.md`
- `docs/PROJECT_GUIDE.md`

## Review Focus

- SOLID adherence:
  - single responsibility
  - narrow interfaces
  - valid inheritance/substitution
  - dependency inversion
  - abstractions that clarify rather than obscure
- Dependency direction between projects.
- Business logic leaking into WPF code-behind.
- Persistence or EF concerns leaking into Application or Domain.
- UI mechanics leaking into Application or Domain.
- Repository responsibilities expanding beyond persistence.
- `LibraryViewProjector` accumulating view rules that may need strategy extraction.
- Whether abstractions reduce real duplication or only add ceremony.
- Simplicity: whether the design remains understandable and explicit.

## Output

Lead with risks and concrete file references. Separate:

- findings
- rationale
- recommended next changes
- open questions
