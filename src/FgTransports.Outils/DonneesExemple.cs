using Dapper;
using FgTransports.Donnees.Installation;
using Npgsql;

namespace FgTransports.Outils;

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
        await tx.CommitAsync();
    }

    private static object T(string code, string nom, string? adr, string cp, string ville, string pays = "FR", string? tel = null,
        string? mail = null, string? siren = null, string? tva = null, bool donneur = true, bool st = false, bool ch = false,
        string? horaires = null, string? contact = null, string? info = null, bool refOblig = false, string? refLib = null,
        bool hayon = false, bool europe = false, string? aux = null)
        => new
        {
            Code = code, Nom = nom, Adr = adr, Cp = cp, Ville = ville, Pays = pays, Tel = tel, Mail = mail, MailFact = mail, Siren = siren,
            Tva = tva, Do = donneur, St = st, Ch = ch, Horaires = horaires, Contact = contact, Info = info, RefOblig = refOblig,
            RefLib = refLib, Hayon = hayon, Europe = europe, Aux = aux,
        };
}
