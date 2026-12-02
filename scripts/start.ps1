param(
    [ValidateSet("https", "http")]
    [string]$LaunchProfile = "https"
)

$ErrorActionPreference = "Stop"
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$virtualPython = Join-Path $projectRoot "python_ai_service\.venv\Scripts\python.exe"

if (-not (Test-Path -LiteralPath $virtualPython)) {
    throw "Python dependencies are not installed. Run scripts\setup.ps1 first."
}

Push-Location $projectRoot
try {
    Write-Host "Starting AdaptiveLearningSystem with the '$LaunchProfile' profile..." -ForegroundColor Cyan
    Write-Host "The ASP.NET application will start the Flask service automatically."
    & dotnet run --launch-profile $LaunchProfile
}
finally {
    Pop-Location
}
