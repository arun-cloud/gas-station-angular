# Builds the Angular app into the API project, so Visual Studio publishes both as one website.
# Usage, from the repository root:  powershell -ExecutionPolicy Bypass -File scripts\prepare-demo.ps1
# Then publish GasStation.Api from Visual Studio. See docs/DEMO-HOSTING.md.
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$web = Join-Path $root 'web'
$target = Join-Path $root 'api\src\GasStation.Api\wwwroot'

Push-Location $web
try {
    if (-not (Test-Path 'node_modules')) {
        npm ci --no-audit --no-fund
        if ($LASTEXITCODE -ne 0) { throw 'npm ci failed.' }
    }
    npx ng build --configuration production
    if ($LASTEXITCODE -ne 0) { throw 'The web build failed.' }
}
finally { Pop-Location }

# wwwroot only ever holds a copy of the build (it is in .gitignore), so replace it whole.
if (Test-Path $target) { Remove-Item $target -Recurse -Force }
Copy-Item (Join-Path $web 'dist\web\browser') $target -Recurse

Write-Host "Ready. In Visual Studio, right-click GasStation.Api and choose Publish."
