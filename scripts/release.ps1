<#
.SYNOPSIS
    Publish WebOsTv.Cli as a standalone single-file executable.

.DESCRIPTION
    This script discovers or prompts for a dotnet runtime path, publishes
    WebOsTv.Cli as a self-contained single-file runtime for Windows and Linux,
    and stores each build in a timestamped folder under releases/version<Version>.
#>

#region Variables
$Version = "0.0.1"
$ScriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$ProjectRoot = Split-Path -Parent $ScriptRoot
$ReleaseRoot = Join-Path $ProjectRoot "releases/version$Version"
$DotnetPath = ""  # Optional: set a fixed dotnet executable path here
$Timestamp = Get-Date -Format "yyyyMMdd-HHmmss"

$Products = @(
    [PSCustomObject]@{ Name = 'WebOsTv.Cli'; Project = 'src/WebOsTv.Cli/WebOsTv.Cli.csproj'; App = 'cli' ; Platform = 'win'; Rid = 'win-x64'; Executable = 'WebOsTv.Cli.exe' },
    [PSCustomObject]@{ Name = 'WebOsTv.Cli'; Project = 'src/WebOsTv.Cli/WebOsTv.Cli.csproj'; App = 'cli' ; Platform = 'lnx'; Rid = 'linux-x64'; Executable = 'WebOsTv.Cli' }
)
#endregion

function Get-DotnetCandidates {
    $candidates = @()

    try {
        $commands = Get-Command dotnet -All -ErrorAction Stop
        foreach ($cmd in $commands) {
            if ($cmd.Source) { $candidates += $cmd.Source }
            elseif ($cmd.Path) { $candidates += $cmd.Path }
        }
    } catch {
        # No dotnet in PATH via Get-Command
    }

    try {
        $wherePaths = & where.exe dotnet 2>$null
        if ($wherePaths) {
            $candidates += $wherePaths | ForEach-Object { $_.Trim() }
        }
    } catch {
        # where.exe may not be available
    }

    if ($env:DOTNET_ROOT) {
        $explicit = Join-Path $env:DOTNET_ROOT 'dotnet'
        if (Test-Path "$explicit.exe") { $candidates += "$explicit.exe" }
        if (Test-Path $explicit) { $candidates += $explicit }
    }

    $programFiles = [System.Environment]::GetEnvironmentVariable('ProgramFiles')
    if ($programFiles) {
        $probe = Join-Path $programFiles 'dotnet\dotnet.exe'
        if (Test-Path $probe) { $candidates += $probe }
    }

    $programFilesX86 = [System.Environment]::GetEnvironmentVariable('ProgramFiles(x86)')
    if ($programFilesX86) {
        $probe = Join-Path $programFilesX86 'dotnet\dotnet.exe'
        if (Test-Path $probe) { $candidates += $probe }
    }

    return @($candidates | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -Unique)
}

function Prompt-ForManualDotnetPath {
    while ($true) {
        $inputPath = Read-Host 'Entrez le chemin complet vers l''exécutable dotnet'
        if ([string]::IsNullOrWhiteSpace($inputPath)) { continue }
        if (Test-Path $inputPath) { return $inputPath }
        Write-Warning "Chemin non trouvé: $inputPath"
    }
}

function Choose-DotnetPathFromCandidates {
    param([string[]]$Candidates)

    if ($Candidates.Count -eq 0) {
        return Prompt-ForManualDotnetPath
    }

    Write-Host 'Runtimes dotnet détectés:'
    for ($i = 0; $i -lt $Candidates.Count; $i++) {
        Write-Host "[$($i + 1)] $($Candidates[$i])"
    }

    while ($true) {
        $choice = Read-Host 'Sélectionnez un runtime par numéro, ou tapez M pour entrer un chemin manuel'
        if ([string]::IsNullOrWhiteSpace($choice)) { continue }

        if ($choice -match '^[0-9]+$') {
            $index = [int]$choice - 1
            if ($index -ge 0 -and $index -lt $Candidates.Count) {
                return $Candidates[$index]
            }
        }

        if ($choice.Trim().ToUpperInvariant() -eq 'M') {
            return Prompt-ForManualDotnetPath
        }

        Write-Warning 'Sélection invalide. Entrez un numéro ou M.'
    }
}

