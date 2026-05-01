[CmdletBinding()]
param(
    [ValidateSet("Release", "Debug")]
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [switch]$FrameworkDependent,
    [switch]$SkipTests,
    [switch]$NoZip,
    [string]$OutputRoot = "artifacts\release"
)

$ErrorActionPreference = "Stop"

function Invoke-Checked {
    param(
        [string]$FilePath,
        [string[]]$Arguments,
        [string]$WorkingDirectory
    )

    & $FilePath @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Command failed: $FilePath $($Arguments -join ' ')"
    }
}

$scriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot = if (Test-Path -LiteralPath (Join-Path $scriptRoot "PetPilot.sln")) {
    $scriptRoot
}
else {
    Split-Path -Parent $scriptRoot
}
$solutionPath = Join-Path $repoRoot "PetPilot.sln"
$appProject = Join-Path $repoRoot "src\\PetPilot.App\\PetPilot.App.csproj"
$pythonRoot = Join-Path $repoRoot "python_service"

$timestamp = Get-Date -Format "yyyyMMdd-HHmmss"
$packageName = "PetPilot-$Configuration-$Runtime-$timestamp"
$releaseRoot = Join-Path $repoRoot $OutputRoot
$packageRoot = Join-Path $releaseRoot $packageName
$appOutDir = Join-Path $packageRoot "app"
$pythonOutDir = Join-Path $packageRoot "python_service"

New-Item -ItemType Directory -Force -Path $releaseRoot | Out-Null
if (Test-Path -LiteralPath $packageRoot) {
    Remove-Item -LiteralPath $packageRoot -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $appOutDir | Out-Null
New-Item -ItemType Directory -Force -Path $pythonOutDir | Out-Null

Write-Host "[Release] Package root: $packageRoot"

if (-not $SkipTests) {
    Write-Host "[Release] Running tests..."
    Invoke-Checked -FilePath "dotnet" -Arguments @("test", $solutionPath, "-c", $Configuration) -WorkingDirectory $repoRoot
}
else {
    Write-Host "[Release] Skip tests."
}

$publishArgs = @(
    "publish",
    $appProject,
    "-c", $Configuration,
    "-r", $Runtime,
    "-o", $appOutDir,
    "/p:PublishSingleFile=true",
    "/p:IncludeNativeLibrariesForSelfExtract=true",
    "/p:DebugType=None",
    "/p:DebugSymbols=false",
    "--self-contained", ((-not $FrameworkDependent).ToString().ToLowerInvariant())
)

Write-Host "[Release] Publishing desktop app..."
Invoke-Checked -FilePath "dotnet" -Arguments $publishArgs -WorkingDirectory $repoRoot

Write-Host "[Release] Copying python_service files..."
$pythonFiles = @("app.py", "requirements.txt", "README.md", "start.ps1")
foreach ($file in $pythonFiles) {
    $src = Join-Path $pythonRoot $file
    if (-not (Test-Path -LiteralPath $src)) {
        throw "Missing python service file: $src"
    }

    Copy-Item -LiteralPath $src -Destination (Join-Path $pythonOutDir $file) -Force
}

Write-Host "[Release] Copying helper scripts and README..."
$helperScripts = @(
    "Run-PetPilot.ps1",
    "Start-PetPilot.ps1",
    "Stop-PetPilot.ps1"
)
foreach ($script in $helperScripts) {
    $src = Join-Path $scriptRoot $script
    if (Test-Path -LiteralPath $src) {
        Copy-Item -LiteralPath $src -Destination (Join-Path $packageRoot $script) -Force
    }
}

$readmeSrc = Join-Path $repoRoot "README.md"
if (Test-Path -LiteralPath $readmeSrc) {
    Copy-Item -LiteralPath $readmeSrc -Destination (Join-Path $packageRoot "README.md") -Force
}

$zipPath = Join-Path $releaseRoot ($packageName + ".zip")
if (-not $NoZip) {
    Write-Host "[Release] Creating zip: $zipPath"
    if (Test-Path -LiteralPath $zipPath) {
        Remove-Item -LiteralPath $zipPath -Force
    }

    Compress-Archive -Path (Join-Path $packageRoot "*") -DestinationPath $zipPath -Force
}
else {
    Write-Host "[Release] Skip zip."
}

Write-Host ""
Write-Host "[Release] Done."
Write-Host "Package folder: $packageRoot"
if (-not $NoZip) {
    Write-Host "Zip file      : $zipPath"
}
