# Construit les deux fichiers de la version de test locale (§3 bis du cahier des charges) :
#   artefacts\FG-Transports-Test-<version>.zip      installation complète (avec la base de données)
#   artefacts\FG-Transports-MiseAJour-<version>.zip mise à jour (sans la base, plus léger)
# À lancer sur Windows avec le SDK .NET 10. Utilisé par l'intégration continue.
param([Parameter(Mandatory = $true)][string]$Version)
$ErrorActionPreference = "Stop"
$racine = Split-Path -Parent $PSScriptRoot
$artefacts = Join-Path $racine "artefacts"
$kit = Join-Path $artefacts "kit-test"
$contenu = Join-Path $kit "contenu"
$versionPg = "16.15-1"
# Empreinte SHA-256 du zip officiel de cette version : un fichier différent est refusé (SEC-020).
# À mettre à jour en même temps que $versionPg.
$empreintePg = "25e6fcdfb8caec38691bf461125e7564508760666f7b8e5dc6a5f0818f58f81e"
if (Test-Path $kit) { Remove-Item $kit -Recurse -Force }
New-Item -ItemType Directory -Force -Path $contenu | Out-Null

Write-Host "Logiciel…"
dotnet publish (Join-Path $racine "src\FgTransports.Client\FgTransports.Client.csproj") -c Release -r win-x64 --self-contained true -m:1 --disable-build-servers `
    -p:Version=$Version -p:DebugType=none -o (Join-Path $contenu "logiciel")
if ($LASTEXITCODE -ne 0) { throw "Échec de la publication du logiciel" }

Write-Host "Liaison avec Claude (FgClaude.exe)…"
$claude = Join-Path $artefacts "claude-test"
dotnet publish (Join-Path $racine "src\FgTransports.Claude\FgTransports.Claude.csproj") -c Release -r win-x64 --self-contained true -m:1 --disable-build-servers `
    -p:Version=$Version -p:DebugType=none -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -o $claude
if ($LASTEXITCODE -ne 0) { throw "Échec de la publication de la liaison Claude" }
Copy-Item (Join-Path $claude "FgClaude.exe") (Join-Path $contenu "logiciel")

Write-Host "Outils (installer, mettre à jour, sauvegarder…)…"
$outils = Join-Path $artefacts "outils-test"
dotnet publish (Join-Path $racine "src\FgTransports.PosteWindows\FgTransports.PosteWindows.csproj") -c Release -r win-x64 --self-contained true -m:1 --disable-build-servers `
    -p:Version=$Version -p:DebugType=none -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -o $outils
if ($LASTEXITCODE -ne 0) { throw "Échec de la publication des outils" }
Copy-Item (Join-Path $outils "FgPoste.exe") (Join-Path $kit "Installer FG Transports.exe")

Write-Host "Base de données PostgreSQL $versionPg (allégée)…"
$zipPg = Join-Path $artefacts "postgresql-$versionPg.zip"
if (-not (Test-Path $zipPg)) {
    Invoke-WebRequest "https://get.enterprisedb.com/postgresql/postgresql-$versionPg-windows-x64-binaries.zip" -OutFile $zipPg
}
if ((Get-FileHash $zipPg -Algorithm SHA256).Hash.ToLowerInvariant() -ne $empreintePg) {
    Remove-Item $zipPg -Force
    throw "Le fichier PostgreSQL téléchargé ne correspond pas à l'empreinte attendue : kit non construit."
}
$pgTemp = Join-Path $artefacts "pg-temp"
if (Test-Path $pgTemp) { Remove-Item $pgTemp -Recurse -Force }
Expand-Archive $zipPg -DestinationPath $pgTemp
$pg = Join-Path $contenu "pgsql"
New-Item -ItemType Directory -Force -Path (Join-Path $pg "bin"), (Join-Path $pg "lib") | Out-Null
Get-ChildItem (Join-Path $pgTemp "pgsql\bin") -File | Where-Object { $_.Name -notlike "wx*" -and $_.Name -notlike "pgAdmin*" } |
    Copy-Item -Destination (Join-Path $pg "bin")
Get-ChildItem (Join-Path $pgTemp "pgsql\lib") -File -Filter *.dll | Copy-Item -Destination (Join-Path $pg "lib")
Copy-Item (Join-Path $pgTemp "pgsql\share") $pg -Recurse
# Bibliothèques Microsoft nécessaires à PostgreSQL, fournies avec lui (le PC n'a rien à installer).
foreach ($dll in @("vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "msvcp140_1.dll", "msvcp140_2.dll", "concrt140.dll")) {
    $source = Join-Path $env:WINDIR "System32\$dll"
    if (Test-Path $source) { Copy-Item $source (Join-Path $pg "bin") }
}
Remove-Item $pgTemp -Recurse -Force

Set-Content -Encoding UTF8 -Path (Join-Path $contenu "VERSION.txt") -Value $Version
Copy-Item (Join-Path $PSScriptRoot "notes\$Version.md") (Join-Path $contenu "NOTES.txt")
Copy-Item (Join-Path $racine "docs\notice-test.md") (Join-Path $contenu "Notice de test.txt")
Copy-Item (Join-Path $racine "docs\notice-test.md") (Join-Path $kit "Notice de test.txt")

$complet = Join-Path $artefacts "FG-Transports-Test-$Version.zip"
$maj = Join-Path $artefacts "FG-Transports-MiseAJour-$Version.zip"
foreach ($f in @($complet, $maj)) { if (Test-Path $f) { Remove-Item $f } }
Compress-Archive -Path (Join-Path $kit "*") -DestinationPath $complet -CompressionLevel Optimal

$kitMaj = Join-Path $artefacts "kit-maj"
if (Test-Path $kitMaj) { Remove-Item $kitMaj -Recurse -Force }
Copy-Item $kit $kitMaj -Recurse
Remove-Item (Join-Path $kitMaj "contenu\pgsql") -Recurse -Force
Compress-Archive -Path (Join-Path $kitMaj "*") -DestinationPath $maj -CompressionLevel Optimal
Remove-Item $kitMaj -Recurse -Force

Get-Item $complet, $maj | Format-Table Name, @{ n = "Mo"; e = { [math]::Round($_.Length / 1MB, 1) } }
