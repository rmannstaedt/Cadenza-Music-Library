# Cadenza architecture acceptance test plan

Use the [validation candidate](../artifacts/validation/stage11-architecture-b08caee2c16c423b8d2e468a2fd92f26/publish/) for this run. Open the entire publish folder, then launch `Cadenza.exe` with its companion files beside it. The [completed implementation plan](../.agents/implementation-plans/completed/2026-11-22-architecture-hardening.md) records the findings and the engineering verification.

**Post-completion user test: mandatory.** Use a disposable Windows account or VM, new SQL catalogs, and copied FLACs. Use catalog A for source edits and B to receive imports. LocalDB is sufficient for the main walkthrough. The second-workstation and remote certificate tests name their additional prerequisites.

Record **Pass**, **Fail**, or **Needs test environment** against each case. For a failure, record the case number, the last completed step, and the message or row you observed. Include a screenshot of the test data if it helps.

## 1. Prepare the test profile, catalog, and audio folders

1. Sign in to a fresh disposable Windows account or VM. Close any Cadenza window in that session. If using a VM, copy the complete publish folders into it.
2. Open PowerShell in that account and run the block below. It creates the test CSV, the audio folders, and the profile's initial storage configuration. All three tier settings are explicit before the first launch.
3. In File Explorer, open `%USERPROFILE%\Cadenza-Architecture-Test` and put copies of FLACs at the paths shown below. Two different source files are convenient for the split, though the test works with two copies of one file.
4. For the upgrade check in case 2, launch the [pre-hardening publish](../artifacts/validation/architecture-baseline-publish-5c23f7e08e38450eb9bbb9749bd6ef24/) first. To begin with the candidate, open the candidate directly and start at case 3 after completing setup.
5. In **Database Setup**, enter `(localdb)\MSSQLLocalDB` as **SQL Server** and `Cadenza_Architecture_A` as **Database**. Select **Windows Authentication**, then choose **Test connection** and **Save**. Use a fresh name if that test database already exists. Continue to refer to it as A.
6. When Cadenza asks for an initial import, select `seed.csv` from the test folder. If you have already dismissed that prompt, confirm you are in A, then use **Settings → Replace library from file...** to import `seed.csv`.
7. Select **ALL → Music → index**. Confirm that the fixture titles can be found and that **Settings → Audio storage folders...** shows `PrimeOriginal` for PRIME, blank for 2nd SORT, and `Incoming` for NEW. Close the settings dialog with **Cancel**.

