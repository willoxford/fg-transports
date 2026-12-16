using Dapper;
using Npgsql;

namespace FgTransports.Donnees.Installation;

/// <summary>
/// Données d'exemple pour les essais : utilisateurs, tiers, véhicules. Les noms d'entreprises sont inventés.
/// À ne jamais charger dans la base de production.
/// </summary>
public static class DonneesExemple
{
    public const string MotDePasse = "essai2026";

    public static async Task ChargerAsync(string chaineAdmin)
    {
        foreach (var (login, nom, prenom, type, agence) in new[]
                 {
                     ("LUDOVIC", "Gagnerot", "Ludovic", "Administrateur", "SUD"),
                     ("COLINE", "Compta", "Coline", "Compta", "SUD"),
                     ("FREDDY", "Secrétariat", "Freddy", "Secrétariat", "SUD"),
                     ("JORDAN", "Exploitation", "Jordan", "Exploitation", "SUD"),
                     ("FLORIAN", "Exploitation", "Florian", "Exploitation", "NORD"),
                 })
        {
            await using var c = new NpgsqlConnection(chaineAdmin);
            if (await c.ExecuteScalarAsync<int>("select count(*) from fg.utilisateurs where login = @login", new { login }) > 0) continue;
            await Migrateur.CreerUtilisateurAsync(chaineAdmin, login, nom, prenom, type, MotDePasse, false, agence);
        }

        await using var cnx = new NpgsqlConnection(chaineAdmin);
        await cnx.OpenAsync();
        await using var tx = await cnx.BeginTransactionAsync();
        await cnx.ExecuteAsync("set local role fg_proprietaire", transaction: tx);

        const string insertTiers = """
            insert into fg.tiers (code, raison_sociale, adresse1, code_postal, ville, pays_code, telephone, email, email_facturation,
                                  siren, tva_intra, est_donneur_ordre, est_sous_traitant, est_chauffeur, horaires, contact,
                                  info_infobulle, ref_facture_obligatoire, ref_facture_libelle, hayon_defaut, palettes_europe_defaut,
                                  compte_auxiliaire_client)
            values (@Code, @Nom, @Adr, @Cp, @Ville, @Pays, @Tel, @Mail, @MailFact, @Siren, @Tva, @Do, @St, @Ch, @Horaires, @Contact,
                    @Info, @RefOblig, @RefLib, @Hayon, @Europe, @Aux)
            on conflict (code) do nothing
            """;
        var tiers = new List<object>
        {
            // Donneurs d'ordre (commissionnaires, inventés)
            T("ATLAN33MER", "ATLANTIQUE FRET SERVICES", "12 avenue de l'Argonne", "33700", "Mérignac", tel: "05 56 00 11 22", mail: "exploitation@atlantique-fret.example", siren: "732829320", tva: "FR44732829320", info: "Solde palettes au 30/11 : +12", refOblig: true, refLib: "N° de commande client", aux: "411ATLAN", europe: true),
            T("GIROF33BRU", "GIRONDE FRET LOGISTIQUE", "ZA du Courneau", "33520", "Bruges", tel: "05 56 11 22 33", mail: "transport@girondefret.example", aux: "411GIROF"),
            T("NORDE59LES", "NORD EXPRESS COMMISSION", "15 rue de la Haute Borne", "59810", "Lesquin", tel: "03 20 00 11 22", mail: "affretement@nordexpress.example", aux: "411NORDE", hayon: true),
            T("FLAND59ROU", "FLANDRES TRANSIT", "8 boulevard Industriel", "59100", "Roubaix", tel: "03 20 22 33 44", aux: "411FLAND"),
            T("AQUIT47AGE", "AQUITAINE COMMISSIONNAIRE", "Rue du Port", "47000", "Agen", tel: "05 53 00 11 22", aux: "411AQUIT"),
            T("LANDE40MON", "LANDES TRANSPORT ORGANISATION", "Zone Industrielle", "40000", "Mont-de-Marsan", aux: "411LANDE"),
            T("BELGI70MON", "BELGIUM FORWARDING SPRL", "Rue de la Gare 4", "7000", "Mons", pays: "BE", tva: "BE0123456749", aux: "411BELGI"),
            T("PICAR80AMI", "PICARDIE LOGISTIQUE", "Rue Dejean", "80000", "Amiens", aux: "411PICAR"),
            T("BEADE47COL", "BEADE TRANSPORT", "Lieu-dit Péchabout", "47450", "Colayrac-Saint-Cirq", tel: "05 53 44 55 66", aux: "411BEADE"),
            // Doublon volontaire pour essayer l'alerte et la fusion
            T("BEADE47COL1", "TRANSPORTS BEADE", "Lieu dit Pechabout", "47450", "Colayrac-Saint-Cirq"),
            // Sous-traitants
            T("ROUTE24PER", "ROUTES DU PÉRIGORD", "ZA Boulazac", "24750", "Boulazac", tel: "05 53 66 77 88", donneur: false, st: true),
            T("ARTOI62ARR", "ARTOIS TRACTION", "Rue des Rosati", "62000", "Arras", donneur: false, st: true),
            T("CENTR45SAR", "CENTRE ROUTE SERVICES", "Avenue d'Orléans", "45770", "Saran", donneur: false, st: true),
            // Chauffeurs (codes à la manière de Winfret)
            T("CHRIS33CAZ", "CHRISTOPHE (chauffeur)", null, "33210", "Mazères", donneur: false, ch: true, tel: "06 00 00 00 01"),
            T("DAVID33LAN", "DAVID (chauffeur)", null, "33210", "Langon", donneur: false, ch: true, tel: "06 00 00 00 02"),
            T("EDDYL59LES", "EDDY L. (chauffeur)", null, "59810", "Lesquin", donneur: false, ch: true, tel: "06 00 00 00 03"),
            T("JEANP59FRE", "JEAN-PIERRE (chauffeur)", null, "59273", "Fretin", donneur: false, ch: true, tel: "06 00 00 00 04"),
            // Expéditeurs / destinataires habituels
            T("CDISC33CES", "CENTRE DISTRIBUTION CESTAS", "Parc d'activités", "33610", "Cestas", donneur: false, horaires: "7h-12h / 13h30-16h", contact: "Quai : 05 56 00 99 88"),
            T("PLATE59SEC", "PLATEFORME SECLIN", "Rue de Lorival", "59113", "Seclin", donneur: false, horaires: "6h-14h"),
            T("VINSB33PAU", "VINS DE BORDEAUX ÉCHANTILLON", "Route des Châteaux", "33250", "Pauillac", donneur: false, contact: "M. Dubois 06 11 22 33 44"),
        };
        foreach (var t in tiers) await cnx.ExecuteAsync(insertTiers, t, tx);

        await cnx.ExecuteAsync("""
            insert into fg.tiers_prefacturation_defaut (tiers_id, article_id, ordre, prix_vente)
            select t.id, a.id, a.ordre, null from fg.tiers t cross join fg.articles a
             where t.code = 'ATLAN33MER' and a.code in ('301', '319')
               and not exists (select 1 from fg.tiers_prefacturation_defaut x where x.tiers_id = t.id)
            """, transaction: tx);
        await cnx.ExecuteAsync("""
            insert into fg.vehicules (immatriculation, type_vehicule_id, libelle, agence_id, profil_co2_id)
            select v.immat, (select id from fg.types_vehicule where code = v.type), v.libelle, (select id from fg.agences where code = v.agence),
                   case when v.type = 'TRACTEUR' then (select id from fg.profils_co2 where par_defaut) end
              from (values ('AA-123-AA', 'TRACTEUR', 'Tracteur 1', 'SUD'), ('AB-234-BC', 'TRACTEUR', 'Tracteur 2', 'SUD'),
                           ('AC-345-CD', 'TRACTEUR', 'Tracteur 3', 'NORD'), ('SR-001-AA', 'SEMI', 'Semi bâchée 1', 'SUD'),
                           ('SR-002-AA', 'SEMI', 'Semi bâchée 2', 'SUD'), ('SR-003-BB', 'SEMI', 'Semi hayon', 'NORD')) v(immat, type, libelle, agence)
            on conflict (immatriculation) do nothing
            """, transaction: tx);
        await ChargerGrillesAsync(cnx, tx);
        await ChargerDossiersAsync(cnx, tx);
        await tx.CommitAsync();
    }

