param(
    [string]$PythonCommand = "python",
    [switch]$SkipDotNetRestore
)

$ErrorActionPreference = "Stop"
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$serviceDirectory = Join-Path $projectRoot "python_ai_service"
$virtualEnvironment = Join-Path $serviceDirectory ".venv"
$virtualPython = Join-Path $virtualEnvironment "Scripts\python.exe"
$requirementsFile = Join-Path $serviceDirectory "requirements.txt"
$projectFile = Join-Path $projectRoot "AdaptiveLearningSystem.csproj"

Write-Host "AdaptiveLearningSystem setup" -ForegroundColor Cyan
Write-Host "Project: $projectRoot"

$dotnetCommand = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnetCommand) {
    throw ".NET 8 SDK was not found. Install it from https://dotnet.microsoft.com/download/dotnet/8.0"
}

$installedSdks = & dotnet --list-sdks
if (-not ($installedSdks | Select-String -Pattern '^8\.')) {
    throw ".NET 8 SDK was not found. Installed SDKs:`n$($installedSdks -join "`n")"
}

if (-not (Test-Path -LiteralPath $virtualPython)) {
    $python = Get-Command $PythonCommand -ErrorAction SilentlyContinue
    if (-not $python) {
        throw "Python was not found. Install Python 3.11 or 3.12 and select 'Add Python to PATH'."
    }

    $versionText = & $python.Source -c "import sys; print(f'{sys.version_info.major}.{sys.version_info.minor}')"
    $version = [version]$versionText
    if ($version -lt [version]"3.11" -or $version -ge [version]"3.13") {
        throw "Python 3.11 or 3.12 is required. Found Python $versionText."
    }

    Write-Host "Creating Python virtual environment..." -ForegroundColor Yellow
    & $python.Source -m venv $virtualEnvironment
    if ($LASTEXITCODE -ne 0) { throw "Python virtual-environment creation failed." }
}

Write-Host "Installing Python AI and video dependencies..." -ForegroundColor Yellow
& $virtualPython -m pip install --upgrade pip
if ($LASTEXITCODE -ne 0) { throw "pip upgrade failed." }
& $virtualPython -m pip install -r $requirementsFile
if ($LASTEXITCODE -ne 0) { throw "Python dependency installation failed." }
& $virtualPython -m pip check
if ($LASTEXITCODE -ne 0) { throw "Python dependency verification failed." }

if (-not $SkipDotNetRestore) {
    Write-Host "Restoring .NET packages..." -ForegroundColor Yellow
    & dotnet restore $projectFile
    if ($LASTEXITCODE -ne 0) { throw ".NET package restore failed." }
}

Write-Host "Verifying the complete environment..." -ForegroundColor Yellow
& (Join-Path $PSScriptRoot "verify-environment.ps1")
if ($LASTEXITCODE -ne 0) { throw "Environment verification failed." }

Write-Host "Setup completed successfully." -ForegroundColor Green
Write-Host "Configure ConnectionStrings__DefaultConnection, then run scripts\start.ps1."
Write-Host "No migration or database-creation command was executed."
