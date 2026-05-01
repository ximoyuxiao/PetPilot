$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$venvPython = Join-Path $root ".venv\Scripts\python.exe"

if (-not (Test-Path $venvPython)) {
    Write-Host "未找到 .venv，请先执行：python -m venv .venv && pip install -r requirements.txt" -ForegroundColor Yellow
    exit 1
}
 
$entry = Join-Path $root "serve.py"
& $venvPython $entry @args
