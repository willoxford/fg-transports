# Installation d'essai sur UN SEUL PC (serveur + poste sur la même machine), avec des données d'exemple.
# Prérequis : PostgreSQL 16 installé sur ce PC. À lancer en administrateur.
$ErrorActionPreference = "Stop"
$essai = "C:\FgTransports-Essai"
& (Join-Path $PSScriptRoot "Installer-Serveur.ps1") -Partage $essai -HotePostes "localhost" -Exemple -SansPartageReseau
& (Join-Path $PSScriptRoot "Installer-Poste.ps1") -Partage $essai
Write-Host ""
Write-Host "Essai prêt : double-cliquez sur « FG Transports » sur le bureau." -ForegroundColor Green
Write-Host "Identifiants : LUDOVIC (administrateur), COLINE (compta), FREDDY (secrétariat), JORDAN et FLORIAN (exploitation)."
Write-Host "Mot de passe de tous les comptes d'essai : essai2026"
