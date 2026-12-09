-- =====================================================================================================
-- 0018 — Corrections de l'audit de sécurité (R1, décembre 2026)
-- =====================================================================================================

-- SEC-001 : les RIB ne sont lisibles, même directement dans la base, qu'avec le droit « tiers.rib ».
drop policy session_valide on fg.tiers_rib;
create policy session_valide on fg.tiers_rib to fg_app
  using ((select fg.session_valide()) and (select fg.a_droit('tiers.rib')))
  with check ((select fg.session_valide()));

-- SEC-002 : le journal ne montre plus l'identifiant de session (c'est le « jeton » de connexion d'un utilisateur).
revoke select on fg.journal from fg_app;
grant select (id, horodatage, utilisateur_id, utilisateur_login, objet_type, objet_id, operation, resume, details)
  on fg.journal to fg_app;

-- SEC-006 : les fonctions de lecture exigent une session ouverte quand elles sont appelées par le logiciel.
create or replace function fg.tarif_proposer(p_donneur bigint, p_departement text, p_palettes int, p_date date)
returns table (prix numeric, grille_id bigint, grille_nom text, grille_client boolean, palettes_min int, palettes_max int)
language sql stable security definer set search_path = fg, pg_temp as $$
  select p.prix, g.id, g.nom, g.client_id is not null, t.palettes_min, t.palettes_max
  from fg.grilles_tarifaires g
  join fg.grilles_tarifaires_tranches t on t.grille_id = g.id
  join fg.grilles_tarifaires_prix p on p.tranche_id = t.id
  where (session_user <> 'fg_app' or (select fg.session_valide()))
    and exists (select 1 from fg.modules m where m.code = 'grilles_tarifaires' and m.actif)
    and g.actif
    and (g.client_id = p_donneur or g.client_id is null)
    and coalesce(p_date, current_date) between coalesce(g.valable_du, '-infinity'::date) and coalesce(g.valable_au, 'infinity'::date)
    and p.departement = upper(trim(p_departement))
    and p_palettes between t.palettes_min and t.palettes_max
  order by (g.client_id is null), g.valable_du desc nulls last
  limit 1
$$;

create or replace function fg.gasoil_dossiers_concernes(p_tiers bigint[], p_debut date, p_fin date, p_pourcentage numeric, p_article_base bigint)
returns table (dossier_id bigint, numero text, date_enlevement date, tiers_id bigint, tiers_code text, tiers_nom text,
               base numeric, montant numeric, deja_soumis boolean)
language sql stable security definer set search_path = fg, pg_temp as $$
  select d.id, d.numero, d.date_enlevement, t.id, t.code, t.raison_sociale,
         fg.gasoil_base(d.id, p_article_base), fg.gasoil_montant(fg.gasoil_base(d.id, p_article_base), p_pourcentage),
         fg.gasoil_hausse_du_dossier(d.id) is not null
  from fg.dossiers d join fg.tiers t on t.id = d.donneur_ordre_id
  where (session_user <> 'fg_app' or (select fg.session_valide()))
    and d.donneur_ordre_id = any(p_tiers) and d.date_enlevement between p_debut and p_fin
    and d.facturable and d.facture_le is null and not d.verrouille
  order by t.code, d.date_enlevement, d.numero
$$;

-- SEC-007 : un document joint est toujours rangé là où le logiciel le range (année/mois/identifiant),
-- jamais ailleurs sur le disque. « not valid » : la règle s'applique aux nouveaux documents et aux modifications.
alter table fg.documents add constraint documents_chemin_range
  check (chemin_relatif ~ '^[0-9]{4}/[0-9]{2}/[0-9a-f]{32}(\.[a-z0-9_-]{1,16})?$') not valid;
