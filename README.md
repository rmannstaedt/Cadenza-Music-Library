# Cadenza Music Library

Cadenza is a WPF .NET 11 desktop application for managing a large personal music catalog, including classical and modern music.

The solution, source projects, namespaces, assets, and executable use Cadenza. On upgrade, missing settings are copied from the former MusicLibrary profile into %APPDATA%\visualtech.dk\Cadenza, preserving the configured SQL database and preferences. Legacy configuration keys, .musiclibrary.json backups, and existing managed notes remain supported; new exports use .cadenza.json.

The main window displays Cadenza Music Library. The current source metadata version is 2.4.7. The latest built installer is recorded in `.agents/context/progress.md`.

The main-window selector always begins with `ALL`, followed by the configured limiting tiers in the fixed relative order `PRIME | NEW | 2nd SORT`. It restricts every ordinary catalog and Folder Tree view through the shared last-known SQL filepath snapshot. `PRIME` means `MUSIC`, `NEW` means `INCOMING` plus catalog discs without a known location, `2nd SORT` means `LESS GOOD`, and `ALL` preserves the complete catalog. Within a limiting tier, an ordinary track confidently found only in another enabled tier is omitted; tracks with no confident filename match anywhere remain visible rather than being guessed away. Folder Tree remains disc-based: it shows one direct tree in `PRIME`, `2nd SORT`, and `ALL`, while `NEW` alone shows `INCOMING | Unknown`. The selection is remembered; switching never scans the filesystem. Editing, lookup, backup, import, settings, and editor file-location details remain global.

In modern genres beneath the navigation divider, ordinary browsing displays and groups a blank `performed by` value using `composer` without changing stored metadata. Ordinary-row double-click is a remembered local choice between `Play disc` (the compatibility default) and `Open in editor`; Folder Tree file double-click always invokes the same exact-file playback as Folder Tree `Ctrl+P`. While the main window is active, the media play/pause key uses the active view's same playback command and consumes a handled native Windows media command so it does not fall through to another application. A native-only alternate mode is available for systems where normal WPF capture is unreliable.

General `Music` and every music genre have a `folder tree` view that maintains a last-known SQL index of disc folders and their physical FLAC files across the enabled `INCOMING`, `MUSIC`, and `LESS GOOD` roots. General `Music` aggregates all 18 genres; its `Unknown` pane provides collection-wide catalog-gap and stale/missing cleanup. Folder Tree filepath preparation runs off the WPF dispatcher—even when that view is restored at startup—so its animated loading surface never prevents navigation to another view. After the main window appears, a once-per-startup scan reconciles all enabled configured roots in an isolated Idle-priority helper process; the WPF process receives lightweight progress and refreshes its SQL snapshot once at completion. Manual refresh remains available for later filesystem changes after that startup scan is terminal. Physical files are associated with the uniquely identified disc only; they are never inferred to correspond to Cadenza catalog tracks or compositions. Ordinary catalog views can play a disc from the selected storage scope, list that disc's files in Folder Tree, or open its folder. Enabled `PRIME`, `NEW`, and `2nd SORT` tiers keep playback within `MUSIC`, `INCOMING`, or `LESS GOOD`; `ALL` matches across enabled roles. `Play disc` and `List files` use composer, title, and opus text to choose the strongest credible filename candidate in that scope, using role priority only to break equal matches and choose the first-file fallback when no candidate is credible. This is a transient starting-point heuristic, not a persisted catalog-work/file association. Selected recognized folders can be opened through the Windows-configured file manager, individual physical FLAC files can be handed explicitly to the Windows default music player, and folders can be used to preview/write a managed disc-and-catalog-notes document or previewed and explicitly renamed between the supported Disc ID formats through fail-closed revalidation, a durable SQL operation journal, verified reconciliation, and a separately reviewed reverse preview.

The project is being developed toward MVVM + Clean/Layered Architecture with clear separation between domain entities, application/use-case logic, infrastructure/persistence, presentation view models, and WPF composition.

Cadenza runs as one interactive instance per Windows session and binds each writable SQL catalog to one workstation profile. That profile can connect to a remote SQL Server. Its three optional audio-storage base paths are saved under `%APPDATA%`. A blank path disables the tier and retains its SQL history. Changing a root's physical path retires the previous observations as stale until the new location is scanned.

