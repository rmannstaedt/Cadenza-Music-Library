# Rename the application to Cadenza

Historical branding phase. Its internal-identity preservation scope was superseded by the complete repository rename on 2026-10-02. Source paths/commands below refer to the renamed checkout; recorded hashes identify the historical candidate.

**Status:** Completed implementation and packaging; owner manual acceptance pending  
**Created / last updated:** 2026-09-30  
**Owner/context:** Owner-requested product rename; implementation authorized by the request.

## Goal and scope

Rename the visible product, Windows executable metadata, executable, installer, shortcuts, and current documentation to Cadenza. Preserve the existing editor changes in the working tree.

Source projects, namespaces, type names, icon source paths, database/configuration keys, roaming settings paths, native backup format/extension/source identity, managed-notes identities, automation identifiers, and mutex names were preserved as legacy compatibility identities during this earlier phase. No data migration, schema change, icon redesign, version bump, installation, or release publication is required.

## Ownership and guidance

WPF owns product UI text and executable metadata; existing Presentation/Application/Infrastructure messages retain their present ownership. Installer scripts own packaging and upgrade cleanup. Follow AGENTS.md, README.md, docs/PROJECT_GUIDE.md, docs/INSTALLATION.md, architecture/coding standards, implementation-plan, and documentation-refresh skills. Existing .agents plan locations take precedence over the reusable skill's generic .ai path.

## Risks and mitigations

- Existing catalog/preferences: preserve all persistence and settings identities.
- WPF generated namespaces/resource loading: set AssemblyName=Cadenza and explicitly retain RootNamespace=Cadenza; build the entire solution.
- Upgrade duplication/stale launchers: retain Inno AppId and previous install directory, create Cadenza shortcuts, remove only known legacy application files/shortcuts, and exclude stale legacy executable output from packaging.
- Test/worker launch failure: update executable consumers; workers already use Environment.ProcessPath.
- Prior owner work: apply narrow edits and retain existing changes and version 2.4.5.

## Stages

1. **Implementation:** Update product messages/titles, root assembly identity/metadata, backup filename prefix, executable consumers, installer names and upgrade cleanup. Preserve compatibility identities and application behavior. Update existing assertions and add packaging checks for executable agreement and upgrade identity. Rollback consists of only this task's edits. Continue automatically after build/contract checks pass.
2. **Verification:** Run `dotnet build Cadenza.slnx /nodeReuse:false -p:UseSharedCompilation=false`, the complete non-UI suite specified in AGENTS.md, and build the Cadenza installer. Inspect executable/installer version/product metadata and payload. Do not run desktop tests without owner confirmation. Review dependency direction, WPF boundaries, launcher paths, legacy identity preservation, and installer cleanup. Continue automatically if required checks pass.
3. **Documentation:** Refresh current README/guides and architecture, decisions, progress, handoff with the product name and explicit compatibility boundary. Preserve historical release evidence. Record exact verification and artifact evidence, then move this plan to completed. Continue automatically.

## Decisions

The product rename is authorized. Retaining durable Cadenza identities is the recommended behavior-preserving implementation; no unresolved destructive or schema decision exists. Building the installer is reversible; installing it is outside this task.

## Final User Test Instructions

Post-completion user test: mandatory.

1. Close Cadenza, run the new Cadenza setup, and confirm Windows shows one Cadenza application entry and Cadenza shortcuts. An upgrade may retain the old physical install directory.
2. Launch Cadenza and confirm the title, About dialog, and Quick Reference use Cadenza; About still reports 2.4.5.
3. Confirm the existing catalog, SQL connection, storage tiers, window state, and column widths are retained. No reimport or configuration reset should be needed.
4. Launch a second instance and confirm the already-running dialog prevents another interactive instance.
5. Export a backup and confirm its suggested name begins Cadenza and ends .cadenza.json. Existing backups remain supported.

Installer: `D:\Visual Studio\Cadenza\artifacts\installer\CadenzaSetup-2.4.5.exe`. No manual test was run by the agent. Prior editor acceptance scenarios remain outstanding independently of the rename.

## Completion log

- 2026-09-30: Inspected source/build/installer identities and existing uncommitted changes; implementation begins.

- 2026-09-30: Product UI/text, executable metadata/name, backup filename prefix, installer/shortcuts and known legacy cleanup implemented. Source/persistence/artifact compatibility identities and prior editor changes retained.
- Verification: required solution build 0 warnings/errors; complete non-UI suite 687/687, including packaging 5/5; standard Release ReadyToRun publish and Inno compile succeeded. App product/title Cadenza, file/product versions 2.4.5.0/2.4.5; installer product Cadenza, version 2.4.5. Twelve publish files total 174,752,562 bytes with no appsettings.json or legacy executable. Installer is 54,763,679 bytes, SHA-256 BEB7C73B54DC13171B582B2679C8912A8F4792E81450D33F46DA614B9F3F2DBD.
- Focused code/design review found no unresolved issue; dependency direction and WPF ownership unchanged. Current docs/context refreshed, historical release records retained, and diff check clean. No lingering build/test/compiler process found. Initial sandboxed NuGet TLS failure was resolved by the approved build/test access; protected context writes used approved access.
- The installer was built only. Desktop automation and manual upgrade/UI acceptance were not performed; the artifact remains a test candidate. Final User Test Instructions and prior editor acceptance scenarios remain mandatory for the owner.