```powershell
$testRoot = Join-Path $env:USERPROFILE 'Cadenza-Architecture-Test'
$currentSettings = Join-Path $env:APPDATA 'visualtech.dk\Cadenza'
$legacySettings = Join-Path $env:APPDATA 'visualtech.dk\MusicLibrary'
if ((Test-Path -LiteralPath $testRoot) -or
    (Test-Path -LiteralPath $currentSettings) -or
    (Test-Path -LiteralPath $legacySettings)) {
    throw 'Use a fresh disposable Windows profile for this setup.'
}

$folders = @(
    'PrimeOriginal\BAROQUE\0123 Move proof folder'
    'PrimeOriginal\CLASSICAL\0124 Split proof folder'
    'PrimeOriginal\CLASSICAL\0125 Copy proof folder'
    'PrimeOriginal\CLASSICAL\0126 Rename proof folder'
    'PrimeReplacement\CLASSICAL'
    'Incoming\CLASSICAL\0127 Publication proof folder'
)
foreach ($folder in $folders) {
    $null = [IO.Directory]::CreateDirectory((Join-Path $testRoot $folder))
}

$null = [IO.Directory]::CreateDirectory($currentSettings)
$settings = @{
    AudioStorage = @{
        CuratedBasePath = Join-Path $testRoot 'PrimeOriginal'
        SecondaryBasePath = ''
        StagingBasePath = Join-Path $testRoot 'Incoming'
    }
} | ConvertTo-Json -Depth 3
[IO.File]::WriteAllText((Join-Path $currentSettings 'appsettings.json'), $settings)

$seed = @'
"genre";"CDkey";"CDtitle";"composer";"opus";"title";"conductor";"orchestra";"artist";"FiledAs";"SoundQuality";"label";"CDnotes";"notes"
"Baroque";"123";"Move proof album";"Fixture composer";"";"Move catalog work";"";"";"";"";"";"";"";""
"Classical";"124";"Split proof album";"Fixture composer";"";"Split work one";"";"";"";"";"";"";"";""
"Classical";"124";"Split proof album";"Fixture composer";"";"Split work two";"";"";"";"";"";"";"";""
"Classical";"125";"Copy proof album";"Fixture composer";"";"Copy catalog work";"";"";"";"";"";"";"";""
"Classical";"126";"Rename proof album";"Fixture composer";"";"Rename catalog work";"";"";"";"";"";"";"";""
"Classical";"127";"Publication proof album";"Fixture composer";"";"Publication catalog work";"";"";"";"";"";"";"";""
"Classical";"130";"Renumber proof album";"Fixture composer";"";"Renumber catalog work";"";"";"";"";"";"";"";""
"Classical";"131";"Track move source";"Fixture composer";"";"Work staying on source";"";"";"";"";"";"";"";""
"Classical";"131";"Track move source";"Fixture composer";"";"Work to reassign";"";"";"";"";"";"";"";""
"Classical";"132";"Track move destination";"Fixture composer";"";"Destination original work";"";"";"";"";"";"";"";""
"Classical";"133";"Number reuse proof";"Fixture composer";"";"Work to keep";"";"";"";"";"";"";"";""
"Classical";"133";"Number reuse proof";"Fixture composer";"";"Original number two work";"";"";"";"";"";"";"";""
"Classical";"134";"Independent edit proof";"Fixture composer";"";"Independent original title";"";"";"";"";"";"";"";""
'@
[IO.File]::WriteAllText((Join-Path $testRoot 'seed.csv'), $seed, [Text.Encoding]::ASCII)
Write-Output $testRoot
```

| Audio folder under the test directory | File name to use |
| --- | --- |
| `PrimeOriginal\BAROQUE\0123 Move proof folder` | `01 Move catalog work.flac` |
| `PrimeOriginal\CLASSICAL\0124 Split proof folder` | `01 Split work one.flac` and `02 Split work two.flac` |
| `PrimeOriginal\CLASSICAL\0125 Copy proof folder` | `01 Copy catalog work.flac` |
| `PrimeOriginal\CLASSICAL\0126 Rename proof folder` | `01 Rename catalog work.flac` |
| `Incoming\CLASSICAL\0127 Publication proof folder` | `01 Publication catalog work.flac` |

**Pass** when there are ten catalog discs and 13 tracks before any edits, and the five test folder occurrences appear after the scan. Disc 0130 has catalog data only so it can be used for the renumber fixture.

**Switching catalogs later.** Use **Settings → Select SQL server...**, set the test database name, choose **Save**, then close and relaunch the candidate. At startup for a fresh catalog B, either import the specified backup at the initial prompt or dismiss that prompt and use the specified replacement action. Check the database name in **Select SQL server...** before confirming **Replace library from file...**. Keep A's and B's names in your test notes.

## 2. Upgrade an existing catalog and keep a legacy backup pair

1. In the pre-hardening build on A, choose **Settings → Export library backup...** and save `legacy-base.cadenza.json` in the test directory.
2. In **ALL → Music → index**, search for `Independent original title`. Select that row and press **Enter**. Change its track **Title** to `Legacy preview title` and choose **OK**.
3. Export `legacy-newer.cadenza.json`. Open the two files in a text editor and check that both show `"formatVersion": 6`. Close the files. Case 11 uses this pair.
4. Leave **PRIME → Classical → folder tree** selected. Close the old app and launch the candidate from its own publish folder using the same account.
5. Confirm that A opens using the saved Windows sign-in. Check that `Legacy preview title` and the existing Disc IDs are present. Confirm that the saved scope, view, and tier paths are still usable. Once scanning finishes, inspect one known folder and open its catalog editor to check **File locations**.
6. Export a new backup and check that it has `"formatVersion": 7` and nonempty `portableId` values on discs and tracks.

