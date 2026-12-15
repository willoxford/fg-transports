# Installe FG Transports sur le serveur : base de données, dossier partagé, logiciel, service de sauvegarde,
# accès réseau à PostgreSQL (pg_hba.conf, pare-feu) et, si un certificat est fourni, chiffrement vérifié.
# À lancer en administrateur, sur le serveur, après avoir installé PostgreSQL 16, UNIQUEMENT quand le gérant le demande.
# Le script peut être relancé : il remet chaque réglage à l'identique (rien n'est ajouté deux fois).
# Aucune adresse, aucun mot de passe n'est écrit dans ce script : tout est demandé ou passé en paramètre.
param(
    [string]$Partage = "D:\FgTransports",          # dossier qui sera partagé sur le réseau
    [string]$NomPartage = "FgTransports",          # nom du partage : \\<serveur>\FgTransports
    [string]$HotePostes,                           # nom complet (ou adresse) du serveur tel que les postes le voient ; demandé s'il manque
    [int]$Port = 5432,
    [string[]]$ReseauxAutorises,                   # réseaux des postes, en notation CIDR (Mazères, VPN de l'agence Nord) ; demandés s'ils manquent
    [string[]]$PostesAdministration,               # (facultatif) adresse(s) CIDR du PC qui publie les mises à jour (« Mettre à jour » du gérant)
    [string[]]$ComptesPublication,                 # (facultatif) comptes Windows autorisés à publier les versions (écriture dans versions\)
    [string]$Certificat,                           # (facultatif) certificat du serveur PostgreSQL (.crt), au nom de -HotePostes
    [string]$CleCertificat,                        # (facultatif) clé privée de ce certificat (.key)
    [string]$CertificatRacine,                     # (facultatif) certificat de l'autorité qui l'a signé, donné aux postes pour vérifier le serveur
    [switch]$Exemple,                              # données d'exemple : refusé sauf essai sur un seul PC (-HotePostes localhost)
    [switch]$SansPartageReseau                     # essai sur un seul PC : ni partage, ni accès réseau à PostgreSQL
)
$ErrorActionPreference = "Stop"
$kit = $PSScriptRoot
Get-ChildItem $kit -Recurse | Unblock-File
$version = (Get-Content (Join-Path $kit "VERSION.txt")).Trim()

Write-Host "=== Installation du serveur FG Transports $version ===" -ForegroundColor Cyan
if (-not $SansPartageReseau -and (-not $PostesAdministration -or -not $ComptesPublication)) {
    # Décision du 14/12/2026 : le gérant publie les mises à jour depuis son PC.
    Write-Warning "Sans -PostesAdministration (adresse du PC du gérant) et -ComptesPublication (son compte Windows), les mises à jour ne pourront être publiées que depuis le serveur. Relancez le script avec ces deux paramètres pour qu'il puisse les publier depuis son PC."
}
$pgBin = Get-ChildItem "C:\Program Files\PostgreSQL\*\bin\pg_dump.exe" -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
if (-not $pgBin) {
    throw "PostgreSQL n'est pas installé. Installez PostgreSQL 16 (https://www.postgresql.org/download/windows/), puis relancez ce script."
}
$psql = Join-Path $pgBin.DirectoryName "psql.exe"
Write-Host "PostgreSQL trouvé : $($pgBin.DirectoryName)"

# ------------------------------------------------------------------ nom du serveur vu des postes
function Test-Local([string]$h) { return $h -in @("localhost", "127.0.0.1", "::1") }
if (-not $HotePostes) {
    if ($SansPartageReseau) { $HotePostes = "localhost" }
    else {
        Write-Host "Nom du serveur tel que les postes le voient : de préférence le nom COMPLET (par exemple serveur.entreprise.local)," -ForegroundColor Yellow
        Write-Host "ou son adresse fixe sur le réseau. Le nom court ($env:COMPUTERNAME) ne marche souvent pas à travers le VPN." -ForegroundColor Yellow
        $HotePostes = (Read-Host "Nom complet ou adresse du serveur").Trim()
    }
}
if (-not $HotePostes) { throw "Le nom du serveur vu des postes est obligatoire (-HotePostes)." }
if (-not (Test-Local $HotePostes)) {
    $ip = $null
    if (-not [System.Net.IPAddress]::TryParse($HotePostes, [ref]$ip)) {
        $resolu = Resolve-DnsName -Name $HotePostes -ErrorAction SilentlyContinue | Where-Object { $_.IPAddress }
        if (-not $resolu) {
            Write-Warning "« $HotePostes » ne se résout pas depuis ce serveur. Les postes ne pourront pas le joindre sous ce nom."
            Write-Warning "Vérifiez le nom (DNS) avec le prestataire, ou indiquez l'adresse fixe du serveur."
            if ((Read-Host "Continuer quand même avec « $HotePostes » ? (o/n)") -ne "o") { throw "Installation arrêtée : nom du serveur à vérifier." }
        } elseif ($HotePostes -notmatch "\.") {
            Write-Warning "« $HotePostes » est un nom court : il peut ne pas être reconnu depuis l'agence Nord (VPN). Un nom complet est préférable."
        }
    }
    if (-not (Test-Connection -ComputerName $HotePostes -Count 1 -Quiet -ErrorAction SilentlyContinue)) {
        Write-Warning "« $HotePostes » ne répond pas au ping (ce n'est pas forcément grave : le pare-feu peut bloquer le ping)."
    }
} elseif (-not $SansPartageReseau) {
    throw "-HotePostes « $HotePostes » désigne ce serveur lui-même : les postes ne pourraient pas le joindre. Indiquez son nom complet ou son adresse."
}

