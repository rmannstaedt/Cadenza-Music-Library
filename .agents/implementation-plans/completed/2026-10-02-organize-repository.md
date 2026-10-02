# Organize the Cadenza repository

Status: Completed
Created: 2026-10-02
Last updated: 2026-10-02
Owner/context: Ruben requested implementation of a tidy Visual Studio checkout.
Related workflow: .agents/skills/refactor-planning/SKILL.md (using this repository's established .agents plan location).

## Goal and boundary

Reduce the repository-root clutter and make source responsibilities easy to find. Keep Cadenza.slnx at the root; put production projects under src and automated tests under tests. Organize the executable's views, controls, mechanics, configuration, services, and startup collaborators in its own project directory.

Keep runtime behavior, namespaces, assembly identities, dependency direction, version 2.4.6, SQL data/schema, settings, legacy upgrade compatibility, audio folders, Git history/remotes, and previous installer artifacts unchanged. No class redesign or new runtime abstraction is needed.

## Stages

1. Inventory source/path assumptions; preserve a source baseline and hash manifest. Move files, verify every source byte survived, then update project/solution references, XAML icons, packaging paths and ignored publish-profile exception.
2. Update source-inspecting test paths and recursive XAML coverage. Run clean Debug and Release solution builds plus the complete non-UI suite. Confirm compiled XAML and icon resources exist; verify publish and installer packaging using separate validation output.
3. Apply code review and documentation-refresh workflows. Update current structure maps, commands and context; preserve historical release evidence. Check no stale active path remains and close the plan.

## Risks and rollback

Moved XAML changes relative resource resolution; use assembly-qualified icon paths. Source-inspection tests must not silently stop covering windows. Visual Studio publish paths must resolve to repository artifacts rather than inside the moved executable. Generated bin/obj output is recreatable and was cleared only after verified in-repository path and reparse checks.

The temp baseline and layout-manifest.json preserve pre-task files and hashes, including earlier uncommitted changes. Roll back only this task's moved paths and edits using that baseline; never reset the working tree. Stop for source loss, a conflicting destination, or failed verification until resolved. No blocking owner action is currently required.

## Verification

dotnet build Cadenza.slnx /nodeReuse:false -p:UseSharedCompilation=false
dotnet build Cadenza.slnx -c Release /nodeReuse:false -p:UseSharedCompilation=false
dotnet test tests\Cadenza.Tests\Cadenza.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false

Desktop automation requires owner confirmation that the computer is free; it is not needed for this structural change and is excluded. Publish/installer validation must use artifacts/validation/repository-layout and must not replace the already-recorded release installer.

## Final User Test Instructions

Post-completion user test: mandatory.
Reopen Cadenza.slnx in Visual Studio. Expect src and tests solution folders, all six projects loaded, and views/code-behind nested in the executable project. Build normally and inspect the publish profile's root artifacts destination. No installed application or data migration is needed for this repository-only organization.

## Completion log

- Inventory found 62 root files; the executable project mixed with all other projects at the repository root.
- Pre-task source baseline and hash manifest recorded in a unique local temp directory.
- Source files moved and every inventoried source hash verified before path edits.

- Stage 1 complete: 62 root files reduced to 7; 342 files relocated; all 414 inventoried source/config/document files verified in place before path edits. Baseline: C:\Users\Ruben\AppData\Local\Temp\Cadenza-Layout-Baseline-113eb9c0130d4b30920a1d2f0cfbf782. No blocking user action.
- Stage 2 complete: clean Debug and Release builds at 0 warnings/errors; non-UI 717/717; six solution projects and references resolve; compiled resources include ten view/control BAMLs, App.baml and the icon; scripts parse; publish profile targets root artifacts. Isolated self-contained x64 ReadyToRun publish and Inno compilation passed. No blocking user action.
- Validation package: artifacts/validation/repository-layout/installer/CadenzaSetup-2.4.6-layout-check.exe; 54,763,471 bytes; SHA-256 C93DCCFC40621885FD32ACA3BFFA055AA1E8CE844025B9E8262A5C511CE00117. Payload: 12 files / 174,757,862 bytes, no appsettings.json or old-named binary. Existing release installer preserved at SHA-256 4D1E672B07B0ED709B8661850ED522250CB07BCDD5FB0E3E8F721697A08C0354.
- Stage 3 complete: code review confirms unchanged runtime C#, dependency direction, valid resource/project/packaging paths, retained XAML coverage, and no outstanding finding. Documentation-refresh aligns README, AGENTS, project/install guides, architecture, standards, current progress and handoff; decision records preserve historical releases. No blocking user action.
- Final owner check: reopen Cadenza.slnx in Visual Studio; if prompted for a startup project choose Cadenza. No application reinstall or data change is required. Desktop automation and interactive Visual Studio acceptance were not run.
