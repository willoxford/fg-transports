# Construit le kit d'installation Windows de FG Transports (à lancer sur Windows avec le SDK .NET 10).
# Résultat : artefacts\FgTransports-<version>-kit.zip
param([string]$Version = "1.0.0")
$ErrorActionPreference = "Stop"
$racine = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$sortie = Join-Path $racine "artefacts\kit"
if (Test-Path $sortie) { Remove-Item $sortie -Recurse -Force }
New-Item -ItemType Directory -Path $sortie | Out-Null

function Publier($projet, $dossier) {
    dotnet publish (Join-Path $racine $projet) -c Release -r win-x64 --self-contained true `
        -p:Version=$Version -p:PublishSingleFile=false -p:DebugType=none -o $dossier
    if ($LASTEXITCODE -ne 0) { throw "Échec de la publication de $projet" }
}

Publier "src\FgTransports.Client\FgTransports.Client.csproj"     (Join-Path $sortie "Logiciel\$Version")
# Liaison Claude : un seul fichier, posé à côté du logiciel (ses bibliothèques ne se mélangent pas avec celles du logiciel).
$claude = Join-Path ([IO.Path]::GetTempPath()) "fgclaude-$Version"
dotnet publish (Join-Path $racine "src\FgTransports.Claude\FgTransports.Claude.csproj") -c Release -r win-x64 --self-contained true `
    -p:Version=$Version -p:DebugType=none -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o $claude
if ($LASTEXITCODE -ne 0) { throw "Échec de la publication de la liaison Claude" }
Copy-Item (Join-Path $claude "FgClaude.exe") (Join-Path $sortie "Logiciel\$Version")
Publier "src\FgTransports.Lanceur\FgTransports.Lanceur.csproj"   (Join-Path $sortie "Poste\FgTransports")
Publier "src\FgTransports.Outils\FgTransports.Outils.csproj"     (Join-Path $sortie "Serveur\FgOutils")
Publier "src\FgTransports.Sauvegarde\FgTransports.Sauvegarde.csproj" (Join-Path $sortie "Serveur\FgSauvegarde")

Copy-Item (Join-Path $PSScriptRoot "*.ps1") $sortie -Exclude "Construire-Kit.ps1"
Copy-Item (Join-Path $PSScriptRoot "*.cmd") $sortie
New-Item -ItemType Directory -Path (Join-Path $sortie "Documentation") | Out-Null
Copy-Item (Join-Path $racine "docs\exploitation.md") (Join-Path $sortie "Documentation")
Set-Content -Path (Join-Path $sortie "VERSION.txt") -Value $Version

$zip = Join-Path $racine "artefacts\FgTransports-$Version-kit.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path (Join-Path $sortie "*") -DestinationPath $zip
Write-Host "Kit prêt : $zip"