# ------------------------------------------------------------------ réseaux autorisés (aucune valeur par défaut)
function Test-Cidr([string]$c) {
    if ($c -notmatch '^([0-9a-fA-F:.]+)/(\d{1,3})$') { return $false }
    $ip = $null
    if (-not [System.Net.IPAddress]::TryParse($Matches[1], [ref]$ip)) { return $false }
    $max = if ($ip.AddressFamily -eq [System.Net.Sockets.AddressFamily]::InterNetworkV6) { 128 } else { 32 }
    return [int]$Matches[2] -le $max
}
if (-not $SansPartageReseau) {
    if (-not $ReseauxAutorises) {
        Write-Host "Réseaux des postes autorisés à joindre la base (notation CIDR, séparés par des virgules)," -ForegroundColor Yellow
        Write-Host "par exemple le réseau de Mazères et celui du VPN de l'agence Nord. Demandez-les au prestataire informatique." -ForegroundColor Yellow
        $ReseauxAutorises = (Read-Host "Réseaux autorisés").Split(",") | ForEach-Object { $_.Trim() } | Where-Object { $_ }
    }
    if (-not $ReseauxAutorises) { throw "Au moins un réseau autorisé est obligatoire (-ReseauxAutorises)." }
    foreach ($r in @($ReseauxAutorises) + @($PostesAdministration | Where-Object { $_ })) {
        if (-not (Test-Cidr $r)) { throw "« $r » n'est pas un réseau en notation CIDR (adresse/longueur, par exemple a.b.c.0/24)." }
        if ($r -match '/0$') { throw "« $r » ouvrirait la base à toutes les adresses : refusé." }
    }
}
if ($Exemple -and -not (Test-Local $HotePostes)) {
    throw "-Exemple est refusé sur un serveur joignable par les postes : les comptes d'exemple ont un mot de passe connu de tous."
}
$avecSsl = [bool]$Certificat
if ($avecSsl -and -not ($CleCertificat -and (Test-Path $Certificat) -and (Test-Path $CleCertificat))) {
    throw "-Certificat et -CleCertificat doivent désigner deux fichiers existants."
}
if ($CertificatRacine -and -not (Test-Path $CertificatRacine)) { throw "Certificat racine introuvable : $CertificatRacine" }
if ($CertificatRacine -and -not $avecSsl) { throw "-CertificatRacine demande aussi -Certificat et -CleCertificat (le serveur doit présenter son certificat)." }

if (-not $env:FG_PG_ADMIN_MDP) {
    $mdp = Read-Host "Mot de passe du compte « postgres » choisi à l'installation de PostgreSQL" -AsSecureString
    $env:FG_PG_ADMIN_MDP = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($mdp))
}
$env:PGPASSWORD = $env:FG_PG_ADMIN_MDP
function Sql([string]$requete) {
    $r = & $psql -h localhost -p $Port -U postgres -d postgres -tAc $requete
    if ($LASTEXITCODE -ne 0) { throw "Commande PostgreSQL refusée : $requete" }
    return ($r | Out-String).Trim()
}

New-Item -ItemType Directory -Force -Path $Partage, (Join-Path $Partage "Documents"), (Join-Path $Partage "Sauvegardes"), (Join-Path $Partage "versions") | Out-Null
$outils = Join-Path $kit "Serveur\FgOutils\FgOutils.exe"
$dossierService = "C:\Program Files\FgTransports\Sauvegarde"
New-Item -ItemType Directory -Force -Path $dossierService | Out-Null

