param(
    [switch]$Pack
)

$ErrorActionPreference = 'Stop'
$sdkRoot = Split-Path -Parent $PSScriptRoot
$userDotnet = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
$dotnet = if (Test-Path $userDotnet) { $userDotnet } else { 'dotnet' }

Push-Location $sdkRoot
try {
    Write-Host "[0/3] Embedding studio/index.html -> WorkbenchHtmlAsset.cs..." -ForegroundColor Cyan
    & python (Join-Path $PSScriptRoot 'embed_studio.py')
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Write-Host "[1/3] Building ArenaCardDiy (Release)..." -ForegroundColor Cyan
    & $dotnet build arena-card-diy/ArenaCardDiy.csproj -c Release
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Write-Host "[2/3] Checking ILRuntime rules (yx-patch check)..." -ForegroundColor Cyan
    & .\tools\yx-patch.exe check arena-card-diy/plugins/ArenaCardDiy.dll
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Write-Host "[3/3] Running unit tests (TestHost)..." -ForegroundColor Cyan
    & $dotnet test arena-card-diy/tests/ArenaCardDiy.Tests.csproj
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    if ($Pack) {
        Write-Host "[4/4] Packing zip (yx-patch pack)..." -ForegroundColor Cyan
        & .\tools\yx-patch.exe pack arena-card-diy
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }

    Write-Host "Done!" -ForegroundColor Green
}
finally {
    Pop-Location
}
