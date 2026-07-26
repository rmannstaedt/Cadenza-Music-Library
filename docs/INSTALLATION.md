# Music Library Installation Guide

This guide explains how to install Music Library, connect it to SQL Server, and import the first catalog.

## Overview

Music Library is a Windows desktop application. Version 2.3.8 is packaged as a normal Windows setup program built with Inno Setup.

Music Library stores its live catalog in SQL Server. Native JSON backups and CSV files are used only for initial import, replacement import, or recovery.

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

For the smoothest first startup, the login should also be able to create and migrate the `MusicLibrary` database. If the database already exists, the login needs permission to read and write the Music Library tables and to apply EF Core migrations.

If the application cannot connect to the configured SQL Server instance, it opens the Database Setup dialog.

## Install Music Library

1. Run the Music Library setup program.
2. Choose the installation folder.
3. Optionally create a desktop shortcut.
4. Start Music Library from the Start Menu or the final installer page.

The installer creates:

- `Music Library` Start Menu shortcut
- `Database Setup` Start Menu shortcut
- optional desktop shortcut

## First Startup

On startup, Music Library:

1. reads the per-user database configuration, if present
2. opens Database Setup if no SQL Server connection has been selected yet
3. connects to the selected SQL Server database
4. creates or migrates the database when permissions allow
5. prompts for an initial JSON or CSV import file if the database has no discs

If you cancel the import prompt, Music Library opens with an empty catalog. If the catalog is still empty next time the application starts, the import prompt appears again.

## Database Setup Dialog

The Database Setup dialog appears automatically if the configured SQL connection fails. You can also open it from the in-app settings button with `Select SQL server...`, or from the Start Menu shortcut named `Database Setup`.

Fields:

- `SQL Server`: server name or instance name
- `Database`: database name, normally `MusicLibrary`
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
Database=MusicLibrary
Authentication=Windows Authentication
```

SQL Server Express:

```text
Server=.\SQLEXPRESS
Database=MusicLibrary
Authentication=Windows Authentication
```

Named SQL Server instance:

```text
Server=MYPC\SQL2025
Database=MusicLibrary
Authentication=Windows Authentication
```

SQL Server Authentication:

```text
Server=SERVERNAME
Database=MusicLibrary
Authentication=SQL Server Authentication
User name=musiclibrary_user
Password=<your password>
```

## Configuration Files

Music Library normally stores database configuration and local UI settings in:

```text
%APPDATA%\visualtech.dk\MusicLibrary
```

The Database Setup dialog writes `appsettings.json` in this per-user folder so normal users do not need to edit files under `Program Files`. `Settings > Audio storage folders...` writes this workstation's `MUSIC`, `LESS GOOD`, and `INCOMING` base paths to the same file. The existing staging configuration identity and a physical path named `CD-RIP` remain compatible. Window state, selected library data scope, and column width settings are stored in the same folder.

The installer does not ship an `appsettings.json` file. On first startup, Music Library prompts for SQL Server setup before it attempts any database connection. The LocalDB values shown in the setup dialog are only a suggestion; Music Library does not automatically connect to LocalDB when no connection has been configured.

Music Library does not read an app-local `appsettings.json` at runtime. To reset database setup, remove the per-user `appsettings.json` file above. To reset all local application settings, remove the folder.

The connection string key is:

```json
{
  "ConnectionStrings": {
    "MusicLibrary": "Server=(localdb)\\MSSQLLocalDB;Database=MusicLibrary;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=True"
  }
}
```

## Initial Data Import

When the database is empty, Music Library prompts for an initial import file. You may select either a native `.musiclibrary.json` / `.json` backup or a Lotus Notes-compatible `.csv` file.

CSV files must use the Music Library export format:

- Windows-1252 encoding
- semicolon-delimited fields
- quoted fields

After import, SQL Server becomes the live source of truth. Editing the source import file later does not change the application database.

## Native Library Backups

After installation and import, use:

```text
Settings > Export library backup...
```

The backup file uses the `.musiclibrary.json` extension. It contains the catalog and, in corrected format version 6, the last-known SQL index of configured audio roots, disc folders, and physical audio files. It does not copy the FLAC files themselves or include local UI settings. It is intended to replace the legacy CSV shape as the long-term full-library backup format.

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
Music Library > Database Setup
```

Save the new connection, then restart Music Library.

## Checking For Updates

Use:

```text
Settings > Check for updates...
```

Music Library checks the latest published GitHub Release for `rmannstaedt/MusicLibrary` and compares its release tag, such as `v2.3.8`, with the running application version. If a newer release is available, Music Library offers to open the release download page.

The text-size offset is a per-user UI setting under `%APPDATA%\visualtech.dk\MusicLibrary`; it is not part of the SQL catalog or native library backup. Music Library uses the Windows default application for `.flac` playback and does not install, bundle, or store a path to a music player.

To publish an update, create a GitHub Release whose tag matches the application version and attach the generated installer, for example `MusicLibrarySetup-2.3.8.exe`.

## Uninstall

Uninstall Music Library from Windows Settings or Control Panel.

Uninstalling the application removes the installed program files. It does not remove:

- the SQL Server database
- the per-user configuration file
- user interface settings under `%APPDATA%`

Remove those manually if you want a completely clean machine.

## Building The Installer

This section is for developers or release builders.

Install Inno Setup 6, then run:

```powershell
.\installer\build-installer.ps1
```

To build it from Visual Studio, publish the `MusicLibrary` project with the `MusicLibraryInstaller` publish profile. The profile publishes the app and then runs the Inno Setup compiler to create the installer.

The script publishes a self-contained, single-file `win-x64` build with ordinary non-composite
ReadyToRun compilation and invokes the Inno Setup compiler. ReadyToRun increases the release
payload and installer size in exchange for reducing startup JIT work. Publish warnings are enabled
so unsupported ReadyToRun dependencies remain visible to release builders. Other runtime targets
are intentionally unsupported. Installer output is written to:

```text
artifacts\installer
```

The application executable, WPF windows, installed shortcuts, uninstall entry, and setup program share `Assets\Icons\MusicLibrary.ico`. The installer deploys a version-named copy and binds shortcuts to that explicit path so Windows cannot reuse an older executable-icon cache entry after an upgrade. Its original SVG source is `Assets\Icons\MusicLibrary.svg`; release builders can regenerate the multi-resolution ICO and PNG preview with `scripts\Build-MusicLibraryIcon.ps1` before packaging.

If Inno Setup is not installed or `ISCC.exe` is not on `PATH`, the script reports that directly.
