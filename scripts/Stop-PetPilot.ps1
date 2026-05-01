$ErrorActionPreference = "Stop"

function Stop-IfAlive {
    param(
        [int]$TargetProcessId,
        [int]$GracefulWaitMs = 2500
    )

    if ($TargetProcessId -le 0) {
        return
    }

    $process = Get-Process -Id $TargetProcessId -ErrorAction SilentlyContinue
    if ($null -ne $process) {
        try {
            if ($process.MainWindowHandle -ne 0) {
                $null = $process.CloseMainWindow()
                Start-Sleep -Milliseconds $GracefulWaitMs
            }
        }
        catch {
            # Ignore and continue to forced stop.
        }

        $process = Get-Process -Id $TargetProcessId -ErrorAction SilentlyContinue
        if ($null -ne $process) {
            Stop-Process -Id $TargetProcessId -Force -ErrorAction SilentlyContinue
        }
    }
}

$stateFile = Join-Path $env:LOCALAPPDATA "PetPilot\run\process-state.json"

if (Test-Path -LiteralPath $stateFile) {
    try {
        $state = Get-Content -LiteralPath $stateFile -Raw | ConvertFrom-Json
        if ($null -ne $state.appPid) {
            Stop-IfAlive -TargetProcessId ([int]$state.appPid)
        }
    }
    catch {
        # Ignore state parsing errors and continue with fallback cleanup.
    }
}

$appProcesses = Get-Process -Name "PetPilot.App" -ErrorAction SilentlyContinue
foreach ($process in $appProcesses) {
    Stop-IfAlive -TargetProcessId $process.Id
}

# Script-level cleanup: stop local PetPilot python_service (port 8765) if still alive.
$pythonProcesses = Get-CimInstance Win32_Process | Where-Object {
    $_.Name -eq "python.exe" -and
    $_.CommandLine -like "*python_service*" -and
    ($_.CommandLine -like "*uvicorn app:app*" -or $_.CommandLine -like "*serve.py*") -and
    $_.CommandLine -like "*--port 8765*"
}
foreach ($process in $pythonProcesses) {
    Stop-Process -Id $process.ProcessId -Force -ErrorAction SilentlyContinue
}
