[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$svgPath = Join-Path $repositoryRoot "src\Cadenza\Assets\Icons\Cadenza.svg"
$iconPath = Join-Path $repositoryRoot "src\Cadenza\Assets\Icons\Cadenza.ico"
$previewPath = Join-Path $repositoryRoot "src\Cadenza\Assets\Icons\Cadenza.png"
$sizes = @(16, 20, 24, 32, 40, 48, 64, 96, 128, 256)
$masterSize = 1024

Add-Type -AssemblyName System.Drawing.Common

$browserCandidates = @(
    "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
    "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe",
    "$env:ProgramFiles\Google\Chrome\Application\chrome.exe"
)

$browser = $browserCandidates |
    Where-Object { $_ -and (Test-Path -LiteralPath $_) } |
    Select-Object -First 1

if (-not $browser) {
    throw "Microsoft Edge or Google Chrome is required to rasterize the SVG icon."
}

if (-not (Test-Path -LiteralPath $svgPath)) {
    throw "Icon source was not found at '$svgPath'."
}

$temporaryDirectory = Join-Path ([System.IO.Path]::GetTempPath()) "CadenzaIcon-$([Guid]::NewGuid().ToString('N'))"
$profileDirectory = Join-Path $temporaryDirectory "BrowserProfile"
$pngEntries = [System.Collections.Generic.List[object]]::new()

New-Item -ItemType Directory -Path $profileDirectory -Force | Out-Null

try {
    $svgUri = ([Uri](Resolve-Path -LiteralPath $svgPath).Path).AbsoluteUri
    $masterPngPath = Join-Path $temporaryDirectory "Cadenza-master.png"
    $arguments = @(
        "--headless=new",
        "--disable-gpu",
        "--disable-extensions",
        "--hide-scrollbars",
        "--no-first-run",
        "--force-device-scale-factor=1",
        "--default-background-color=00000000",
        "--window-size=$masterSize,$masterSize",
        "--screenshot=$masterPngPath",
        "--user-data-dir=$profileDirectory",
        $svgUri
    )

    $browserProcess = Start-Process `
        -FilePath $browser `
        -ArgumentList $arguments `
        -Wait `
        -PassThru `
        -WindowStyle Hidden

    if ($browserProcess.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $masterPngPath)) {
        throw "Icon master rasterization failed."
    }

    $masterImage = [System.Drawing.Image]::FromFile($masterPngPath)

    try {
        foreach ($size in $sizes) {
            $pngPath = Join-Path $temporaryDirectory "Cadenza-$size.png"
            $bitmap = [System.Drawing.Bitmap]::new(
                $size,
                $size,
                [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $graphics = [System.Drawing.Graphics]::FromImage($bitmap)

            try {
                $graphics.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
                $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
                $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
                $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
                $graphics.DrawImage($masterImage, 0, 0, $size, $size)
                $bitmap.Save($pngPath, [System.Drawing.Imaging.ImageFormat]::Png)
            }
            finally {
                $graphics.Dispose()
                $bitmap.Dispose()
            }

            $pngEntries.Add([pscustomobject]@{
                Size = $size
                Bytes = [System.IO.File]::ReadAllBytes($pngPath)
            })

            if ($size -eq 256) {
                Copy-Item -LiteralPath $pngPath -Destination $previewPath -Force
            }
        }
    }
    finally {
        $masterImage.Dispose()
    }

    $stream = [System.IO.File]::Create($iconPath)
    $writer = [System.IO.BinaryWriter]::new($stream)

    try {
        $writer.Write([UInt16]0)
        $writer.Write([UInt16]1)
        $writer.Write([UInt16]$pngEntries.Count)

        $imageOffset = 6 + (16 * $pngEntries.Count)
        foreach ($entry in $pngEntries) {
            $dimension = if ($entry.Size -eq 256) { 0 } else { $entry.Size }
            $writer.Write([Byte]$dimension)
            $writer.Write([Byte]$dimension)
            $writer.Write([Byte]0)
            $writer.Write([Byte]0)
            $writer.Write([UInt16]1)
            $writer.Write([UInt16]32)
            $writer.Write([UInt32]$entry.Bytes.Length)
            $writer.Write([UInt32]$imageOffset)
            $imageOffset += $entry.Bytes.Length
        }

        foreach ($entry in $pngEntries) {
            $writer.Write($entry.Bytes)
        }
    }
    finally {
        $writer.Dispose()
        $stream.Dispose()
    }
}
finally {
    Remove-Item -LiteralPath $temporaryDirectory -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host "Generated $iconPath"
Write-Host "Generated $previewPath"
