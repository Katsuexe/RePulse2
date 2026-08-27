#Requires -Version 5.1
Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$ScriptDir  = Split-Path -Parent $MyInvocation.MyCommand.Definition
$ReleaseDir = Join-Path $ScriptDir "..\release"

Write-Host "Building RePulse releases for Windows and Linux..." -ForegroundColor Cyan

# Nettoyage complet des anciennes versions
if (Test-Path $ReleaseDir) {
    Remove-Item -Recurse -Force $ReleaseDir
}
New-Item -ItemType Directory -Force -Path "$ReleaseDir\win-x64"  | Out-Null
New-Item -ItemType Directory -Force -Path "$ReleaseDir\linux-x64" | Out-Null

# 1. Serveur Web
Write-Host "`nPublishing Web Server for win-x64..." -ForegroundColor Yellow
dotnet publish "$ScriptDir\WebOsTv.Web\WebOsTv.Web.csproj" `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -o "$ReleaseDir\win-x64"

Write-Host "`nPublishing Web Server for linux-x64..." -ForegroundColor Yellow
dotnet publish "$ScriptDir\WebOsTv.Web\WebOsTv.Web.csproj" `
    -c Release -r linux-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -o "$ReleaseDir\linux-x64"

# 2. Lanceur Desktop (Avalonia)
Write-Host "`nPublishing Desktop Launcher for win-x64..." -ForegroundColor Yellow
dotnet publish "$ScriptDir\WebOsTv.Desktop\WebOsTv.Desktop.csproj" `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -o "$ReleaseDir\win-x64"

Write-Host "`nPublishing Desktop Launcher for linux-x64..." -ForegroundColor Yellow
dotnet publish "$ScriptDir\WebOsTv.Desktop\WebOsTv.Desktop.csproj" `
    -c Release -r linux-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -o "$ReleaseDir\linux-x64"

# 3. Nettoyage des fichiers inutiles (debug symbols, IIS config)
Write-Host "`nStripping debug files..." -ForegroundColor Yellow
Get-ChildItem -Recurse -Path $ReleaseDir -Filter "*.pdb" | Remove-Item -Force
Get-ChildItem -Recurse -Path $ReleaseDir -Filter "web.config" | Remove-Item -Force

# 4. Renommage des exécutables principaux
Write-Host "`nRenaming executables..." -ForegroundColor Yellow
Rename-Item "$ReleaseDir\win-x64\WebOsTv.Desktop.exe" "Repulse.exe"
Rename-Item "$ReleaseDir\linux-x64\WebOsTv.Desktop"    "Repulse"

# 5. Archives
Push-Location $ReleaseDir

Write-Host "`nCreating archives..." -ForegroundColor Yellow
Compress-Archive -Path "win-x64" -DestinationPath "RePulse_win-x64.zip" -Force

# tar est disponible nativement sur Windows 10+ (build 17063+)
tar -czvf "RePulse_linux-x64.tar.gz" "linux-x64"

Pop-Location

Write-Host "`nDone! Archives disponibles dans : $ReleaseDir" -ForegroundColor Green
Write-Host "  - RePulse_win-x64.zip"
Write-Host "  - RePulse_linux-x64.tar.gz"
