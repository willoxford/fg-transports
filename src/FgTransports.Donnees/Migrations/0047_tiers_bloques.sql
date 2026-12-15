-- 1.41.0 — Tiers bloqués (demande de Ludovic, 15/12/2026) :
--  * bloquer ou débloquer une fiche tiers est un droit à part (« tiers.bloquer »), donné par défaut à la Compta et au
--    Secrétariat (l'administrateur a tous les droits) ; réglable par type de compte comme les autres droits ;
--  * un tiers bloqué ne peut pas être pris dans un dossier (donneur d'ordre, expéditeur, destinataire, enlèvement ou
--    livraison par) : la base le refuse avec le motif du blocage. Un dossier qui l'avait déjà reste modifiable.

insert into fg.droits (code, libelle, ecran, ordre) values
  ('tiers.bloquer', 'Bloquer ou débloquer un tiers', 'Tiers', 55)
on conflict (code) do nothing;

insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, 'tiers.bloquer' from fg.types_compte t
where t.nom in ('Compta', 'Secrétariat')
on conflict do nothing;

-- ------------------------------------------------------------------ la case « Bloqué » de la fiche
create or replace function fg.tiers_blocage_droit() returns trigger
language plpgsql as $$
begin
  if fg.en_reprise() or session_user <> 'fg_app' or current_setting('fg.fusion_tiers', true) = 'on' then return new; end if;
  if (tg_op = 'INSERT' and (new.bloque or new.motif_blocage is not null))
     or (tg_op = 'UPDATE' and (new.bloque, new.motif_blocage) is distinct from (old.bloque, old.motif_blocage)) then
    if not fg.a_droit('tiers.bloquer') then
      raise exception using errcode = 'FG001',
        message = 'Seules la Compta et le Secrétariat peuvent bloquer ou débloquer un tiers (droit « Bloquer ou débloquer un tiers »).';
    end if;
  end if;
  return new;
end $$;
drop trigger if exists b_blocage_droit on fg.tiers;
create trigger b_blocage_droit before insert or update on fg.tiers
  for each row execute function fg.tiers_blocage_droit();

-- ------------------------------------------------------------------ un tiers bloqué n'entre pas dans un dossier
create or replace function fg.tiers_bloque_message(p_tiers bigint) returns text
language sql stable security definer set search_path = fg, pg_temp as $$
  select format('Le tiers %s (%s) est bloqué%s : il ne peut pas être pris dans un dossier. Voyez avec la Compta ou le Secrétariat.',
                t.code, t.raison_sociale, coalesce(' (' || nullif(btrim(t.motif_blocage), '') || ')', ''))
  from fg.tiers t where t.id = p_tiers and t.bloque
$$;
revoke execute on function fg.tiers_bloque_message(bigint) from public;
grant execute on function fg.tiers_bloque_message(bigint) to fg_app;

create or replace function fg.dossier_tiers_bloques() returns trigger
language plpgsql as $$
declare m text;
begin
  if fg.en_reprise() then return new; end if;
  if tg_op = 'INSERT' or new.donneur_ordre_id is distinct from old.donneur_ordre_id then
    m := fg.tiers_bloque_message(new.donneur_ordre_id); if m is not null then raise exception using errcode = 'FG001', message = m; end if;
  end if;
  if tg_op = 'INSERT' or new.expediteur_id is distinct from old.expediteur_id then
    m := fg.tiers_bloque_message(new.expediteur_id); if m is not null then raise exception using errcode = 'FG001', message = m; end if;
  end if;
  if tg_op = 'INSERT' or new.destinataire_id is distinct from old.destinataire_id then
    m := fg.tiers_bloque_message(new.destinataire_id); if m is not null then raise exception using errcode = 'FG001', message = m; end if;
  end if;
  if tg_op = 'INSERT' or new.enlevement_par_id is distinct from old.enlevement_par_id then
    m := fg.tiers_bloque_message(new.enlevement_par_id); if m is not null then raise exception using errcode = 'FG001', message = m; end if;
  end if;
  if tg_op = 'INSERT' or new.livraison_par_id is distinct from old.livraison_par_id then
    m := fg.tiers_bloque_message(new.livraison_par_id); if m is not null then raise exception using errcode = 'FG001', message = m; end if;
  end if;
  return new;
end $$;
drop trigger if exists b_tiers_bloques on fg.dossiers;
create trigger b_tiers_bloques before insert or update of donneur_ordre_id, expediteur_id, destinataire_id, enlevement_par_id, livraison_par_id
  on fg.dossiers for each row execute function fg.dossier_tiers_bloques();

-- ------------------------------------------------------------------ fusion de doublons : rien ne se perd en silence
-- (nombreux doublons dans les tiers de Winfret) : un tiers bloqué le reste après fusion, ses identifiants, comptes
-- comptables (411/401) et coordonnées complètent la fiche gardée quand elle ne les a pas.
CREATE OR REPLACE FUNCTION fg.fusionner_tiers(p_conserve bigint, p_absorbe bigint)
 RETURNS TABLE(table_nom text, lignes bigint)
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'fg', 'pg_temp'
AS $function$
declare
  fk record; n bigint; conserve fg.tiers%rowtype; absorbe fg.tiers%rowtype; bilan jsonb := '{}'; doublons text;
begin
  if session_user = 'fg_app' and not fg.a_droit('tiers.fusionner') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de fusionner des tiers.';
  end if;
  if p_conserve = p_absorbe then
    raise exception using errcode = 'FG010', message = 'On ne peut pas fusionner un tiers avec lui-même.';
  end if;
  perform set_config('fg.fusion_tiers', 'on', true);
  select * into conserve from fg.tiers where id = p_conserve for update;
  select * into absorbe from fg.tiers where id = p_absorbe for update;
  if conserve.id is null or absorbe.id is null then
    raise exception using errcode = 'FG010', message = 'Tiers introuvable.';
  end if;
  if conserve.fusionne_dans_id is not null then
    raise exception using errcode = 'FG010', message = format('Le tiers %s a déjà été fusionné : choisissez le tiers qui l''a absorbé.', conserve.code);
  end if;

  -- Un seul RIB par défaut par tiers : celui du tiers conservé l'emporte.
  if exists (select 1 from fg.tiers_rib where tiers_id = p_conserve and par_defaut) then
    update fg.tiers_rib set par_defaut = false where tiers_id = p_absorbe and par_defaut;
  end if;

  -- Ce qui ne peut exister qu'une fois par tiers.
  delete from fg.hausses_gasoil_tiers a where a.tiers_id = p_absorbe
     and exists (select 1 from fg.hausses_gasoil_tiers c where c.hausse_id = a.hausse_id and c.tiers_id = p_conserve);
  select string_agg(a.numero, ', ' order by a.numero) into doublons
    from fg.factures_fournisseurs a join fg.factures_fournisseurs c on c.numero = a.numero and c.tiers_id = p_conserve
   where a.tiers_id = p_absorbe;
  if doublons is not null then
    raise exception using errcode = 'FG015',
      message = format('Les deux tiers ont chacun une facture fournisseur portant le même numéro (%s) : corrigez-en une avant de fusionner.', doublons);
  end if;
  select string_agg(distinct d.numero, ', ') into doublons
    from fg.factures_fournisseurs_dossiers a
    join fg.factures_fournisseurs_dossiers c on c.dossier_id = a.dossier_id and c.tiers_id = p_conserve
    join fg.dossiers d on d.id = a.dossier_id
   where a.tiers_id = p_absorbe;
  if doublons is not null then
    raise exception using errcode = 'FG015',
      message = format('Ces dossiers sont rattachés à une facture de chacun des deux tiers (%s) : corrigez les factures fournisseurs avant de fusionner.', doublons);
  end if;

  for fk in
    select c.conrelid::regclass as tbl, a.attname as col, cl.relname as nom
      from pg_constraint c
      join pg_class cl on cl.oid = c.conrelid
      join pg_attribute a on a.attrelid = c.conrelid and a.attnum = c.conkey[1]
     where c.contype = 'f' and c.confrelid = 'fg.tiers'::regclass and array_length(c.conkey, 1) = 1
       and not (c.conrelid = 'fg.tiers'::regclass and a.attname = 'fusionne_dans_id')
  loop
    execute format('update %s set %I = $1 where %I = $2', fk.tbl, fk.col, fk.col) using p_conserve, p_absorbe;
    get diagnostics n = row_count;
    if n > 0 then
      bilan := bilan || jsonb_build_object(fk.nom || '.' || fk.col, n);
      table_nom := fk.nom || '.' || fk.col; lignes := n; return next;
    end if;
  end loop;

  -- Les documents joints à la fiche suivent.
  update fg.documents set objet_id = p_conserve where objet_type = 'tiers' and objet_id = p_absorbe;
  get diagnostics n = row_count;
  if n > 0 then
    bilan := bilan || jsonb_build_object('documents', n);
    table_nom := 'documents'; lignes := n; return next;
  end if;

  -- Les tiers qui avaient déjà été fusionnés dans l'absorbé pointent désormais vers le conservé.
  update fg.tiers set fusionne_dans_id = p_conserve where fusionne_dans_id = p_absorbe;

  update fg.tiers set
    est_donneur_ordre = conserve.est_donneur_ordre or absorbe.est_donneur_ordre,
    est_sous_traitant = conserve.est_sous_traitant or absorbe.est_sous_traitant,
    est_chauffeur = conserve.est_chauffeur or absorbe.est_chauffeur,
    est_correspondant = conserve.est_correspondant or absorbe.est_correspondant,
    est_agence = conserve.est_agence or absorbe.est_agence,
    soumis_hausse_gasoil = conserve.soumis_hausse_gasoil or absorbe.soumis_hausse_gasoil,
    -- 1.41.0 : rien ne se perd en silence. Un blocage reste (motif repris), les identifiants, comptes comptables et
    -- coordonnées vides sont complétés par l'absorbé ; deux comptes clients différents : l'ancien est noté au mémo.
    bloque = conserve.bloque or absorbe.bloque,
    motif_blocage = case when absorbe.bloque and not conserve.bloque then absorbe.motif_blocage
                         when absorbe.bloque and conserve.bloque and absorbe.motif_blocage is not null
                              and absorbe.motif_blocage is distinct from conserve.motif_blocage
                         then concat_ws(' / ', conserve.motif_blocage, absorbe.motif_blocage)
                         else conserve.motif_blocage end,
    siren = coalesce(nullif(btrim(conserve.siren), ''), absorbe.siren),
    tva_intra = coalesce(nullif(btrim(conserve.tva_intra), ''), absorbe.tva_intra),
    compte_general_client = coalesce(nullif(btrim(conserve.compte_general_client), ''), absorbe.compte_general_client),
    compte_auxiliaire_client = coalesce(nullif(btrim(conserve.compte_auxiliaire_client), ''), absorbe.compte_auxiliaire_client),
    compte_general_fournisseur = coalesce(nullif(btrim(conserve.compte_general_fournisseur), ''), absorbe.compte_general_fournisseur),
    compte_auxiliaire_fournisseur = coalesce(nullif(btrim(conserve.compte_auxiliaire_fournisseur), ''), absorbe.compte_auxiliaire_fournisseur),
    telephone = coalesce(nullif(btrim(conserve.telephone), ''), absorbe.telephone),
    portable = coalesce(nullif(btrim(conserve.portable), ''), absorbe.portable),
    fax = coalesce(nullif(btrim(conserve.fax), ''), absorbe.fax),
    email = coalesce(nullif(btrim(conserve.email), ''), absorbe.email),
    email_facturation = coalesce(nullif(btrim(conserve.email_facturation), ''), absorbe.email_facturation),
    memo_interne = concat_ws(E'\n', nullif(btrim(conserve.memo_interne), ''),
      case when nullif(btrim(absorbe.compte_auxiliaire_client), '') is not null and nullif(btrim(conserve.compte_auxiliaire_client), '') is not null
                and btrim(absorbe.compte_auxiliaire_client) <> btrim(conserve.compte_auxiliaire_client)
           then format('Compte client de %s (fusionné) : %s', absorbe.code, absorbe.compte_auxiliaire_client) end,
      case when nullif(btrim(absorbe.compte_auxiliaire_fournisseur), '') is not null and nullif(btrim(conserve.compte_auxiliaire_fournisseur), '') is not null
                and btrim(absorbe.compte_auxiliaire_fournisseur) <> btrim(conserve.compte_auxiliaire_fournisseur)
           then format('Compte fournisseur de %s (fusionné) : %s', absorbe.code, absorbe.compte_auxiliaire_fournisseur) end,
      case when nullif(btrim(absorbe.memo_interne), '') is not null and absorbe.memo_interne is distinct from conserve.memo_interne
           then format('Mémo de %s (fusionné) : %s', absorbe.code, absorbe.memo_interne) end)
  where id = p_conserve;
  -- Les lignes de hausse gasoil des dossiers repris sont recalculées avec les hausses du tiers conservé.
  perform fg.gasoil_recalculer_dossier(id) from fg.dossiers
   where donneur_ordre_id = p_conserve and facture_le is null and not verrouille;

  update fg.tiers set actif = false, fusionne_dans_id = p_conserve where id = p_absorbe;

  perform fg.ecrire_journal('tiers', p_conserve, 'FUSION',
    format('Fusion : %s (%s) absorbé dans %s (%s)', absorbe.code, absorbe.raison_sociale, conserve.code, conserve.raison_sociale),
    jsonb_build_object('conserve_id', p_conserve, 'absorbe_id', p_absorbe, 'absorbe_code', absorbe.code, 'rattachements', bilan));
  perform set_config('fg.fusion_tiers', 'off', true);
end $function$;