**Pass** when the upgrade opens the same catalog and profile without an SQL setup prompt, the saved record and path settings are usable, and export writes format 7. The isolated [upgrade and rollback rehearsal](../artifacts/validation/stage11-upgrade-b08caee2c16c423b8d2e468a2fd92f26/evidence.txt) also checked an actual pre-upgrade SQL backup and the earlier exporter.

## 3. Browse while startup scans and check worker shutdown

1. In the candidate on A, select **PRIME → Classical → folder tree** and close Cadenza to make it the restored view.
2. Reopen it. As soon as the window is usable, switch to **ALL → Music → index** and search for `Move catalog work`. Then go to **PRIME → Classical → folder tree** again.
3. While **Startup scan in progress** is visible, check that the refresh controls wait for startup, and that you can still browse, search, or open a catalog editor. If Disc 0126 is already visible and ready for conversion, open its preview and try **Perform rename** while the scan holds the operation lock. A busy message should leave the source available for a fresh preview. If the scan finishes first and the rename succeeds, use **Preview reverse...** to put the folder back before case 5. Judge contention only if you observed the overlap.
4. Wait for the scan to finish. Check that the refresh buttons are available and **Refresh view** completes. Reopen Folder Tree and change tiers a few times. Opening views should use the retained rows without starting another startup scan.
5. With A closed, temporarily rename the test `Incoming` base to `Incoming.offline`. Leave `PrimeOriginal` available. Reopen A and inspect **ALL → Music → folder tree**. The unavailable base should be reported as an issue, and the available PRIME roots should still show their known folders. Close the app and restore the name `Incoming`.
6. If scanning lasts long enough on the next restart, close the main window while it runs. In Task Manager's **Details** tab, use the **Command line** column to identify the test `Cadenza.exe` child with `--startup-audio-scan-worker`. Confirm that it exits, then reopen A and verify that refresh becomes available after startup again.

**Pass** when the app remains navigable, visible progress matches the scan state, available roots finish despite an unavailable base, and normal close leaves the worker gone. If the small fixture finishes before you can close it or try a rename during the lock, use the controlled worker and contention checks in case 13. The [packaged worker evidence](../artifacts/validation/stage11-architecture-b08caee2c16c423b8d2e468a2fd92f26/evidence.txt) covers 65,672 test files and forced parent exit.

## 4. Check the single-writer rule

1. While the candidate is open on A, try to launch the same candidate a second time in the same Windows session. A message should say Cadenza is already running. Dismiss it and continue in the original window.
2. For the workstation check, use a disposable catalog on a SQL Server reachable from two different Windows profiles. Point both profiles at the **same server, instance, and database**, with a permitted test sign-in for each. A private LocalDB instance under each account gives each profile its own database.
3. Give each profile its own explicit temporary tier settings as in case 1. From the first profile, open the shared test catalog and create or import a recognizable test disc. Confirm its folder becomes known, then close the app.
4. From the second profile, use **Database Setup** to connect to the same test catalog and launch normally. Expect the message that another Cadenza workstation profile owns it.
5. Return to the first profile and reopen the shared catalog. Verify the test disc and first profile's filepath binding. Switch back to A before continuing.

**Pass** when the same-session launch is refused, and a second workstation profile with valid SQL access cannot adopt the first profile's catalog. LocalDB users can use the two-profile SQL fixture in case 13 for the second check.

## 5. Preview, reject, perform, and reverse a folder rename

