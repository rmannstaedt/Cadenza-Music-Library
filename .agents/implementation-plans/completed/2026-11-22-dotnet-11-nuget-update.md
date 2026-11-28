# .NET 11 and NuGet update

| | |
| --- | --- |
| Status | Completed |
| Created | 2026-11-22 |
| Last updated | 2026-11-22 |
| Owner and context | Ruben · Requested a full NuGet update with the .NET 11 SDK installed |
| Baseline | `a40ab2d` · application version 2.4.7 |

## Goal and scope

Update the solution to the latest stable compatible NuGet packages verified on the official feed. Target .NET 11 across the projects because EF Core 11 targets .NET 11. Include the test packages, EF CLI manifest, and executable publish profile. Preserve the catalog schema, installer identity, SQL connection behavior, and existing application behavior. Keep this change independent of the architecture hardening plan.

Follow `AGENTS.md`, `.agents/standards/architecture-principles.md`, `.agents/standards/coding-standards.md`, and `docs/PROJECT_GUIDE.md`. Use `documentation-refresh` for the current framework references.

## Stages

1. **Implementation · retarget and update.** Move all six project targets and the publish profile to .NET 11. Keep Windows targets for WPF and its tests. Align EF Core, its design-time references, and the tool manifest at 11.0.0. Use Microsoft.Extensions 11.0.0, SqlClient 7.1.2, FluentAssertions 8.11.0, Microsoft.NET.Test.Sdk 18.12.0, xunit.v3.mtp-off 4.0.3, and xunit.runner.visualstudio 4.0.1. Use the framework-provided Microsoft.Extensions.Options in Application. FlaUI 5.0.0 is already current. Preserve the existing dependency direction and asset exclusions. Revert the project/manifest edit as one checkpoint if restore fails.
2. **Implementation and review · preserve compatibility.** Keep EF SQL Server query compatibility at the prior 150 level for runtime and design time. Maintain the existing authentication choices. Apply source or test adaptations only where the new packages require them. Check change boundaries and model/migration drift before proceeding to verification.
3. **Verification · restore, build, and test.** Run the required solution build and full filtered non-UI suite from `AGENTS.md`. Check EF CLI/model and the existing isolated SQL migration tests. Audit direct and transitive packages. Verify the self-contained x64 publish path in an isolated output if available. Obtain desktop confirmation before running any FlaUI suite. Record exact outcomes and address integration failures before declaring the update verified.
4. **Documentation and closeout.** Update current framework references and developer prerequisites where affected. Review the final diff and check test-owned processes. Record evidence and any desktop acceptance gap. Keep the solution version and existing release artifacts as configured. Continue automatically through the verified stages, with desktop-only checks gated by the owner’s availability.

## Final User Test Instructions

Use a disposable profile and test catalog with the updated build. Start Cadenza, check ordinary view selection and search, open the editor and save a change, restart and confirm persistence, then open Folder Tree and verify navigation remains responsive. Use the existing database connection and startup behavior as the acceptance baseline. Inspect the revised configuration and package inventory when reviewing the update, and close the test instance and dispose of the test catalog afterward.

Post-completion user test: mandatory.

## Completion log

| Date | Stage | Result |
| --- | --- | --- |
| 2026-11-22 | Planning | Verified SDK 11.0.100, official stable package versions, and EF Core 11 SQL Server compatibility changes. |
| 2026-11-22 | Implementation | Retargeted all six projects and the installer publish profile. Updated the directly consumed SqlClient and retained the documented VSTest commands with the xUnit package variant. Removed the redundant Options package reference and addressed the new test compiler warnings. |
| 2026-11-22 | SQL compatibility | Confirmed via SqlClient 7.1.2 that the configured catalog is on SQL Server 2025 Standard Developer Edition 17.0.1155.3 at catalog compatibility level 170. Configured EF SQL generation at the previous level of 150 for both runtime and design time. The probe read server and catalog metadata only. |
| 2026-11-22 | Verification | Solution build passed with zero warnings and errors. All 717 non-UI tests passed, including the existing SQL migration tests. EF CLI 11.0.0 found no pending model changes. NuGet reported no outdated direct packages and no known vulnerabilities across the six restored projects, including transitive dependencies. No new build or test processes remained. |
| 2026-11-22 | Publish and documentation | Self-contained Windows x64 Release publish with single-file and ReadyToRun settings passed in an isolated validation directory. The executable reported file version 2.4.7.0 and the publish contained no appsettings.json. Framework and tooling requirements were updated in the project documentation. |
| 2026-11-22 | Desktop coverage | WPF UI automation and performance smoke tests require a free desktop and remain unverified. The disposable-profile smoke test above is the manual release verification. |
