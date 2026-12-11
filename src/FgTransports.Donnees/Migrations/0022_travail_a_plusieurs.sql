-- Lot 9 — Travail à plusieurs (décisions du 11/12/2026).
-- 1. Verrou des fiches : le premier qui ouvre un dossier, un groupage ou une fiche tiers en a la main ;
--    les autres l'ont en lecture seule. Le verrou ne se libère jamais avec le temps : seulement quand
--    la fiche ou le logiciel est fermé (ou si le poste ne donne plus signe de vie : PC arrêté, plantage).
--    Les traitements de la base (facturation, hausse gasoil, statuts…) ne sont pas bloqués par ce verrou.
-- 2. Dossier facturé : seuls la préfacturation, les marchandises et les champs recopiés sur la facture
--    sont bloqués ; le reste du dossier reste modifiable.

-- ------------------------------------------------------------------------------- verrou des fiches

-- Une session est « vivante » tant que son poste se signale (toutes les minutes).
create function fg.session_vivante(p_session uuid) returns boolean
language sql stable security definer set search_path = fg, pg_temp as $$
  select exists (select 1 from fg.sessions s
                  where s.id = p_session and s.fermee_le is null and s.derniere_activite > now() - interval '3 minutes')
$$;
revoke all on function fg.session_vivante(uuid) from public;

-- Nom de la personne qui a la main sur une fiche, si ce n'est pas la session courante.
create function fg.verrou_detenteur(p_objet_type text, p_objet_id bigint) returns text
language sql stable security definer set search_path = fg, pg_temp as $$
  select btrim(coalesce(u.prenom, '') || ' ' || u.nom) || coalesce(' (' || nullif(s.machine, '') || ')', '')
    from fg.verrous v join fg.sessions s on s.id = v.session_id join fg.utilisateurs u on u.id = s.utilisateur_id
   where v.objet_type = p_objet_type and v.objet_id = p_objet_id
     and v.session_id is distinct from fg.session_courante()
     and s.fermee_le is null and s.derniere_activite > now() - interval '3 minutes'
   order by v.pris_le limit 1
$$;
revoke all on function fg.verrou_detenteur(text, bigint) from public;
grant execute on function fg.verrou_detenteur(text, bigint) to fg_app;

-- Ouvre une fiche : prend la main si personne ne l'a, sinon dit qui l'a.
create function fg.ouvrir_fiche(p_objet_type text, p_objet_id bigint)
returns table (a_la_main boolean, nom_complet text, machine text, depuis timestamptz)
language plpgsql security definer set search_path = fg, pg_temp as $$
#variable_conflict use_column
declare autre uuid;
begin
  if not fg.session_valide() then raise exception using errcode = 'FG004', message = 'Session expirée : reconnectez-vous.'; end if;
  if p_objet_type not in ('dossiers', 'groupages', 'tiers') then
    raise exception using errcode = 'FG015', message = format('Type de fiche inconnu : %s.', p_objet_type);
  end if;
  perform pg_advisory_xact_lock(hashtextextended('fg.verrou.' || p_objet_type || '.' || p_objet_id, 0));
  -- Les verrous des postes qui ne répondent plus (fermés, arrêtés) ne comptent plus.
  delete from fg.verrous v
   where v.objet_type = p_objet_type and v.objet_id = p_objet_id and not fg.session_vivante(v.session_id);
  select v.session_id into autre from fg.verrous v
   where v.objet_type = p_objet_type and v.objet_id = p_objet_id and v.session_id <> fg.session_courante()
   order by v.pris_le limit 1;
  if autre is null then
    insert into fg.verrous (objet_type, objet_id, session_id) values (p_objet_type, p_objet_id, fg.session_courante())
      on conflict do nothing;
    return query select true, null::text, null::text, null::timestamptz;
  else
    return query
      select false, btrim(coalesce(u.prenom, '') || ' ' || u.nom), s.machine, v.pris_le
        from fg.verrous v join fg.sessions s on s.id = v.session_id join fg.utilisateurs u on u.id = s.utilisateur_id
       where v.objet_type = p_objet_type and v.objet_id = p_objet_id and v.session_id = autre;
  end if;
end $$;
revoke all on function fg.ouvrir_fiche(text, bigint) from public;
grant execute on function fg.ouvrir_fiche(text, bigint) to fg_app;

-- Ancienne fonction (postes pas encore à jour) : même règle, ne prend la main que si personne ne l'a.
create or replace function fg.prendre_verrou(p_objet_type text, p_objet_id bigint)
returns table (login text, nom_complet text, machine text, depuis timestamptz)
language plpgsql security definer set search_path = fg, pg_temp as $$
#variable_conflict use_column
begin
  return query
    select ''::text, o.nom_complet, o.machine, o.depuis from fg.ouvrir_fiche(p_objet_type, p_objet_id) o where not o.a_la_main;
end $$;

-- Rendre la main prévient les collègues qui regardent la fiche en lecture seule.
create or replace function fg.liberer_verrou(p_objet_type text, p_objet_id bigint) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  delete from fg.verrous where objet_type = p_objet_type and objet_id = p_objet_id and session_id = fg.session_courante();
  if found then
    perform pg_notify('fg_changements', json_build_object('t', 'verrous.' || p_objet_type, 'id', p_objet_id, 'op', 'D')::text);
  end if;
end $$;

create or replace function fg.fermer_session() returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare r record;
begin
  update fg.sessions set fermee_le = now() where id = fg.session_courante() and fermee_le is null;
  for r in delete from fg.verrous where session_id = fg.session_courante() returning objet_type, objet_id loop
    perform pg_notify('fg_changements', json_build_object('t', 'verrous.' || r.objet_type, 'id', r.objet_id, 'op', 'D')::text);
  end loop;
