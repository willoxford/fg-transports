-- 0055 — Retours de debug du 16/12/2026, suite (version 1.50.0).
--
-- n°31 : avoir sur une ou plusieurs LIGNES d'une facture (par exemple le transport sans le hayon), en plus de l'avoir
--        par dossier. Un dossier ne revient « à facturer » que lorsque toutes ses lignes de la facture ont été créditées :
--        sinon il serait refacturé en entier alors qu'une partie n'a pas été annulée.
-- n°32 : anomalies relevées au rangement des CMR scannées (signature absente en case 22 ou 24) : le lot reste
--        « en attente de CMR » et l'anomalie s'affiche dans la liste.

-- ---------------------------------------------------------------------------------------------- n°31

-- Chaque ligne d'un avoir désigne la ligne de la facture qu'elle crédite. Les avoirs faits avant cette version
-- (sans cette information) créditaient des dossiers entiers : ils restent lus comme tels.
alter table fg.factures_lignes add column if not exists ligne_origine_id bigint references fg.factures_lignes;
create index if not exists factures_lignes_ligne_origine on fg.factures_lignes (ligne_origine_id) where ligne_origine_id is not null;

-- Vrai si cette ligne de facture a déjà été créditée par un avoir.
create or replace function fg.ligne_facture_creditee(p_ligne bigint) returns boolean
language sql stable security definer set search_path = fg, pg_temp as $$
  select exists (
    select 1 from fg.factures_lignes l
      join fg.factures a on a.facture_origine_id = l.facture_id and a.nature = 'AVOIR'
      join fg.factures_lignes x on x.facture_id = a.id
     where l.id = p_ligne
       and (x.ligne_origine_id = l.id
            or (x.ligne_origine_id is null and x.dossier_id is not distinct from l.dossier_id)))
$$;
grant execute on function fg.ligne_facture_creditee(bigint) to fg_app;

-- Cœur commun des avoirs : crédite exactement ces lignes de la facture (déjà contrôlées), rouvre les dossiers
-- entièrement crédités, journalise. Pas appelable directement par le logiciel.
create or replace function fg.avoir_sur_lignes(p_facture bigint, p_lignes bigint[], p_date date, p_motif text) returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare f fg.factures%rowtype; aid bigint; nb int; cibles bigint[]; af bigint;
begin
  select * into f from fg.factures where id = p_facture;
  insert into fg.factures (numero, nature, societe_id, tiers_id, client, date_facture, date_echeance, regime_tva, mention_tva, cmr_jointes,
                           total_ht, total_tva, total_ttc, facture_origine_id, motif)
  values (fg.numero_facture(), 'AVOIR', f.societe_id, f.tiers_id, f.client, p_date, p_date, f.regime_tva, f.mention_tva, false,
          0, 0, 0, p_facture, trim(p_motif))
  returning id into aid;
  perform fg.exiger_date_chronologique(aid, p_date);
  insert into fg.factures_lignes (facture_id, ordre, dossier_id, dossier_numero, detail, article_code, libelle, quantite, prix_unitaire,
                                  montant_ht, taux_tva, compte_vente, ligne_origine_id)
  select aid, ordre, dossier_id, dossier_numero, detail, article_code, libelle, -quantite, prix_unitaire, -montant_ht, taux_tva, compte_vente, id
  from fg.factures_lignes where facture_id = p_facture and id = any(p_lignes) order by ordre, id;
  get diagnostics nb = row_count;
  if nb = 0 then raise exception using errcode = 'FG015', message = 'Il n''y a rien à créditer sur cette facture.'; end if;
  perform fg.facture_totaliser(aid);
  -- Dossiers dont toutes les lignes de cette facture sont maintenant créditées : ils reviennent « à facturer ».
  select coalesce(array_agg(distinct l.dossier_id), '{}') into cibles
    from fg.factures_lignes l
   where l.facture_id = p_facture and l.id = any(p_lignes) and l.dossier_id is not null
     and not exists (select 1 from fg.factures_lignes r where r.facture_id = p_facture and r.dossier_id = l.dossier_id
                                                      and not fg.ligne_facture_creditee(r.id));
  perform 1 from fg.dossiers where id = any(cibles) order by id for update;
  -- Le dossier rouvert reprend le statut « à facturer » s'il en existe un (paramétrage), sinon le statut « livré ».
  select id into af from fg.statuts where a_facturer and actif order by ordre limit 1;
  if af is null then select id into af from fg.statuts where marque_livre and actif order by ordre limit 1; end if;
  -- Seul le dossier encore rattaché à CETTE facture est rouvert (jamais un dossier déjà refacturé ailleurs).
  update fg.dossiers set facture_le = null, verrouille = false, facture_id = null where id = any(cibles) and facture_id = p_facture;
  if af is not null then
    with maj as (
      update fg.dossiers set statut_id = af where id = any(cibles) and facture_id is null and livre_le is not null
                                             and statut_id is distinct from af returning id)
    insert into fg.dossiers_statuts (dossier_id, statut_id, origine, par)
    select id, af, 'AUTOMATIQUE', fg.utilisateur_courant() from maj;
  end if;
  perform fg.ecrire_journal('factures', aid, 'AVOIR',
    (select format('Avoir %s sur la facture %s — %s € TTC — %s', numero, f.numero, total_ttc, motif) from fg.factures where id = aid), null);
  return aid;
