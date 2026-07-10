# Code Review Fixes

Status: Completed

Created: 2026-07-10

## Goal

Correct review findings 1, 2, 3, 6, and 7 without changing the application's database-selection workflow, catalog behavior, or supported installation platform.

## Scope

- Use a fresh EF Core context and fresh entity state for each explicit retry attempt, and recognize already-committed outcomes where replay could duplicate data.
- Prevent stale single-row editor loads from replacing a newer selection.
- Keep per-user connection-string storage and trusted-certificate compatibility, while enabling connection encryption by default.
- Exercise the real migration chain from a representative older schema to the current model.
- Make the installer contract explicitly Windows x64 only.

## Non-Goals

- Do not change import genre validation (finding 4).
- Do not change modern-view preview loading (finding 5).
- Do not add Credential Manager, DPAPI, installation prompts, or database schema changes solely for credential storage.
- Do not add non-x64 installer support.

## Risks And Mitigations

- Retry replay can duplicate inserts after an uncertain commit. Each attempt will use a new context and new entity graph; insert workflows will verify stable catalog identities before replay.
- Selection loads can complete out of order. A monotonically increasing generation will prevent stale results from being applied.
- Migration tests require LocalDB. The test will use an isolated temporary database and always attempt cleanup.
- Packaging drift can silently produce a stale artifact. Tests will pin the PowerShell and Inno Setup scripts to the same x64 publish directory.

## Stages

1. Add retry infrastructure and update all explicit execution-strategy blocks.
2. Add stale single-row selection-load protection and regression tests.
3. Enable encryption by default while retaining trusted-certificate compatibility.
4. Add old-schema-to-current migration coverage and x64 packaging-contract coverage.
5. Refresh affected documentation, run focused and full non-UI tests, build, and perform a final scoped code review.

## Verification

- `dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj /nodeReuse:false -p:UseSharedCompilation=false`
- `dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false`
- Focused LocalDB retry and migration tests.
- No UI automation is required for these changes.

## Final User Test Instructions

1. Open Database Setup without an existing connection and confirm both `Encrypt connection` and `Trust server certificate` are selected.
2. Open an existing track in the editor, rapidly select two different rows, and confirm the editor finishes on the last selected row.
3. Build the installer normally and confirm it packages the `win-x64` publish output.

Post-completion user test: mandatory.

## Completion Log

- Explicit EF retry attempts now use fresh contexts and fresh insert/replacement graphs. Post-commit fault-injection tests cover add-range outcome recognition and safe catalog-number retry behavior.
- Single-track editor loading and main selection coordination now reject stale overlapping completions.
- Database Setup defaults to encrypted transport while retaining trusted-certificate compatibility and the existing per-user configuration model.
- An isolated LocalDB test migrates representative pre-`CatalogState` data through the current schema.
- Installer publishing is fixed to `win-x64`, with matching PowerShell/Inno contract coverage.
- Verification completed: 256 tests passed; solution build passed with zero warnings and zero errors.
