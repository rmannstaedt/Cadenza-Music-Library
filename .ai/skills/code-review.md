# Skill: Code Review

Use when the user asks for a review.

## Review Stance

Prioritize:

- bugs
- behavioral regressions
- architectural drift
- missing verification
- risky edge cases

Do not lead with a summary. Findings come first.

## MusicLibrary-Specific Checks

- SOLID remains intact: small responsibilities, narrow interfaces, composition over unjustified inheritance.
- Layer dependencies remain valid.
- WPF code-behind contains mechanics only.
- View/category names are not renamed casually.
- Result-grid changes are tested across grouped and flat views.
- Typed jump changes are tested upward, downward, first-category, nested grouped, and flat cases.
- Column width changes do not fight user resize or persisted widths.
- SQL/EF/import concerns remain in Infrastructure.
- New abstractions make ownership clearer or remove real duplication.

## Output

For each finding include:

- severity
- file and line
- problem
- likely impact
- suggested fix

If no issues are found, say so and mention remaining test gaps.
