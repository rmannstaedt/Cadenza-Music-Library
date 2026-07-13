[CmdletBinding()]
param(
    [ValidateSet('Plan', 'Apply', 'Verify', 'Rollback')]
    [string]$Mode = 'Plan',

    [string]$RootPath,

    [string]$OutputDirectory,

    [string]$ManifestPath,

    [string[]]$EntryId = @(),

    [string]$ApprovedManifestHash,

    [string]$Confirmation
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:SupersededMutationMessage = @'
Apply and Rollback are permanently disabled in this superseded utility because it targets the abandoned " -dddd[a]" folder convention. Use the MusicLibrary Folder Tree workflow for approved " #dddd[a]" transformations.
'@.Trim()

if ($Mode -in @('Apply', 'Rollback')) {
    throw $script:SupersededMutationMessage
}

$script:SupportedRoots = @('MUSIC', 'MUSIC - LESS GOOD', 'CD-RIP')
$script:ManifestSchemaVersion = 1
$script:PathComparer = [StringComparer]::OrdinalIgnoreCase

function Get-NormalizedFullPath {
    param([Parameter(Mandatory)][string]$Path)

    $fullPath = [IO.Path]::GetFullPath($Path)
    $root = [IO.Path]::GetPathRoot($fullPath)

    if (-not $script:PathComparer.Equals($fullPath, $root)) {
        $fullPath = $fullPath.TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    }

    return $fullPath
}

function Test-IsSameOrDescendantPath {
    param(
        [Parameter(Mandatory)][string]$CandidatePath,
        [Parameter(Mandatory)][string]$ParentPath
    )

    $normalizedCandidate = Get-NormalizedFullPath $CandidatePath
    $normalizedParent = Get-NormalizedFullPath $ParentPath

    return $script:PathComparer.Equals($normalizedCandidate, $normalizedParent) `
        -or $normalizedCandidate.StartsWith(
            $normalizedParent + [IO.Path]::DirectorySeparatorChar,
            [StringComparison]::OrdinalIgnoreCase)
}

function Get-Sha256Text {
    param([Parameter(Mandatory)][string]$Text)

    $bytes = [Text.Encoding]::UTF8.GetBytes($Text)
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
}

function Get-FileSha256 {
    param([Parameter(Mandatory)][string]$Path)

    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToUpperInvariant()
}

function Get-StableEntryId {
    param(
        [Parameter(Mandatory)][string]$SourceRelativePath,
        [Parameter(Mandatory)][string]$TargetRelativePath
    )

    return (Get-Sha256Text "$SourceRelativePath`n$TargetRelativePath").Substring(0, 16)
}

function Get-DirectoryInventory {
    param(
        [Parameter(Mandatory)][string]$Path,
        [string]$ProjectedRootPath
    )

    if (-not [IO.Directory]::Exists($Path)) {
        throw "Directory does not exist: $Path"
    }

    $normalizedPath = Get-NormalizedFullPath $Path
    $projectedPath = if ([string]::IsNullOrWhiteSpace($ProjectedRootPath)) {
        $normalizedPath
    }
    else {
        Get-NormalizedFullPath $ProjectedRootPath
    }

    $items = @(Get-ChildItem -LiteralPath $normalizedPath -Force -Recurse -ErrorAction Stop |
        Sort-Object FullName)

    $incrementalHash = [Security.Cryptography.IncrementalHash]::CreateHash(
        [Security.Cryptography.HashAlgorithmName]::SHA256)

    try {
        [long]$totalBytes = 0
        [int]$fileCount = 0
        [int]$directoryCount = 0
        [int]$maximumSourcePathLength = $normalizedPath.Length
        [int]$maximumProjectedPathLength = $projectedPath.Length
        $reparsePointPaths = [Collections.Generic.List[string]]::new()

        $rootItem = Get-Item -LiteralPath $normalizedPath -Force -ErrorAction Stop
        if (($rootItem.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            $reparsePointPaths.Add('.')
        }

        foreach ($item in $items) {
            $relativePath = [IO.Path]::GetRelativePath($normalizedPath, $item.FullName)
            $projectedItemPath = [IO.Path]::Combine($projectedPath, $relativePath)
            $maximumSourcePathLength = [Math]::Max($maximumSourcePathLength, $item.FullName.Length)
            $maximumProjectedPathLength = [Math]::Max($maximumProjectedPathLength, $projectedItemPath.Length)

            if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                $reparsePointPaths.Add($relativePath)
            }

            if ($item.PSIsContainer) {
                $directoryCount++
                $line = "D|$relativePath`n"
            }
            else {
                $fileCount++
                $totalBytes += $item.Length
                $line = "F|$relativePath|$($item.Length)|$($item.LastWriteTimeUtc.Ticks)`n"
            }

            $incrementalHash.AppendData([Text.Encoding]::UTF8.GetBytes($line))
        }

        return [pscustomobject][ordered]@{
            FileCount = $fileCount
            DirectoryCount = $directoryCount
            TotalBytes = $totalBytes
            InventoryHash = [Convert]::ToHexString($incrementalHash.GetHashAndReset())
            MaximumSourcePathLength = $maximumSourcePathLength
            MaximumProjectedPathLength = $maximumProjectedPathLength
            ReparsePointCount = $reparsePointPaths.Count
            ReparsePointPaths = @($reparsePointPaths)
        }
    }
    finally {
        $incrementalHash.Dispose()
    }
}

function Test-InventoryMatches {
    param(
        [Parameter(Mandatory)]$Expected,
        [Parameter(Mandatory)]$Actual
    )

    return [int64]$Expected.FileCount -eq [int64]$Actual.FileCount `
        -and [int64]$Expected.DirectoryCount -eq [int64]$Actual.DirectoryCount `
        -and [int64]$Expected.TotalBytes -eq [int64]$Actual.TotalBytes `
        -and $script:PathComparer.Equals([string]$Expected.InventoryHash, [string]$Actual.InventoryHash)
}

function Add-RejectionReason {
    param(
        [Parameter(Mandatory)]$Entry,
        [Parameter(Mandatory)][string]$Reason
    )

    $Entry.Status = 'Rejected'
    $Entry.Reasons = @($Entry.Reasons) + $Reason
}

function Get-RootName {
    param([Parameter(Mandatory)][string]$RelativePath)

    return $RelativePath.Split([IO.Path]::DirectorySeparatorChar, 2)[0]
}

function Test-IsIncomingPath {
    param([Parameter(Mandatory)][string]$RelativePath)

    $incomingRoot = [IO.Path]::Combine('CD-RIP', '-incoming-')
    return $script:PathComparer.Equals($RelativePath, $incomingRoot) `
        -or $RelativePath.StartsWith(
            $incomingRoot + [IO.Path]::DirectorySeparatorChar,
            [StringComparison]::OrdinalIgnoreCase)
}

function Test-IsMusicalAndPlaysPath {
    param([Parameter(Mandatory)][string]$RelativePath)

    $segments = $RelativePath.Split([IO.Path]::DirectorySeparatorChar)
    return $segments.Count -ge 3 `
        -and $segments[0] -in $script:SupportedRoots `
        -and $script:PathComparer.Equals($segments[1], 'MUSICAL & PLAYS')
}

function New-PlanEntry {
    param(
        [Parameter(Mandatory)][IO.DirectoryInfo]$Directory,
        [Parameter(Mandatory)][string]$Root,
        [Parameter(Mandatory)][string]$SourceRelativePath,
        [Parameter(Mandatory)][string]$TargetName,
        [Parameter(Mandatory)][string]$DiscIndexText,
        [Parameter(Mandatory)][AllowEmptyString()][string]$Segment,
        [Parameter(Mandatory)][string]$Recognition,
        [Parameter(Mandatory)][string]$Status
    )

    $sourcePath = Get-NormalizedFullPath $Directory.FullName
    $targetPath = if ($Status -eq 'AlreadyMigrated') {
        $sourcePath
    }
    else {
        Get-NormalizedFullPath ([IO.Path]::Combine($Directory.Parent.FullName, $TargetName))
    }
    $targetRelativePath = [IO.Path]::GetRelativePath($Root, $targetPath)
    $inventory = Get-DirectoryInventory -Path $sourcePath -ProjectedRootPath $targetPath

    return [pscustomobject][ordered]@{
        EntryId = Get-StableEntryId $SourceRelativePath $targetRelativePath
        Status = $Status
        Reasons = @()
        Recognition = $Recognition
        RootRole = Get-RootName $SourceRelativePath
        DiscIndex = [int]$DiscIndexText
        DiscIndexText = $DiscIndexText
        Segment = $Segment.ToLowerInvariant()
        CatalogKey = $DiscIndexText + $Segment.ToLowerInvariant()
        SourcePath = $sourcePath
        SourceRelativePath = $SourceRelativePath
        TargetPath = $targetPath
        TargetRelativePath = $targetRelativePath
        SourceName = $Directory.Name
        TargetName = $TargetName
        SourceNameLength = $Directory.Name.Length
        TargetNameLength = $TargetName.Length
        Inventory = $inventory
    }
}

function New-MigrationPlan {
    param(
        [Parameter(Mandatory)][string]$Root,
        [Parameter(Mandatory)][string]$Destination
    )

    $normalizedRoot = Get-NormalizedFullPath $Root
    if (-not [IO.Directory]::Exists($normalizedRoot)) {
        throw "Root path does not exist: $normalizedRoot"
    }

    $normalizedDestination = Get-NormalizedFullPath $Destination
    if (Test-IsSameOrDescendantPath -CandidatePath $normalizedDestination -ParentPath $normalizedRoot) {
        throw "OutputDirectory must be outside the audio root. Root: $normalizedRoot Output: $normalizedDestination"
    }
    [IO.Directory]::CreateDirectory($normalizedDestination) | Out-Null

    $entries = [Collections.Generic.List[object]]::new()
    [int]$excludedIncomingDirectoryCount = 0
    [int]$scannedDirectoryCount = 0

    $directories = [Collections.Generic.List[IO.DirectoryInfo]]::new()
    foreach ($supportedRoot in $script:SupportedRoots) {
        $supportedRootPath = [IO.Path]::Combine($normalizedRoot, $supportedRoot)
        if (-not [IO.Directory]::Exists($supportedRootPath)) {
            continue
        }

        foreach ($directory in @(Get-ChildItem `
            -LiteralPath $supportedRootPath `
            -Directory `
            -Force `
            -Recurse `
            -ErrorAction Stop)) {
            $directories.Add($directory)
        }
    }

    $directories = @($directories | Sort-Object FullName)

    foreach ($directory in $directories) {
        $scannedDirectoryCount++
        $relativePath = [IO.Path]::GetRelativePath($normalizedRoot, $directory.FullName)
        $rootName = Get-RootName $relativePath

        if ($rootName -notin $script:SupportedRoots) {
            continue
        }

        if (Test-IsIncomingPath $relativePath) {
            $excludedIncomingDirectoryCount++
            continue
        }

        $name = $directory.Name
        $alreadyMigrated = [regex]::Match(
            $name,
            '^(?<description>.+)\s-(?<id>\d{4})(?<segment>[a-z]?)$',
            [Text.RegularExpressions.RegexOptions]::IgnoreCase -bor
            [Text.RegularExpressions.RegexOptions]::CultureInvariant)

        if ($alreadyMigrated.Success) {
            $entries.Add((New-PlanEntry `
                -Directory $directory `
                -Root $normalizedRoot `
                -SourceRelativePath $relativePath `
                -TargetName $name `
                -DiscIndexText $alreadyMigrated.Groups['id'].Value `
                -Segment $alreadyMigrated.Groups['segment'].Value `
                -Recognition 'AlreadyMigrated' `
                -Status 'AlreadyMigrated'))
            continue
        }

        if (Test-IsMusicalAndPlaysPath $relativePath) {
            $legacyMatch = [regex]::Match(
                $name,
                '^(?<description>.+)\s+\((?<id>\d{4})(?<segment>[a-z]?)\)$',
                [Text.RegularExpressions.RegexOptions]::IgnoreCase -bor
                [Text.RegularExpressions.RegexOptions]::CultureInvariant)
            $recognition = 'LegacyMusicalAndPlaysTrailingParentheses'
        }
        else {
            $legacyMatch = [regex]::Match(
                $name,
                '^(?<id>\d{4})(?<segment>[a-z]?)\s+(?<description>.+)$',
                [Text.RegularExpressions.RegexOptions]::IgnoreCase -bor
                [Text.RegularExpressions.RegexOptions]::CultureInvariant)
            $recognition = 'LegacyLeadingIdentifier'
        }

        if (-not $legacyMatch.Success) {
            continue
        }

        $discIndexText = $legacyMatch.Groups['id'].Value
        $segment = $legacyMatch.Groups['segment'].Value
        $description = $legacyMatch.Groups['description'].Value
        $targetName = "$description -$discIndexText$($segment.ToLowerInvariant())"

        $entries.Add((New-PlanEntry `
            -Directory $directory `
            -Root $normalizedRoot `
            -SourceRelativePath $relativePath `
            -TargetName $targetName `
            -DiscIndexText $discIndexText `
            -Segment $segment `
            -Recognition $recognition `
            -Status 'Ready'))
    }

    foreach ($entry in @($entries | Where-Object Status -eq 'Ready')) {
        if ($entry.TargetNameLength -gt 255) {
            Add-RejectionReason $entry "Target directory component exceeds 255 characters."
        }

        if ([IO.Directory]::Exists($entry.TargetPath) -or [IO.File]::Exists($entry.TargetPath)) {
            Add-RejectionReason $entry "Target path already exists."
        }

        if ([int]$entry.Inventory.ReparsePointCount -gt 0) {
            Add-RejectionReason $entry "Candidate contains one or more reparse points or junctions: $($entry.Inventory.ReparsePointPaths -join ', ')"
        }
    }

    $targetGroups = @($entries |
        Where-Object Status -eq 'Ready' |
        Group-Object { $_.TargetPath.ToUpperInvariant() } |
        Where-Object Count -gt 1)
    foreach ($group in $targetGroups) {
        foreach ($entry in $group.Group) {
            Add-RejectionReason $entry "Target path collides with another planned target."
        }
    }

    $rootKeyGroups = @($entries |
        Where-Object { $_.Status -in @('Ready', 'AlreadyMigrated') } |
        Group-Object { ($_.RootRole + '|' + $_.CatalogKey).ToUpperInvariant() } |
        Where-Object Count -gt 1)
    foreach ($group in $rootKeyGroups) {
        foreach ($entry in $group.Group) {
            if ($entry.Status -eq 'Ready') {
                Add-RejectionReason $entry "Catalog key is repeated within the same collection root."
            }
        }
    }

    $candidateEntries = @($entries | Where-Object Status -eq 'Ready' | Sort-Object { $_.SourcePath.Length })
    for ($outerIndex = 0; $outerIndex -lt $candidateEntries.Count; $outerIndex++) {
        $parentCandidate = $candidateEntries[$outerIndex]
        $prefix = $parentCandidate.SourcePath + [IO.Path]::DirectorySeparatorChar

        for ($innerIndex = $outerIndex + 1; $innerIndex -lt $candidateEntries.Count; $innerIndex++) {
            $childCandidate = $candidateEntries[$innerIndex]
            if ($childCandidate.SourcePath.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
                Add-RejectionReason $parentCandidate "Contains another catalog candidate; nested catalog migrations require manual review."
                Add-RejectionReason $childCandidate "Nested beneath another catalog candidate; nested catalog migrations require manual review."
            }
        }
    }

    $orderedEntries = @($entries | Sort-Object SourceRelativePath)
    $manifest = [pscustomobject][ordered]@{
        SchemaVersion = $script:ManifestSchemaVersion
        CreatedUtc = [DateTime]::UtcNow.ToString('O')
        RootPath = $normalizedRoot
        TargetConvention = '<description> -<dddd><optional lowercase segment>'
        SupportedRoots = $script:SupportedRoots
        ExcludedRelativeRoot = [IO.Path]::Combine('CD-RIP', '-incoming-')
        ScannedDirectoryCount = $scannedDirectoryCount
        ExcludedIncomingDirectoryCount = $excludedIncomingDirectoryCount
        Entries = $orderedEntries
    }

    $manifestPath = [IO.Path]::Combine($normalizedDestination, 'audio-folder-migration-manifest.json')
    $csvPath = [IO.Path]::Combine($normalizedDestination, 'audio-folder-migration-review.csv')
    $summaryPath = [IO.Path]::Combine($normalizedDestination, 'audio-folder-migration-summary.txt')

    $manifest | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $manifestPath -Encoding utf8NoBOM
    $manifestHash = Get-FileSha256 $manifestPath

    $orderedEntries |
        Select-Object EntryId, Status, Recognition, RootRole, CatalogKey,
            SourceRelativePath, TargetRelativePath, SourceNameLength, TargetNameLength,
            @{ Name = 'FileCount'; Expression = { $_.Inventory.FileCount } },
            @{ Name = 'DirectoryCount'; Expression = { $_.Inventory.DirectoryCount } },
            @{ Name = 'TotalBytes'; Expression = { $_.Inventory.TotalBytes } },
            @{ Name = 'MaximumSourcePathLength'; Expression = { $_.Inventory.MaximumSourcePathLength } },
            @{ Name = 'MaximumProjectedPathLength'; Expression = { $_.Inventory.MaximumProjectedPathLength } },
            @{ Name = 'ReparsePointCount'; Expression = { $_.Inventory.ReparsePointCount } },
            @{ Name = 'ReparsePointPaths'; Expression = { $_.Inventory.ReparsePointPaths -join ' | ' } },
            @{ Name = 'Reasons'; Expression = { $_.Reasons -join ' | ' } } |
        Export-Csv -LiteralPath $csvPath -NoTypeInformation -Encoding utf8NoBOM

    $summary = @(
        "Manifest SHA256: $manifestHash"
        "Root: $normalizedRoot"
        "Scanned directories: $scannedDirectoryCount"
        "Excluded incoming directories: $excludedIncomingDirectoryCount"
        "Recognized entries: $($orderedEntries.Count)"
        "Ready: $(@($orderedEntries | Where-Object Status -eq 'Ready').Count)"
        "Already migrated: $(@($orderedEntries | Where-Object Status -eq 'AlreadyMigrated').Count)"
        "Rejected: $(@($orderedEntries | Where-Object Status -eq 'Rejected').Count)"
    )
    $summary | Set-Content -LiteralPath $summaryPath -Encoding utf8NoBOM

    return [pscustomobject][ordered]@{
        Mode = 'Plan'
        ManifestPath = $manifestPath
        ManifestHash = $manifestHash
        ReviewCsvPath = $csvPath
        SummaryPath = $summaryPath
        ReadyCount = @($orderedEntries | Where-Object Status -eq 'Ready').Count
        AlreadyMigratedCount = @($orderedEntries | Where-Object Status -eq 'AlreadyMigrated').Count
        RejectedCount = @($orderedEntries | Where-Object Status -eq 'Rejected').Count
    }
}

function Import-ApprovedManifest {
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][string]$ExpectedHash
    )

    if (-not [IO.File]::Exists($Path)) {
        throw "Manifest does not exist: $Path"
    }

    if ([string]::IsNullOrWhiteSpace($ExpectedHash)) {
        throw 'ApprovedManifestHash is required for this mode.'
    }

    $actualHash = Get-FileSha256 $Path
    if (-not $script:PathComparer.Equals($actualHash, $ExpectedHash.Trim())) {
        throw "Manifest hash mismatch. Expected $ExpectedHash but found $actualHash."
    }

    $manifest = Get-Content -Raw -LiteralPath $Path | ConvertFrom-Json -Depth 20
    if ([int]$manifest.SchemaVersion -ne $script:ManifestSchemaVersion) {
        throw "Unsupported manifest schema version: $($manifest.SchemaVersion)"
    }

    if (Test-IsSameOrDescendantPath -CandidatePath $Path -ParentPath ([string]$manifest.RootPath)) {
        throw "Approved manifest must remain outside the audio root: $Path"
    }

    return $manifest
}

function Get-SelectedEntries {
    param(
        [Parameter(Mandatory)]$Manifest,
        [string[]]$RequestedEntryIds,
        [switch]$RequireExplicitSelection
    )

    $readyEntries = @($Manifest.Entries | Where-Object Status -eq 'Ready')
    if ($null -eq $RequestedEntryIds -or $RequestedEntryIds.Count -eq 0) {
        if ($RequireExplicitSelection) {
            throw 'This mutation mode requires at least one explicit EntryId. There is no apply-all or rollback-all default.'
        }
        return $readyEntries
    }

    $selected = @($readyEntries | Where-Object { $_.EntryId -in $RequestedEntryIds })
    $missing = @($RequestedEntryIds | Where-Object { $_ -notin $selected.EntryId })
    if ($missing.Count -gt 0) {
        throw "Requested EntryId values are not Ready entries in the manifest: $($missing -join ', ')"
    }

    return $selected
}

function Get-EntryState {
    param([Parameter(Mandatory)]$Entry)

    $sourceExists = [IO.Directory]::Exists([string]$Entry.SourcePath)
    $targetExists = [IO.Directory]::Exists([string]$Entry.TargetPath)

    if ($sourceExists -and -not $targetExists) {
        return 'Original'
    }
    if (-not $sourceExists -and $targetExists) {
        return 'Migrated'
    }
    if ($sourceExists -and $targetExists) {
        return 'BothExist'
    }

    return 'BothMissing'
}

function Assert-EntryInventory {
    param(
        [Parameter(Mandatory)]$Entry,
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][string]$Context
    )

    $actual = Get-DirectoryInventory -Path $Path
    if (-not (Test-InventoryMatches -Expected $Entry.Inventory -Actual $actual)) {
        throw "Inventory mismatch during $Context for EntryId $($Entry.EntryId): $Path"
    }
}

function Write-JournalEvent {
    param(
        [Parameter(Mandatory)][string]$JournalPath,
        [Parameter(Mandatory)][string]$Operation,
        [Parameter(Mandatory)][string]$State,
        [Parameter(Mandatory)][string]$RunId,
        [Parameter(Mandatory)]$Entry
    )

    $event = [pscustomobject][ordered]@{
        TimestampUtc = [DateTime]::UtcNow.ToString('O')
        EventType = 'EntryState'
        RunId = $RunId
        Operation = $Operation
        State = $State
        EntryId = $Entry.EntryId
        SourcePath = $Entry.SourcePath
        TargetPath = $Entry.TargetPath
    }
    Add-Content -LiteralPath $JournalPath -Value ($event | ConvertTo-Json -Compress) -Encoding utf8NoBOM
}

function New-OperationJournal {
    param(
        [Parameter(Mandatory)][string]$ManifestFile,
        [Parameter(Mandatory)][string]$ManifestHash,
        [Parameter(Mandatory)]$Manifest,
        [Parameter(Mandatory)][string]$Operation,
        [Parameter(Mandatory)][object[]]$Entries
    )

    $runId = [Guid]::NewGuid().ToString('N')
    $timestamp = [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ')
    $journalName = "$timestamp-$($Operation.ToLowerInvariant())-$($runId.Substring(0, 12)).jsonl"
    $journalPath = [IO.Path]::Combine([IO.Path]::GetDirectoryName($ManifestFile), $journalName)

    $header = [pscustomobject][ordered]@{
        TimestampUtc = [DateTime]::UtcNow.ToString('O')
        EventType = 'RunHeader'
        RunId = $runId
        Operation = $Operation
        ManifestPath = $ManifestFile
        ManifestHash = $ManifestHash
        ManifestSchemaVersion = $Manifest.SchemaVersion
        AudioRoot = $Manifest.RootPath
        EntryIds = @($Entries.EntryId)
        MachineName = [Environment]::MachineName
        UserName = [Environment]::UserName
    }

    [IO.File]::WriteAllText(
        $journalPath,
        ($header | ConvertTo-Json -Compress) + [Environment]::NewLine,
        [Text.UTF8Encoding]::new($false))

    return [pscustomobject][ordered]@{
        RunId = $runId
        JournalPath = $journalPath
    }
}

function Invoke-Apply {
    param(
        [Parameter(Mandatory)]$Manifest,
        [Parameter(Mandatory)][string]$ManifestFile,
        [Parameter(Mandatory)][string]$ManifestHash,
        [Parameter(Mandatory)][object[]]$Entries,
        [Parameter(Mandatory)][string]$ConfirmationText
    )

    throw $script:SupersededMutationMessage

    if ($ConfirmationText -cne 'APPLY') {
        throw "Apply requires -Confirmation APPLY."
    }

    foreach ($entry in $Entries) {
        $state = Get-EntryState $entry
        if ($state -ne 'Original') {
            throw "Apply preflight requires Original state for EntryId $($entry.EntryId), found $state."
        }
        Assert-EntryInventory -Entry $entry -Path $entry.SourcePath -Context 'apply preflight'
    }

    $journal = New-OperationJournal `
        -ManifestFile $ManifestFile `
        -ManifestHash $ManifestHash `
        -Manifest $Manifest `
        -Operation 'Apply' `
        -Entries $Entries
    [int]$completed = 0

    foreach ($entry in @($Entries | Sort-Object { $_.SourcePath.Length } -Descending)) {
        Write-JournalEvent -JournalPath $journal.JournalPath -Operation 'Apply' -State 'Started' -RunId $journal.RunId -Entry $entry
        [IO.Directory]::Move([string]$entry.SourcePath, [string]$entry.TargetPath)
        Assert-EntryInventory -Entry $entry -Path $entry.TargetPath -Context 'apply verification'
        Write-JournalEvent -JournalPath $journal.JournalPath -Operation 'Apply' -State 'Completed' -RunId $journal.RunId -Entry $entry
        $completed++
    }

    return [pscustomobject][ordered]@{
        Mode = 'Apply'
        RunId = $journal.RunId
        CompletedCount = $completed
        JournalPath = $journal.JournalPath
    }
}

function Invoke-Verify {
    param(
        [Parameter(Mandatory)][string]$ManifestFile,
        [Parameter(Mandatory)][object[]]$Entries
    )

    $results = [Collections.Generic.List[object]]::new()

    foreach ($entry in $Entries) {
        $state = Get-EntryState $entry
        $inventoryMatches = $false
        $message = ''

        if ($state -eq 'Original') {
            $actual = Get-DirectoryInventory -Path $entry.SourcePath
            $inventoryMatches = Test-InventoryMatches -Expected $entry.Inventory -Actual $actual
        }
        elseif ($state -eq 'Migrated') {
            $actual = Get-DirectoryInventory -Path $entry.TargetPath
            $inventoryMatches = Test-InventoryMatches -Expected $entry.Inventory -Actual $actual
        }
        else {
            $message = "Invalid path state: $state"
        }

        if (-not $inventoryMatches -and [string]::IsNullOrWhiteSpace($message)) {
            $message = 'Inventory mismatch.'
        }

        $results.Add([pscustomobject][ordered]@{
            EntryId = $entry.EntryId
            CatalogKey = $entry.CatalogKey
            State = $state
            InventoryMatches = $inventoryMatches
            Message = $message
            SourcePath = $entry.SourcePath
            TargetPath = $entry.TargetPath
        })
    }

    $reportPath = [IO.Path]::Combine([IO.Path]::GetDirectoryName($ManifestFile), 'audio-folder-migration-verification.csv')
    $results | Export-Csv -LiteralPath $reportPath -NoTypeInformation -Encoding utf8NoBOM

    $invalid = @($results | Where-Object { $_.State -notin @('Original', 'Migrated') -or -not $_.InventoryMatches })
    if ($invalid.Count -gt 0) {
        throw "Verification found $($invalid.Count) invalid entries. See $reportPath"
    }

    return [pscustomobject][ordered]@{
        Mode = 'Verify'
        VerifiedCount = $results.Count
        OriginalCount = @($results | Where-Object State -eq 'Original').Count
        MigratedCount = @($results | Where-Object State -eq 'Migrated').Count
        ReportPath = $reportPath
    }
}

function Invoke-Rollback {
    param(
        [Parameter(Mandatory)]$Manifest,
        [Parameter(Mandatory)][string]$ManifestFile,
        [Parameter(Mandatory)][string]$ManifestHash,
        [Parameter(Mandatory)][object[]]$Entries,
        [Parameter(Mandatory)][string]$ConfirmationText
    )

    throw $script:SupersededMutationMessage

    if ($ConfirmationText -cne 'ROLLBACK') {
        throw "Rollback requires -Confirmation ROLLBACK."
    }

    $migratedEntries = [Collections.Generic.List[object]]::new()
    foreach ($entry in $Entries) {
        $state = Get-EntryState $entry
        if ($state -eq 'Original') {
            Assert-EntryInventory -Entry $entry -Path $entry.SourcePath -Context 'rollback preflight'
            continue
        }
        if ($state -ne 'Migrated') {
            throw "Rollback preflight requires Original or Migrated state for EntryId $($entry.EntryId), found $state."
        }

        Assert-EntryInventory -Entry $entry -Path $entry.TargetPath -Context 'rollback preflight'
        $migratedEntries.Add($entry)
    }

    $journal = New-OperationJournal `
        -ManifestFile $ManifestFile `
        -ManifestHash $ManifestHash `
        -Manifest $Manifest `
        -Operation 'Rollback' `
        -Entries $Entries
    [int]$completed = 0

    foreach ($entry in @($migratedEntries | Sort-Object { $_.TargetPath.Length } -Descending)) {
        Write-JournalEvent -JournalPath $journal.JournalPath -Operation 'Rollback' -State 'Started' -RunId $journal.RunId -Entry $entry
        [IO.Directory]::Move([string]$entry.TargetPath, [string]$entry.SourcePath)
        Assert-EntryInventory -Entry $entry -Path $entry.SourcePath -Context 'rollback verification'
        Write-JournalEvent -JournalPath $journal.JournalPath -Operation 'Rollback' -State 'Completed' -RunId $journal.RunId -Entry $entry
        $completed++
    }

    return [pscustomobject][ordered]@{
        Mode = 'Rollback'
        RunId = $journal.RunId
        CompletedCount = $completed
        AlreadyOriginalCount = $Entries.Count - $completed
        JournalPath = $journal.JournalPath
    }
}

switch ($Mode) {
    'Plan' {
        if ([string]::IsNullOrWhiteSpace($RootPath)) {
            throw 'RootPath is required in Plan mode.'
        }
        if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
            throw 'OutputDirectory is required in Plan mode.'
        }

        New-MigrationPlan -Root $RootPath -Destination $OutputDirectory
        break
    }
    default {
        if ([string]::IsNullOrWhiteSpace($ManifestPath)) {
            throw 'ManifestPath is required in Apply, Verify, and Rollback modes.'
        }

        $normalizedManifestPath = Get-NormalizedFullPath $ManifestPath
        $manifest = Import-ApprovedManifest -Path $normalizedManifestPath -ExpectedHash $ApprovedManifestHash
        $requiresExplicitSelection = $Mode -in @('Apply', 'Rollback')
        $selectedEntries = @(Get-SelectedEntries `
            -Manifest $manifest `
            -RequestedEntryIds $EntryId `
            -RequireExplicitSelection:$requiresExplicitSelection)

        if ($selectedEntries.Count -eq 0) {
            throw 'The selected manifest contains no Ready entries.'
        }

        if ($Mode -eq 'Apply') {
            Invoke-Apply `
                -Manifest $manifest `
                -ManifestFile $normalizedManifestPath `
                -ManifestHash $ApprovedManifestHash `
                -Entries $selectedEntries `
                -ConfirmationText $Confirmation
        }
        elseif ($Mode -eq 'Verify') {
            Invoke-Verify -ManifestFile $normalizedManifestPath -Entries $selectedEntries
        }
        elseif ($Mode -eq 'Rollback') {
            Invoke-Rollback `
                -Manifest $manifest `
                -ManifestFile $normalizedManifestPath `
                -ManifestHash $ApprovedManifestHash `
                -Entries $selectedEntries `
                -ConfirmationText $Confirmation
        }
        break
    }
}
