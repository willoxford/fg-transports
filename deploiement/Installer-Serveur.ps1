# Installe FG Transports sur le serveur : base de données, dossier partagé, logiciel, service de sauvegarde.
# À lancer en administrateur, sur le serveur, après avoir installé PostgreSQL 16.
param(
    [string]$Partage = "D:\FgTransports",          # dossier qui sera partagé sur le réseau
    [string]$NomPartage = "FgTransports",          # nom du partage : \\SERVEUR\FgTransports
    [string]$HotePostes = $env:COMPUTERNAME,       # nom du serveur tel que les postes le voient
    [int]$Port = 5432,
    [switch]$Exemple,                              # charge des données d'exemple (essai uniquement)
    [switch]$SansPartageReseau
)
$ErrorActionPreference = "Stop"
$kit = $PSScriptRoot
Get-ChildItem $kit -Recurse | Unblock-File
$version = (Get-Content (Join-Path $kit "VERSION.txt")).Trim()

Write-Host "=== Installation du serveur FG Transports $version ===" -ForegroundColor Cyan
$pgBin = Get-ChildItem "C:\Program Files\PostgreSQL\*\bin\pg_dump.exe" -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
if (-not $pgBin) {
    throw "PostgreSQL n'est pas installé. Installez PostgreSQL 16 (https://www.postgresql.org/download/windows/), puis relancez ce script."
}
Write-Host "PostgreSQL trouvé : $($pgBin.DirectoryName)"

if (-not $env:FG_PG_ADMIN_MDP) {
    $mdp = Read-Host "Mot de passe du compte « postgres » choisi à l'installation de PostgreSQL" -AsSecureString
    $env:FG_PG_ADMIN_MDP = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($mdp))
}

New-Item -ItemType Directory -Force -Path $Partage, (Join-Path $Partage "Documents"), (Join-Path $Partage "Sauvegardes") | Out-Null
$outils = Join-Path $kit "Serveur\FgOutils\FgOutils.exe"
$dossierService = "C:\Program Files\FgTransports\Sauvegarde"
New-Item -ItemType Directory -Force -Path $dossierService | Out-Null

$arguments = @("installer", "--hote", "localhost", "--hote-postes", $HotePostes, "--port", "$Port", "--partage", $Partage, "--dossier-service", $dossierService)
if ($Exemple) { $arguments += "--exemple" }
& $outils @arguments
if ($LASTEXITCODE -ne 0) { throw "L'installation de la base a échoué." }

Write-Host "Dépôt du logiciel sur le serveur…"
if (Test-Path (Join-Path $Partage "versions\$version\manifeste.json")) {
    & $outils activer --partage $Partage --version $version
} else {
    & $outils publier --source (Join-Path $kit "Logiciel\$version") --partage $Partage --version $version --activer
}
if ($LASTEXITCODE -ne 0) { throw "Le dépôt du logiciel a échoué." }

Write-Host "Installation du service de sauvegarde…"
Copy-Item (Join-Path $kit "Serveur\FgSauvegarde\*") $dossierService -Recurse -Force
$service = Get-Service FgTransportsSauvegarde -ErrorAction SilentlyContinue
if ($service) { Stop-Service FgTransportsSauvegarde; sc.exe delete FgTransportsSauvegarde | Out-Null; Start-Sleep 2 }
New-Service -Name FgTransportsSauvegarde -DisplayName "FG Transports - Sauvegarde" `
    -BinaryPathName "`"$dossierService\FgSauvegarde.exe`"" -StartupType Automatic `
    -Description "Sauvegardes à chaud de la base FG Transports, aux horaires réglés dans le logiciel." | Out-Null
sc.exe failure FgTransportsSauvegarde reset= 86400 actions= restart/60000/restart/60000/restart/60000 | Out-Null
Start-Service FgTransportsSauvegarde

if (-not $SansPartageReseau) {
    if (-not (Get-SmbShare -Name $NomPartage -ErrorAction SilentlyContinue)) {
        New-SmbShare -Name $NomPartage -Path $Partage -ChangeAccess "Tout le monde" -ErrorAction SilentlyContinue | Out-Null
        if (-not (Get-SmbShare -Name $NomPartage -ErrorAction SilentlyContinue)) {
            New-SmbShare -Name $NomPartage -Path $Partage -ChangeAccess "Everyone" | Out-Null
        }
    }
    Write-Host "Dossier partagé : \\$HotePostes\$NomPartage"
}

Remove-Item Env:\FG_PG_ADMIN_MDP
Write-Host ""
Write-Host "Serveur prêt." -ForegroundColor Green
if ($SansPartageReseau) { Write-Host "Dossier du logiciel : $Partage" }
else { Write-Host "Sur chaque poste : lancez Installer-Poste.cmd et indiquez \\$HotePostes\$NomPartage" }
Write-Host "À faire par le prestataire informatique : voir Documentation\exploitation.md (accès réseau à PostgreSQL, VPN de Lesquin, droits du partage)."
