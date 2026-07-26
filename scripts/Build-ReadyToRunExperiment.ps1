param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$runtime = "win-x64"
$projectPath = Join-Path $root "MusicLibrary.csproj"
$buildPropertiesPath = Join-Path $root "Directory.Build.props"
$innoScriptPath = Join-Path $root "installer\MusicLibrary.iss"

[xml]$buildProperties = Get-Content -Raw $buildPropertiesPath
$version = $buildProperties.Project.PropertyGroup.Version
if ([string]::IsNullOrWhiteSpace($version))
{
    throw "Could not read the application version from Directory.Build.props."
}

$experimentRoot = Join-Path $root "artifacts\experiments\readytorun\$version"
$baselineDir = Join-Path $experimentRoot "baseline"
$readyToRunDir = Join-Path $experimentRoot "r2r"
$installerDir = Join-Path $experimentRoot "installer"
$manifestPath = Join-Path $experimentRoot "manifest.json"

$resolvedArtifactsRoot = [System.IO.Path]::GetFullPath(
    (Join-Path $root "artifacts\experiments\readytorun"))
$resolvedExperimentRoot = [System.IO.Path]::GetFullPath($experimentRoot)
$requiredPrefix = $resolvedArtifactsRoot.TrimEnd(
    [System.IO.Path]::DirectorySeparatorChar,
    [System.IO.Path]::AltDirectorySeparatorChar) + [System.IO.Path]::DirectorySeparatorChar

if (-not $resolvedExperimentRoot.StartsWith(
    $requiredPrefix,
    [System.StringComparison]::OrdinalIgnoreCase))
{
    throw "The experiment output must stay beneath $resolvedArtifactsRoot."
}

if (Test-Path -LiteralPath $resolvedExperimentRoot)
{
    Remove-Item -LiteralPath $resolvedExperimentRoot -Recurse -Force
}

New-Item -ItemType Directory -Force -Path $baselineDir, $readyToRunDir, $installerDir |
    Out-Null

function Publish-Variant
{
    param(
        [Parameter(Mandatory)]
        [string]$Name,

        [Parameter(Mandatory)]
        [string]$OutputDirectory,

        [Parameter(Mandatory)]
        [bool]$ReadyToRun
    )

    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()

    $publishArguments = @(
        "publish",
        $projectPath,
        "-c", $Configuration,
        "-r", $runtime,
        "--self-contained", "true",
        "-p:PublishSingleFile=true",
        "-p:UseSharedCompilation=false",
        "-p:PublishReadyToRun=$($ReadyToRun.ToString().ToLowerInvariant())",
        "-p:PublishReadyToRunComposite=false",
        "/nodeReuse:false",
        "-o", $OutputDirectory
    )

    if ($ReadyToRun)
    {
        $publishArguments += "-p:PublishReadyToRunShowWarnings=true"
    }

    $publishLogPath = Join-Path $experimentRoot "$Name-publish.log"
    & dotnet @publishArguments 2>&1 |
        Tee-Object -FilePath $publishLogPath |
        ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE -ne 0)
    {
        throw "$Name publish failed with exit code $LASTEXITCODE."
    }

    $stopwatch.Stop()

    $executablePath = Join-Path $OutputDirectory "MusicLibrary.exe"
    if (-not (Test-Path -LiteralPath $executablePath))
    {
        throw "$Name publish did not produce MusicLibrary.exe."
    }

    if (Test-Path -LiteralPath (Join-Path $OutputDirectory "appsettings.json"))
    {
        throw "$Name publish unexpectedly contains appsettings.json."
    }

    $files = Get-ChildItem -LiteralPath $OutputDirectory -File -Recurse
    $executable = Get-Item -LiteralPath $executablePath

    [pscustomobject]@{
        Name = $Name
        ReadyToRun = $ReadyToRun
        PublishDurationMilliseconds = $stopwatch.ElapsedMilliseconds
        FileCount = @($files).Count
        TotalBytes = ($files | Measure-Object -Property Length -Sum).Sum
        ExecutableBytes = $executable.Length
        ExecutableSha256 = (Get-FileHash -LiteralPath $executablePath -Algorithm SHA256).Hash
        FileVersion = $executable.VersionInfo.FileVersion
        ProductVersion = $executable.VersionInfo.ProductVersion
        ExecutablePath = $executablePath
        PublishLogPath = $publishLogPath
    }
}

function Find-InnoCompiler
{
    $command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($null -ne $command)
    {
        return $command.Source
    }

    $defaultCompiler = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    if (Test-Path -LiteralPath $defaultCompiler)
    {
        return $defaultCompiler
    }

    throw "Inno Setup compiler ISCC.exe was not found. Install Inno Setup 6 or add ISCC.exe to PATH."
}

$baseline = Publish-Variant `
    -Name "baseline" `
    -OutputDirectory $baselineDir `
    -ReadyToRun $false

$readyToRun = Publish-Variant `
    -Name "r2r" `
    -OutputDirectory $readyToRunDir `
    -ReadyToRun $true

if ($baseline.FileVersion -ne $readyToRun.FileVersion -or
    $baseline.ProductVersion -ne $readyToRun.ProductVersion)
{
    throw "Baseline and ReadyToRun version metadata do not match."
}

$outputBaseFilename = "MusicLibrarySetup-$version-r2r-test"
$innoCompiler = Find-InnoCompiler
& $innoCompiler `
    "/DPublishDir=$readyToRunDir" `
    "/DOutputDir=$installerDir" `
    "/DOutputBaseFilename=$outputBaseFilename" `
    $innoScriptPath

if ($LASTEXITCODE -ne 0)
{
    throw "Inno Setup failed with exit code $LASTEXITCODE."
}

$installerPath = Join-Path $installerDir "$outputBaseFilename.exe"
if (-not (Test-Path -LiteralPath $installerPath))
{
    throw "Inno Setup did not produce the expected experimental installer."
}

$installer = Get-Item -LiteralPath $installerPath
$manifest = [pscustomobject]@{
    Version = $version
    Runtime = $runtime
    Configuration = $Configuration
    GeneratedAtUtc = [DateTimeOffset]::UtcNow
    Baseline = $baseline
    ReadyToRun = $readyToRun
    Installer = [pscustomobject]@{
        Bytes = $installer.Length
        Sha256 = (Get-FileHash -LiteralPath $installerPath -Algorithm SHA256).Hash
        FileVersion = $installer.VersionInfo.FileVersion
        ProductVersion = $installer.VersionInfo.ProductVersion
        Path = $installerPath
    }
}

$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifestPath -Encoding utf8
$manifest | Format-List
