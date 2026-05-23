# Music Library Installation Guide

This guide explains how to install Music Library, connect it to SQL Server, and import the first catalog.

## Overview

Music Library is a Windows desktop application. Version 1.0 is packaged as a normal Windows setup program built with Inno Setup.

Music Library stores its live catalog in SQL Server. CSV files are used only for initial import, replacement import, or recovery.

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

1. reads the installed configuration
2. reads the per-user configuration override, if present
3. connects to SQL Server
4. creates or migrates the database when permissions allow
5. prompts for a CSV file if the database has no discs

If you cancel the CSV prompt, Music Library opens with an empty catalog. If the catalog is still empty next time the application starts, the CSV prompt appears again.

## Database Setup Dialog

The Database Setup dialog appears automatically if the configured SQL connection fails. You can also open it from the Start Menu shortcut named `Database Setup`.

Fields:

- `SQL Server`: server name or instance name
- `Database`: database name, normally `MusicLibrary`
- `Authentication`: Windows Authentication or SQL Server Authentication
- `User name` and `Password`: used only for SQL Server Authentication
- `Encrypt connection`: enables SQL connection encryption
- `Trust server certificate`: accepts the server certificate without separate certificate validation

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

Music Library reads configuration in this order:

1. `appsettings.json` beside `MusicLibrary.exe`
2. `%APPDATA%\visualtech.dk\MusicLibrary\appsettings.json`

The per-user file takes precedence. The Database Setup dialog writes the per-user file so normal users do not need to edit files under `Program Files`.

The connection string key is:

```json
{
  "ConnectionStrings": {
    "MusicLibrary": "Server=(localdb)\\MSSQLLocalDB;Database=MusicLibrary;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False"
  }
}
```

## CSV Import

When the database is empty, Music Library prompts for a CSV file.

The CSV file must use the Music Library export format:

- Windows-1252 encoding
- semicolon-delimited fields
- quoted fields

After import, SQL Server becomes the live source of truth. Editing the CSV file later does not change the application database.

## Reconfiguring The Database

Use the Start Menu shortcut:

```text
Music Library > Database Setup
```

Save the new connection, then start Music Library normally.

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

The script publishes a self-contained `win-x64` build and invokes the Inno Setup compiler. Installer output is written to:

```text
artifacts\installer
```

If Inno Setup is not installed or `ISCC.exe` is not on `PATH`, the script reports that directly.