function Resolve-DotnetPath {
    if (-not [string]::IsNullOrWhiteSpace($DotnetPath) -and (Test-Path $DotnetPath)) {
        return $DotnetPath
    }

    $candidates = @(Get-DotnetCandidates)
    if ($candidates.Count -gt 1) {
        Write-Host 'Plusieurs runtimes dotnet ont été détectés.'
        return Choose-DotnetPathFromCandidates -Candidates $candidates
    }

    if ($candidates.Count -eq 1) {
        $candidate = $candidates[0]
        Write-Host "Runtime dotnet trouvé: $candidate"
        Write-Host 'Utilisation du runtime détecté automatiquement.'
        return $candidate
    }

    Write-Host 'Aucun runtime dotnet n''a pu être détecté automatiquement.'
    return Prompt-ForManualDotnetPath
}

function Invoke-DotnetPublish {
    param(
        [string]$DotnetPath,
        [string]$ProjectFile,
        [string]$RuntimeIdentifier,
        [string]$OutputFolder
    )

    $arguments = @(
        'publish',
        $ProjectFile,
        '-c', 'Release',
        '-r', $RuntimeIdentifier,
        '-p:PublishSingleFile=true',
        '-p:SelfContained=true',
        '-p:PublishTrimmed=true',
        '-p:DebugType=None',
        '-p:DebugSymbols=false',
        '-o', $OutputFolder,
        '--nologo'
    )

    Write-Host "Publication de $ProjectFile pour $RuntimeIdentifier vers $OutputFolder"
    Write-Host "  chemin dotnet: [$DotnetPath]"
    Write-Host "  fichier projet: [$ProjectFile]"
    Write-Host "  dossier de sortie: [$OutputFolder]"

    if (-not (Test-Path $DotnetPath)) {
        throw "Exécutable dotnet non trouvé: $DotnetPath"
    }

    if (-not (Test-Path $ProjectFile)) {
        throw "Fichier projet non trouvé: $ProjectFile"
    }

    if (-not (Test-Path $OutputFolder)) {
        New-Item -ItemType Directory -Force -Path $OutputFolder | Out-Null
    }

    & "$DotnetPath" @arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish a échoué pour $ProjectFile avec le code de sortie $LASTEXITCODE"
    }
}

function Cleanup-PublishFolder {
    param(
        [string]$Folder,
        [string]$ExpectedFileName
    )

    if (-not (Test-Path $Folder)) { return }

    Get-ChildItem -Path $Folder -File | Where-Object { $_.Name -ne $ExpectedFileName } | ForEach-Object {
        Remove-Item -Force -ErrorAction SilentlyContinue $_.FullName
    }
}

function Import-LegacyBuildArtifacts {
    $legacyRoot = Join-Path $ProjectRoot 'build'
    if (-not (Test-Path $legacyRoot)) { return }

    Write-Host 'Dossier build/ hérité détecté. Import des exécutables reconnus vers releases...'
    foreach ($product in $Products) {
        $legacyFile = Join-Path $legacyRoot $product.Executable
        if (Test-Path $legacyFile) {
            $destination = Join-Path $ReleaseRoot "$Timestamp\$($product.Platform)\$($product.App)"
            New-Item -ItemType Directory -Force -Path $destination | Out-Null
            Copy-Item -Path $legacyFile -Destination $destination -Force
            Write-Host "Copie de $($product.Executable) hérité vers $destination"
        }
    }
}

#region Main
try {
    $dotnetPath = Resolve-DotnetPath
    Write-Host "Utilisation du runtime dotnet: $dotnetPath"

    Import-LegacyBuildArtifacts

    foreach ($product in $Products) {
        $publishFolder = Join-Path $ReleaseRoot "$Timestamp\$($product.Platform)\$($product.App)"
        New-Item -ItemType Directory -Force -Path $publishFolder | Out-Null

        Invoke-DotnetPublish -DotnetPath $dotnetPath -ProjectFile (Join-Path $ProjectRoot $product.Project) -RuntimeIdentifier $product.Rid -OutputFolder $publishFolder
        Cleanup-PublishFolder -Folder $publishFolder -ExpectedFileName $product.Executable

        $finalPath = Join-Path $publishFolder $product.Executable
        if (-not (Test-Path $finalPath)) {
            throw "La publication a réussi, mais l'exécutable attendu n'a pas été trouvé: $finalPath"
        }

        Write-Host "Release créée: $finalPath"
    }

    Write-Host "`nToutes les releases ont été créées dans: $ReleaseRoot"
} catch {
    Write-Error $_
    exit 1
}
#endregion