1. After startup finishes in A, select **PRIME → Classical → folder tree**. Select the file under `0126 Rename proof folder`. Open **Convert selected to #dddd format...**.
2. Review the proposed source, target, and file list. Close the preview and verify in Explorer that the directory still has its original name.
3. Select files from both 0125 and 0126 with **Ctrl+click**, then open **Convert selected to #dddd format...** again. While the two-folder preview is open, copy an extra FLAC into the 0126 source folder and name it `02 Extra fixture.flac`. Choose **Perform rename**.
4. Verify that revalidation blocks the batch. In Explorer, confirm that both folder names and the files under them are intact. Remove `02 Extra fixture.flac` and close the preview.
5. Select only the 0126 row, create a fresh preview, and choose **Perform rename**. Verify a completed entry and the target `Rename proof folder #0126` on disk. In Folder Tree, confirm Disc 0126 points to the target. Refresh the view and verify that the target is its only known folder.
6. Use **Preview reverse...** from the completed result. Check the destination, then choose **Perform rename** in the reverse preview. After closing both previews, confirm `0126 Rename proof folder` is back on disk and visible after refresh.

**Pass** when preview and cancellation leave the source intact, a changed inventory blocks the old plan, and each approved rename produces one verified target. Case 13 covers a stop between the physical rename and the SQL update, including a remapped root and the **Retry folder recovery** control.

## 6. Move, split, and copy test folders

### Move a folder to a different physical genre

1. In A, confirm **PRIME → Baroque → folder tree** shows Disc 0123 and **Baroque → index** contains `Move catalog work`.
2. In Explorer, move the whole `0123 Move proof folder` directory from `PrimeOriginal\BAROQUE` to `PrimeOriginal\CLASSICAL`. Keep its name and file intact.
3. Select **PRIME → Classical → folder tree** and choose **Refresh view**. Then choose **Refresh view** in **Baroque → folder tree**. Expect the Classical pane to show Disc 0123 as `Move proof album`, its catalog title, and the old source to leave the known tree after both scans.
4. In Explorer, rename the copied test FLAC in the moved folder to `01 Move catalog work revised.flac`. Return to **Classical → folder tree**, select the formerly known file row, and choose **Refresh selected**. Confirm the new filename appears and the row still belongs to Disc 0123.
5. In **ALL**, check that `Move catalog work` is still in **Baroque → index**. Open the record and confirm its genre is **Baroque** and **File locations** shows the Classical path.

**Pass** when the physical row follows the folder, its catalog title and Disc ID remain correct, and selected refresh works from its new physical view.

### Split one disc into two folder occurrences

1. In `PrimeOriginal\CLASSICAL`, rename `0124 Split proof folder` to `0124a Split proof folder` and create `0124b Split proof folder` beside it.
2. Move `02 Split work two.flac` from the `a` folder to the `b` folder.
3. In **PRIME → Classical → folder tree**, choose **Refresh view**. Expand or inspect both folder headings under Disc 0124.
4. In **ALL → Classical → index**, check that Disc 0124 still has its two original catalog tracks.

**Pass** when both suffixed folders appear under Disc 0124 with one physical file in each.

### Copy a folder as a separate disc

1. In **ALL → Classical → index**, select the track on Disc 0125. Use **New disc**, enter `Independent copy album` as **Disc title** and `Independent copy work` as the track **Title**, and save with **OK**. Record the assigned Disc ID.
2. In Explorer, copy the original folder to a new sibling in `PrimeOriginal\CLASSICAL`. Name the copy with the new ID, padded to four digits if needed, followed by a space and `Independent copy folder`.
3. In **PRIME → Classical → folder tree**, choose **Refresh view**. Check the original and the copy. Open each catalog disc to verify that its title and path identify the intended occurrence.

**Pass** when the source uses Disc 0125 and the copy uses the newly assigned ID, even though their FLAC contents are the same.

## 7. Remap a root and check retained observations