New native backups use format 7 with stable disc and catalog-track identities. Incremental import previews exact changes, flags Disc ID changes and track moves for manual handling, and blocks matches against a reused track number. [User Guide](docs/USER_GUIDE.md#library-backups)

## Repository Structure

* Cadenza Music Library.slnx: open this top-level solution in Visual Studio.
* src/Cadenza/: WPF executable and composition root. App.xaml stays at the project root; Windows, Controls, Mechanics, Services, Configuration, and Startup group the view files and framework helpers. Assets and Properties belong to this project.
* src/Domain/: entities and enums (Cadenza.Domain).
* src/Application/: abstractions, use cases, validation, edit models, and view projection (Cadenza.Application).
* src/Infrastructure/: EF Core SQL Server persistence, migrations, imports, Windows scanning, and repositories (Cadenza.Infrastructure).
* src/Presentation/: MVVM view models, commands, navigation/layout helpers, and UI settings storage (Cadenza.Presentation).
* tests/Cadenza.Tests/: xUnit, FluentAssertions, FlaUI UI automation, and performance smoke tests.
* docs/: human-facing project documentation.
* scripts/ and installer/: development helpers and Windows packaging.
* artifacts/: ignored installer, publish, and validation output.
* datasources/ and licenses/: local import input and third-party license records.
* .agents/: AI-assisted development context, decisions, progress, plans, and standards.

Build output (bin and obj) lives beside each project inside src or tests. The hidden .git and .vs directories contain Git history and Visual Studio settings; keep them in place. The repository root holds only the solution, shared build/tool configuration, and entry-point documentation.

## Documentation

Human-facing documentation:

* `docs/USER_GUIDE.md`: end-user guide.
* `docs/INSTALLATION.md`: installation, database setup, and installer build guide.
* `docs/PROJECT_GUIDE.md`: project guide.
* `docs/business-rules.md`: stable catalog and persistence rules.
* `docs/ui-behaviour.md`: user-visible WPF behaviour requirements.
* `docs/quality-requirements.md`: performance and quality requirements.

AI-assisted development documentation:

* `AGENTS.md`: concise agent entry point.
* `.agents/context/architecture.md`: current architecture summary.
* `.agents/context/decisions.md`: decision notes.
* `.agents/context/progress.md`: compact current status and watch items.
* `.agents/context/HANDOFF.md`: concise continuation handoff when needed.
* `.agents/standards/`: architecture, coding, and UI mechanics standards.
* `.agents/prompts/`: onboarding and continuation prompts.
* `.agents/skills/`: reusable local workflows used by AI coding tools.

Agents and AI coding tools should read `AGENTS.md` before making changes.

## Build

```powershell
dotnet build "Cadenza Music Library.slnx" /nodeReuse:false -p:UseSharedCompilation=false
```

## Test

```powershell
dotnet test tests\Cadenza.Tests\Cadenza.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
```

The excluded `Phase2WpfUiAutomationTests` and `Phase3PerformanceSmokeTests` use FlaUI and may interfere with desktop input or focus. Run them only when the computer is free for UI automation.

## Run

```powershell
dotnet run --project src\Cadenza\Cadenza.csproj
```

## Install

Cadenza requires a reachable SQL Server database engine. SQL Server LocalDB is supported, but it is not required.

Installation and database setup instructions are in `docs/INSTALLATION.md`. Everyday application usage is documented in `docs/USER_GUIDE.md`.

The installer does not ship an `appsettings.json` file. On first startup, Cadenza opens Database Setup if no SQL Server connection has been selected; the LocalDB value shown there is only a prefilled suggestion.

Windows Authentication is the default. Cadenza protects saved SQL passwords for the current Windows user and upgrades an existing saved password automatically. New remote connections encrypt traffic and validate the server certificate. Database Setup offers an explicit compatibility choice for a self-signed certificate. [Installation Guide](docs/INSTALLATION.md#database-setup-dialog)

The installer skeleton is under `installer/` and can be built with:

```powershell
.\installer\build-installer.ps1
```

## Import

Cadenza normally uses SQL Server as the live store. CSV is seed/recovery input only.

Run a complete replacement import from a selected native JSON backup or CSV file:

```powershell
dotnet run --project src\Cadenza\Cadenza.csproj -- --replace-from-file
```

This prompts for an import file, migrates the database, clears the current SQL catalog, imports the selected file, resets the next `DiscIndex` from the imported catalog, and exits. The legacy `--replace-from-csv` switch is still accepted.

Verify CSV import encoding:

```powershell
dotnet run --project src\Cadenza\Cadenza.csproj -- --verify-import-encoding
```

Startup import settings:

* `CadenzaImport:ImportOnStartupWhenDatabaseIsEmpty`: when `true`, startup prompts for a JSON or CSV import file if the database has no discs. Cancelling the prompt starts with an empty catalog and prompts again on the next startup if the catalog is still empty.
* `CadenzaImport:ReplaceDatabaseFromCsvOnStartup`: when `true`, startup prompts for a JSON or CSV import file and performs a full replacement import every time the app starts. Use with care.
