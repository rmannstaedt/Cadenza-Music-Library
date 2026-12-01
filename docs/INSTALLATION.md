# Cadenza Installation Guide

This guide explains how to install Cadenza, connect it to SQL Server, and import the first catalog.

## Overview

The main window title is Cadenza Music Library. Cadenza is a Windows desktop application. Version 2.7.0 is packaged as a Windows setup program built with Inno Setup.

Cadenza stores its live catalog in SQL Server. Native JSON backups and CSV files are used only for initial import, replacement import, or recovery.

Cadenza was formerly Music Library. The setup file is CadenzaSetup-2.7.0.exe, and the executable is Cadenza.exe. New installations default to Program Files\Cadenza. Upgrades keep the installer identity and existing physical directory, replace standard old launchers and shortcuts, and show Cadenza in Windows. An upgraded installation may still reside under Program Files\Music Library.

The configured SQL database is preserved; it is never renamed or reimported. On startup, Cadenza copies missing appsettings.json, ui-state.json, and column-widths.json from %APPDATA%\visualtech.dk\MusicLibrary into %APPDATA%\visualtech.dk\Cadenza. Existing Cadenza files take precedence, and legacy files remain untouched. Canonical configuration keys are ConnectionStrings:Cadenza and CadenzaImport; legacy MusicLibrary/MusicLibraryImport keys remain readable. New database suggestions use Cadenza, but a configured MusicLibrary database remains valid. New backups use .cadenza.json; legacy .musiclibrary.json backups remain importable. New notes use Cadenza Notes.md, while existing legacy notes are previewed and updated in place.

## Requirements

Required:

- Windows
- a reachable SQL Server database engine

Supported SQL Server options include:

- SQL Server
- SQL Server Express
- SQL Server LocalDB
- a named SQL Server instance on another reachable machine

LocalDB is supported, but it is not a required prerequisite.

## Database Permissions

The configured SQL login must be able to connect to SQL Server.

For the smoothest first startup, the login should also be able to create and migrate the `Cadenza` database. If the database already exists, the login needs permission to read and write the Cadenza tables and to apply EF Core migrations.

If the application cannot connect to the configured SQL Server instance, it opens the Database Setup dialog.

## Install Cadenza

1. Run the Cadenza setup program.
2. Choose the installation folder.
3. Optionally create a desktop shortcut.
4. Start Cadenza from the Start Menu or the final installer page.

The installer creates:

- `Cadenza` Start Menu shortcut
- `Database Setup` Start Menu shortcut
- optional desktop shortcut

Open **Settings → User Guide...** beside **Quick Reference...** to read the illustrated guide in the Windows default PDF viewer. The installer places the guide in the installation directory's `Documentation` folder. [Illustrated user guide](Cadenza-User-Guide-Illustrated.pdf)

Open **Settings → About Cadenza → MIT License** to read the license offline. The installer also places `Cadenza-LICENSE.txt` alongside the executable.

## First Startup

On startup, Cadenza:

1. reads the per-user database configuration, if present
2. opens Database Setup if no SQL Server connection has been selected yet
3. connects to the selected SQL Server database
4. creates or migrates the database when permissions allow
5. prompts for an initial JSON or CSV import file if the database has no discs

If you cancel the import prompt, Cadenza opens with an empty catalog. If the catalog is still empty next time the application starts, the import prompt appears again.

## Database Setup Dialog

The Database Setup dialog appears automatically if the configured SQL connection fails. You can also open it from the in-app settings button with `Select SQL server...`, or from the Start Menu shortcut named `Database Setup`.

Fields:

- `SQL Server`: server name or instance name
- `Database`: database name, normally `Cadenza`
- `Authentication`: Windows Authentication or SQL Server Authentication
- `User name` and `Password`: used only for SQL Server Authentication
- `Encrypt connection` enables SQL connection encryption.
- `Trust a self-signed server certificate` skips certificate validation with standard SQL encryption. Select it only for a server you trust.

Windows Authentication remains the default. New SQL Server endpoints use encryption with certificate validation. Use the server name covered by its certificate and a certificate trusted by Windows. Previously saved connection options are preserved on upgrade. LocalDB retains its Windows Authentication and local encryption defaults.