1. After confirming that Disc 0126 is known in `PrimeOriginal\CLASSICAL`, open **Settings → Audio storage folders...**. Change **PRIME** from `PrimeOriginal` to the empty, reachable `PrimeReplacement` base. Save and restart the candidate on A.
2. After scanning, open **PRIME → Classical → folder tree**. Check that Disc 0126 is absent from the known tree. In **NEW → Music → folder tree → Unknown**, look for the unresolved observation. A completed scan of the empty replacement can show **Missing** after retirement as **Stale**. Select the unresolved 0126 folder and choose **Forget selected...**. Cancel once and confirm the observation is still listed. Repeat and confirm removal of that folder's SQL observation, then verify its catalog track and the original file in `PrimeOriginal` are still present.
3. In Explorer, copy `0126 Rename proof folder` and its FLAC to `PrimeReplacement\CLASSICAL`. Select **PRIME → Classical → folder tree** and choose **Refresh view**. Confirm that the path becomes known after this local scan and that **File locations** for 0126 points at the replacement.
4. Return **PRIME** to `PrimeOriginal` in settings. Save, restart, and confirm Disc 0126 is known at its original path after the scan.
5. Blank **PRIME** in settings, save, and restart. Check that the PRIME selector is absent and that **ALL → Classical → index** still contains the catalog work. Restore the original PRIME path and restart to verify the tree becomes available again.

**Pass** when a remap retires prior evidence, a scanned copy becomes known on the replacement, and disabling a tier hides its physical scope while the catalog remains available. The root synchronizer fixture in case 13 verifies the retained SQL history before another scan.

## 8. Verify a detached Folder Tree pane and the editor update together

1. On A with both test tiers restored, select **NEW → Music → folder tree → INCOMING** and confirm `01 Publication catalog work.flac` is present under Disc 0127.
2. Double-click the **INCOMING** tab header to detach the pane. Select the test file in the detached window and leave the window open.
3. In the main window, keep **NEW** selected and open **Music → index**. Find `Publication catalog work`, select it, and press **Enter**. Confirm the editor shows the known path below `Incoming\CLASSICAL`.
4. Choose **Edit disc**, change **Disc title** to `Publication title after save`, then choose **OK**.
5. Inspect the already-open detached pane. It should show the new catalog title with the same physical file selected. Return to the main window and confirm the current scope and view still match your choice. Close the detached pane to reattach it, then return to Folder Tree and check the title again.
6. Switch between **ALL**, **PRIME**, and **NEW** while searching in ordinary catalog views. Check that the final view and scope show their own completed result, including a remembered selection when that row is still present there.

**Pass** when already-prepared and detached views reflect the saved state, a surviving row remains selected, and publication does not pull you back into another view. Case 13 covers a forced display-read failure after a successful commit, a read spanning concurrent SQL work, and cancellation.

## 9. Round-trip a version 7 backup and test approval invalidation

1. In A, complete all earlier audio checks, wait for scanning to finish, and export `A-baseline.cadenza.json`.
2. Open the candidate on a fresh `Cadenza_Architecture_B` and import `A-baseline.cadenza.json` as the first file or via **Settings → Replace library from file...**. Confirm the replacement only after checking the B database name. Open **ALL → Music → index** and verify that B contains the same test records and Disc IDs.
3. Export `B-round-trip.cadenza.json`. In a text editor, find Disc 0133 in both files. Check that its `portableId` and both tracks' `portableId` values match between A and B. Keep both backup files.
4. Return to A, open the current track on Disc 0134, set its track title to `Independent approved title`, save, and export `A-proposed.cadenza.json`.
5. In B, open **Settings → Import new or modified library data...**, choose `A-proposed.cadenza.json`, and verify the preview shows the update. Choose **Cancel**. Reopen the track and confirm its previous title is present.
6. In Explorer, copy `A-proposed.cadenza.json` to `A-expiry-test.cadenza.json`. Open the copy through the same incremental import menu and leave **Review incremental import** open. In a text editor, add one blank line at the very end of that copy, save it, and close the editor.
7. Return to the open preview and choose **Apply changes**. Expect **Import preview expired** and an instruction to open a fresh preview. Confirm B still has the previous title. Leave B in that state for case 10.