$arguments = @("installer", "--hote", "localhost", "--hote-postes", $HotePostes, "--port", "$Port", "--partage", $Partage, "--dossier-service", $dossierService)
if (-not $SansPartageReseau) { $arguments += @("--nom-partage", $NomPartage) }
if ($CertificatRacine) { $arguments += @("--certificat-racine", $CertificatRacine) }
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
$service = Get-Service FgTransportsSauvegarde -ErrorAction SilentlyContinue
if ($service) { Stop-Service FgTransportsSauvegarde; sc.exe delete FgTransportsSauvegarde | Out-Null; Start-Sleep 2 }
Copy-Item (Join-Path $kit "Serveur\FgSauvegarde\*") $dossierService -Recurse -Force
New-Service -Name FgTransportsSauvegarde -DisplayName "FG Transports - Sauvegarde" `
    -BinaryPathName "`"$dossierService\FgSauvegarde.exe`"" -StartupType Automatic `
    -Description "Sauvegardes à chaud de la base FG Transports, aux horaires réglés dans le logiciel." | Out-Null
sc.exe failure FgTransportsSauvegarde reset= 86400 actions= restart/60000/restart/60000/restart/60000 | Out-Null
# Le service ne tourne plus avec le compte Système : il a son propre compte, qui n'écrit que dans les dossiers
# qu'on lui ouvre ici (SEC-021). Un autre dossier de sauvegarde réglé dans le logiciel (disque externe, NAS) doit lui
# être ouvert à la main : voir Documentation\exploitation.md.
$compteService = "NT SERVICE\FgTransportsSauvegarde"
sc.exe config FgTransportsSauvegarde obj= "$compteService" | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Impossible de régler le compte du service de sauvegarde." }
icacls $dossierService /grant "$($compteService):(OI)(CI)RX" | Out-Null
icacls (Join-Path $Partage "Sauvegardes") /grant "$($compteService):(OI)(CI)M" | Out-Null
icacls (Join-Path $Partage "Documents") /grant "$($compteService):(OI)(CI)RX" | Out-Null
# Son fichier de réglages (mot de passe du rôle de sauvegarde) : lisible par lui et les administrateurs seulement (SEC-031).
icacls (Join-Path $dossierService "fgsauvegarde.json") /inheritance:r /grant:r "*S-1-5-32-544:F" "*S-1-5-18:F" "$($compteService):R" | Out-Null
Start-Service FgTransportsSauvegarde

