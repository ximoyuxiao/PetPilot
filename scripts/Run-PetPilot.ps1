[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug",
    [switch]$SkipBuild,
    [switch]$NoRestart
)

$ErrorActionPreference = "Stop"

$scriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot = if (Test-Path -LiteralPath (Join-Path $scriptRoot "PetPilot.sln")) {
    $scriptRoot
}
else {
    Split-Path -Parent $scriptRoot
}
$startScript = Join-Path $scriptRoot "Start-PetPilot.ps1"
$stopScript = Join-Path $scriptRoot "Stop-PetPilot.ps1"

if (-not (Test-Path -LiteralPath $startScript)) {
    throw "Start script not found: $startScript"
}

if (-not $NoRestart) {
    if (Test-Path -LiteralPath $stopScript) {
        Write-Host "[Run] Stopping old PetPilot processes..."
        & $stopScript
    }
    else {
        Write-Warning "Stop script not found: $stopScript"
    }
}

Write-Host "[Run] Starting PetPilot (Configuration=$Configuration, SkipBuild=$SkipBuild)..."

$startParams = @{
    Configuration = $Configuration
}
if ($SkipBuild) {
    $startParams.SkipBuild = $true
}

& $startScript @startParams

Write-Host "[Run] PetPilot start command finished. Check %LOCALAPPDATA%\\PetPilot\\logs\\launcher.log for details."
