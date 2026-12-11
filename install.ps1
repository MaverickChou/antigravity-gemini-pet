#Requires -Version 5.1
$ErrorActionPreference = "Stop"

Write-Host "=== Installing Antigravity Gemini-chan Desktop Pet Plugin ===" -ForegroundColor Cyan

# 1. Locate a real Python 3 executable (skip Microsoft Store WindowsApps alias)
$pythonExe = $null
$candidates = @()
try {
    $candidates += (where.exe python 2>$null)
    $candidates += (where.exe python3 2>$null)
} catch {}

foreach ($c in $candidates) {
    if ($c -and (Test-Path $c) -and ($c -notlike "*\WindowsApps\*")) {
        $pythonExe = $c
        break
    }
}
if (-not $pythonExe) {
    $fallback = Join-Path $env:LOCALAPPDATA "Python\bin\python.exe"
    if (Test-Path $fallback) { $pythonExe = $fallback }
}
if (-not $pythonExe) {
    Write-Warning "Could not auto-detect a non-WindowsApps python.exe. Falling back to 'python' on PATH."
    $pythonExe = "python"
} else {
    Write-Host "Detected Python: $pythonExe" -ForegroundColor Green
}

# 2. Build .NET 9 WPF transparent desktop overlay
$repoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$overlayProj = Join-Path $repoRoot "desktop-overlay\GeminiDesktopPet.csproj"
Write-Host "Building transparent desktop overlay (.NET 9 WPF)..." -ForegroundColor Cyan
dotnet build $overlayProj -c Release
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build failed. Please ensure .NET 9 Windows Desktop SDK is installed."
}

# 3. Stop any running overlay instance before updating files
Stop-Process -Name "GeminiDesktopPet" -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 600

# 4. Copy plugin files to ~/.gemini/config/plugins/gemini-pet
$targetDir = Join-Path $env:USERPROFILE ".gemini\config\plugins\gemini-pet"
New-Item -ItemType Directory -Force "$targetDir\bin" | Out-Null
Copy-Item "$repoRoot\plugin\*" $targetDir -Recurse -Force
Copy-Item "$repoRoot\desktop-overlay\bin\Release\net9.0-windows\GeminiDesktopPet.*" "$targetDir\bin\" -Force

# 5. Patch detected Python path into mcp_config.json and hooks.json
$escapedPy = $pythonExe.Replace("\", "\\")
$mcpPath = Join-Path $targetDir "mcp_config.json"
$hooksPath = Join-Path $targetDir "hooks.json"

(Get-Content -Raw $mcpPath -Encoding UTF8).Replace('"command": "python"', "`"command`": `"$escapedPy`"") |
    Set-Content $mcpPath -Encoding UTF8
(Get-Content -Raw $hooksPath -Encoding UTF8).Replace('"command": "python hooks/report_state.py"', "`"command`": `"$escapedPy hooks/report_state.py`"") |
    Set-Content $hooksPath -Encoding UTF8

Write-Host ""
Write-Host "Installed successfully to: $targetDir" -ForegroundColor Green
Write-Host "Open or restart Antigravity — Gemini-chan will appear on your desktop automatically!" -ForegroundColor Yellow
Write-Host "Open the '+' side pane menu -> 'Gemini 娘' inside Antigravity to control everything." -ForegroundColor Yellow
