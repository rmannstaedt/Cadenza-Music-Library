param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [switch]$SkipPublish
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$publishDir = Join-Path $root "artifacts\publish\$Runtime"
$installerDir = Join-Path $root "artifacts\installer"
$scriptPath = Join-Path $PSScriptRoot "MusicLibrary.iss"

New-Item -ItemType Directory -Force -Path $publishDir | Out-Null
New-Item -ItemType Directory -Force -Path $installerDir | Out-Null

if (-not $SkipPublish)
{
    dotnet publish (Join-Path $root "MusicLibrary.csproj") `
        -c $Configuration `
        -r $Runtime `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:UseSharedCompilation=false `
        -o $publishDir

    if ($LASTEXITCODE -ne 0)
    {
        throw "dotnet publish failed with exit code $LASTEXITCODE."
    }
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
