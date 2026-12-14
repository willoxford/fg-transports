-- 1.35.0 — Audit de nuit n°4 (14/12/2026) : cohérence des données et travail à plusieurs.

-- =============================================================================== cadenas sur toute modification
-- Demande de Ludovic : « on cadenasse les modifications de données quand une personne est sur une modification
-- en cours, qu'importe la modification ». Jusqu'ici, le verrou d'une fiche ne bloquait que les écritures directes
-- d'un poste : les actions passant par une fonction de la base (statut, planning, groupage, facturation, CMR
-- jointe, fusion de tiers, hausse gasoil…) passaient à côté. Désormais, toute action venue d'un poste
-- (session_user = fg_app) est refusée sur une fiche qu'une autre personne a ouverte, quel que soit le chemin.

-- Exception décidée par Ludovic le 11/12/2026 (cahier des charges §5) : la facturation n'est pas bloquée par le
-- verrou ; un dossier ouvert par un exploitant est facturé quand même (sa partie facturée passe en lecture seule).
-- Le logiciel le signale au début de la transaction d'émission d'une facture ou d'un avoir.
create or replace function fg.debut_facturation() returns void
language sql security definer set search_path = fg, pg_temp as $$
  select set_config('fg.facturation', 'oui', true)
$$;
revoke all on function fg.debut_facturation() from public;
grant execute on function fg.debut_facturation() to fg_app;

create or replace function fg.en_facturation() returns boolean
language sql stable as $$ select coalesce(current_setting('fg.facturation', true), '') = 'oui' $$;

create or replace function fg.controle_verrou_fiche() returns trigger
language plpgsql as $$
declare
  ligne jsonb := to_jsonb(coalesce(new, old));
  objet bigint := (ligne ->> tg_argv[1])::bigint;
  qui text;
  libelle text;
begin
  if session_user <> 'fg_app' or objet is null or fg.en_facturation() then return coalesce(new, old); end if;
  if tg_op = 'INSERT' and tg_argv[1] = 'id' then return new; end if;
  -- Une écriture qui ne change rien d'utile (seulement la version) ne gêne personne.
  if tg_op = 'UPDATE'
     and (to_jsonb(new) - array['version', 'modifie_par', 'modifie_le']) = (to_jsonb(old) - array['version', 'modifie_par', 'modifie_le']) then
    return new;
  end if;
  qui := fg.verrou_detenteur(tg_argv[0], objet);
  if qui is null then return coalesce(new, old); end if;
  libelle := case tg_argv[0]
    when 'dossiers' then 'Le dossier ' || coalesce((select numero from fg.dossiers where id = objet), '')
    when 'groupages' then 'Le groupage ' || coalesce((select numero from fg.groupages where id = objet), '')
    else 'La fiche ' || coalesce((select code from fg.tiers where id = objet), '') end;
  raise exception using errcode = 'FG018',
    message = format('%s est ouvert par %s : il est en lecture seule pour vous. Demandez-lui de le fermer.', libelle, qui);
end $$;

-- Même contrôle pour une fonction de la base qui va modifier une fiche.
create or replace function fg.exiger_fiche_libre(p_objet_type text, p_objet_id bigint) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare qui text; libelle text;
begin
  if session_user <> 'fg_app' or p_objet_id is null or fg.en_facturation() then return; end if;
  qui := fg.verrou_detenteur(p_objet_type, p_objet_id);
  if qui is null then return; end if;
  libelle := case p_objet_type
    when 'dossiers' then 'Le dossier ' || coalesce((select numero from fg.dossiers where id = p_objet_id), '')
    when 'groupages' then 'Le groupage ' || coalesce((select numero from fg.groupages where id = p_objet_id), '')
    else 'La fiche ' || coalesce((select code from fg.tiers where id = p_objet_id), '') end;
  raise exception using errcode = 'FG018',
    message = format('%s est ouvert par %s : il est en lecture seule pour vous. Demandez-lui de le fermer.', libelle, qui);
end $$;
revoke all on function fg.exiger_fiche_libre(text, bigint) from public;
grant execute on function fg.exiger_fiche_libre(text, bigint) to fg_app;

