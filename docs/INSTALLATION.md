# Cadenza Installation Guide

This guide explains how to install Cadenza, connect it to SQL Server, and import the first catalog.

## Overview

The main window title is Cadenza Music Library. Cadenza is a Windows desktop application. Version 2.4.7 is packaged as a normal Windows setup program built with Inno Setup.

Cadenza stores its live catalog in SQL Server. Native JSON backups and CSV files are used only for initial import, replacement import, or recovery.

Cadenza was formerly Music Library. The setup file is CadenzaSetup-2.4.7.exe, and the executable is Cadenza.exe. New installations default to Program Files\Cadenza. Upgrades keep the installer identity and existing physical directory, replace standard old launchers/shortcuts, and show Cadenza in Windows. An upgraded installation may still reside under Program Files\Music Library.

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
- `Encrypt connection`: enables SQL connection encryption
- `Trust server certificate`: accepts the server certificate without separate certificate validation

Both options are selected by default. This encrypts SQL traffic while keeping LocalDB and SQL Server installations with self-signed certificates straightforward to configure. Windows Authentication remains the default and recommended authentication mode.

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

The Database Setup dialog writes `appsettings.json` in this per-user folder so normal users do not need to edit files under `Program Files`. `Settings > Audio storage folders...` writes this workstation's optional `PRIME`, `2nd SORT`, and `NEW` base paths to the same file. A blank path disables that tier after restart without deleting retained SQL filepath history; nonblank paths must be absolute and mutually distinct. The existing staging configuration identity and a physical path named `CD-RIP` remain compatible. Window state, selected library data scope, and column width settings are stored in the same folder.

The installer does not ship an `appsettings.json` file. On first startup, Cadenza prompts for SQL Server setup before it attempts any database connection. The LocalDB values shown in the setup dialog are only a suggestion; Cadenza does not automatically connect to LocalDB when no connection has been configured.

Cadenza does not read an app-local `appsettings.json` at runtime. To reset database setup, remove the per-user `appsettings.json` file above. To reset all local application settings, remove the folder.

The connection string key is:

```json
{
  "ConnectionStrings": {
    "Cadenza": "Server=(localdb)\\MSSQLLocalDB;Database=Cadenza;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=True"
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

The backup file uses the `.cadenza.json` extension. It contains the catalog and, in corrected format version 6, the last-known SQL index of configured audio roots, disc folders, and physical audio files. It does not copy the FLAC files themselves or include local UI settings. It is intended to replace the legacy CSV shape as the long-term full-library backup format.

To replace the catalog from a native backup or Lotus Notes-compatible CSV file, use:

```text
Settings > Replace library from file...
```

This clears and replaces the SQL catalog. Native JSON files are validated before replacement and may restore supported filepath observations as unverified SQL data; CSV files use the legacy CSV parser and replacement rules. Import never scans or changes audio files on disk. Keep a separate backup if you might need the current catalog again.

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

The text-size offset is a per-user UI setting under `%APPDATA%\visualtech.dk\Cadenza`; it is not part of the SQL catalog or native library backup. Cadenza uses the Windows default application for `.flac` playback and does not install, bundle, or store a path to a music player.

To publish an update, create a GitHub Release whose tag matches the application version and attach the generated installer, for example `CadenzaSetup-2.4.7.exe`.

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
ReadyToRun compilation and invokes the Inno Setup compiler. ReadyToRun increases the release
payload and installer size in exchange for reducing startup JIT work. Publish warnings are enabled
so unsupported ReadyToRun dependencies remain visible to release builders. Other runtime targets
are intentionally unsupported. Installer output is written to:

```text
artifacts\installer
```

The application executable, WPF windows, installed shortcuts, uninstall entry, and setup program share `src\Cadenza\Assets\Icons\Cadenza.ico`. The installer deploys a version-named copy and binds shortcuts to that explicit path so Windows cannot reuse an older executable-icon cache entry after an upgrade. Its original SVG source is `src\Cadenza\Assets\Icons\Cadenza.svg`; release builders can regenerate the multi-resolution ICO and PNG preview with `scripts\Build-CadenzaIcon.ps1` before packaging.

If Inno Setup is not installed or `ISCC.exe` is not on `PATH`, the script reports that directly.
