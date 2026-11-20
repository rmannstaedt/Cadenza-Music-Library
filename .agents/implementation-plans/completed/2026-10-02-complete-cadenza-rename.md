# Complete Cadenza repository rename

Created/updated: 2026-10-02. Status: implementation and automated verification complete; owner installation/UI acceptance pending. Owner authorized a full repository rename.

Goal: align projects, assemblies/namespaces/types, XAML, filenames/assets, tests, scripts/publish profiles, settings/backup defaults, docs and agent context to Cadenza. Preserve existing editor changes and user-completed folder/solution/test-folder moves.

Compatibility: preserve the live SQL database, migration IDs, tables/columns and catalog/view keys. Read legacy configuration and migrate saved settings without overwriting newer state. Accept legacy native JSON and managed-note markers/filenames. Coordinate single-instance ownership with the legacy app. Retain installer AppId/legacy cleanup, exact historical artifact names/hashes, Git metadata/remotes, licenses, catalog CSV and generated output.

Stages:
1. Audit and rename source/resources, project references, type namespaces, migration model type names, launchers, scripts and documentation commands.
2. Implement tested settings/key/notes/single-instance compatibility. Verify project/resource references.
3. Build Cadenza.slnx, run the complete non-UI suite and regenerate the installer. Inspect metadata/payload. Desktop automation is excluded.
4. Review completeness/boundaries/compatibility; correct current documentation and record verification.

Final owner check (mandatory): install the candidate, confirm Cadenza UI/shortcuts/About, existing SQL catalog/tiers/preferences, native backup export/import, old managed-note preview, and second-instance refusal. Prior editor acceptance is separate. The agent builds but does not install.

Completion log:
- Audit found already-renamed folder/solution/test folder with incomplete project filenames/references and 385 old-name text files.
- Baseline copies retained privately in Windows temporary storage before text changes; existing work preserved.
- Renamed all six source/test projects, 43 source/assets/profile filenames, namespaces/types, XAML/resource/project references, test fixtures and automation identities, scripts, native-export defaults, and documentation. Updated ignored publish/user profiles plus five Visual Studio workspace/cache names and three saved JSON paths without changing binary settings.
- Added atomic missing-file profile migration for configuration, UI state and column widths. Canonical configuration values win over legacy aliases, and explicit connection save writes the Cadenza key while retaining the configured SQL database value.
- Retained compatibility for existing backup schema/content and managed-note filenames/markers. Existing legacy notes are updated in place only by an explicit write; a target change after preview blocks the write. Both generations remain excluded from audio rename inventory.
- The interactive instance acquires both Cadenza and legacy production mutexes. Test and startup-worker identities remain isolated.
- Cleaned twelve validated generated bin/obj directories and rebuilt from source. Debug and Release solution builds each pass with 0 warnings/errors. Complete non-UI verification passes 705/705 after the clean build, including 18 compatibility cases and 5 packaging cases. Desktop automation was not run.
- Verified seven solution/project XML files and seventeen project/resource paths; no old-named source/settings files or old source namespaces/project references remain. All remaining product-name occurrences are deliberate compatibility values or historical records; generic music-library descriptions remain valid.
- The installer script removes only the verified repository artifacts/publish runtime output before publishing, rejecting reparse-point ancestors. Fresh self-contained win-x64 ReadyToRun publication and Inno Setup compilation passed. The 12-file payload is 174,757,090 bytes and contains no appsettings.json or old-named binaries.
- Installer: artifacts/installer/CadenzaSetup-2.4.5.exe; 54,767,775 bytes; SHA-256 FC5A20B844A6084E2C8BE9631B1324AA282ACEF58A60D6E1992CC2206FB6BEBA. App metadata: Cadenza / 2.4.5.0 / 2.4.5. Setup metadata: Cadenza / 2.4.5.
- Focused compatibility/boundary review and git diff whitespace checking passed. Prior editor changes, physical database/catalog/schema IDs, installer AppId, historical artifacts and Git metadata/remotes remain preserved.
- The installer/application was not launched or installed by the agent. No agent-created build/test app or compiler remains. A separately running legacy MusicLibrary process was left untouched.
- Current progress, handoff and durable naming decision now describe the complete rename and distinguish superseded historical candidates. Owner installation/upgrade/UI checks listed above and the prior editor lifecycle scenarios remain pending. Version 2.4.2 remains the last owner-accepted release.