-- Pièces jointes, archivage : un dossier (ou un tiers) ouvert ailleurs ne reçoit ni ne perd de document,
-- et ne s'archive pas.
create or replace function fg.controle_verrou_document() returns trigger
language plpgsql as $$
declare d fg.documents%rowtype;
begin
  if tg_op = 'DELETE' then d := old; else d := new; end if;
  if d.objet_type in ('dossiers', 'tiers', 'groupages') then perform fg.exiger_fiche_libre(d.objet_type, d.objet_id); end if;
  return coalesce(new, old);
end $$;
drop trigger if exists c_verrou_fiche on fg.documents;
create trigger c_verrou_fiche before insert or update or delete on fg.documents
  for each row execute function fg.controle_verrou_document();

drop trigger if exists c_verrou_fiche on fg.dossiers_archives;
create trigger c_verrou_fiche before insert or update or delete on fg.dossiers_archives
  for each row execute function fg.controle_verrou_fiche('dossiers', 'dossier_id');

-- Étapes : les affecter, les grouper ou les dégrouper touche le dossier et le groupage.
create or replace function fg.controle_verrou_etape() returns trigger
language plpgsql as $$
declare changes text[];
begin
  if session_user <> 'fg_app' then return coalesce(new, old); end if;
  if tg_op = 'UPDATE' then
    select array_agg(n.key) into changes
      from jsonb_each(to_jsonb(new)) n join jsonb_each(to_jsonb(old)) o using (key)
     where n.value is distinct from o.value and n.key not in ('version', 'modifie_par', 'modifie_le');
    if changes is null then return new; end if;
    -- Ranger les lots dans un groupage ne touche que le groupage.
    if changes <@ array['ordre_enlevement', 'ordre_livraison'] then
      perform fg.exiger_fiche_libre('groupages', new.groupage_id);
      return new;
    end if;
    -- Affecter un chauffeur ou un statut à une étape ne touche que le dossier.
    if not ('groupage_id' = any(changes)) then
      perform fg.exiger_fiche_libre('dossiers', new.dossier_id);
      return new;
    end if;
  end if;
  -- Grouper, dégrouper, créer ou supprimer une étape touche le dossier et le groupage.
  if tg_op in ('UPDATE', 'DELETE') then
    perform fg.exiger_fiche_libre('dossiers', old.dossier_id);
    perform fg.exiger_fiche_libre('groupages', old.groupage_id);
  end if;
  if tg_op in ('INSERT', 'UPDATE') then
    perform fg.exiger_fiche_libre('dossiers', new.dossier_id);
    perform fg.exiger_fiche_libre('groupages', new.groupage_id);
  end if;
  return coalesce(new, old);
end $$;
drop trigger if exists c_verrou_fiche on fg.etapes;
create trigger c_verrou_fiche before insert or update or delete on fg.etapes
  for each row execute function fg.controle_verrou_etape();

