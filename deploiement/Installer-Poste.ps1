# Installe FG Transports sur un poste Windows (sans droits administrateur).
param([string]$Partage)
$ErrorActionPreference = "Stop"
$kit = $PSScriptRoot
Get-ChildItem $kit -Recurse | Unblock-File
if (-not $Partage) { $Partage = Read-Host "Dossier partagé du serveur (par exemple \\SERVEUR\FgTransports)" }
if (-not (Test-Path (Join-Path $Partage "connexion.json"))) {
    throw "Le dossier $Partage est introuvable ou ne contient pas connexion.json. Vérifiez le réseau (ou le VPN pour Lesquin)."
}
$destination = Join-Path $env:LOCALAPPDATA "FgTransports\lanceur"
New-Item -ItemType Directory -Force -Path $destination | Out-Null
Copy-Item (Join-Path $kit "Poste\FgTransports\*") $destination -Recurse -Force
@{ Partage = $Partage } | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $destination "lanceur.json")

$shell = New-Object -ComObject WScript.Shell
foreach ($dossier in @([Environment]::GetFolderPath("Desktop"), [Environment]::GetFolderPath("Programs"))) {
    $raccourci = $shell.CreateShortcut((Join-Path $dossier "FG Transports.lnk"))
    $raccourci.TargetPath = Join-Path $destination "FgTransports.exe"
    $raccourci.WorkingDirectory = $destination
    $raccourci.IconLocation = (Join-Path $destination "FgTransports.exe") + ",0"
    $raccourci.Description = "FG Transports"
    $raccourci.Save()
}
Write-Host "FG Transports est installé. Un raccourci « FG Transports » est sur le bureau." -ForegroundColor Green