**Pass** when replacement preserves stable identities, cancellation leaves catalog data intact, and changing the file after approval was prepared prevents application. Case 13 extends this to SQL data changed after preview and an import whose commit acknowledgement is lost.

## 10. Check Disc ID changes, track reassignment, and reused numbers

1. In B, select `Original number two work` on Disc 0133, open the editor, and choose **Delete track...**. Read the confirmation and verify that it affects one track. Keep `Work to keep` on 0133.
2. Select the remaining 0133 row, choose **New track**, and save the title `Different work at number two`. Export `B-before-merge.cadenza.json`. Confirm 0133 now has a `trackIndex` of 2 for the replacement and its `portableId` differs from the original second track in `A-baseline.cadenza.json`.
3. Switch to A. Open `Work to reassign` on Disc 0131. Choose **Edit disc ID**, enter `0132`, and choose **OK**. Verify that the moved track appears under 0132 and `Work staying on source` remains on 0131.
4. In A, edit the track title `Original number two work` on 0133 to `Source update to the original work`. Save and export `A-structural.cadenza.json`. The independent update on 0134 from case 9 is part of this export.
5. Copy that export to `A-structural-renumber.cadenza.json`. Open the copy in a text editor. Find the disc titled `Renumber proof album` and change that disc's `"discIndex": 130` to `"discIndex": 230`. Keep its `portableId`, tracks, and timestamps as exported. The fixture has no audio folder for this disc. Save and close the copy.
6. Switch to B and choose **Settings → Import new or modified library data...**. Open `A-structural-renumber.cadenza.json` and check the preview against the table below.
7. Choose **Apply changes**. In **ALL → Music → index**, verify each result in B, then close and reopen B and verify the same results. Preview the same file again. The already applied title edit should be skipped as current, and the unresolved decisions should still be shown.

| Record | Expected preview | Expected after applying to B |
| --- | --- | --- |
| Disc 0130 shown as 0230 in the backup | **Needs review** explains the two Disc IDs | Same disc remains at 0130 |
| `Work to reassign` from 0131 to 0132 | **Needs review** shows source and destination | The work remains on 0131 |
| Track 2 on Disc 0133 | **Conflict** identifies the different tracks at the same number | `Different work at number two` remains present |
| Disc 0134 track | **Update** for the eligible newer title | `Independent approved title` is saved |

**Pass** when eligible changes apply and the three structural or identity cases retain their original B state. The edited backup copy in step 5 represents the same disc under a different number. The editor's **Edit disc ID** exercises the track-move case in step 3.

## 11. Restore a legacy backup and review a numeric match

1. Use a fresh disposable `Cadenza_Architecture_LegacyTarget` catalog. Restore `legacy-base.cadenza.json` from case 2 through the initial prompt or **Settings → Replace library from file...**.
2. Confirm that `Independent original title` is present on Disc 0134. Export it from the candidate and verify the new backup uses format 7 with a portable identity on that disc and its track.
3. Choose **Settings → Import new or modified library data...** and pick `legacy-newer.cadenza.json`. Find the update to 0134. Its existing-number match should require confirmation. Cancel the first preview and confirm the title is still the old one.
4. Open the same incremental import again. Check **Confirm** for the matching track on 0134, then choose **Review confirmed matches**. Review the newly calculated changes, then choose **Apply changes**.
5. Verify that the track title becomes `Legacy preview title`. If you also have a V3, V4, or V5 backup suitable for testing, restore it into its own empty test catalog and compare the disc and track data to that file.

