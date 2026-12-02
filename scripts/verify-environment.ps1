param(
    [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$virtualPython = Join-Path $projectRoot "python_ai_service\.venv\Scripts\python.exe"
$verificationScript = Join-Path $projectRoot "python_ai_service\verify_environment.py"
$projectFile = Join-Path $projectRoot "AdaptiveLearningSystem.csproj"

if (-not (Test-Path -LiteralPath $virtualPython)) {
    throw "Python virtual environment is missing. Run scripts\setup.ps1 first."
}

Write-Host "Checking Python dependencies and Flask endpoints..." -ForegroundColor Yellow
& $virtualPython $verificationScript
if ($LASTEXITCODE -ne 0) { throw "Python verification failed." }

if (-not $SkipBuild) {
    Write-Host "Building ASP.NET Core project..." -ForegroundColor Yellow
    & dotnet build $projectFile --no-restore
    if ($LASTEXITCODE -ne 0) { throw ".NET build failed." }
}

Write-Host "Environment verification passed." -ForegroundColor Green
