[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# This fixture remains as safety/reference evidence for the superseded utility.
# Its historical Apply/Rollback assertions are no longer runnable because those
# modes are deliberately disabled after adoption of the #dddd[a] convention.

$migrationScript = Join-Path $PSScriptRoot 'Invoke-AudioFolderNamingMigration.ps1'

foreach ($retiredMode in @('Apply', 'Rollback')) {
    try {
        & $migrationScript -Mode $retiredMode
        throw "Superseded mode $retiredMode unexpectedly ran."
    }
    catch {
        if ($_.Exception.Message -notlike '*permanently disabled*') {
            throw
        }
    }
}

Write-Host 'PASS: superseded Apply and Rollback modes are quarantined.'
return

$testWorkspace = Join-Path 'C:\Tmp' ("MusicLibraryFolderMigrationTests-" + [Guid]::NewGuid().ToString('N'))
$testRoot = Join-Path $testWorkspace 'audio'
$artifactRoot = Join-Path $testWorkspace 'artifacts'

function Assert-True {
    param(
        [Parameter(Mandatory)][bool]$Condition,
        [Parameter(Mandatory)][string]$Message
    )

    if (-not $Condition) {
        throw "Assertion failed: $Message"
    }
}

function New-FixtureDirectory {
    param(
        [Parameter(Mandatory)][string]$RelativePath,
        [string]$FileName = 'track.flac',
        [string]$Content = 'fixture audio bytes'
    )

    $path = Join-Path $testRoot $RelativePath
    [IO.Directory]::CreateDirectory($path) | Out-Null
    if (-not [string]::IsNullOrWhiteSpace($FileName)) {
        [IO.File]::WriteAllText((Join-Path $path $FileName), $Content, [Text.Encoding]::UTF8)
    }
    return $path
}

try {
    [IO.Directory]::CreateDirectory($artifactRoot) | Out-Null

    $ordinarySource = New-FixtureDirectory 'MUSIC\MODERN\Artist\0106 Album'
    $splitSource = New-FixtureDirectory 'MUSIC\CLASSICAL\Beethoven\1777a Symphonies'
    $musicalSource = New-FixtureDirectory "MUSIC\MUSICAL & PLAYS\'1492' Conquest of Paradise - Vangelis (0734)"
    $nestedDiscSource = New-FixtureDirectory 'MUSIC\MUSICAL & PLAYS\Chess\Chess (0708)' -FileName ''
    [IO.Directory]::CreateDirectory((Join-Path $nestedDiscSource 'disk 1')) | Out-Null
    [IO.File]::WriteAllText((Join-Path $nestedDiscSource 'disk 1\01 - Overture.flac'), 'nested fixture')
    $stagingSource = New-FixtureDirectory 'CD-RIP\CLASSICAL\1547 Gulda spielt Beethoven'
    $stagingMusicalSource = New-FixtureDirectory 'CD-RIP\MUSICAL & PLAYS\Den Sidste Slæderejse - Knud Møller (1796)'
    $secondarySource = New-FixtureDirectory 'MUSIC - LESS GOOD\MODERN\0864 Alternate Album'
    $unicodeSource = New-FixtureDirectory 'MUSIC\CLASSICAL\Dvořák\0201 Dvořák – Smyčcový kvartet' -FileName '01 – Allegro.flac'

    New-FixtureDirectory 'CD-RIP\-incoming-\prestomusic.com\9999 Unprocessed Download' | Out-Null
    New-FixtureDirectory 'UNRELATED SYSTEM AREA\9998 Must Not Be Scanned' | Out-Null
    New-FixtureDirectory 'MUSIC\MODERN\Artist\Existing Album -0123' | Out-Null

    New-FixtureDirectory 'MUSIC\MODERN\Collision\0107 Collision Album' | Out-Null
    New-FixtureDirectory 'MUSIC\MODERN\Collision\Collision Album -0107' | Out-Null

    New-FixtureDirectory 'MUSIC\MODERN\Duplicate One\0863 First Duplicate' | Out-Null
    New-FixtureDirectory 'MUSIC\MODERN\Duplicate Two\0863 Second Duplicate' | Out-Null

    $junctionSource = New-FixtureDirectory 'MUSIC\MODERN\Junction Artist\0300 Junction Album'
    $junctionTarget = Join-Path $testWorkspace 'junction-target'
    [IO.Directory]::CreateDirectory($junctionTarget) | Out-Null
    New-Item -ItemType Junction -Path (Join-Path $junctionSource 'linked-content') -Target $junctionTarget | Out-Null

    $longSource = New-FixtureDirectory 'MUSIC\CLASSICAL\Long Composer\0200 Long Album' -FileName ''
    $longChildOne = Join-Path $longSource ('A' * 80)
    $longChildTwo = Join-Path $longChildOne ('B' * 80)
    [IO.Directory]::CreateDirectory($longChildTwo) | Out-Null
    [IO.File]::WriteAllText((Join-Path $longChildTwo ('C' * 80 + '.flac')), 'long path fixture')

    $insideRootRejected = $false
    try {
        & $migrationScript -Mode Plan -RootPath $testRoot -OutputDirectory (Join-Path $testRoot 'migration-artifacts') | Out-Null
    }
    catch {
        $insideRootRejected = $_.Exception.Message -like '*OutputDirectory must be outside the audio root*'
    }
    Assert-True $insideRootRejected 'Artifact output inside the audio root must be rejected.'

    $plan = & $migrationScript -Mode Plan -RootPath $testRoot -OutputDirectory $artifactRoot
    Assert-True ([IO.File]::Exists($plan.ManifestPath)) 'Plan should create a manifest.'
    Assert-True ($plan.ReadyCount -eq 9) "Expected 9 Ready entries, found $($plan.ReadyCount)."
    Assert-True ($plan.AlreadyMigratedCount -eq 2) "Expected 2 already-migrated entries, found $($plan.AlreadyMigratedCount)."
    Assert-True ($plan.RejectedCount -eq 4) "Expected 4 rejected entries, found $($plan.RejectedCount)."

    $manifest = Get-Content -Raw -LiteralPath $plan.ManifestPath | ConvertFrom-Json -Depth 20
    Assert-True (@($manifest.Entries | Where-Object SourceRelativePath -like 'CD-RIP\-incoming-*').Count -eq 0) 'Incoming subtree must be excluded.'

    $ordinaryEntry = $manifest.Entries | Where-Object SourcePath -eq $ordinarySource
    Assert-True ($ordinaryEntry.TargetName -eq 'Album -0106') 'Ordinary identifier should move to the final token.'

    $splitEntry = $manifest.Entries | Where-Object SourcePath -eq $splitSource
    Assert-True ($splitEntry.TargetName -eq 'Symphonies -1777a') 'Split suffix should be preserved.'

    $musicalEntry = $manifest.Entries | Where-Object SourcePath -eq $musicalSource
    Assert-True ($musicalEntry.TargetName -eq "'1492' Conquest of Paradise - Vangelis -0734") 'Quoted title number must remain descriptive text.'

    $stagingMusicalEntry = $manifest.Entries | Where-Object SourcePath -eq $stagingMusicalSource
    Assert-True ($stagingMusicalEntry.TargetName -eq 'Den Sidste Slæderejse - Knud Møller -1796') 'Processed staging soundtrack should use the trailing legacy parser.'

    $unicodeEntry = $manifest.Entries | Where-Object SourcePath -eq $unicodeSource
    Assert-True ($unicodeEntry.TargetName -eq 'Dvořák – Smyčcový kvartet -0201') 'Unicode description should be preserved.'

    $longEntry = $manifest.Entries | Where-Object SourcePath -eq $longSource
    Assert-True ($longEntry.Inventory.MaximumSourcePathLength -gt 260) 'Long-path fixture should exceed 260 characters.'

    $junctionEntry = $manifest.Entries | Where-Object SourcePath -eq $junctionSource
    Assert-True ($junctionEntry.Status -eq 'Rejected') 'Candidate containing a junction must be rejected.'
    Assert-True ($junctionEntry.Inventory.ReparsePointCount -eq 1) 'Junction should be recorded in the inventory.'

    $implicitApplyRejected = $false
    try {
        & $migrationScript `
            -Mode Apply `
            -ManifestPath $plan.ManifestPath `
            -ApprovedManifestHash $plan.ManifestHash `
            -Confirmation APPLY | Out-Null
    }
    catch {
        $implicitApplyRejected = $_.Exception.Message -like '*requires at least one explicit EntryId*'
    }
    Assert-True $implicitApplyRejected 'Apply without explicit EntryId selection must be rejected.'

    $pilotEntries = @($ordinaryEntry, $splitEntry, $musicalEntry, ($manifest.Entries | Where-Object SourcePath -eq $stagingSource))
    $pilotIds = @($pilotEntries.EntryId)

    $apply = & $migrationScript `
        -Mode Apply `
        -ManifestPath $plan.ManifestPath `
        -ApprovedManifestHash $plan.ManifestHash `
        -EntryId $pilotIds `
        -Confirmation APPLY
    Assert-True ($apply.CompletedCount -eq $pilotIds.Count) 'Pilot apply should migrate every selected entry.'

    foreach ($entry in $pilotEntries) {
        Assert-True (-not [IO.Directory]::Exists($entry.SourcePath)) "Source should be absent after apply: $($entry.SourcePath)"
        Assert-True ([IO.Directory]::Exists($entry.TargetPath)) "Target should exist after apply: $($entry.TargetPath)"
    }

    $verification = & $migrationScript `
        -Mode Verify `
        -ManifestPath $plan.ManifestPath `
        -ApprovedManifestHash $plan.ManifestHash `
        -EntryId $pilotIds
    Assert-True ($verification.MigratedCount -eq $pilotIds.Count) 'Verify should recognize every selected entry as migrated.'

    $rollback = & $migrationScript `
        -Mode Rollback `
        -ManifestPath $plan.ManifestPath `
        -ApprovedManifestHash $plan.ManifestHash `
        -EntryId $pilotIds `
        -Confirmation ROLLBACK
    Assert-True ($rollback.CompletedCount -eq $pilotIds.Count) 'Rollback should restore every selected entry.'
    Assert-True ($apply.JournalPath -ne $rollback.JournalPath) 'Apply and rollback must have unique journal paths.'

    $applyHeader = Get-Content -LiteralPath $apply.JournalPath -TotalCount 1 | ConvertFrom-Json
    Assert-True ($applyHeader.EventType -eq 'RunHeader') 'Journal should start with a run header.'
    Assert-True ($applyHeader.RunId -eq $apply.RunId) 'Journal header should identify its run.'
    Assert-True ($applyHeader.ManifestHash -eq $plan.ManifestHash) 'Journal header should record the approved manifest hash.'
    Assert-True (@($applyHeader.EntryIds).Count -eq $pilotIds.Count) 'Journal header should record the selected entries.'

    foreach ($entry in $pilotEntries) {
        Assert-True ([IO.Directory]::Exists($entry.SourcePath)) "Source should exist after rollback: $($entry.SourcePath)"
        Assert-True (-not [IO.Directory]::Exists($entry.TargetPath)) "Target should be absent after rollback: $($entry.TargetPath)"
    }

    $interruptedEntry = $manifest.Entries | Where-Object SourcePath -eq $nestedDiscSource
    [IO.Directory]::Move($interruptedEntry.SourcePath, $interruptedEntry.TargetPath)

    $interruptedVerification = & $migrationScript `
        -Mode Verify `
        -ManifestPath $plan.ManifestPath `
        -ApprovedManifestHash $plan.ManifestHash `
        -EntryId $interruptedEntry.EntryId
    Assert-True ($interruptedVerification.MigratedCount -eq 1) 'Verify should recover state after an unjournaled completed move.'

    $interruptedRollback = & $migrationScript `
        -Mode Rollback `
        -ManifestPath $plan.ManifestPath `
        -ApprovedManifestHash $plan.ManifestHash `
        -EntryId $interruptedEntry.EntryId `
        -Confirmation ROLLBACK
    Assert-True ($interruptedRollback.CompletedCount -eq 1) 'Rollback should recover an unjournaled completed move.'

    $tamperedManifest = Join-Path $artifactRoot 'tampered-manifest.json'
    [IO.File]::Copy($plan.ManifestPath, $tamperedManifest)
    [IO.File]::AppendAllText($tamperedManifest, ' ')
    $hashRejected = $false
    try {
        & $migrationScript `
            -Mode Verify `
            -ManifestPath $tamperedManifest `
            -ApprovedManifestHash $plan.ManifestHash `
            -EntryId $ordinaryEntry.EntryId | Out-Null
    }
    catch {
        $hashRejected = $_.Exception.Message -like '*Manifest hash mismatch*'
    }
    Assert-True $hashRejected 'Tampered manifest must be rejected by its hash.'

    Write-Output 'All audio-folder naming migration tests passed.'
}
finally {
    $resolvedTestRoot = [IO.Path]::GetFullPath($testWorkspace)
    $resolvedTempRoot = [IO.Path]::GetFullPath('C:\Tmp')
    if (-not $resolvedTestRoot.StartsWith($resolvedTempRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to clean unexpected test path: $resolvedTestRoot"
    }
    if ([IO.Directory]::Exists($resolvedTestRoot)) {
        Remove-Item -LiteralPath $resolvedTestRoot -Recurse -Force
    }
}
