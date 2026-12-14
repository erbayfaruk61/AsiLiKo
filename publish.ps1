param(
    # Bos birakilirsa Directory.Build.props icindeki <Version> kullanilir
    [string]$Version = ""
)

$ErrorActionPreference = "Stop"

Write-Host "=> AsiLiKo publish baslatiliyor..." -ForegroundColor Cyan

Stop-Process -Name AsiLiKo -Force -ErrorAction SilentlyContinue
# Kapanan sürecin exe dosyasını bırakmasını bekle (aksi halde paketleme "dosya kullanımda" hatası verir)
Wait-Process -Name AsiLiKo -Timeout 10 -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500

if ([string]::IsNullOrWhiteSpace($Version)) {
    [xml]$props = Get-Content (Join-Path $PSScriptRoot "Directory.Build.props")
    $Version = ($props.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
}
Write-Host "=> Surum: $Version" -ForegroundColor Cyan

dotnet publish src\AsiLiKo.UI\AsiLiKo.UI.csproj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:Version=$Version `
    -o dist\portable\

if ($LASTEXITCODE -ne 0) { throw "Build hatasi!" }

Write-Host "Tasinabilir tek dosya hazir: dist\portable\AsiLiKo.exe" -ForegroundColor Green
