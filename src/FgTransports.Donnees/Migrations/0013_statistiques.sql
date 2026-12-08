-- =====================================================================================================
-- FG Transports — Lot 9 — Statistiques.
-- Règles (validées par Ludovic) :
--   * le CA est celui de la préfacturation des dossiers (total_vente), facturés ou non ;
--   * il est rattaché à la DATE D'ENLÈVEMENT du dossier (un dossier sans date d'enlèvement n'est pas compté) ;
--   * un dossier non facturable (FOC) compte dans les volumes (lots, colis, poids, ml) mais pas dans le CA,
--     les achats ni la marge ;
--   * les achats et la marge ne sont visibles qu'avec le droit « statistiques.marges »
--     (Administrateur, Compta et Direction au départ) : sans ce droit, la base renvoie ces colonnes vides.
-- =====================================================================================================

insert into fg.droits (code, libelle, ecran, ordre) values
  ('statistiques.consulter', 'Consulter les statistiques (volumes et CA)', 'Statistiques', 800),
  ('statistiques.marges', 'Voir les achats et les marges dans les statistiques', 'Statistiques', 810);

-- Type de compte « Direction » : il voit les statistiques complètes, et consulte dossiers, tiers, plannings et factures.
-- Comme tous les types de compte, ses droits se règlent dans Paramètres > Droits par type de compte.
insert into fg.types_compte (nom, est_admin, ordre)
select 'Direction', false, 5 where not exists (select 1 from fg.types_compte where nom = 'Direction');

insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, d.code from fg.types_compte t
cross join (values ('statistiques.consulter'), ('statistiques.marges'), ('tiers.consulter'), ('dossiers.consulter'),
                   ('plannings.consulter'), ('palettes.consulter'), ('factures.consulter'), ('fournisseurs.consulter'),
                   ('export.excel')) d(code)
where t.nom = 'Direction'
on conflict do nothing;

insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, d.code from fg.types_compte t
cross join (values ('statistiques.consulter'), ('statistiques.marges')) d(code)
where t.nom = 'Compta'
on conflict do nothing;

insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, 'statistiques.consulter' from fg.types_compte t where t.nom in ('Secrétariat', 'Exploitation')
on conflict do nothing;

-- ---------------------------------------------------------------------- outils communs
-- L'utilisateur voit-il les marges ? (Hors logiciel — outils d'installation, tests — : oui.)
create function fg.stats_voit_marges() returns boolean
language sql stable security definer set search_path = fg, pg_temp as $$
  select session_user <> 'fg_app' or fg.a_droit('statistiques.marges')
$$;

-- Dossiers retenus par les statistiques, avec les montants déjà corrigés de la règle FOC.
create function fg.stats_dossiers(p_du date, p_au date, p_agence bigint, p_sens bigint, p_service bigint)
returns table (id bigint, numero text, date_enlevement date, agence_id bigint, sens_id bigint, service_id bigint,
               donneur_ordre_id bigint, facturable boolean, quantite numeric, poids_kg numeric, ml numeric,
               vente numeric, achat numeric)
language plpgsql stable security definer set search_path = fg, pg_temp as $$
begin
  perform fg.exiger('statistiques.consulter', 'Vous n''avez pas le droit de consulter les statistiques.');
  if p_du is null or p_au is null or p_au < p_du then
    raise exception using errcode = 'FG001', message = 'Choisissez une période valide (la date de fin doit suivre la date de début).';
  end if;
  return query
    select d.id, d.numero, d.date_enlevement, d.agence_id, d.sens_id, d.service_id, d.donneur_ordre_id, d.facturable,
           d.quantite, coalesce(d.poids_kg, 0), d.ml,
           case when d.facturable then d.total_vente else 0 end,
           case when d.facturable then d.total_achat else 0 end
    from fg.dossiers d
    where d.date_enlevement between p_du and p_au
      and (p_agence is null or d.agence_id = p_agence)
      and (p_sens is null or d.sens_id = p_sens)
      and (p_service is null or d.service_id = p_service);
end $$;

-- ---------------------------------------------------------------------- CA et marge par client
create function fg.stats_clients(p_du date, p_au date, p_agence bigint)
returns table (tiers_id bigint, code text, raison_sociale text, dossiers int, dossiers_foc int,
               quantite numeric, poids_kg numeric, ml numeric, ca numeric, achats numeric, marge numeric)
