-- =====================================================================================================
-- FG Transports — Reprise de l'historique depuis les exports Excel de Winfret (liste des dossiers)
-- Quand on n'a pas encore de compte en lecture seule sur la base Winfret, on peut reprendre l'historique
-- des transports à partir des fichiers « exporte.xls » de Winfret. Le logiciel lit ces fichiers et range
-- leurs lignes dans les mêmes tables de travail que la reprise directe ; l'intégration des dossiers est
-- celle de la reprise directe. Trois étapes en plus, propres aux exports :
--   * preparer_exports : un dossier de FG Transports qui porte déjà le même numéro (saisi pendant les essais)
--                        n'est jamais écrasé ; « livré » se déduit du statut Winfret (conversions) ;
--   * tiers_partiels   : les exports ne donnent que le nom, le code postal et la ville des tiers. Un tiers qui
--                        existe déjà n'est jamais écrasé : on le relie seulement ;
--   * finir_exports    : l'historique est déjà facturé dans Winfret : il ne doit pas arriver « à facturer ».
-- =====================================================================================================

insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('reprise.exports_jours_factures', '30',
   'Reprise par les exports Winfret : un dossier enlevé depuis plus de N jours est considéré comme déjà facturé dans Winfret', 'Reprise Winfret')
on conflict (cle) do nothing;

-- Conversions de départ propres aux libellés des exports (modifiables dans Paramètres).
insert into fg.reprise_conversions (domaine, valeur_winfret, valeur_fg, service_fg, commentaire)
select x.domaine, x.w, x.f, null, x.c
from (values ('STATUT', 'LIVRE', 'LIVRE', 'Livré'),
             ('STATUT', '06.05 BL EMARGE', 'LIVRE', 'BL émargé : livré'),
             ('STATUT', 'A CHARGER', 'A_CHARGER', 'À charger'),
             ('STATUT', 'OT CLIENT', 'OTCLIENT', 'Commande du client reçue'),
             ('ARTICLE', 'TRANSPORT', '301', 'Prix du transport lu dans les exports Winfret (colonnes CA et Coût)'),
             ('EMBALLAGE', 'PAL 80X120', 'PAL80120', 'Palette 80x120'),
             ('EMBALLAGE', 'PAL CONS 80X120', 'PALEUR', 'Palette consignée (Europe) 80x120'),
             ('EMBALLAGE', 'PAL. 100X120', 'PAL100120', 'Palette 100x120'),
             ('EMBALLAGE', 'PAL 100X120', 'PAL100120', 'Palette 100x120'),
             ('EMBALLAGE', 'BIG BAG', 'BIGBAG', 'Big bag')) x(domaine, w, f, c)
where not exists (select 1 from fg.reprise_conversions r where r.domaine = x.domaine and upper(btrim(r.valeur_winfret)) = upper(x.w));

create function fg.reprise_integrer_exports(p_execution bigint, p_entite text) returns jsonb
language plpgsql security definer set search_path = fg, pg_temp as $$
declare
  r record; j jsonb; existe bigint; v_code text; v_txt text; crees int := 0; maj int := 0; ignores int := 0;
  non_affecte text := fg.parametre('reprise.code_non_affecte', 'NON_AFFECTE');
  jours int := coalesce(fg.reprise_num(fg.parametre('reprise.exports_jours_factures', '30'))::int, 30);