Use `Test connection` before saving. The test checks that the login can reach SQL Server. Database creation and migration still happen at normal application startup.

## Common Connection Examples

LocalDB:

```text
Server=(localdb)\MSSQLLocalDB
Database=Cadenza
Authentication=Windows Authentication
```

SQL Server Express:

```text
Server=.\SQLEXPRESS
Database=Cadenza
Authentication=Windows Authentication
```

Named SQL Server instance:

```text
Server=MYPC\SQL2025
Database=Cadenza
Authentication=Windows Authentication
```

SQL Server Authentication:

```text
Server=SERVERNAME
Database=Cadenza
Authentication=SQL Server Authentication
User name=cadenza_user
Password=<your password>
```

## Configuration Files

Cadenza normally stores database configuration and local UI settings in:

```text
%APPDATA%\visualtech.dk\Cadenza
```

The Database Setup dialog writes `appsettings.json` in this per-user folder. Window state, the selected library data scope, and column widths are stored there as well. Audio source bindings are stored in the catalog. Use **Settings → Manage Genres** to add full paths in **PRIME**, **NEW**, or **2nd SORT**. A new catalog starts without enabled audio sources. On upgrade, Cadenza preserves committed source paths and adopts the effective former intake as a NEW source when its ownership is clear.

The installer does not ship an `appsettings.json` file. On first startup, Cadenza prompts for SQL Server setup before it attempts any database connection. The LocalDB values shown in the setup dialog are only a suggestion; Cadenza does not automatically connect to LocalDB when no connection has been configured.

Cadenza reads its runtime settings from the per-user location. Use Database Setup to change the connection while retaining the other settings. Keep the settings and coordination directories when reinstalling on the same workstation.

Cadenza saves a SQL Authentication password as a Windows DPAPI `CurrentUser` value under `ProtectedSqlPasswords`. The connection string stores the server, database, login name, and connection options. On upgrade, Cadenza protects an existing plaintext password, verifies it from the staged settings file, then atomically replaces the file. Restarting under the same Windows user uses the saved password automatically. A different user or a Windows profile that cannot decrypt the saved value is prompted for sign-in in Database Setup.

The former `%APPDATA%\visualtech.dk\MusicLibrary\appsettings.json` is preserved on upgrade. It and copies of older settings may still hold the original plaintext password. Once the new setup works, rotate that SQL password if a legacy copy could expose it. Save the replacement password using Database Setup and remove obsolete copies when no longer needed.

The connection string key is:

```json
{
  "ConnectionStrings": {
    "Cadenza": "Server=(localdb)\\MSSQLLocalDB;Database=Cadenza;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False"
  }
}
```

## Initial Data Import

When the database is empty, Cadenza prompts for an initial import file. You may select either a native `.cadenza.json` / `.json` backup or a Lotus Notes-compatible `.csv` file.

CSV files must use the Cadenza export format:

- Windows-1252 encoding
- semicolon-delimited fields
- quoted fields

After import, SQL Server becomes the live source of truth. Editing the source import file later does not change the application database.

## Native Library Backups

After installation and import, use:

```text
Settings > Export library backup...
```

The `.cadenza.json` backup contains the catalog, stable disc and track identities, and the last-known SQL index of audio roots, disc folders, and physical audio files. Builds with Manage Genres write format 8, which adds genre names, types, credit rules, source associations, and Unassigned track assignments. Supported native versions 3–7 and legacy CSV files remain usable for replacement. Keep a separate copy of the audio files and local settings.

To replace the catalog from a native backup or Lotus Notes-compatible CSV file, use:

```text
Settings > Replace library from file...
```

Cadenza previews the catalog counts, genre changes and repair issues before replacing the SQL catalog. Unreadable or structurally unsafe backups and CSVs with no records leave the catalog in place. Native restore keeps repairable records and isolates unsafe filepath evidence. Format 8 matches audio observations to local bindings by source identity, path, tier and optional genre. Foreign sources are retained as inactive history. Review and apply the receiving workstation's paths in Manage Genres, then refresh to verify them and rebuild **Unknown**. Keep a separate backup if you might need the current catalog again.

## Reconfiguring The Database

Use the in-app settings button:

```text
Settings > Select SQL server...
```

Or use the Start Menu shortcut:

```text
Cadenza > Database Setup
```