language plpgsql stable security definer set search_path = fg, pg_temp as $$
declare voit boolean := fg.stats_voit_marges();
begin
  return query
    select s.donneur_ordre_id, coalesce(t.code, ''), coalesce(t.raison_sociale, '(sans donneur d''ordre)'),
           count(*)::int, (count(*) filter (where not s.facturable))::int,
           sum(s.quantite), sum(s.poids_kg), sum(s.ml), sum(s.vente),
           case when voit then sum(s.achat) end,
           case when voit then sum(s.vente) - sum(s.achat) end
    from fg.stats_dossiers(p_du, p_au, p_agence, null, null) s
    left join fg.tiers t on t.id = s.donneur_ordre_id
    group by s.donneur_ordre_id, t.code, t.raison_sociale
    order by sum(s.vente) desc, coalesce(t.code, '');
end $$;

-- Les dossiers d'un client sur la période (détail d'une ligne de « CA et marge par client »).
create function fg.stats_dossiers_client(p_tiers bigint, p_du date, p_au date, p_agence bigint)
returns table (id bigint, numero text, date_enlevement date, facturable boolean, quantite numeric, poids_kg numeric,
               ml numeric, ca numeric, achats numeric, marge numeric, facture boolean)
language plpgsql stable security definer set search_path = fg, pg_temp as $$
declare voit boolean := fg.stats_voit_marges();
begin
  return query
    select s.id, s.numero, s.date_enlevement, s.facturable, s.quantite, s.poids_kg, s.ml, s.vente,
           case when voit then s.achat end, case when voit then s.vente - s.achat end,
           d.facture_le is not null
    from fg.stats_dossiers(p_du, p_au, p_agence, null, null) s
    join fg.dossiers d on d.id = s.id
    where s.donneur_ordre_id is not distinct from p_tiers
    order by s.date_enlevement, s.numero;
end $$;

-- ---------------------------------------------------------------------- activité par jour
create function fg.stats_jours(p_du date, p_au date, p_agence bigint, p_sens bigint, p_service bigint)
returns table (jour date, dossiers int, dossiers_foc int, quantite numeric, poids_kg numeric, ml numeric,
               ca numeric, achats numeric, marge numeric)
language plpgsql stable security definer set search_path = fg, pg_temp as $$
declare voit boolean := fg.stats_voit_marges();
begin
  return query
    select s.date_enlevement, count(*)::int, (count(*) filter (where not s.facturable))::int,
           sum(s.quantite), sum(s.poids_kg), sum(s.ml), sum(s.vente),
           case when voit then sum(s.achat) end,
           case when voit then sum(s.vente) - sum(s.achat) end
    from fg.stats_dossiers(p_du, p_au, p_agence, p_sens, p_service) s
    group by s.date_enlevement
    order by s.date_enlevement;
end $$;

-- ---------------------------------------------------------------------- comparaison année N / N-1
-- Douze lignes (une par mois), même les mois sans activité.
create function fg.stats_mois(p_annee int, p_agence bigint)
returns table (mois int, dossiers_n int, ca_n numeric, marge_n numeric, dossiers_n1 int, ca_n1 numeric, marge_n1 numeric)
language plpgsql stable security definer set search_path = fg, pg_temp as $$
declare voit boolean := fg.stats_voit_marges();
begin
  if p_annee is null or p_annee < 1900 or p_annee > 2999 then
    raise exception using errcode = 'FG001', message = 'Choisissez une année valide.';
  end if;
  return query
    with s as (
      select extract(year from x.date_enlevement)::int as an, extract(month from x.date_enlevement)::int as m, x.vente, x.achat
      from fg.stats_dossiers(make_date(p_annee - 1, 1, 1), make_date(p_annee, 12, 31), p_agence, null, null) x
    )
    select g.m,
           (count(s.*) filter (where s.an = p_annee))::int,
           coalesce(sum(s.vente) filter (where s.an = p_annee), 0),
           case when voit then coalesce(sum(s.vente - s.achat) filter (where s.an = p_annee), 0) end,
           (count(s.*) filter (where s.an = p_annee - 1))::int,
           coalesce(sum(s.vente) filter (where s.an = p_annee - 1), 0),
           case when voit then coalesce(sum(s.vente - s.achat) filter (where s.an = p_annee - 1), 0) end
    from generate_series(1, 12) g(m)
    left join s on s.m = g.m
    group by g.m
    order by g.m;
end $$;

revoke all on function fg.stats_dossiers(date, date, bigint, bigint, bigint), fg.stats_clients(date, date, bigint),
  fg.stats_dossiers_client(bigint, date, date, bigint), fg.stats_jours(date, date, bigint, bigint, bigint),
  fg.stats_mois(int, bigint), fg.stats_voit_marges() from public;
grant execute on function fg.stats_clients(date, date, bigint), fg.stats_dossiers_client(bigint, date, date, bigint),
  fg.stats_jours(date, date, bigint, bigint, bigint), fg.stats_mois(int, bigint), fg.stats_voit_marges() to fg_app;