    /// <summary>Une vingtaine de dossiers réalistes, sur aujourd'hui, demain et les jours passés, dans différents statuts.</summary>
    /// <summary>
    /// Grilles tarifaires d'exemple (lot 10) : une grille générale (Sud-Ouest, Nord, Île-de-France) et une grille
    /// propre à ATLANTIQUE FRET SERVICES, moins chère vers le Nord. Tranches : 1, 2, 3-4, 5-6, 7-8 palettes.
    /// </summary>
    private static async Task ChargerGrillesAsync(NpgsqlConnection cnx, NpgsqlTransaction tx)
    {
        if (await cnx.ExecuteScalarAsync<long>("select count(*) from fg.grilles_tarifaires", transaction: tx) > 0) return;
        await cnx.ExecuteAsync("""
            with g as (
              insert into fg.grilles_tarifaires (nom, client_id, valable_du, commentaire)
              values ('Tarif général ' || extract(year from current_date), null, make_date(extract(year from current_date)::int, 1, 1),
                      'Exemple : à remplacer par vos vrais prix'),
                     ('Contrat ATLANTIQUE FRET', (select id from fg.tiers where code = 'ATLAN33MER'), make_date(extract(year from current_date)::int, 1, 1),
                      'Exemple : prix négociés vers le Nord')
              returning id, client_id
            ), t as (
              insert into fg.grilles_tarifaires_tranches (grille_id, palettes_min, palettes_max, ordre)
              select g.id, x.mn, x.mx, x.o from g cross join (values (1, 1, 0), (2, 2, 1), (3, 4, 2), (5, 6, 3), (7, 8, 4)) x(mn, mx, o)
              returning id, grille_id, ordre
            )
            insert into fg.grilles_tarifaires_prix (grille_id, tranche_id, departement, prix)
            select t.grille_id, t.id, d.dep,
                   round((d.base * (array[1.0, 1.7, 2.6, 3.6, 4.5])[t.ordre + 1]) * case when g.client_id is null then 1 else 0.9 end, 0)
            from t join g on g.id = t.grille_id
            cross join (values ('33', 55), ('24', 65), ('40', 65), ('47', 60), ('64', 75), ('17', 75), ('16', 75),
                               ('59', 150), ('62', 155), ('80', 145), ('02', 150), ('60', 140), ('75', 135), ('77', 135), ('91', 135), ('92', 135),
                               ('93', 135), ('94', 135), ('95', 135), ('78', 135)) d(dep, base)
            where g.client_id is null or d.dep in ('59', '62', '80', '02', '60')
            """, transaction: tx);
    }