# ------------------------------------------------------------------ PostgreSQL : chiffrement, écoute réseau, accès autorisés
$redemarrer = $false
if ($avecSsl) {
    Write-Host "Chiffrement de PostgreSQL (certificat fourni)…"
    $donnees = Sql "show data_directory"
    Copy-Item $Certificat (Join-Path $donnees "fg-serveur.crt") -Force
    Copy-Item $CleCertificat (Join-Path $donnees "fg-serveur.key") -Force
    # Clé privée lisible seulement par les administrateurs, SYSTEM et le compte du service PostgreSQL.
    $cle = Join-Path $donnees "fg-serveur.key"
    $comptePg = (Get-CimInstance Win32_Service | Where-Object { $_.Name -like "postgresql*" } | Select-Object -First 1).StartName
    icacls $cle /inheritance:r /grant:r "*S-1-5-32-544:F" "*S-1-5-18:F" | Out-Null
    if ($comptePg) { icacls $cle /grant "$($comptePg):R" | Out-Null }
    Sql "alter system set ssl_cert_file = 'fg-serveur.crt'" | Out-Null
    Sql "alter system set ssl_key_file = 'fg-serveur.key'" | Out-Null
    Sql "alter system set ssl = on" | Out-Null
}
if (-not $SansPartageReseau) {
    if ((Sql "show listen_addresses") -notin @("*", "0.0.0.0")) {
        Sql "alter system set listen_addresses = '*'" | Out-Null
        $redemarrer = $true
    }
    Write-Host "Accès à la base réservé aux réseaux autorisés (pg_hba.conf)…"
    $hba = Sql "show hba_file"
    $type = if ($avecSsl) { "hostssl" } else { "host" }
    if (-not $avecSsl) {
        Write-Warning "Aucun certificat fourni : la liaison avec les postes n'est pas chiffrée de façon vérifiée. Voir Documentation\exploitation.md (chiffrement)."
    }
    $debut = "# --- FG Transports : début (bloc géré par Installer-Serveur.ps1, ne pas modifier à la main) ---"
    $fin = "# --- FG Transports : fin ---"
    $bloc = @($debut)
    foreach ($r in $ReseauxAutorises) { $bloc += "$type  fgtransports  fg_app  $r  scram-sha-256" }
    foreach ($r in ($PostesAdministration | Where-Object { $_ })) { $bloc += "$type  fgtransports,postgres  postgres  $r  scram-sha-256" }
    $bloc += $fin
    Copy-Item $hba "$hba.avant-fg" -Force
    $lignes = Get-Content $hba
    $garde = @(); $dedans = $false
    foreach ($l in $lignes) {
        if ($l -eq $debut) { $dedans = $true; continue }
        if ($l -eq $fin) { $dedans = $false; continue }
        if (-not $dedans) { $garde += $l }
    }
    # Sans marque d'octets en tête (PostgreSQL ne la comprend pas).
    [System.IO.File]::WriteAllLines($hba, [string[]]($garde + $bloc), (New-Object System.Text.UTF8Encoding($false)))

    Write-Host "Pare-feu : port $Port ouvert seulement pour les réseaux autorisés…"
    $nomRegle = "FG Transports - PostgreSQL"
    Get-NetFirewallRule -DisplayName $nomRegle -ErrorAction SilentlyContinue | Remove-NetFirewallRule
    $adresses = @($ReseauxAutorises) + @($PostesAdministration | Where-Object { $_ })
    New-NetFirewallRule -DisplayName $nomRegle -Direction Inbound -Protocol TCP -LocalPort $Port `
        -RemoteAddress $adresses -Action Allow -Profile Any | Out-Null
}
$servicePg = Get-Service "postgresql*" -ErrorAction SilentlyContinue | Select-Object -First 1
if ($redemarrer -and $servicePg) {
    Write-Host "Redémarrage de PostgreSQL (écoute réseau)…"
    Restart-Service $servicePg.Name -Force
    Start-Sleep 3
} else {
    Sql "select pg_reload_conf()" | Out-Null
}

# ------------------------------------------------------------------ partage et droits
if (-not $SansPartageReseau) {
    Write-Host "Droits du dossier partagé…"
    # Noms des groupes tirés de leur identifiant : identiques quelle que soit la langue de Windows.
    function Nom([string]$sid) { (New-Object System.Security.Principal.SecurityIdentifier($sid)).Translate([System.Security.Principal.NTAccount]).Value }
    $admins = "*S-1-5-32-544"; $systeme = "*S-1-5-18"; $utilisateurs = "*S-1-5-11"   # Administrateurs, SYSTEM, Utilisateurs authentifiés
    # Racine (connexion.json, versions\) : lecture pour tous, écriture pour les administrateurs seulement.
    icacls $Partage /inheritance:r /grant:r "$($admins):(OI)(CI)F" "$($systeme):(OI)(CI)F" "$($utilisateurs):(OI)(CI)RX" | Out-Null
    # Documents : les postes y déposent les pièces jointes.
    icacls (Join-Path $Partage "Documents") /grant:r "$($utilisateurs):(OI)(CI)M" | Out-Null
    # Sauvegardes : réservées aux administrateurs et au service (elles contiennent toute la base).
    icacls (Join-Path $Partage "Sauvegardes") /inheritance:r /grant:r "$($admins):(OI)(CI)F" "$($systeme):(OI)(CI)F" "$($compteService):(OI)(CI)M" | Out-Null
    # versions\ : écriture pour les comptes qui publient les mises à jour (en plus des administrateurs).
    foreach ($c in ($ComptesPublication | Where-Object { $_ })) {
        icacls (Join-Path $Partage "versions") /grant "$($c):(OI)(CI)M" | Out-Null
    }
    # Partage : l'accès réel est réglé par les droits ci-dessus ; plus de « Tout le monde » en modification.
    $existant = Get-SmbShare -Name $NomPartage -ErrorAction SilentlyContinue
    if ($existant) { Remove-SmbShare -Name $NomPartage -Force }
    New-SmbShare -Name $NomPartage -Path $Partage -FullAccess (Nom "S-1-5-32-544") -ChangeAccess (Nom "S-1-5-11") | Out-Null
    Write-Host "Dossier partagé : \\$HotePostes\$NomPartage"
}

Remove-Item Env:\FG_PG_ADMIN_MDP
Remove-Item Env:\PGPASSWORD
Write-Host ""
Write-Host "Serveur prêt." -ForegroundColor Green
if ($SansPartageReseau) { Write-Host "Dossier du logiciel : $Partage" }
else {
    Write-Host "Sur chaque poste : lancez Installer-Poste.cmd et indiquez \\$HotePostes\$NomPartage"
    Write-Host "Sur le PC du gérant (installation de test) : double-clic sur « Passer au serveur », avec ce même dossier."
}
Write-Host "Voir Documentation\exploitation.md (VPN de l'agence Nord, nombre de connexions, documents à recopier)."
