# Coding Standards

- Inspect current files before editing.
- Keep changes scoped to the user request.
- Preserve existing behavior unless the user explicitly asks to change it.
- Prefer existing patterns and names.
- Keep classes small and bounded.
- Add abstractions only when they remove real duplication or clarify ownership.
- Prefer composition over inheritance.
- Use structured APIs/parsers instead of ad hoc string manipulation where reasonable.
- Use `rg` for searching.
- Do not modify generated build output.
- Do not change C# code during documentation-only tasks.

## Comments

- Add comments sparingly.
- Use comments to explain non-obvious intent or WPF mechanics, not obvious assignments.

## Verification

- Run `dotnet build MusicLibrary.slnx` after meaningful code changes.
- Use a temporary output directory when the running app locks normal output DLLs.
