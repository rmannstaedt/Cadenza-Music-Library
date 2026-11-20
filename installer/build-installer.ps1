param(
    [string]$Configuration = "Release",
    [switch]$SkipPublish
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$runtime = "win-x64"
$publishDir = Join-Path $root "artifacts\publish\$runtime"
$installerDir = Join-Path $root "artifacts\installer"
$scriptPath = Join-Path $PSScriptRoot "Cadenza.iss"

New-Item -ItemType Directory -Force -Path $publishDir | Out-Null
New-Item -ItemType Directory -Force -Path $installerDir | Out-Null

if (-not $SkipPublish)
{
    $resolvedPublishDir = [System.IO.Path]::GetFullPath($publishDir)
    $publishRoot = [System.IO.Path]::GetFullPath((Join-Path $root "artifacts\publish"))
    $requiredPrefix = $publishRoot.TrimEnd([System.IO.Path]::DirectorySeparatorChar) +
        [System.IO.Path]::DirectorySeparatorChar
    if (-not $resolvedPublishDir.StartsWith($requiredPrefix, [System.StringComparison]::OrdinalIgnoreCase))
    {
        throw "Publish cleanup must stay inside the repository artifacts\publish directory."
    }

    foreach ($directory in @((Join-Path $root "artifacts"), $publishRoot, $resolvedPublishDir))
    {
        if ((Get-Item -LiteralPath $directory).Attributes -band [System.IO.FileAttributes]::ReparsePoint)
        {
            throw "Publish cleanup cannot follow a reparse-point directory."
        }
    }

    Remove-Item -LiteralPath $resolvedPublishDir -Recurse -Force
    New-Item -ItemType Directory -Path $resolvedPublishDir | Out-Null
    dotnet publish (Join-Path $root "src\Cadenza\Cadenza.csproj") `
        -c $Configuration `
        -r $runtime `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:PublishReadyToRun=true `
        -p:PublishReadyToRunComposite=false `
        -p:PublishReadyToRunShowWarnings=true `
        -p:UseSharedCompilation=false `
        /nodeReuse:false `
        -o $publishDir

    if ($LASTEXITCODE -ne 0)
    {
        throw "dotnet publish failed with exit code $LASTEXITCODE."
    }
}
elseif (-not (Test-Path (Join-Path $publishDir "Cadenza.exe")))
{
    throw "The win-x64 publish output does not contain Cadenza.exe. Run without -SkipPublish first."
}

$innoCommand = Get-Command ISCC.exe -ErrorAction SilentlyContinue
$innoCompilerPath = if ($null -ne $innoCommand) { $innoCommand.Source } else { $null }

if ($null -eq $innoCompilerPath)
{
    $defaultCompiler = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    if (Test-Path $defaultCompiler)
    {
        $innoCompilerPath = $defaultCompiler
    }
}

if ($null -eq $innoCompilerPath)
{
    throw "Inno Setup compiler ISCC.exe was not found. Install Inno Setup 6 or add ISCC.exe to PATH."
}

& $innoCompilerPath $scriptPath

if ($LASTEXITCODE -ne 0)
{
    throw "Inno Setup compiler failed with exit code $LASTEXITCODE."
}