end $$;

-- Contrôle à l'écriture : une fiche tenue par quelqu'un d'autre ne peut pas être modifiée depuis un écran.
-- Arguments : type de fiche, colonne qui porte son identifiant.
-- Sur un dossier, le planning peut toujours renseigner « Enlèvement par » / « Livraison par ».
create function fg.controle_verrou_fiche() returns trigger
language plpgsql as $$
declare
  ligne jsonb := to_jsonb(coalesce(new, old));
  objet bigint := (ligne ->> tg_argv[1])::bigint;
  qui text;
  libelle text;
begin
  if current_user <> 'fg_app' or objet is null then return coalesce(new, old); end if;
  if tg_op = 'INSERT' and tg_argv[1] = 'id' then return new; end if;
  if tg_table_name = 'dossiers' and tg_op = 'UPDATE'
     and (to_jsonb(new) - array['enlevement_par_id', 'livraison_par_id', 'version', 'modifie_par', 'modifie_le'])
       = (to_jsonb(old) - array['enlevement_par_id', 'livraison_par_id', 'version', 'modifie_par', 'modifie_le']) then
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

create trigger c_verrou_fiche before update or delete on fg.dossiers
  for each row execute function fg.controle_verrou_fiche('dossiers', 'id');
create trigger c_verrou_fiche before insert or update or delete on fg.dossiers_marchandises
  for each row execute function fg.controle_verrou_fiche('dossiers', 'dossier_id');
create trigger c_verrou_fiche before insert or update or delete on fg.dossiers_prefacturation
  for each row execute function fg.controle_verrou_fiche('dossiers', 'dossier_id');
create trigger c_verrou_fiche before update or delete on fg.groupages
  for each row execute function fg.controle_verrou_fiche('groupages', 'id');
create trigger c_verrou_fiche before update or delete on fg.tiers
  for each row execute function fg.controle_verrou_fiche('tiers', 'id');
create trigger c_verrou_fiche before insert or update or delete on fg.tiers_rib
  for each row execute function fg.controle_verrou_fiche('tiers', 'tiers_id');
create trigger c_verrou_fiche before insert or update or delete on fg.tiers_prefacturation_defaut
  for each row execute function fg.controle_verrou_fiche('tiers', 'tiers_id');

-- ------------------------------------------------------------------- dossier facturé : blocage partiel

-- Champs du dossier recopiés sur la facture ou qui la déterminent : figés une fois facturé.
create function fg.dossier_champs_factures(d fg.dossiers) returns jsonb
language sql immutable as $$
  select jsonb_build_object(
    'facturable', d.facturable, 'donneur_ordre_id', d.donneur_ordre_id,
    'quantite', d.quantite, 'poids_kg', d.poids_kg, 'poids_taxable_kg', d.poids_taxable_kg,
    'ml', d.ml, 'ml_force', d.ml_force, 'volume_m3', d.volume_m3,
    'palettes_consignees', d.palettes_consignees, 'palettes_nombre', d.palettes_nombre,
    'total_vente', d.total_vente, 'total_achat', d.total_achat,
    'facture_le', d.facture_le, 'facture_id', d.facture_id)
$$;
revoke all on function fg.dossier_champs_factures(fg.dossiers) from public;
grant execute on function fg.dossier_champs_factures(fg.dossiers) to fg_app;

create or replace function fg.dossier_verrou() returns trigger
language plpgsql as $$
declare dossier bigint; verrou boolean; num text;
begin
  if current_user <> 'fg_app' then return coalesce(new, old); end if;
  if tg_table_name = 'dossiers' then
    if tg_op = 'UPDATE' and old.verrouille and new.verrouille and not fg.a_droit('dossiers.factures')
       and fg.dossier_champs_factures(new) is distinct from fg.dossier_champs_factures(old) then
      raise exception using errcode = 'FG012', message = format('Le dossier %s est facturé : le client, la préfacturation et les marchandises (colis, poids, palettes) ne peuvent plus changer. Le reste du dossier reste modifiable. Seules la Compta et le Secrétariat peuvent le débloquer.', old.numero);
    end if;
    if tg_op = 'UPDATE' and old.verrouille <> new.verrouille and not fg.a_droit('dossiers.factures') then
      raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de débloquer un dossier facturé.';
    end if;
    if tg_op = 'DELETE' and old.verrouille then
      raise exception using errcode = 'FG012', message = format('Le dossier %s est facturé : il ne peut pas être supprimé.', old.numero);
    end if;
    return coalesce(new, old);
  end if;
  -- Lignes de marchandise et de préfacturation : une réécriture à l'identique (ou un simple
  -- changement d'ordre d'affichage) n'est pas un changement.
  if tg_op = 'UPDATE' and (to_jsonb(new) - array['ordre', 'version', 'modifie_par', 'modifie_le'])
                        = (to_jsonb(old) - array['ordre', 'version', 'modifie_par', 'modifie_le']) then
    return new;
  end if;
  dossier := coalesce(new.dossier_id, old.dossier_id);
  select verrouille, numero into verrou, num from fg.dossiers where id = dossier;
  if verrou and not fg.a_droit('dossiers.factures') then
    raise exception using errcode = 'FG012', message = format('Le dossier %s est facturé : sa préfacturation et ses marchandises ne peuvent plus changer. Seules la Compta et le Secrétariat peuvent le débloquer.', num);
  end if;
  return coalesce(new, old);
end $$;