-- Le poste qui garde des fiches ouvertes le redit à chaque signe de vie : la base retire les verrous des fiches
-- qu'il a fermées (verrou resté coincé après une coupure) et lui renvoie celles dont il a perdu la main
-- (coupure de plus de 3 minutes pendant laquelle un collègue l'a prise) ; il les reprend si elles sont libres.
create or replace function fg.garder_fiches(p_types text[], p_ids bigint[])
returns table (objet_type text, objet_id bigint, a_la_main boolean, nom_complet text, machine text, depuis timestamptz)
language plpgsql security definer set search_path = fg, pg_temp as $$
#variable_conflict use_column
declare r record; o record;
begin
  if not fg.session_valide() then return; end if;
  for r in delete from fg.verrous v
            where v.session_id = fg.session_courante()
              and not exists (select 1 from unnest(p_types, p_ids) f(t, i) where f.t = v.objet_type and f.i = v.objet_id)
           returning v.objet_type, v.objet_id loop
    perform pg_notify('fg_changements', json_build_object('t', 'verrous.' || r.objet_type, 'id', r.objet_id, 'op', 'D')::text);
  end loop;
  for r in select f.t, f.i from unnest(p_types, p_ids) f(t, i) where f.t in ('dossiers', 'groupages', 'tiers') loop
    select * into o from fg.ouvrir_fiche(r.t, r.i) limit 1;
    return query select r.t, r.i, o.a_la_main, o.nom_complet, o.machine, o.depuis;
  end loop;
end $$;
revoke all on function fg.garder_fiches(text[], bigint[]) from public;
grant execute on function fg.garder_fiches(text[], bigint[]) to fg_app;

-- Groupage : grouper ou dégrouper modifie le groupage (contrôle explicite, l'écriture se fait sur les étapes).
-- On ne mélange plus les natures : une ramasse ne va que dans un groupage de ramasse, une distribution
-- prend ramasses et livraisons (même règle que l'écran).
create or replace function fg.grouper(p_groupage bigint, p_etapes bigint[])
 returns void language plpgsql security definer set search_path to 'fg', 'pg_temp'
as $function$
declare n int; g fg.groupages%rowtype;
begin
  if session_user = 'fg_app' and not fg.a_droit('groupages.modifier') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de modifier les groupages.';
  end if;
  select * into g from fg.groupages where id = p_groupage for update;
  perform fg.exiger_fiche_libre('groupages', p_groupage);
  perform 1 from fg.etapes where id = any(p_etapes) order by id for update;
  if g.cloture then raise exception using errcode = 'FG013', message = format('Le groupage %s est clôturé.', g.numero); end if;
  if exists (select 1 from fg.etapes where id = any(p_etapes) and groupage_id is not null and groupage_id <> p_groupage) then
    raise exception using errcode = 'FG013', message = 'Une des étapes est déjà dans un autre groupage : retirez-la d''abord.';
  end if;
  if exists (select 1 from fg.etapes where id = any(p_etapes)
              and not (nature = g.nature or (g.nature = 'DISTRIBUTION' and nature in ('RAMASSE', 'LIVRAISON')))) then
    raise exception using errcode = 'FG013',
      message = format('Le groupage %s est un groupage de %s : on n''y met pas d''étape d''une autre nature.', g.numero, lower(g.nature));
  end if;
  select coalesce(max(greatest(coalesce(ordre_enlevement, 0), coalesce(ordre_livraison, 0))), 0) into n from fg.etapes where groupage_id = p_groupage;
  update fg.etapes e set groupage_id = p_groupage,
         ordre_enlevement = n + x.rang, ordre_livraison = n + x.rang
    from (select id, row_number() over (order by array_position(p_etapes, id)) as rang from fg.etapes where id = any(p_etapes)) x
   where e.id = x.id and e.groupage_id is null;
  perform fg.recopier_chauffeur(p_groupage);
  perform pg_notify('fg_changements', json_build_object('t', 'groupages', 'id', p_groupage, 'op', 'U')::text);
end $function$;

-- La nature d'un groupage qui contient déjà des étapes ne change plus (sinon l'ordre et le chauffeur se faussent).
create or replace function fg.groupage_nature_figee() returns trigger
language plpgsql as $$
begin
  if new.nature is distinct from old.nature and exists (select 1 from fg.etapes where groupage_id = new.id) then
    raise exception using errcode = 'FG013',
      message = format('Le groupage %s contient déjà des lots : sa nature ne peut plus changer. Retirez d''abord les lots.', new.numero);
  end if;
  return new;
end $$;
drop trigger if exists b_nature_figee on fg.groupages;
create trigger b_nature_figee before update of nature on fg.groupages
  for each row execute function fg.groupage_nature_figee();

-- Chauffeur retiré du groupage : il est retiré des dossiers où le groupage l'avait inscrit.
create or replace function fg.groupage_chauffeur() returns trigger
language plpgsql security definer set search_path to 'fg', 'pg_temp' as $$
begin
  if new.chauffeur_id is distinct from old.chauffeur_id then
    if old.chauffeur_id is not null then
      update fg.dossiers d set enlevement_par_id = null
        from fg.etapes e where e.groupage_id = new.id and e.dossier_id = d.id and e.nature = 'RAMASSE'
         and d.enlevement_par_id = old.chauffeur_id and not d.verrouille;
      update fg.dossiers d set livraison_par_id = null
        from fg.etapes e where e.groupage_id = new.id and e.dossier_id = d.id and e.nature = 'LIVRAISON'
         and d.livraison_par_id = old.chauffeur_id and not d.verrouille;
    end if;
    perform fg.recopier_chauffeur(new.id);
  end if;
  return null;
end $$;

-- Un groupage ne se supprime plus en laissant ses étapes en l'air : il faut d'abord les retirer (ce que fait le logiciel).
alter table fg.etapes drop constraint etapes_groupage_id_fkey;
alter table fg.etapes add constraint etapes_groupage_id_fkey foreign key (groupage_id) references fg.groupages on delete restrict;

-- =============================================================================== cohérence des données

-- 1. Statut remis avant « Livré » (erreur de saisie corrigée) : le dossier n'est plus « livré », il sort de
--    « À facturer » et revient dans « En attente de CMR » seulement quand il sera de nouveau livré.
CREATE OR REPLACE FUNCTION fg.poser_statut_interne(p_dossier bigint, p_statut bigint, p_origine text)
 RETURNS void LANGUAGE plpgsql SECURITY DEFINER SET search_path TO 'fg', 'pg_temp'
AS $function$
declare s fg.statuts%rowtype; d fg.dossiers%rowtype; af bigint; premier_livre int;
begin
  select * into s from fg.statuts where id = p_statut;
  select * into d from fg.dossiers where id = p_dossier for update;
  if d.id is null or s.id is null then return; end if;
  if d.verrouille then
    if p_origine <> 'MANUEL' then return; end if;
    if session_user = 'fg_app' and not fg.a_droit('dossiers.factures') then
      raise exception using errcode = 'FG012',
        message = format('Le dossier %s est facturé : il est verrouillé. Seules la Compta et le Secrétariat peuvent changer son statut.', d.numero);
    end if;
  end if;
  if p_origine = 'MANUEL' and session_user = 'fg_app' then
    if not s.manuel then
      raise exception using errcode = 'FG011', message = format('Le statut %s ne se pose pas à la main.', s.libelle);
    end if;
    if not fg.a_droit('dossiers.statut') then
      raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de changer le statut des dossiers.';
    end if;
  end if;
  select min(ordre) into premier_livre from fg.statuts where marque_livre;
  update fg.dossiers set statut_id = p_statut,
         livre_le = case
           when s.marque_livre then coalesce(livre_le, now())
           when p_origine = 'MANUEL' and not d.verrouille and d.facture_le is null and s.ordre < premier_livre then null
           else livre_le end
   where id = p_dossier;
  insert into fg.dossiers_statuts (dossier_id, statut_id, origine, par) values (p_dossier, p_statut, p_origine, fg.utilisateur_courant());
  if s.marque_livre and d.facturable and d.facture_le is null then
    select id into af from fg.statuts where a_facturer and actif order by ordre limit 1;
    if af is not null then
      update fg.dossiers set statut_id = af where id = p_dossier;
      insert into fg.dossiers_statuts (dossier_id, statut_id, origine, par) values (p_dossier, af, 'AUTOMATIQUE', fg.utilisateur_courant());
    end if;
  end if;
end $function$;
revoke execute on function fg.poser_statut_interne(bigint, bigint, text) from public;

-- 2. Deux règles d'étapes qui se recouvrent (« tous sens » et un sens précis) ne créent plus deux étapes de même
--    nature : la règle propre au sens passe avant. Et une règle exactement en double est refusée.
CREATE OR REPLACE FUNCTION fg.generer_etapes(p_dossier bigint)
 RETURNS void LANGUAGE plpgsql SECURITY DEFINER SET search_path TO 'fg', 'pg_temp'
AS $function$
declare d fg.dossiers%rowtype;
begin
  select * into d from fg.dossiers where id = p_dossier;
  if d.id is null then return; end if;
  delete from fg.etapes e where e.dossier_id = p_dossier and e.groupage_id is null
    and not exists (select 1 from fg.regles_etapes r
                     where r.service_id = d.service_id and (r.sens_id is null or r.sens_id = d.sens_id)
                       and r.nature = e.nature and r.type_planning_id = e.type_planning_id);
  insert into fg.etapes (dossier_id, ordre, nature, type_planning_id)
  select distinct on (r.nature) p_dossier, r.ordre, r.nature, r.type_planning_id
    from fg.regles_etapes r
   where r.service_id = d.service_id and (r.sens_id is null or r.sens_id = d.sens_id)
     and not exists (select 1 from fg.etapes e where e.dossier_id = p_dossier and e.nature = r.nature)
   order by r.nature, r.sens_id nulls last, r.ordre, r.id;
end $function$;

create or replace function fg.regle_etape_unique() returns trigger
language plpgsql as $$
begin
  if exists (select 1 from fg.regles_etapes r
              where r.id <> new.id and r.service_id = new.service_id and r.sens_id is not distinct from new.sens_id
                and r.nature = new.nature) then
    raise exception using errcode = 'FG001',
      message = 'Cette étape existe déjà pour ce service et ce sens : modifiez la ligne existante au lieu d''en ajouter une.';
  end if;
  return new;
end $$;
drop trigger if exists b_unique on fg.regles_etapes;
create trigger b_unique before insert or update on fg.regles_etapes
  for each row execute function fg.regle_etape_unique();

-- 3. Totaux des hausses gasoil (nombre de dossiers, montant) toujours à jour, quel que soit le chemin qui a
--    changé une ligne de hausse (dossier modifié, supprimé, recalculé…).
-- Une table de transition par sorte d'écriture (règle de PostgreSQL).
create or replace function fg.gasoil_totaux_insert() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
declare h bigint;
begin
  for h in select distinct hausse_gasoil_id from nouvelles where hausse_gasoil_id is not null loop perform fg.gasoil_totaliser(h); end loop;
  return null;
end $$;
create or replace function fg.gasoil_totaux_delete() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
declare h bigint;
begin
  for h in select distinct hausse_gasoil_id from anciennes where hausse_gasoil_id is not null loop perform fg.gasoil_totaliser(h); end loop;
  return null;
end $$;
create or replace function fg.gasoil_totaux_update() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
declare h bigint;
begin
  for h in select hausse_gasoil_id from nouvelles where hausse_gasoil_id is not null
           union select hausse_gasoil_id from anciennes where hausse_gasoil_id is not null loop
    perform fg.gasoil_totaliser(h);
  end loop;
  return null;
end $$;
create trigger z_gasoil_totaux_i after insert on fg.dossiers_prefacturation
  referencing new table as nouvelles for each statement execute function fg.gasoil_totaux_insert();
create trigger z_gasoil_totaux_d after delete on fg.dossiers_prefacturation
  referencing old table as anciennes for each statement execute function fg.gasoil_totaux_delete();
create trigger z_gasoil_totaux_u after update on fg.dossiers_prefacturation
  referencing new table as nouvelles old table as anciennes for each statement execute function fg.gasoil_totaux_update();
-- Les totaux sont des calculs : leur mise à jour ne demande pas le droit d'appliquer une hausse.
create or replace function fg.hausse_droits() returns trigger
language plpgsql as $$
begin
  if tg_op = 'UPDATE'
     and (to_jsonb(new) - array['nb_dossiers', 'montant_total', 'version', 'modifie_par', 'modifie_le'])
       = (to_jsonb(old) - array['nb_dossiers', 'montant_total', 'version', 'modifie_par', 'modifie_le']) then
    return new;
  end if;
  perform fg.exiger_droit('gasoil.appliquer');
  return coalesce(new, old);
end $$;
drop trigger b_droits on fg.hausses_gasoil;
create trigger b_droits before insert or delete or update on fg.hausses_gasoil
  for each row execute function fg.hausse_droits();
select fg.gasoil_totaliser(id) from fg.hausses_gasoil;

-- 4. Instruction rapide déjà cochée sur des dossiers : son code ne change plus et elle ne se supprime plus
--    (sinon le texte disparaîtrait sans bruit des dossiers, des plannings et des CMR). On peut la désactiver.
create or replace function fg.instruction_utilisee() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if (tg_op = 'DELETE' or new.code is distinct from old.code)
     and exists (select 1 from fg.dossiers where old.code = any(instructions_cochees)) then
    raise exception using errcode = 'FG001',
      message = format('L''instruction « %s » est cochée sur des dossiers : on ne peut ni la supprimer ni changer son code. Décochez « Actif » pour ne plus la proposer.', old.libelle);
  end if;
  return coalesce(new, old);
end $$;
drop trigger if exists b_utilisee on fg.instructions_rapides;
create trigger b_utilisee before update or delete on fg.instructions_rapides
  for each row execute function fg.instruction_utilisee();

-- 5. Supprimer un dossier retire aussi ses pièces jointes de la liste (plus de documents orphelins).
create or replace function fg.dossier_documents_suppression() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  delete from fg.documents where objet_type = 'dossiers' and objet_id = old.id;
  return old;
end $$;
drop trigger if exists y_documents on fg.dossiers;
create trigger y_documents after delete on fg.dossiers
  for each row execute function fg.dossier_documents_suppression();

-- 6. Même facture fournisseur saisie deux fois avec une autre casse ou des espaces (« fa-123 » / « FA 123 ») :
--    refusée, pour ne pas payer deux fois.
create or replace function fg.facture_fournisseur_unique() returns trigger
language plpgsql as $$
begin
  if exists (select 1 from fg.factures_fournisseurs f
              where f.id <> new.id and f.tiers_id = new.tiers_id
                and upper(regexp_replace(f.numero, '\s', '', 'g')) = upper(regexp_replace(new.numero, '\s', '', 'g'))) then
    raise exception using errcode = 'FG001',
      message = format('La facture %s de ce sous-traitant est déjà saisie.', new.numero);
  end if;
  return new;
end $$;
drop trigger if exists b_unique on fg.factures_fournisseurs;
create trigger b_unique before insert or update of numero, tiers_id on fg.factures_fournisseurs
  for each row execute function fg.facture_fournisseur_unique();

-- 7. Numérotations : un compteur ne recule jamais (doublon de numéro), et celui des factures ne se touche pas
--    à la main (une série de factures ne doit pas avoir de trou).
create or replace function fg.numerotation_protegee() returns trigger
language plpgsql as $$
begin
  if session_user <> 'fg_app' or current_user <> 'fg_app' then return coalesce(new, old); end if;
  if tg_op = 'DELETE' or new.code is distinct from old.code then
    raise exception using errcode = 'FG001', message = 'Une numérotation ne se supprime pas et son code ne change pas.';
  end if;
  if new.prochain < old.prochain then
    raise exception using errcode = 'FG001',
      message = format('Le prochain numéro « %s » ne peut pas reculer (de %s à %s) : des numéros seraient donnés deux fois.', old.libelle, old.prochain, new.prochain);
  end if;
  if old.code = 'FACTURE' and (new.prochain <> old.prochain or new.prefixe <> old.prefixe) then
    raise exception using errcode = 'FG001', message = 'La numérotation des factures ne se modifie pas à la main : la série ne doit avoir aucun trou.';
  end if;
  return new;
end $$;
drop trigger if exists b_protegee on fg.numerotations;
create trigger b_protegee before update or delete on fg.numerotations
  for each row execute function fg.numerotation_protegee();

-- 8. Hausse gasoil et grilles : contrôle de version (plus d'écrasement silencieux entre deux postes).
create or replace function fg.exiger_version(p_table text, p_id bigint, p_version int) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare v int;
begin
  if p_version is null then return; end if;
  execute format('select version from fg.%I where id = $1 for update', p_table) into v using p_id;
  if v is distinct from p_version then
    raise exception using errcode = 'FG019',
      message = 'Un collègue vient de modifier cette fiche : elle a été rechargée, refaites votre modification.';
  end if;
end $$;
revoke all on function fg.exiger_version(text, bigint, int) from public;
grant execute on function fg.exiger_version(text, bigint, int) to fg_app;

-- 9. Délai de l'alerte « En attente de CMR », réglable (il était fixé à 3 jours).
insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('cmr.jours_alerte', '3', 'En attente de CMR : nombre de jours après la livraison au-delà duquel la ligne passe en rouge', 'Exploitation')
on conflict (cle) do nothing;
