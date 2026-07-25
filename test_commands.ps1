# Script de test des commandes CLI WebOsTv.Cli.exe
param(
    [string]$HostIp = "192.168.88.254",
    [switch]$Secure = $true
)

$PSScriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path

# Trouver la version et la release la plus récente
$VersionDir = Join-Path $PSScriptRoot "releases/version0.0.1"
if (-not (Test-Path $VersionDir)) {
    Write-Error "Dossier de releases introuvable : $VersionDir"
    exit 1
}

$LatestRelease = Get-ChildItem -Path $VersionDir -Directory | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $LatestRelease) {
    Write-Error "Aucune release trouvée sous $VersionDir"
    exit 1
}

$CliPath = Join-Path $LatestRelease.FullName "win/cli/WebOsTv.Cli.exe"
if (-not (Test-Path $CliPath)) {
    Write-Error "Exécutable CLI introuvable : $CliPath"
    exit 1
}

Write-Host "Utilisation du CLI de la release : $CliPath"
Write-Host "Cible TV : $HostIp (Secure = $Secure)"
Write-Host "--------------------------------------------------"

$SecureFlag = ""
if ($Secure) {
    $SecureFlag = "--secure"
}

function Exec-Command {
    param([string]$Arguments)
    Write-Host "Exécution: WebOsTv.Cli.exe --host $HostIp $SecureFlag $Arguments" -ForegroundColor Cyan
    & $CliPath --host $HostIp $SecureFlag $Arguments
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Échec de la commande." -ForegroundColor Red
    } else {
        Write-Host "Réussite." -ForegroundColor Green
    }
    Write-Host ""
}

# 1. Test de notification
Exec-Command '--notify "Test Script: Début des tests"'

# 2. Test du volume (up, down, set)
Exec-Command '--volume-up'
Start-Sleep -Seconds 1
Exec-Command '--volume-down'
Start-Sleep -Seconds 1
Exec-Command '--set-volume 15'
Start-Sleep -Seconds 1

# 3. Test de listing des applications
Exec-Command '--list-apps'

# 4. Test des boutons de télécommande (souris/clavier)
Exec-Command '--button HOME'
Start-Sleep -Seconds 3 # Laisser le temps à l'accueil de s'ouvrir
Exec-Command '--button BACK'
Start-Sleep -Seconds 1

# 5. Notification de fin de test
Exec-Command '--notify "Test Script: Fin des tests avec succès !"'

Write-Host "Tous les tests ont été lancés (hors extinction)." -ForegroundColor Yellow