begin
  perform fg.exiger('reprise.executer', 'Seul l''administrateur peut lancer la reprise Winfret.');
  insert into fg.reprise_transactions values (pg_current_xact_id()) on conflict do nothing;
  perform set_config('fg.reprise', 'on', true);

  -- ---------------------------------------------------------------- avant l'intégration des dossiers
  if p_entite = 'preparer_exports' then
    -- Un dossier de FG Transports qui n'a pas été repris (saisi à la main) et qui porte le même numéro : on n'y touche pas.
    for r in select distinct l.cle, coalesce(fg.reprise_texte(l.donnees, 'numero'), l.cle) as numero
               from fg.reprise_lignes l
              where l.execution_id = p_execution and l.entite = 'dossiers'
                and fg.reprise_cible('dossiers', l.cle) is null
                and exists (select 1 from fg.dossiers d where d.numero = coalesce(fg.reprise_texte(l.donnees, 'numero'), l.cle)) loop
      perform fg.reprise_noter(p_execution, 'dossiers', r.cle, 'ERREUR',
        format('Le numéro %s existe déjà dans FG Transports (dossier saisi pendant les essais) : dossier Winfret non repris. '
               'Réinitialisez les données de test puis relancez la reprise.', r.numero));
      delete from fg.reprise_lignes where execution_id = p_execution
         and ((entite = 'dossiers' and cle = r.cle)
              or (entite in ('dossiers_marchandises', 'dossiers_prefacturation') and donnees ->> 'dossier_cle' = r.cle));
      ignores := ignores + 1;
    end loop;
    -- « Livré » : le statut Winfret, une fois converti, est un statut qui marque le dossier livré.
    update fg.reprise_lignes l set donnees = l.donnees || jsonb_build_object('livre', '1')
     where l.execution_id = p_execution and l.entite = 'dossiers'
       and exists (select 1 from fg.statuts s where s.marque_livre and s.code = fg.reprise_conv('STATUT', fg.reprise_texte(l.donnees, 'statut')));
    get diagnostics maj = row_count;

  -- ---------------------------------------------------------------- tiers connus seulement par leur nom et leur ville
  elsif p_entite = 'tiers_partiels' then
    -- La table des tiers grossit de milliers de fiches pendant l'étape : les recherches par code passent par l'index,
    -- quelles que soient les statistiques du moment (sinon chaque recherche relit toute la table).
    perform set_config('enable_seqscan', 'off', true);
    perform set_config('jit', 'off', true);
    for r in select distinct on (cle) cle, donnees from fg.reprise_lignes
              where execution_id = p_execution and entite = 'tiers_partiels' order by cle, id loop
      j := r.donnees;
      if upper(r.cle) = upper(non_affecte) then ignores := ignores + 1; continue; end if;
      v_code := fg.reprise_code(r.cle);
      existe := coalesce(fg.reprise_cible('tiers', r.cle), (select id from fg.tiers where code = v_code));
      if existe is not null and (select fusionne_dans_id from fg.tiers where id = existe) is not null then
        existe := fg.reprise_tiers(r.cle);   -- fusionné : vers le tiers conservé
      end if;
      if existe is not null then
        -- Jamais d'écrasement : on complète seulement ce qui est vide, et on ajoute le rôle de donneur d'ordre.
        update fg.tiers set
          code_postal = case when btrim(code_postal) = '' then coalesce(fg.reprise_texte(j, 'code_postal'), '') else code_postal end,
          ville = case when btrim(ville) = '' then coalesce(fg.reprise_texte(j, 'ville'), '') else ville end,
          est_donneur_ordre = est_donneur_ordre or fg.reprise_bool(j ->> 'est_donneur_ordre')
        where id = existe
          and (btrim(code_postal) = '' or btrim(ville) = '' or (not est_donneur_ordre and fg.reprise_bool(j ->> 'est_donneur_ordre')));
        perform fg.reprise_lier(p_execution, 'tiers', r.cle, existe);
        maj := maj + 1;
        continue;
      end if;
      if v_code is null then ignores := ignores + 1; continue; end if;
      if exists (select 1 from fg.tiers where code = v_code) then
        v_code := left(v_code, 16) || '_' || (select count(*) + 1 from fg.tiers where code like left(v_code, 16) || '\_%');
      end if;
      v_txt := upper(left(coalesce(fg.reprise_conv('PAYS', fg.reprise_texte(j, 'pays')), 'FR'), 2));
      if not exists (select 1 from fg.pays where code = v_txt) then
        perform fg.reprise_noter(p_execution, 'tiers', r.cle, 'ALERTE', format('Pays inconnu « %s » : France mise à la place.', fg.reprise_texte(j, 'pays')));
        v_txt := 'FR';
      end if;
      insert into fg.tiers (code, raison_sociale, code_postal, ville, pays_code, est_donneur_ordre)
      values (v_code, coalesce(fg.reprise_texte(j, 'raison_sociale'), v_code), coalesce(fg.reprise_texte(j, 'code_postal'), ''),
              coalesce(fg.reprise_texte(j, 'ville'), ''), v_txt, fg.reprise_bool(j ->> 'est_donneur_ordre'))
      returning id into existe;
      perform fg.reprise_lier(p_execution, 'tiers', r.cle, existe);
      crees := crees + 1;
    end loop;
    perform set_config('enable_seqscan', 'on', true);
    perform set_config('jit', 'on', true);

  -- ---------------------------------------------------------------- après l'intégration des dossiers
  elsif p_entite = 'finir_exports' then
    -- L'historique a déjà été facturé dans Winfret : il ne doit pas arriver dans « À facturer » ni être modifié.
    update fg.dossiers d set
      facture_le = coalesce(d.livre_le, d.date_livraison::timestamptz, d.date_enlevement::timestamptz, d.cree_le),
      verrouille = true
     where d.id in (select c.cible_id from fg.reprise_correspondances c
                     where c.entite = 'dossiers' and c.cle in (select l.cle from fg.reprise_lignes l where l.execution_id = p_execution and l.entite = 'dossiers'))
       and d.facture_id is null and d.facture_le is null
       and coalesce(d.date_enlevement, d.cree_le::date) < current_date - jours;
    get diagnostics maj = row_count;
    -- La numérotation des dossiers continue après le dernier numéro D-ROUTE de Winfret (jamais en arrière).
    -- Les autres natures (C-ROUTE…) ont leur propre série de numéros dans Winfret : elles ne comptent pas.
    update fg.numerotations n set prochain = x.suivant
      from (select max(d.numero::bigint) + 1 as suivant
              from fg.reprise_lignes l
              join fg.reprise_correspondances c on c.entite = 'dossiers' and c.cle = l.cle
              join fg.dossiers d on d.id = c.cible_id
             where l.execution_id = p_execution and l.entite = 'dossiers' and d.numero ~ '^[0-9]{1,18}$'
               and upper(coalesce(fg.reprise_texte(l.donnees, 'nature_winfret'), 'D-ROUTE')) = 'D-ROUTE') x
     where n.code = 'DOSSIER' and x.suivant is not null and n.prochain < x.suivant;
    get diagnostics crees = row_count;
  else
    raise exception using errcode = 'FG017', message = format('Sorte de données inconnue pour la reprise : %s', p_entite);
  end if;

  update fg.reprise_executions set resultats = resultats || jsonb_build_object(p_entite, jsonb_build_object('crees', crees, 'maj', maj, 'ignores', ignores))
   where id = p_execution;
  perform fg.ecrire_journal('reprise_executions', p_execution, 'INTEGRATION',
    format('Reprise %s : %s créé(s), %s mis à jour, %s ignoré(s)', p_entite, crees, maj, ignores), null);
  delete from fg.reprise_transactions where xid = pg_current_xact_id();
  perform set_config('fg.reprise', 'off', true);
  return jsonb_build_object('crees', crees, 'maj', maj, 'ignores', ignores);
