-- Évolution « vitesse et sécurité » (audit du 16-17/12/2026, question 2, validée par Ludovic le 18/12/2026).
-- Rien ne change à l'écran, sauf la vitesse. Aucune donnée n'est modifiée ni effacée.

-- 1. Vitesse — factures fournisseurs : le montant attendu d'une facture se calculait en parcourant toutes les lignes
--    d'achat de tous les dossiers (vue fg.v_achats_attendus), une fois par facture affichée. Il se calcule maintenant
--    seulement sur les dossiers de la facture. Même règle qu'avant (sous-traitant de la ligne, sinon « Livraison par »,
--    sinon « Enlèvement par », s'il est sous-traitant et ni chauffeur ni agence ; dossiers archivés exclus).
create or replace function fg.attendu_facture_fournisseur(p_facture bigint) returns numeric
language sql stable security definer set search_path = fg, pg_temp as $$
select coalesce(sum(round(p.quantite * p.prix_achat, 2)), 0)
  from fg.factures_fournisseurs_dossiers l
  join fg.dossiers d on d.id = l.dossier_id
  join fg.dossiers_prefacturation p on p.dossier_id = l.dossier_id
  left join fg.tiers lp on lp.id = d.livraison_par_id
  left join fg.tiers ep on ep.id = d.enlevement_par_id
 where l.facture_fournisseur_id = p_facture
   and (session_user <> 'fg_app' or fg.session_valide())
   and coalesce(p.prix_achat, 0) <> 0
   and not exists (select 1 from fg.dossiers_archives a where a.dossier_id = d.id)
   and coalesce(p.sous_traitant_id,
         case when lp.est_sous_traitant and not lp.est_chauffeur and not coalesce(lp.est_agence, false) then d.livraison_par_id end,
         case when ep.est_sous_traitant and not ep.est_chauffeur and not coalesce(ep.est_agence, false) then d.enlevement_par_id end)
       = l.tiers_id
$$;

-- 2. Vitesse — suivi des factures (avoirs rattachés à une facture) et règlements (affectations d'un règlement).
create index if not exists factures_facture_origine_id_idx on fg.factures (facture_origine_id) where facture_origine_id is not null;
create index if not exists reglements_affectations_reglement_id_idx on fg.reglements_affectations (reglement_id);
-- Lignes d'achat d'un sous-traitant (factures fournisseurs attendues, confirmations d'affrètement).
create index if not exists dossiers_prefacturation_sous_traitant_id_idx on fg.dossiers_prefacturation (sous_traitant_id)
  where sous_traitant_id is not null;

-- 3. Vitesse — recherche (Ctrl+K) et liste des dossiers : « numéro qui commence par » et « ville qui commence par »
--    utilisent un index quel que soit le réglage de langue de la base.
create index if not exists dossiers_numero_prefixe_idx on fg.dossiers (numero text_pattern_ops);
create index if not exists tiers_ville_norm_prefixe_idx on fg.tiers (ville_norm text_pattern_ops);

-- 4. Sécurité — ces fonctions répondaient sans connexion : quelqu'un qui connaît le mot de passe technique d'un poste
--    pouvait lire la TVA d'une facture, le motif de blocage d'un tiers, un montant de vente ou le nom de la personne
--    qui a une fiche ouverte. Elles ne répondent plus qu'à une session ouverte (le service de sauvegarde et les
--    migrations, qui ne passent pas par fg_app, ne sont pas concernés).
create or replace function fg.tva_facture(p_facture bigint) returns table (taux numeric, base numeric, montant numeric)
language sql stable security definer set search_path = fg, pg_temp as $$
  select l.taux_tva, sum(l.montant_ht),
         case when max(v.base) = sum(l.montant_ht) then max(v.montant) else round(sum(l.montant_ht) * l.taux_tva / 100, 2) end
    from fg.factures_lignes l
    left join fg.factures_tva v on v.facture_id = p_facture and v.taux = l.taux_tva
   where l.facture_id = p_facture
     and (session_user <> 'fg_app' or fg.session_valide())
   group by l.taux_tva
$$;

create or replace function fg.tiers_bloque_message(p_tiers bigint) returns text
language sql stable security definer set search_path = fg, pg_temp as $$
  select format('Le tiers %s (%s) est bloqué%s : il ne peut pas être pris dans un dossier. Voyez avec la Compta ou le Secrétariat.',
                t.code, t.raison_sociale, coalesce(' (' || nullif(btrim(t.motif_blocage), '') || ')', ''))
  from fg.tiers t where t.id = p_tiers and t.bloque
    and (session_user <> 'fg_app' or fg.session_valide())
$$;

create or replace function fg.gasoil_base(p_dossier bigint, p_article bigint) returns numeric
language sql stable security definer set search_path = fg, pg_temp as $$
  select coalesce(sum(round(quantite * coalesce(prix_vente, 0), 2)), 0)
  from fg.dossiers_prefacturation where dossier_id = p_dossier and article_id = p_article and hausse_gasoil_id is null
    and (session_user <> 'fg_app' or fg.session_valide())
$$;

create or replace function fg.verrou_detenteur(p_objet_type text, p_objet_id bigint) returns text
language sql stable security definer set search_path = fg, pg_temp as $$
  select btrim(coalesce(u.prenom, '') || ' ' || u.nom) || coalesce(' (' || nullif(s.machine, '') || ')', '')
    from fg.verrous v join fg.sessions s on s.id = v.session_id join fg.utilisateurs u on u.id = s.utilisateur_id
   where v.objet_type = p_objet_type and v.objet_id = p_objet_id
     and v.session_id is distinct from fg.session_courante()
     and s.fermee_le is null and s.derniere_activite > now() - interval '3 minutes'
     and (session_user <> 'fg_app' or fg.session_valide())
   order by v.pris_le limit 1
$$;

create or replace function fg.ligne_facture_creditee(p_ligne bigint) returns boolean
language sql stable security definer set search_path = fg, pg_temp as $$
  select (session_user <> 'fg_app' or fg.session_valide()) and exists (
    select 1 from fg.factures_lignes l
      join fg.factures a on a.facture_origine_id = l.facture_id and a.nature = 'AVOIR'
      join fg.factures_lignes x on x.facture_id = a.id
     where l.id = p_ligne
       and (x.ligne_origine_id = l.id
            or (x.ligne_origine_id is null and x.dossier_id is not distinct from l.dossier_id)))
$$;