**Pass** when legacy replacement works and the newer legacy record updates only after the match is confirmed and the revised preview is applied. The archived [version 6 sample](../artifacts/validation/stage11-upgrade-b08caee2c16c423b8d2e468a2fd92f26/restored-previous-v6.cadenza.json) can exercise replacement on its own. The two files from case 2 exercise legacy match review.

## 12. Check SQL sign-in, saved passwords, and certificates

### Existing Windows sign-in

1. On A, open **Settings → Select SQL server...**. Verify that it prefills the correct server, test database, and **Windows Authentication**.
2. Close the dialog. Restart the candidate and confirm A opens from those settings.

**Pass** when everyday Windows sign-in opens the catalog directly. Case 2 exercises this across an upgrade.

### Existing saved SQL password

1. Close the candidate. In PowerShell from the pre-hardening publish folder, run `.\Cadenza.exe --configure-database`. Save a test login for a fresh disposable catalog such as `Cadenza_Architecture_SqlAuth` on a test server that permits SQL Server Authentication. Record the server name and encryption and trust checkbox states. Launch the older build normally, verify that it opens the test catalog, then close it.
2. Launch the candidate using the same Windows profile. Verify that it opens the test catalog without a password prompt.
3. In that disposable Windows profile, open `%APPDATA%\visualtech.dk\Cadenza\appsettings.json` locally. Check for a `ProtectedSqlPasswords` entry and inspect the chosen connection string for the absence of a `Password` or `Pwd` field. Keep the contents of both login fields and protected values out of any screenshots.
4. In **Settings → Select SQL server...**, verify the server, database, and existing certificate choices. Cancel the dialog. Close and reopen the app once more to verify that the saved sign-in works again.
5. If you export a native backup from this test catalog, confirm it contains the catalog and no login or protected-password fields.
6. To check the different-user behavior, copy that disposable test settings file into the settings folder of a second disposable Windows profile. Run `.\Cadenza.exe --configure-database` in PowerShell from the candidate publish folder in that profile. Verify that it displays a saved-password error, retains the server and login name, and shows a blank password box. Cancel the dialog.

**Pass** when first launch protects and reuses the saved password, restart keeps the sign-in usable, and the second Windows user is asked to enter the password. Use the SQL settings fixtures in case 13 to verify a failed protection or write and the subsequent retry.

### Certificate validation for a new remote server

1. Start **Database Setup** with a saved LocalDB or other test endpoint. Type the DNS name of a different test SQL Server. Check that **Encrypt connection** is selected and **Trust a self-signed server certificate** is clear. If a SQL password was prefilled for the previous endpoint, check that it clears.
2. For a test server with a certificate trusted by Windows and valid for its name, enter the test sign-in and choose **Test connection**. It should succeed with validation enabled.
3. For a reachable test server with a self-signed certificate that Windows does not trust, use valid test credentials and choose **Test connection** with the trust box clear. Expect failure. Select **Trust a self-signed server certificate** for that test server and try again. Expect success.
4. Close with **Cancel** to preserve the earlier saved test connection, or save only if you mean to use the new endpoint for this disposable profile.

**Pass** when a new remote endpoint begins with certificate validation, and the controlled self-signed server requires the explicit compatibility choice. Record this case as **Needs test environment** if suitable servers are unavailable.

## 13. Reproduce timing and failure cases with isolated fixtures

The completed plan records the passing automated runs. These commands reproduce the exact failure paths and persistence checks using test-owned catalogs, files, and processes. Run them in PowerShell from the solution directory with the .NET SDK and LocalDB available. The filters below exclude the desktop keyboard and mouse automation collections.

```powershell
Set-Location -LiteralPath 'D:\Visual Studio\Cadenza Music Library'
```