Save the new connection, then restart Cadenza.

### Moving a catalog to another workstation

Each SQL catalog has one writable Cadenza workstation profile. The profile identity lives under `%LOCALAPPDATA%\visualtech.dk\Cadenza\Coordination`. The SQL Server can be on another machine. If Cadenza reports that a different profile owns the catalog, use the owning workstation or transfer the catalog through a backup.

1. On the owning workstation, finish or recover journaled folder operations, then export a native backup and close Cadenza.
2. On the new workstation, select an empty catalog with a different database name and restore the native backup there. Use **Settings → Manage Genres** to review the restored sources and apply the local paths, then refresh Folder Tree.
3. Verify catalog contents and refresh the receiving workstation's audio roots. Imported paths are unverified SQL observations until scanned locally. Use the new catalog once you confirm it is ready.

### Upgrading and rolling back

Before upgrading a catalog, keep a SQL Server backup and a native backup made by the previous version. Keep the previous installer. Before restoring an older SQL backup, account for any catalog edits made after it. Close the app and let the scan worker exit, then have the database owner restore the pre-upgrade backup and use the matching earlier executable. Use the pre-upgrade native backup when importing into an earlier version. Cadenza 2.5.3 reads format 7 and the supported earlier formats.

On the first launch after upgrading from 2.5.1 or earlier, Cadenza creates the Music/index display-position table and fills it after the workspace opens. Leave Cadenza open while it prepares the positions, then restart to time startup with the saved index order.

Cadenza 2.5.0 rejects native backups with repeated root paths. Use the updated reader for a format-7 backup made after a tier handover that retains a shared historical path. An older reader can also reject rows with recoverable metadata. SQL downgrade checks protect repeated root paths, original restore evidence, and pending verified genre moves. Use the pre-upgrade SQL backup when the older schema cannot represent the current data.

Keep the protected Cadenza settings during rollback. If the earlier executable needs a SQL Authentication password, enter it from your approved source in that version's Database Setup under an isolated rollback profile. An older executable may save the password in plaintext. When returning to the current version, use the protected current settings or re-enter the password through its Database Setup.

The text-size offset is a per-user UI setting under `%APPDATA%\visualtech.dk\Cadenza`; it is not part of the SQL catalog or native library backup. Cadenza uses the Windows default application for `.flac` playback and does not install, bundle, or store a path to a music player.

To publish an update, create a GitHub Release whose tag matches the application version and attach the generated installer, for example `CadenzaSetup-2.7.0.exe`.

## Uninstall

Uninstall Cadenza from Windows Settings or Control Panel.

Uninstalling the application removes the installed program files. It does not remove:

- the SQL Server database
- the per-user configuration file
- user interface settings under `%APPDATA%`

Remove those manually if you want a completely clean machine.

## Building The Installer

This section is for developers or release builders.

Install the .NET 11 SDK and Inno Setup 6, then run:

```powershell
.\installer\build-installer.ps1
```

To build it from Visual Studio, publish the `Cadenza` project with the `CadenzaInstaller` publish profile. The profile publishes the app and then runs the Inno Setup compiler to create the installer.

The script publishes a self-contained, single-file `win-x64` build with ordinary non-composite
ReadyToRun compilation and invokes the Inno Setup compiler. The publish keeps the mixed-mode
WPF runtime DLLs alongside `Cadenza.exe` so they can load correctly on .NET 11. ReadyToRun increases
the release payload and installer size in exchange for reducing startup JIT work. Publish warnings are enabled
so unsupported ReadyToRun dependencies remain visible to release builders. Other runtime targets
are intentionally unsupported. Installer output is written to:

```text
artifacts\installer
```

The application executable, WPF windows, installed shortcuts, uninstall entry, and setup program share `src\Cadenza\Assets\Icons\Cadenza.ico`. The installer deploys a version-named copy and binds shortcuts to that explicit path so Windows cannot reuse an older executable-icon cache entry after an upgrade. Its original SVG source is `src\Cadenza\Assets\Icons\Cadenza.svg`; release builders can regenerate the multi-resolution ICO and PNG preview with `scripts\Build-CadenzaIcon.ps1` before packaging.

If Inno Setup is not installed or `ISCC.exe` is not on `PATH`, the script reports that directly.