end $$;

grant execute on function fg.reprise_integrer_exports(bigint, text) to fg_app;

-- ---------------------------------------------------------------------- rapport de contrôle
-- Comme avant, plus : les tiers des exports dans la lecture, et le chiffre d'affaires des dossiers par année
-- (indicateur CA_DOSSIERS : somme des prix de vente des dossiers, à comparer à la colonne CA des exports).
-- Les nombres de tiers et de dossiers repris se comptent sur la reprise affichée (et non sur toutes les reprises).
create or replace function fg.reprise_controle(p_execution bigint)
returns table (ordre int, rubrique text, libelle text, winfret numeric, fg numeric, ecart numeric)
language plpgsql stable security definer set search_path = fg, pg_temp as $$
begin
  perform fg.exiger('reprise.executer', 'Seul l''administrateur peut consulter la reprise Winfret.');
  return query
  with lues as (
    select entite, count(distinct cle) as n from fg.reprise_lignes
     where execution_id = p_execution
       and not (entite in ('tiers', 'tiers_partiels') and upper(cle) = upper(fg.parametre('reprise.code_non_affecte', 'NON_AFFECTE')))
     group by entite),
  reprises as (
    select l.entite, count(distinct l.cle) as n
      from fg.reprise_lignes l
      join fg.reprise_correspondances c on c.entite = case l.entite when 'tiers_partiels' then 'tiers' else l.entite end and c.cle = l.cle
     where l.execution_id = p_execution group by l.entite),
  ctl as (
    select upper(fg.reprise_texte(donnees, 'indicateur')) as indicateur, coalesce(fg.reprise_texte(donnees, 'cle'), '') as cle,
           sum(fg.reprise_num(donnees ->> 'valeur')) as valeur
      from fg.reprise_lignes where execution_id = p_execution and entite = 'controles' group by 1, 2),
  fact as (
    select f.* from fg.factures f where f.id in (select cible_id from fg.reprise_correspondances where entite = 'factures')),
  fg_ca as (
    select extract(year from date_facture)::text as cle, sum(total_ht) as v from fact group by 1),
  doss as (
    select d.* from fg.dossiers d
     where d.id in (select c.cible_id from fg.reprise_correspondances c
                     where c.entite = 'dossiers' and c.cle in (select l.cle from fg.reprise_lignes l where l.execution_id = p_execution and l.entite = 'dossiers'))),
  tiers_repris as (
    select c.cible_id from fg.reprise_correspondances c
     where c.entite = 'tiers'
       and c.cle in (select l.cle from fg.reprise_lignes l where l.execution_id = p_execution and l.entite in ('tiers', 'tiers_partiels'))),
  fg_ca_doss as (
    select extract(year from coalesce(date_enlevement, cree_le::date))::text as cle, sum(total_vente) as v from doss group by 1),
  soldes_w as (
    select fg.reprise_tiers(c.cle) as tiers_id, sum(c.valeur) as v from ctl c where c.indicateur = 'SOLDE_CLIENT' group by 1),
  soldes_fg as (
    select t.id as tiers_id,
           coalesce((select sum(total_ttc) from fg.factures f where f.tiers_id = t.id), 0)
         - coalesce((select sum(montant) from fg.reglements g where g.tiers_id = t.id), 0) as v
      from fg.tiers t where t.id in (select tiers_id from soldes_w))
  select 1, 'Lecture'::text, format('%s lus dans Winfret / repris', case e.entite when 'tiers_partiels' then 'tiers' else e.entite end),
         l.n::numeric, coalesce(p.n, 0)::numeric, coalesce(p.n, 0) - l.n
    from (select distinct entite from fg.reprise_lignes where execution_id = p_execution and entite <> 'controles') e
    join lues l on l.entite = e.entite left join reprises p on p.entite = e.entite
   where e.entite in ('emballages', 'articles', 'modes_reglement', 'tiers', 'tiers_partiels', 'dossiers', 'groupages', 'factures', 'reglements', 'palettes_soldes')
  union all
  select 2, 'Nombres', 'Tiers', c.valeur, (select count(distinct cible_id) from tiers_repris)::numeric,
         (select count(distinct cible_id) from tiers_repris) - c.valeur
    from ctl c where c.indicateur = 'NB_TIERS'
  union all
  select 2, 'Nombres', 'Dossiers', c.valeur, (select count(*) from doss)::numeric, (select count(*) from doss) - c.valeur
    from ctl c where c.indicateur = 'NB_DOSSIERS'
  union all
  select 2, 'Nombres', 'Factures et avoirs', c.valeur, (select count(*) from fact)::numeric, (select count(*) from fact) - c.valeur
    from ctl c where c.indicateur = 'NB_FACTURES'
  union all
  select 3, 'Chiffre d''affaires HT', 'Année ' || coalesce(c.cle, g.cle), c.valeur, coalesce(g.v, 0), coalesce(g.v, 0) - coalesce(c.valeur, 0)
    from (select * from ctl where indicateur = 'CA_HT') c full join fg_ca g on g.cle = c.cle
   where exists (select 1 from ctl where indicateur = 'CA_HT') or exists (select 1 from fact)
  union all
  select 3, 'CA des dossiers HT', 'Année ' || coalesce(c.cle, g.cle), c.valeur, coalesce(g.v, 0), coalesce(g.v, 0) - coalesce(c.valeur, 0)
    from (select * from ctl where indicateur = 'CA_DOSSIERS') c full join fg_ca_doss g on g.cle = c.cle
   where exists (select 1 from ctl where indicateur = 'CA_DOSSIERS')
  union all
  select 4, 'Soldes clients (TTC)', coalesce(t.code || ' — ' || t.raison_sociale, '(client introuvable)'), w.v, coalesce(s.v, 0), coalesce(s.v, 0) - w.v
    from soldes_w w left join fg.tiers t on t.id = w.tiers_id left join soldes_fg s on s.tiers_id = w.tiers_id
  order by 1, 3;
end $$;

-- ---------------------------------------------------------------------- statistiques à jour entre deux étapes
-- Une étape crée des dizaines de milliers de lignes (correspondances, dossiers…) : sans statistiques fraîches, la base
-- choisirait pour l'étape suivante un chemin prévu pour une petite table (des heures au lieu de secondes).
-- Les tables qui grossissent PENDANT une étape (tiers, dossiers…) : le logiciel fait passer les recherches par les index
-- (enable_seqscan = off le temps de l'intégration), quelles que soient leurs statistiques.
create function fg.reprise_analyser() returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  perform fg.exiger('reprise.executer', 'Seul l''administrateur peut lancer la reprise Winfret.');
  analyze fg.reprise_lignes;
  analyze fg.reprise_correspondances;
end $$;
grant execute on function fg.reprise_analyser() to fg_app;
