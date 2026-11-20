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
