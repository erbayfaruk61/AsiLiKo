$ErrorActionPreference = "Stop"

Write-Host "=> AsiLiKo publish baslatiliyor..." -ForegroundColor Cyan

Stop-Process -Name AsiLiKo -Force -ErrorAction SilentlyContinue

$version = "0.1.0"

dotnet publish src\AsiLiKo.UI\AsiLiKo.UI.csproj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:Version=$version `
    -o dist\portable\

if ($LASTEXITCODE -ne 0) { throw "Build hatasi!" }

Write-Host "Tasinabilir tek dosya hazir: dist\portable\AsiLiKo.exe" -ForegroundColor Green