end $$;
revoke execute on function fg.avoir_sur_lignes(bigint, bigint[], date, text) from fg_app;

-- Contrôles communs : droit, facture, motif.
create or replace function fg.controler_avoir(p_facture bigint, p_motif text) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare n text;
begin
  perform fg.exiger('factures.avoir', 'Vous n''avez pas le droit de faire un avoir.');
  select nature into n from fg.factures where id = p_facture for update;  -- deux avoirs en même temps : l'un attend l'autre
  if not found or n <> 'FACTURE' then
    raise exception using errcode = 'FG010', message = 'Un avoir se fait sur une facture.';
  end if;
  if nullif(trim(p_motif), '') is null then
    raise exception using errcode = 'FG010', message = 'Indiquez le motif de l''avoir.';
  end if;
end $$;
revoke execute on function fg.controler_avoir(bigint, text) from fg_app;

-- Avoir par dossier (comme avant) : crédite les lignes pas encore créditées des dossiers choisis ; sans liste, tout ce
-- qui reste de la facture (dossiers et lignes sans dossier).
create or replace function fg.emettre_avoir(p_facture bigint, p_dossiers bigint[], p_date date, p_motif text) returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare lignes bigint[]; deja text;
begin
  perform fg.controler_avoir(p_facture, p_motif);
  if p_dossiers is not null then
    if not exists (select 1 from fg.factures_lignes where facture_id = p_facture and dossier_id = any(p_dossiers)) then
      raise exception using errcode = 'FG010', message = 'Aucun dossier de cette facture n''est choisi.';
    end if;
    -- Un dossier choisi dont tout est déjà crédité : refus (rien n'est fait deux fois).
    select string_agg(distinct l.dossier_numero, ', ') into deja from fg.factures_lignes l
     where l.facture_id = p_facture and l.dossier_id = any(p_dossiers)
       and not exists (select 1 from fg.factures_lignes r where r.facture_id = p_facture and r.dossier_id = l.dossier_id
                                                        and not fg.ligne_facture_creditee(r.id));
    if deja is not null then
      raise exception using errcode = 'FG015', message = format('Un avoir a déjà été fait pour : %s.', deja);
    end if;
  end if;
  select coalesce(array_agg(id), '{}') into lignes from fg.factures_lignes
   where facture_id = p_facture and (p_dossiers is null or dossier_id = any(p_dossiers)) and not fg.ligne_facture_creditee(id);
  return fg.avoir_sur_lignes(p_facture, lignes, p_date, p_motif);
end $$;

-- n°31 : avoir sur des lignes choisies.
create or replace function fg.emettre_avoir_lignes(p_facture bigint, p_lignes bigint[], p_date date, p_motif text) returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare deja text;
begin
  perform fg.controler_avoir(p_facture, p_motif);
  if coalesce(cardinality(p_lignes), 0) = 0
     or exists (select 1 from unnest(p_lignes) i where not exists (select 1 from fg.factures_lignes where id = i and facture_id = p_facture)) then
    raise exception using errcode = 'FG010', message = 'Choisissez les lignes de cette facture à créditer.';
  end if;
  select string_agg(format('%s %s', coalesce(dossier_numero, ''), libelle), ', ' order by ordre) into deja
    from fg.factures_lignes where id = any(p_lignes) and fg.ligne_facture_creditee(id);
  if deja is not null then
    raise exception using errcode = 'FG015', message = format('Un avoir a déjà été fait pour : %s.', trim(deja));
  end if;
  return fg.avoir_sur_lignes(p_facture, p_lignes, p_date, p_motif);
end $$;
grant execute on function fg.emettre_avoir_lignes(bigint, bigint[], date, text) to fg_app;

-- ---------------------------------------------------------------------------------------------- n°32

create table if not exists fg.cmr_anomalies (
  id bigint generated always as identity primary key,
  dossier_id bigint not null unique references fg.dossiers on delete cascade,
  texte text not null,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);
call fg.equiper_table('fg.cmr_anomalies', 'dossiers.modifier', 'dossiers.modifier', 'dossiers.modifier');

-- Note l'anomalie d'un lot (texte vide : l'efface). Une seule anomalie par lot : la dernière lecture.
create or replace function fg.noter_anomalie_cmr(p_dossier bigint, p_texte text) returns void
language plpgsql set search_path = fg, pg_temp as $$
begin
  if nullif(trim(p_texte), '') is null then
    delete from fg.cmr_anomalies where dossier_id = p_dossier;
  else
    insert into fg.cmr_anomalies (dossier_id, texte) values (p_dossier, trim(p_texte))
    on conflict (dossier_id) do update set texte = excluded.texte;
  end if;
end $$;
grant execute on function fg.noter_anomalie_cmr(bigint, text) to fg_app;

-- Seuil d'encre réglable (en pour mille de la surface de la case) au-delà duquel une case est jugée signée.
insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('cmr.seuil_signature', '3', 'CMR scannées : encre minimale (pour mille de la case) pour juger une case 22 ou 24 signée', 'Exploitation')
on conflict (cle) do nothing;