| Finding | Fixture names to run | Pass condition |
| --- | --- | --- |
| Scan and rename serialization, original-root recovery, and retry | `WindowsAudioLocationOperationLockTests`, `AudioFolderTransformationExecutionServiceTests`, `AudioFolderOperationRepositoryTests`, `FolderTreePresentationTests` | A scan cannot write old paths past a completed rename. Interrupted work reconciles once using the original root. An identical copy at a remapped path cannot verify the operation. Pending evidence blocks conflicting commands and enables retry. |
| Root remaps and physical folder reconciliation | `AudioStorageRootSynchronizerTests`, `AudioFolderMoveWorkflowTests`, `AudioFileLocationRepositoryTests` | A remap retires old evidence. A disabled same-path tier retains its SQL history. Both scan orders, unavailable source, split and copy preserve the correct disc associations. Forgetting observations preserves catalog and audio files. |
| Coherent reads and committed changes that cannot refresh the display immediately | `AudioLocationSnapshotConsistencyTests`, `AudioLocationSnapshotPublisherTests`, `AudioFolderTransformationExecutionServiceTests` | A read produces a coherent set of roots and file parents. A cancelled or failed read preserves the last usable snapshot. A completed rename stays completed with a separate refresh warning. |
| Changed SQL evidence, lost acknowledgement, and retry | `IncrementalImportApprovalTests`, `PortableCatalogBackupTests` | A stale file or catalog baseline leaves SQL unchanged. A lost acknowledgement resolves to a single committed receipt and the original counts. Number reuse never overwrites another track. |
| Writer admission and separate worker lifecycle | `CatalogWriterAdmissionTests`, `StartupAudioScanWorkerProcessTests`, `AudioLocationStartupScanTests` | A second profile is refused before migration. A standalone worker exits safely. The admitted worker publishes once and cancellation releases the worker and lease. Use the packaged worker evidence in case 3 for parent loss. |
| Role composition, browse projection, and migration stability | `CadenzaHostCompositionTests`, `ArchitectureBoundaryTests`, `Phase1BProjectionSearchTests`, `CadenzaMigrationTests`, `InstallerPackagingTests` | Each role resolves its intended dependencies, the browse route still returns complete results, previous data migrates, and package and schema checks pass. |
| Credential migration and recovery | `SqlConnectionSettingsTests`, `CadenzaRenameCompatibilityTests` | Verified protected settings survive restart. A blocked write or failed protection leaves the prior file available. An unreadable password produces a setup message. |

To run a row, put its fixture names after `FullyQualifiedName~` and join them with `|`. For example, run this for the interruption and recovery cases.

```powershell
dotnet test 'tests\Cadenza.Tests\Cadenza.Tests.csproj' --filter 'FullyQualifiedName~WindowsAudioLocationOperationLockTests|FullyQualifiedName~AudioFolderTransformationExecutionServiceTests|FullyQualifiedName~AudioFolderOperationRepositoryTests|FullyQualifiedName~FolderTreePresentationTests' /nodeReuse:false -p:UseSharedCompilation=false
```

To check that the historical SQL root seeds and the current EF model are still aligned, run the model check after the solution build.

```powershell
dotnet build 'Cadenza Music Library.slnx' /nodeReuse:false -p:UseSharedCompilation=false
dotnet tool run dotnet-ef migrations has-pending-model-changes --project 'src\Infrastructure\Cadenza.Infrastructure.csproj' --startup-project 'src\Cadenza\Cadenza.csproj' --context CadenzaDbContext --no-build
```

**Pass** when the selected tests finish green and EF reports no pending model changes. For the already measured desktop regressions and timings, see the [final WPF and performance run](../artifacts/validation/stage11-architecture-b08caee2c16c423b8d2e468a2fd92f26/results/architecture-complete.trx).

## 14. Finish the run

1. Record the build you used, the Windows account or VM, the test catalog names, and the result of each case. Keep the rename preview, the import conflict preview, and the relevant before-and-after backup copies when they help document a result.
2. Close the test application and confirm the matching startup worker has exited.
3. After reviewing the evidence, remove the disposable test catalogs, copied audio, and test profile or VM when you no longer need them. Retain the original fixture backups and your results for release acceptance.