    private static async Task ChargerDossiersAsync(NpgsqlConnection cnx, NpgsqlTransaction tx)
    {
        if (await cnx.ExecuteScalarAsync<long>("select count(*) from fg.dossiers", transaction: tx) > 0) return;
        await cnx.ExecuteAsync("update fg.tiers set service_defaut_id = (select id from fg.services where code = 'STANDARD') where est_donneur_ordre", transaction: tx);
        var r = new Random(2026);
        string[] donneurs = ["ATLAN33MER", "GIROF33BRU", "NORDE59LES", "FLAND59ROU", "AQUIT47AGE", "LANDE40MON", "PICAR80AMI"];
        string[] sud = ["CDISC33CES", "VINSB33PAU", "BEADE47COL", "GIROF33BRU", "AQUIT47AGE"];
        string[] nord = ["PLATE59SEC", "NORDE59LES", "FLAND59ROU", "PICAR80AMI"];
        string[] statuts = ["OTCLIENT", "OTCLIENT", "A_CHARGER", "LIVRE", ""];
        string[] instructions = ["HAYON", "PRENDRE RDV 24H AVANT", "7H30-12H - 06 19 94 02 65", "", "", "TRANSPALETTE"];
        for (var i = 0; i < 22; i++)
        {
            var versLille = i % 3 != 2;
            var exp = versLille ? sud[r.Next(sud.Length)] : nord[r.Next(nord.Length)];
            var des = versLille ? nord[r.Next(nord.Length)] : sud[r.Next(sud.Length)];
            var regional = i % 7 == 6;
            if (regional) des = versLille ? sud[(Array.IndexOf(sud, exp) + 1) % sud.Length] : nord[(Array.IndexOf(nord, exp) + 1) % nord.Length];
            var jour = DateTime.Today.AddDays(r.Next(-6, 3));
            var palettes = r.Next(1, 9);
            var prix = Math.Round(80m + palettes * 45m + r.Next(0, 60), 0);
            var statut = statuts[r.Next(statuts.Length)];
            if (jour > DateTime.Today && statut == "LIVRE") statut = "OTCLIENT";
            var id = await cnx.ExecuteScalarAsync<long>("""
                insert into fg.dossiers (numero, agence_id, sens_id, service_id, facturable, donneur_ordre_id, expediteur_id, destinataire_id,
                    quantite, poids_kg, ml, poids_taxable_kg, date_enlevement, date_livraison, ref_enlevement, commentaires, statut_id, livre_le,
                    km, profil_co2_id, palettes_consignees, palettes_nombre, hayon)
                values (@numero,
                    (select id from fg.agences where code = @agence), (select id from fg.sens where code = @sens),
                    (select id from fg.services where code = @service), true,
                    (select id from fg.tiers where code = @do), (select id from fg.tiers where code = @exp), (select id from fg.tiers where code = @des),
                    @palettes, @poids, @ml, greatest(@poids, @ml * 1000), @jour, @livraison, @ref, @instr,
                    (select id from fg.statuts where code = @statut), case when @statut = 'LIVRE' then now() end,
                    @km, (select id from fg.profils_co2 where par_defaut), @europe, case when @europe then @palettes end, @hayon)
                returning id
                """, new
            {
                // Numéros à part (90000001…) : jamais utilisés par Winfret, pour que la reprise de l'historique ne les croise pas.
                numero = $"9{i + 1:D7}",
                agence = versLille ? "SUD" : "NORD",
                sens = versLille ? (regional ? "BORD_LIV" : "LILLE_LIV") : (regional ? "LILLE_LIV" : "BORD_LIV"),
                service = regional ? "REGIONAL" : "STANDARD",
                @do = donneurs[r.Next(donneurs.Length)],
                exp,
                des,
                palettes,
                poids = (decimal)(palettes * r.Next(250, 700)),
                ml = palettes * 0.40m,
                jour,
                livraison = jour.AddDays(regional ? 0 : 1),
                @ref = $"CMD{r.Next(100000, 999999)}",
                instr = instructions[r.Next(instructions.Length)],
                statut,
                km = regional ? (decimal?)r.Next(40, 160) : 870m,
                europe = i % 5 == 0,
                hayon = i % 6 == 0,
            }, tx);
            var poids = await cnx.ExecuteScalarAsync<decimal>("select poids_kg from fg.dossiers where id = @id", new { id }, tx);
            await cnx.ExecuteAsync("update fg.dossiers set co2_kg = round(km * 86 * (poids_kg / 1000) / 1000, 4) where id = @id", new { id }, tx);
            await cnx.ExecuteAsync("""
                insert into fg.dossiers_marchandises (dossier_id, ordre, quantite, emballage_id)
                values (@id, 1, @q, (select id from fg.emballages where code = 'PAL80120'))
                """, new { id, q = palettes }, tx);
            await cnx.ExecuteAsync("""
                insert into fg.dossiers_prefacturation (dossier_id, ordre, article_id, quantite, prix_vente, taux_tva_id, prix_achat, sous_traitant_id)
                select @id, 1, a.id, 1, @prix, a.taux_tva_id, @achat, (select id from fg.tiers where code = @st) from fg.articles a where a.code = '301'
                """, new
            {
                id,
                prix,
                achat = i % 4 == 3 || i % 5 == 1 ? Math.Round(prix * 0.8m, 0) : (decimal?)null,
                st = i % 4 == 3 ? "ARTOI62ARR" : i % 5 == 1 ? "ROUTE24PER" : null
            }, tx);
            if (statut.Length > 0)
                await cnx.ExecuteAsync("insert into fg.dossiers_statuts (dossier_id, statut_id, origine) select @id, id, 'IMPORT' from fg.statuts where code = @statut",
                    new { id, statut }, tx);
            _ = poids;
        }

        // Palettes Europe : grilles remplies pour les dossiers consignés déjà livrés (un sur deux avec une palette non rendue),
        // un solde repris de Winfret, et les clients soumis à la hausse gasoil.
        await cnx.ExecuteAsync("""
            insert into fg.palettes_mouvements (tiers_id, dossier_id, date_mouvement, chargees, rendues, livrees, recues)
            select d.donneur_ordre_id, d.id, coalesce(d.date_livraison, d.date_enlevement, current_date), d.palettes_nombre,
                   case when row_number() over (order by d.numero) % 2 = 0 then d.palettes_nombre else greatest(d.palettes_nombre - 1, 0) end,
                   d.palettes_nombre, d.palettes_nombre
              from fg.dossiers d where d.palettes_consignees and d.livre_le is not null and d.donneur_ordre_id is not null
            """, transaction: tx);
        await cnx.ExecuteAsync("""
            insert into fg.palettes_mouvements (tiers_id, date_mouvement, chargees, rendues, commentaire)
            select id, current_date - 40, 12, 0, 'Solde repris de Winfret' from fg.tiers where code = 'ATLAN33MER'
            """, transaction: tx);
        await cnx.ExecuteAsync("update fg.tiers set soumis_hausse_gasoil = true where est_donneur_ordre and code not like 'MAZZA%'", transaction: tx);

        // Facturation : deux factures d'exemple sur des dossiers livrés (une en retard à relancer, une réglée).
        await cnx.ExecuteAsync("savepoint factures_exemple", transaction: tx);
        try
        {
            var aFacturer = (await cnx.QueryAsync<(long Dossier, long Tiers)>(
                "select dossier_id, tiers_id from fg.v_a_facturer where anomalies = '' and tiers_id is not null order by tiers_code, numero",
                transaction: tx)).GroupBy(x => x.Tiers).Take(2).ToList();
            var jours = new[] { 50, 20 };   // 30 jours date de facture : la première est échue depuis 20 jours
            for (var k = 0; k < aFacturer.Count; k++)
            {
                await cnx.ExecuteAsync("update fg.dossiers set date_enlevement = current_date - @j - 2, date_livraison = current_date - @j - 1 where id = @id",
                    new { id = aFacturer[k].First().Dossier, j = jours[k] }, tx);
                var fid = await cnx.ExecuteScalarAsync<long>("select fg.emettre_facture(@t, @d, current_date - @j, true)",
                    new { t = aFacturer[k].Key, d = new[] { aFacturer[k].First().Dossier }, j = jours[k] }, tx);
                await cnx.ExecuteAsync("select fg.noter_suivi_facture(array[@fid], 'ENVOI', now() - make_interval(days => @j))", new { fid, j = jours[k] }, tx);
                if (k == 1)
                    await cnx.ExecuteAsync("""
                        select fg.enregistrer_reglement(f.tiers_id, current_date - 5, (select id from fg.modes_reglement where actif order by ordre limit 1),
                                                        f.total_ttc, 'VIR EXEMPLE', null, jsonb_build_array(jsonb_build_object('facture_id', f.id, 'montant', f.total_ttc)))
                        from fg.factures f where f.id = @fid
                        """, new { fid }, tx);
            }
            await cnx.ExecuteAsync("release savepoint factures_exemple", transaction: tx);
        }
        catch (PostgresException)
        {
            await cnx.ExecuteAsync("rollback to savepoint factures_exemple", transaction: tx); // les données d'exemple restent utilisables sans factures
        }

        // Facturation fournisseur : une facture reçue d'ARTOIS TRACTION pour deux dossiers, avec 15 € d'écart.
        var artois = (await cnx.QueryAsync<(long Dossier, decimal Montant)>(
            "select dossier_id, montant_attendu from fg.v_achats_attendus where tiers_id = (select id from fg.tiers where code = 'ARTOI62ARR') order by dossier_id limit 2",
            transaction: tx)).ToList();
        if (artois.Count > 0)
            await cnx.ExecuteAsync("""
                select fg.enregistrer_facture_fournisseur(null, null, (select id from fg.tiers where code = 'ARTOI62ARR'), 'AT-2026-0412', current_date - 2,
                       current_date + 28, @ht, round(@ht * 0.2, 2), null, @dossiers)
                """, new { ht = artois.Sum(a => a.Montant) + 15m, dossiers = artois.Select(a => a.Dossier).ToArray() }, tx);

        // Quelques groupages : une ramasse à Mazères et une traction arrivée ce matin à Lesquin (pour les arrivages).
        var ramasses = (await cnx.QueryAsync<long>("""
            select e.id from fg.etapes e join fg.dossiers d on d.id = e.dossier_id join fg.sens s on s.id = d.sens_id
             where e.nature = 'RAMASSE' and s.code = 'LILLE_LIV' order by d.numero limit 6
            """, transaction: tx)).ToArray();
        if (ramasses.Length >= 4)
        {
            var g1 = await cnx.ExecuteScalarAsync<long>("""
                insert into fg.groupages (numero, nature, agence_id, sens_id, chauffeur_id, date_depart, destinataire_id)
                values (fg.prochain_numero('GROUPAGE'), 'RAMASSE', (select id from fg.agences where code = 'SUD'), (select id from fg.sens where code = 'LILLE_LIV'),
                        (select id from fg.tiers where code = 'CHRIS33CAZ'), now() - interval '1 day', (select id from fg.tiers where code = 'MAZZA33CAZ'))
                returning id
                """, transaction: tx);
            await cnx.ExecuteAsync("select fg.grouper(@g1, @e)", new { g1, e = ramasses[..4] }, tx);
            var tractions = (await cnx.QueryAsync<long>("select id from fg.etapes where nature = 'TRACTION' and dossier_id in (select dossier_id from fg.etapes where id = any(@e))",
                new { e = ramasses[..4] }, tx)).ToArray();
            var g2 = await cnx.ExecuteScalarAsync<long>("""
                insert into fg.groupages (numero, nature, agence_id, sens_id, chauffeur_id, tracteur_id, remorque_id, date_depart, date_arrivee,
                                          expediteur_id, destinataire_id, correspondant_id)
                values (fg.prochain_numero('GROUPAGE'), 'TRACTION', (select id from fg.agences where code = 'SUD'), (select id from fg.sens where code = 'LILLE_LIV'),
                        (select id from fg.tiers where code = 'DAVID33LAN'), (select id from fg.vehicules where immatriculation = 'AA-123-AA'),
                        (select id from fg.vehicules where immatriculation = 'SR-001-AA'), current_date - interval '4 hours', current_date + interval '5 hours',
                        (select id from fg.tiers where code = 'MAZZA33CAZ'), (select id from fg.tiers where code = 'MAZZA59VIL'), (select id from fg.tiers where code = 'RELAI45ORL'))
                returning id
                """, transaction: tx);
            await cnx.ExecuteAsync("select fg.grouper(@g2, @tractions)", new { g2, tractions }, tx);
        }
    }

    private static object T(string code, string nom, string? adr, string cp, string ville, string pays = "FR", string? tel = null,
        string? mail = null, string? siren = null, string? tva = null, bool donneur = true, bool st = false, bool ch = false,
        string? horaires = null, string? contact = null, string? info = null, bool refOblig = false, string? refLib = null,
        bool hayon = false, bool europe = false, string? aux = null)
        => new
        {
            Code = code,
            Nom = nom,
            Adr = adr,
            Cp = cp,
            Ville = ville,
            Pays = pays,
            Tel = tel,
            Mail = mail,
            MailFact = mail,
            Siren = siren,
            Tva = tva,
            Do = donneur,
            St = st,
            Ch = ch,
            Horaires = horaires,
            Contact = contact,
            Info = info,
            RefOblig = refOblig,
            RefLib = refLib,
            Hayon = hayon,
            Europe = europe,
            Aux = aux,
        };
}
