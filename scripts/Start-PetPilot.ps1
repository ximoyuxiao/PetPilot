[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug",
    [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"

function Write-LauncherLog {
    param([string]$Message)
    $timestamp = Get-Date -Format "yyyy-MM-dd HH:mm:ss"
    $line = "[$timestamp] $Message"
    Add-Content -LiteralPath $script:launcherLog -Value $line -Encoding UTF8
}

$scriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot = if (Test-Path -LiteralPath (Join-Path $scriptRoot "PetPilot.sln")) {
    $scriptRoot
}
else {
    Split-Path -Parent $scriptRoot
}

$appProject = Join-Path $repoRoot "src\PetPilot.App\PetPilot.App.csproj"
$appExe = Join-Path $repoRoot "src\PetPilot.App\bin\$Configuration\net8.0-windows\PetPilot.App.exe"

$stateRoot = Join-Path $env:LOCALAPPDATA "PetPilot\run"
$logRoot = Join-Path $env:LOCALAPPDATA "PetPilot\logs"
$traceLogRoot = Join-Path $logRoot "traces"
$script:launcherLog = Join-Path $logRoot "launcher.log"
$stateFile = Join-Path $stateRoot "process-state.json"

New-Item -ItemType Directory -Force -Path $stateRoot | Out-Null
New-Item -ItemType Directory -Force -Path $logRoot | Out-Null
New-Item -ItemType Directory -Force -Path $traceLogRoot | Out-Null

Write-LauncherLog "Start requested: Configuration=$Configuration, SkipBuild=$SkipBuild"

if (-not $SkipBuild -or -not (Test-Path -LiteralPath $appExe)) {
    $buildLog = Join-Path $logRoot ("build-{0}.log" -f (Get-Date -Format "yyyyMMdd-HHmmss"))
    Write-LauncherLog "Building desktop app: $appProject"

    & dotnet build $appProject -c $Configuration *> $buildLog
    if ($LASTEXITCODE -ne 0) {
        Write-LauncherLog "Build failed. See $buildLog"
        throw "dotnet build failed. Log: $buildLog"
    }

    Write-LauncherLog "Build completed. Log: $buildLog"
}

if (-not (Test-Path -LiteralPath $appExe)) {
    throw "Desktop executable not found: $appExe"
}

$appPid = $null
$existingApp = Get-Process -Name "PetPilot.App" -ErrorAction SilentlyContinue | Select-Object -First 1
if ($null -ne $existingApp) {
    $appPid = $existingApp.Id
    Write-LauncherLog "Desktop app already running. Existing PID=$appPid"
}
else {
    Write-LauncherLog "Starting desktop app (WinExe): $appExe"
    $appProcess = Start-Process -FilePath $appExe -WorkingDirectory (Split-Path -Parent $appExe) -PassThru
    $appPid = $appProcess.Id
}

$state = [ordered]@{
    startedAt = (Get-Date).ToString("o")
    configuration = $Configuration
    appPid = $appPid
    pythonPid = $null
    pythonManagedByScript = $false
    appExe = $appExe
    logs = @{
        root = $logRoot
        launcher = $script:launcherLog
        traces = $traceLogRoot
    }
}

$state | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $stateFile -Encoding UTF8
Write-LauncherLog "Start done. App PID=$appPid. Python will be managed by app supervisor if enabled. State file=$stateFile"
