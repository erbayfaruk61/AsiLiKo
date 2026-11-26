$ErrorActionPreference = "Stop"

Write-Host "=> AsiLiKo build başlatılıyor..." -ForegroundColor Cyan

# Çalışan örneği kapat
Stop-Process -Name AsiLiKo -Force -ErrorAction SilentlyContinue

# Versiyon bilgisi
$version = "0.1.0"

# Build
dotnet publish src\AsiLiKo.UI\AsiLiKo.UI.csproj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:Version=$version `
    -o dist\portable\

if ($LASTEXITCODE -ne 0) { throw "Build hatası!" }

Write-Host ""
Write-Host "✓ Taşınabilir tek dosya hazır: dist\portable\AsiLiKo.exe" -ForegroundColor Green
