-- =====================================================================================================
-- FG Transports — 0019 — Audit de nuit (version 1.12.0) : corrections de règles métier.
-- Facturation : avoirs (verrou, lignes sans dossier, imputation sur la facture d'origine), règlements (verrou),
--   date de facture dans le futur, sortie de litige des factures fournisseurs.
-- Exploitation : statut d'un dossier facturé, groupage/dégroupage, livraison cachée en transbordement,
--   fusion de tiers, tranches de grille en double, fuseau horaire.
-- =====================================================================================================

-- ---------------------------------------------------------------------- fuseau horaire
-- Les dates « du jour » (échéances, dates de facture, statistiques) sont celles de la France, quel que soit le serveur.
do $$
begin
  execute format('alter database %I set timezone = %L', current_database(), 'Europe/Paris');
exception when insufficient_privilege then
  raise notice 'Fuseau horaire non réglé (droits insuffisants).';
end $$;
set timezone = 'Europe/Paris';

insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('facture.jours_avance_max', '0', 'Facturation : nombre de jours dans le futur autorisés pour la date d''une facture ou d''un avoir (0 = pas de date future)', 'Facturation')
on conflict (cle) do nothing;


-- ---------------------------------------------------------------------- facturation client
create or replace function fg.exiger_date_chronologique(p_facture bigint, p_date date) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare derniere date;
begin
  if p_date is null then
    raise exception using errcode = 'FG010', message = 'Indiquez la date de la facture.';
  end if;
  -- Une date dans le futur bloquerait toutes les factures suivantes (numérotation chronologique).
  if p_date > current_date + coalesce(nullif(fg.parametre('facture.jours_avance_max', '0'), '')::int, 0) then
    raise exception using errcode = 'FG015',
      message = format('La date (%s) est dans le futur : une facture se date au plus tard aujourd''hui.', to_char(p_date, 'DD/MM/YYYY'));
  end if;
  select max(date_facture) into derniere from fg.factures where id <> p_facture;
  if derniere is not null and p_date < derniere then
    raise exception using errcode = 'FG015',
      message = format('La date (%s) est antérieure à celle de la dernière facture émise (%s) : la numérotation doit rester chronologique.',
                       to_char(p_date, 'DD/MM/YYYY'), to_char(derniere, 'DD/MM/YYYY'));
  end if;
end $$;

-- Avoir : verrou sur la facture (pas de double avoir), lignes sans dossier comprises dans l'avoir total, avoir vide refusé.
create or replace function fg.emettre_avoir(p_facture bigint, p_dossiers bigint[], p_date date, p_motif text) returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare f fg.factures%rowtype; aid bigint; nb int; deja text; cibles bigint[]; af bigint;
begin
  perform fg.exiger('factures.avoir', 'Vous n''avez pas le droit de faire un avoir.');
  select * into f from fg.factures where id = p_facture for update;  -- deux avoirs en même temps : l'un attend l'autre
  if not found or f.nature <> 'FACTURE' then
    raise exception using errcode = 'FG010', message = 'Un avoir se fait sur une facture.';
  end if;
  if nullif(trim(p_motif), '') is null then
    raise exception using errcode = 'FG010', message = 'Indiquez le motif de l''avoir.';
  end if;
  select array_agg(distinct dossier_id) into cibles from fg.factures_lignes
  where facture_id = p_facture and (p_dossiers is null or dossier_id = any(p_dossiers));
  if cibles is null then raise exception using errcode = 'FG010', message = 'Aucun dossier de cette facture n''est choisi.'; end if;
  perform 1 from fg.dossiers where id = any(cibles) order by id for update;
  select string_agg(distinct coalesce(l.dossier_numero, 'lignes sans dossier'), ', ') into deja
  from fg.factures_lignes l join fg.factures a on a.id = l.facture_id
  where a.facture_origine_id = p_facture and (l.dossier_id = any(cibles) or (p_dossiers is null and l.dossier_id is null));
  if deja is not null then
    raise exception using errcode = 'FG015', message = format('Un avoir a déjà été fait pour : %s.', deja);
  end if;
  insert into fg.factures (numero, nature, societe_id, tiers_id, client, date_facture, date_echeance, regime_tva, mention_tva, cmr_jointes,
                           total_ht, total_tva, total_ttc, facture_origine_id, motif)
  values (fg.prochain_numero('FACTURE'), 'AVOIR', f.societe_id, f.tiers_id, f.client, p_date, p_date, f.regime_tva, f.mention_tva, false,
          0, 0, 0, p_facture, trim(p_motif))
  returning id into aid;
  perform fg.exiger_date_chronologique(aid, p_date);
  insert into fg.factures_lignes (facture_id, ordre, dossier_id, dossier_numero, detail, article_code, libelle, quantite, prix_unitaire, montant_ht, taux_tva, compte_vente)
  select aid, ordre, dossier_id, dossier_numero, detail, article_code, libelle, -quantite, prix_unitaire, -montant_ht, taux_tva, compte_vente
  from fg.factures_lignes where facture_id = p_facture and (dossier_id = any(cibles) or (p_dossiers is null and dossier_id is null)) order by ordre;
  get diagnostics nb = row_count;
  if nb = 0 then raise exception using errcode = 'FG015', message = 'Il n''y a rien à créditer sur cette facture.'; end if;
  perform fg.facture_totaliser(aid);
  select id into af from fg.statuts where a_facturer and actif order by ordre limit 1;
  update fg.dossiers set facture_le = null, verrouille = false, facture_id = null, statut_id = coalesce(af, statut_id) where id = any(cibles);
  if af is not null then
    insert into fg.dossiers_statuts (dossier_id, statut_id, origine, par)
    select x, af, 'AUTOMATIQUE', fg.utilisateur_courant() from unnest(cibles) x;
  end if;
  perform fg.ecrire_journal('factures', aid, 'AVOIR',
    (select format('Avoir %s sur la facture %s — %s € TTC — %s', numero, f.numero, total_ttc, motif) from fg.factures where id = aid), null);
  return aid;
end $$;

-- Un avoir vient en déduction de sa facture d'origine : la facture n'est plus due (ni relancée) pour la part créditée,
-- et l'avoir lui-même n'a plus de reste. Si la facture était déjà payée, son reste devient négatif (somme due au client).
create or replace view fg.v_factures_suivi with (security_invoker = true) as
select f.id, f.numero, f.nature, f.tiers_id, t.code as tiers_code, f.client->>'nom' as tiers_nom, f.client->>'email' as email,
       f.date_facture, f.date_echeance, f.total_ht, f.total_tva, f.total_ttc, f.regime_tva, f.cmr_jointes,
       f.envoyee_le, f.relance1_le, f.relance2_le, f.relance3_le, f.relance4_le, f.exportee_le, f.facture_origine_id,
       (select numero from fg.factures o where o.id = f.facture_origine_id) as facture_origine,
       coalesce((select sum(montant) from fg.reglements_affectations a where a.facture_id = f.id), 0) as regle,
       case when f.nature = 'AVOIR' and f.facture_origine_id is not null
            then - coalesce((select sum(montant) from fg.reglements_affectations a where a.facture_id = f.id), 0)
            else f.total_ttc - coalesce((select sum(montant) from fg.reglements_affectations a where a.facture_id = f.id), 0)
                 + coalesce((select sum(av.total_ttc) from fg.factures av where av.facture_origine_id = f.id), 0) end as reste,
       (select max(r.date_reglement) from fg.reglements_affectations a join fg.reglements r on r.id = a.reglement_id where a.facture_id = f.id) as dernier_reglement,
       (select count(distinct dossier_id) from fg.factures_lignes l where l.facture_id = f.id) as nb_dossiers,
       f.version, f.cree_le,
       coalesce((select sum(av.total_ttc) from fg.factures av where av.facture_origine_id = f.id), 0) as avoirs
from fg.factures f join fg.tiers t on t.id = f.tiers_id;

create or replace function fg.enregistrer_reglement(p_tiers bigint, p_date date, p_mode bigint, p_montant numeric, p_reference text,
                                         p_commentaire text, p_affectations jsonb) returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare rid bigint; a record; total numeric := 0; reste numeric;
begin
  perform fg.exiger('reglements.saisir', 'Vous n''avez pas le droit de saisir des règlements.');
  if p_montant is null or p_montant <= 0 then raise exception using errcode = 'FG010', message = 'Le montant du règlement doit être positif.'; end if;
  perform 1 from fg.factures
   where id in (select (x->>'facture_id')::bigint from jsonb_array_elements(coalesce(p_affectations, '[]')) x)
   order by id for update;  -- deux règlements pointés en même temps sur la même facture : l'un attend l'autre
  insert into fg.reglements (tiers_id, date_reglement, mode_reglement_id, montant, reference, commentaire)
  values (p_tiers, p_date, p_mode, p_montant, nullif(trim(p_reference), ''), nullif(trim(p_commentaire), '')) returning id into rid;
  for a in select (x->>'facture_id')::bigint as facture_id, (x->>'montant')::numeric as montant from jsonb_array_elements(coalesce(p_affectations, '[]')) x loop
    if a.montant = 0 then continue; end if;
    select v.reste into reste from fg.v_factures_suivi v where v.id = a.facture_id and v.tiers_id = p_tiers;
    if reste is null then raise exception using errcode = 'FG010', message = 'Une des factures n''est pas à ce client.'; end if;
    if abs(a.montant) > abs(reste) or sign(a.montant) <> sign(reste) then
      raise exception using errcode = 'FG015', message = format('Le montant pointé (%s €) dépasse le reste dû de la facture (%s €).', a.montant, reste);
    end if;
    insert into fg.reglements_affectations (reglement_id, facture_id, montant) values (rid, a.facture_id, a.montant);
    total := total + a.montant;
  end loop;
  if total > p_montant then
    raise exception using errcode = 'FG015', message = format('Vous avez pointé %s € pour un règlement de %s €.', total, p_montant);
  end if;
  return rid;
end $$;

-- ---------------------------------------------------------------------- facturation fournisseur
-- Une facture validée, payée ou exportée ne se modifie pas, même en litige.
create or replace function fg.enregistrer_facture_fournisseur(p_id bigint, p_version int, p_tiers bigint, p_numero text, p_date date, p_echeance date,
                                                   p_ht numeric, p_tva numeric, p_commentaire text, p_dossiers bigint[]) returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare f fg.factures_fournisseurs%rowtype; fid bigint; autre text;
begin
  perform fg.exiger('fournisseurs.saisir', 'Vous n''avez pas le droit de saisir les factures des sous-traitants.');
  if nullif(trim(p_numero), '') is null then raise exception using errcode = 'FG010', message = 'Indiquez le numéro de la facture.'; end if;
  if p_date is null then raise exception using errcode = 'FG010', message = 'Indiquez la date de la facture.'; end if;
  if p_ht is null then raise exception using errcode = 'FG010', message = 'Indiquez le montant HT.'; end if;
  if coalesce(array_length(p_dossiers, 1), 0) = 0 then
    raise exception using errcode = 'FG010', message = 'Rattachez la facture à au moins un dossier.';
  end if;
  if not exists (select 1 from fg.tiers where id = p_tiers) then raise exception using errcode = 'FG010', message = 'Sous-traitant introuvable.'; end if;

  if p_id is null then
    insert into fg.factures_fournisseurs (tiers_id, numero, date_facture, date_echeance, montant_ht, montant_tva, commentaire)
    values (p_tiers, trim(p_numero), p_date, p_echeance, round(p_ht, 2), round(coalesce(p_tva, 0), 2), nullif(trim(p_commentaire), ''))
    returning id into fid;
  else
    select * into f from fg.factures_fournisseurs where id = p_id for update;
    if not found then raise exception using errcode = 'FG010', message = 'Facture introuvable.'; end if;
    perform fg.verifier_version_fournisseur(f, p_version);
    if f.etat not in ('RECUE', 'LITIGE') or f.validee_le is not null or f.exportee_le is not null then
      raise exception using errcode = 'FG015',
        message = format('La facture %s a été validée, payée ou exportée en comptabilité : elle ne se modifie plus ici.', f.numero);
    end if;
    update fg.factures_fournisseurs set tiers_id = p_tiers, numero = trim(p_numero), date_facture = p_date, date_echeance = p_echeance,
      montant_ht = round(p_ht, 2), montant_tva = round(coalesce(p_tva, 0), 2), commentaire = nullif(trim(p_commentaire), '')
    where id = p_id;
    fid := p_id;
    delete from fg.factures_fournisseurs_dossiers where facture_fournisseur_id = fid;
  end if;

  select string_agg(d.numero || ' (facture ' || ff.numero || ')', ', ') into autre
  from fg.factures_fournisseurs_dossiers l join fg.dossiers d on d.id = l.dossier_id join fg.factures_fournisseurs ff on ff.id = l.facture_fournisseur_id
  where l.tiers_id = p_tiers and l.dossier_id = any(p_dossiers);
  if autre is not null then
    raise exception using errcode = 'FG015', message = format('Déjà rattaché à une autre facture de ce sous-traitant : %s.', autre);
  end if;
  insert into fg.factures_fournisseurs_dossiers (facture_fournisseur_id, dossier_id, tiers_id)
  select distinct fid, x, p_tiers from unnest(p_dossiers) x;

  perform fg.ecrire_journal('factures_fournisseurs', fid, case when p_id is null then 'RECEPTION' else 'MODIFICATION' end,
    (select format('Facture %s de %s — %s € HT — %s dossier(s)', f2.numero, t.code, f2.montant_ht, array_length(p_dossiers, 1))
     from fg.factures_fournisseurs f2 join fg.tiers t on t.id = f2.tiers_id where f2.id = fid), null);
  return fid;
exception when unique_violation then
  raise exception using errcode = 'FG015', message = format('Une facture n° %s de ce sous-traitant est déjà enregistrée.', trim(p_numero));
end $$;

create or replace function fg.changer_etat_facture_fournisseur(p_id bigint, p_version int, p_etat text, p_commentaire text, p_date date default current_date)
returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare f fg.factures_fournisseurs%rowtype; attendu numeric; fin text := p_etat; com text := nullif(trim(p_commentaire), '');
begin
  select * into f from fg.factures_fournisseurs where id = p_id for update;
  if not found then raise exception using errcode = 'FG010', message = 'Facture introuvable.'; end if;
  perform fg.verifier_version_fournisseur(f, p_version);
  attendu := fg.attendu_facture_fournisseur(p_id);
  case p_etat
    when 'VALIDEE' then
      perform fg.exiger('fournisseurs.valider', 'Vous n''avez pas le droit de valider les factures des sous-traitants (bon pour paiement).');
      if f.etat <> 'RECUE' then
        raise exception using errcode = 'FG015', message = 'Seule une facture reçue (ou en écart) peut être validée.';
      end if;
      if f.montant_ht <> attendu and com is null then
        raise exception using errcode = 'FG015',
          message = format('Écart de %s € entre la facture et le prix d''achat : indiquez pourquoi vous la validez quand même.', f.montant_ht - attendu);
      end if;
      update fg.factures_fournisseurs set etat = 'VALIDEE', validee_par = fg.utilisateur_courant(), validee_le = now(),
        commentaire = coalesce(com, commentaire) where id = p_id;
    when 'PAYEE' then
      perform fg.exiger('fournisseurs.payer', 'Vous n''avez pas le droit de noter les factures payées.');
      if f.etat <> 'VALIDEE' then
        raise exception using errcode = 'FG015', message = 'Une facture doit être validée (bon pour paiement) avant d''être payée.';
      end if;
      update fg.factures_fournisseurs set etat = 'PAYEE', payee_le = coalesce(p_date, current_date), commentaire = coalesce(com, commentaire) where id = p_id;
    when 'LITIGE' then
      perform fg.exiger('fournisseurs.saisir', 'Vous n''avez pas le droit de modifier les factures des sous-traitants.');
      if f.etat = 'LITIGE' then raise exception using errcode = 'FG015', message = 'La facture est déjà en litige.'; end if;
      if com is null then raise exception using errcode = 'FG010', message = 'Indiquez le motif du litige.'; end if;
      update fg.factures_fournisseurs set etat = 'LITIGE', etat_avant_litige = f.etat, commentaire = com where id = p_id;
    when 'RECUE' then
      if f.etat = 'LITIGE' then
        -- Sortie de litige : la facture retrouve l'état qu'elle avait (une facture validée ou payée le reste).
        perform fg.exiger('fournisseurs.saisir', 'Vous n''avez pas le droit de modifier les factures des sous-traitants.');
        fin := case when f.etat_avant_litige in ('VALIDEE', 'PAYEE') then f.etat_avant_litige else 'RECUE' end;
        update fg.factures_fournisseurs set etat = fin, etat_avant_litige = null, commentaire = coalesce(com, commentaire) where id = p_id;
      elsif f.etat in ('VALIDEE', 'PAYEE') then
        perform fg.exiger('fournisseurs.valider', 'Vous n''avez pas le droit d''annuler une validation.');
        if f.exportee_le is not null then
          raise exception using errcode = 'FG015', message = 'Cette facture a déjà été exportée en comptabilité : corrigez-la dans EBP.';
        end if;
        update fg.factures_fournisseurs set etat = 'RECUE', validee_par = null, validee_le = null, payee_le = null,
          commentaire = coalesce(com, commentaire) where id = p_id;
      else
        raise exception using errcode = 'FG015', message = 'La facture est déjà « reçue ».';
      end if;
    else raise exception using errcode = 'FG010', message = 'État inconnu : ' || p_etat;
  end case;
  perform fg.ecrire_journal('factures_fournisseurs', p_id, 'ETAT_' || fin,
    format('Facture %s : %s → %s%s', f.numero, f.etat, fin, coalesce(' — ' || com, '')), null);
end $$;

create or replace function fg.supprimer_facture_fournisseur(p_id bigint, p_version int) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare f fg.factures_fournisseurs%rowtype;
begin
  perform fg.exiger('fournisseurs.saisir', 'Vous n''avez pas le droit de supprimer les factures des sous-traitants.');
  select * into f from fg.factures_fournisseurs where id = p_id for update;
  if not found then return; end if;
  perform fg.verifier_version_fournisseur(f, p_version);
  if f.etat not in ('RECUE', 'LITIGE') or f.validee_le is not null or f.exportee_le is not null then
    raise exception using errcode = 'FG015', message = 'Une facture validée, payée ou exportée ne se supprime pas.';
  end if;
  delete from fg.documents where objet_type = 'factures_fournisseurs' and objet_id = p_id;
  delete from fg.factures_fournisseurs where id = p_id;
  perform fg.ecrire_journal('factures_fournisseurs', p_id, 'SUPPRESSION', format('Facture %s supprimée (lignes de nouveau attendues)', f.numero), null);
end $$;

-- ---------------------------------------------------------------------- exploitation
create or replace function fg.poser_statut(p_dossier bigint, p_statut bigint, p_origine text) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare s fg.statuts%rowtype; d fg.dossiers%rowtype; af bigint;
begin
  select * into s from fg.statuts where id = p_statut;
  select * into d from fg.dossiers where id = p_dossier for update;
  if d.id is null or s.id is null then return; end if;
  -- Dossier facturé : son statut ne bouge plus tout seul (document joint…), et seuls les ayants droit le changent à la main.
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
  update fg.dossiers set statut_id = p_statut,
         livre_le = case when s.marque_livre and livre_le is null then now() else livre_le end
   where id = p_dossier;
  insert into fg.dossiers_statuts (dossier_id, statut_id, origine, par) values (p_dossier, p_statut, p_origine, fg.utilisateur_courant());
  if s.marque_livre and d.facturable and d.facture_le is null then
    select id into af from fg.statuts where a_facturer and actif order by ordre limit 1;
    if af is not null then
      update fg.dossiers set statut_id = af where id = p_dossier;
      insert into fg.dossiers_statuts (dossier_id, statut_id, origine, par) values (p_dossier, af, 'AUTOMATIQUE', fg.utilisateur_courant());
    end if;
  end if;
end $$;

create or replace function fg.grouper(p_groupage bigint, p_etapes bigint[]) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare n int; g fg.groupages%rowtype;
begin
  if session_user = 'fg_app' and not fg.a_droit('groupages.modifier') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de modifier les groupages.';
  end if;
  select * into g from fg.groupages where id = p_groupage for update;
  perform 1 from fg.etapes where id = any(p_etapes) order by id for update;
  if g.cloture then raise exception using errcode = 'FG013', message = format('Le groupage %s est clôturé.', g.numero); end if;
  if exists (select 1 from fg.etapes where id = any(p_etapes) and groupage_id is not null and groupage_id <> p_groupage) then
    raise exception using errcode = 'FG013', message = 'Une des étapes est déjà dans un autre groupage : retirez-la d''abord.';
  end if;
  select coalesce(max(greatest(coalesce(ordre_enlevement, 0), coalesce(ordre_livraison, 0))), 0) into n from fg.etapes where groupage_id = p_groupage;
  update fg.etapes e set groupage_id = p_groupage,
         ordre_enlevement = n + x.rang, ordre_livraison = n + x.rang
    from (select id, row_number() over (order by array_position(p_etapes, id)) as rang from fg.etapes where id = any(p_etapes)) x
   where e.id = x.id and e.groupage_id is null;
  perform fg.recopier_chauffeur(p_groupage);
  perform pg_notify('fg_changements', json_build_object('t', 'groupages', 'id', p_groupage, 'op', 'U')::text);
end $$;

create or replace function fg.degrouper(p_etapes bigint[]) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if session_user = 'fg_app' and not fg.a_droit('groupages.modifier') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de modifier les groupages.';
  end if;
  if exists (select 1 from fg.etapes e join fg.groupages g on g.id = e.groupage_id where e.id = any(p_etapes) and g.cloture) then
    raise exception using errcode = 'FG013', message = 'Le groupage est clôturé : on ne peut plus en retirer d''étape.';
  end if;
  perform 1 from fg.etapes where id = any(p_etapes) order by id for update;
  -- Le chauffeur que le groupage avait inscrit sur le dossier est retiré avec lui.
  update fg.dossiers d set enlevement_par_id = null
    from fg.etapes e join fg.groupages g on g.id = e.groupage_id
   where e.id = any(p_etapes) and e.dossier_id = d.id and e.nature = 'RAMASSE' and d.enlevement_par_id = g.chauffeur_id and not d.verrouille;
  update fg.dossiers d set livraison_par_id = null
    from fg.etapes e join fg.groupages g on g.id = e.groupage_id
   where e.id = any(p_etapes) and e.dossier_id = d.id and e.nature = 'LIVRAISON' and d.livraison_par_id = g.chauffeur_id and not d.verrouille;
  update fg.etapes set groupage_id = null, ordre_enlevement = null, ordre_livraison = null where id = any(p_etapes);
end $$;

-- Transbordement dont l'enlèvement est fait par un sous-traitant : la traction n'est pas dans les plannings (le sous-traitant
-- la fait), la livraison doit donc y apparaître sans attendre qu'elle soit groupée.
create or replace view fg.v_planning with (security_invoker = true) as
select * from fg.v_etapes
 where not (nature = 'RAMASSE' and enl_on_truck)
   and not (nature = 'LIVRAISON' and liv_on_truck)
   and not (transbordement and nature = 'RAMASSE' and enl_sous_traitant)
   and not (transbordement and nature = 'LIVRAISON' and liv_sous_traitant)
   and not (transbordement and nature = 'TRACTION' and (enl_sous_traitant or liv_sous_traitant))
   and not (nature = 'AFFRETEMENT' and enlevement_par_id is not null and livraison_par_id is not null)
   and not (nature = 'LIVRAISON' and traction_a_grouper and not (transbordement and enl_sous_traitant));

-- Fusion de tiers : pas d'erreur sur ce qui ne peut exister qu'une fois par tiers, documents joints et hausse gasoil repris.
create or replace function fg.fusionner_tiers(p_conserve bigint, p_absorbe bigint)
returns table (table_nom text, lignes bigint)
language plpgsql security definer set search_path = fg, pg_temp as $$
declare
  fk record; n bigint; conserve fg.tiers%rowtype; absorbe fg.tiers%rowtype; bilan jsonb := '{}'; doublons text;
begin
  if session_user = 'fg_app' and not fg.a_droit('tiers.fusionner') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de fusionner des tiers.';
  end if;
  if p_conserve = p_absorbe then
    raise exception using errcode = 'FG010', message = 'On ne peut pas fusionner un tiers avec lui-même.';
  end if;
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
    soumis_hausse_gasoil = conserve.soumis_hausse_gasoil or absorbe.soumis_hausse_gasoil
  where id = p_conserve;
  -- Les lignes de hausse gasoil des dossiers repris sont recalculées avec les hausses du tiers conservé.
  perform fg.gasoil_recalculer_dossier(id) from fg.dossiers
   where donneur_ordre_id = p_conserve and facture_le is null and not verrouille;

  update fg.tiers set actif = false, fusionne_dans_id = p_conserve where id = p_absorbe;

  perform fg.ecrire_journal('tiers', p_conserve, 'FUSION',
    format('Fusion : %s (%s) absorbé dans %s (%s)', absorbe.code, absorbe.raison_sociale, conserve.code, conserve.raison_sociale),
    jsonb_build_object('conserve_id', p_conserve, 'absorbe_id', p_absorbe, 'absorbe_code', absorbe.code, 'rattachements', bilan));
end $$;

-- ---------------------------------------------------------------------- grilles
-- Deux tranches identiques se chevauchent aussi.
create or replace function fg.grille_enregistrer(p_id bigint, p_version int, p_nom text, p_client bigint, p_du date, p_au date,
                                      p_actif boolean, p_commentaire text, p_tranches jsonb, p_prix jsonb)
returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare gid bigint := p_id; v int; ids bigint[] := '{}'; t jsonb; tid bigint; i int := 0; autre text;
begin
  perform fg.exiger('tarifs.gerer', 'Vous n''avez pas le droit de modifier les grilles tarifaires.');
  if coalesce(trim(p_nom), '') = '' then
    raise exception using errcode = 'FG001', message = 'Donnez un nom à la grille.';
  end if;
  if p_du is not null and p_au is not null and p_au < p_du then
    raise exception using errcode = 'FG001', message = 'La date de fin de validité doit suivre la date de début.';
  end if;
  if jsonb_array_length(coalesce(p_tranches, '[]')) = 0 then
    raise exception using errcode = 'FG001', message = 'Indiquez au moins une tranche de palettes.';
  end if;
  -- Les tranches ne doivent pas se chevaucher.
  if exists (select 1 from jsonb_array_elements(p_tranches) with ordinality a(v, i), jsonb_array_elements(p_tranches) with ordinality b(v, j)
             where a.i < b.j and (a.v->>'min')::int <= (b.v->>'max')::int and (b.v->>'min')::int <= (a.v->>'max')::int) then
    raise exception using errcode = 'FG001', message = 'Deux tranches de palettes se chevauchent.';
  end if;
  -- Une seule grille active à la fois pour un même client (ou pour la grille générale) sur une même période.
  if p_actif then
    select g.nom into autre from fg.grilles_tarifaires g
    where g.actif and g.id is distinct from p_id and g.client_id is not distinct from p_client
      and coalesce(g.valable_du, '-infinity'::date) <= coalesce(p_au, 'infinity'::date)
      and coalesce(p_du, '-infinity'::date) <= coalesce(g.valable_au, 'infinity'::date)
    limit 1;
    if autre is not null then
      raise exception using errcode = 'FG001',
        message = format('La grille « %s » est déjà valable sur cette période pour %s. Changez les dates de validité ou désactivez l''une des deux.',
                         autre, case when p_client is null then 'la grille générale' else 'ce client' end);
    end if;
  end if;

  if gid is null or gid = 0 then
    insert into fg.grilles_tarifaires (nom, client_id, valable_du, valable_au, actif, commentaire)
    values (trim(p_nom), p_client, p_du, p_au, p_actif, nullif(trim(p_commentaire), '')) returning id into gid;
  else
    select version into v from fg.grilles_tarifaires where id = gid for update;
    if v is null then
      raise exception using errcode = 'FG001', message = 'Cette grille a été supprimée par quelqu''un d''autre.';
    end if;
    if v <> p_version then
      raise exception using errcode = 'FG006', message = 'Cette grille a été modifiée par quelqu''un d''autre pendant que vous l''aviez ouverte. Rien n''a été enregistré : rouvrez-la, puis refaites vos changements.';
    end if;
    update fg.grilles_tarifaires set nom = trim(p_nom), client_id = p_client, valable_du = p_du, valable_au = p_au,
           actif = p_actif, commentaire = nullif(trim(p_commentaire), '')
    where id = gid;
    delete from fg.grilles_tarifaires_tranches where grille_id = gid;  -- les prix partent avec (cascade)
  end if;

  for t in select value from jsonb_array_elements(p_tranches) loop
    insert into fg.grilles_tarifaires_tranches (grille_id, palettes_min, palettes_max, ordre)
    values (gid, (t->>'min')::int, (t->>'max')::int, i) returning id into tid;
    ids := ids || tid;
    i := i + 1;
  end loop;

  insert into fg.grilles_tarifaires_prix (grille_id, tranche_id, departement, prix)
  select gid, ids[(p->>'tranche')::int + 1], upper(trim(p->>'departement')), (p->>'prix')::numeric
  from jsonb_array_elements(coalesce(p_prix, '[]')) p
  where p->>'prix' is not null;
  return gid;
end $$;

-- ---------------------------------------------------------------------- PAY / FOC en masse
-- Passe des dossiers en facturable (PAY) ou non (FOC). Le statut suit (« à facturer » ↔ « livré ») et le changement est
-- noté dans l'historique des statuts. Un dossier facturé (verrouillé) n'est pas changé.
create function fg.changer_facturable(p_dossiers bigint[], p_facturable boolean)
returns table (changes int, verrouilles int)
language plpgsql security definer set search_path = fg, pg_temp as $$
declare livre bigint; af bigint;
begin
  perform fg.exiger('dossiers.modifier', 'Vous n''avez pas le droit de modifier les dossiers.');
  select id into livre from fg.statuts where marque_livre and actif order by ordre limit 1;
  select id into af from fg.statuts where a_facturer and actif order by ordre limit 1;
  perform 1 from fg.dossiers where id = any(p_dossiers) order by id for update;
  select count(*)::int into verrouilles from fg.dossiers where id = any(p_dossiers) and facturable <> p_facturable and verrouille;
  with avant as (
    select id, statut_id from fg.dossiers where id = any(p_dossiers) and facturable <> p_facturable and not verrouille
  ), maj as (
    update fg.dossiers d set facturable = p_facturable,
      statut_id = case
        when not p_facturable and d.statut_id in (select id from fg.statuts where a_facturer) then coalesce(livre, d.statut_id)
        when p_facturable and d.livre_le is not null and d.facture_le is null and d.statut_id in (select id from fg.statuts where marque_livre)
          then coalesce(af, d.statut_id)
        else d.statut_id end
    from avant where d.id = avant.id
    returning d.id, d.statut_id, avant.statut_id as statut_avant
  ), histo as (
    insert into fg.dossiers_statuts (dossier_id, statut_id, origine, par)
    select id, statut_id, 'AUTOMATIQUE', fg.utilisateur_courant() from maj where statut_id is distinct from statut_avant
  )
  select count(*)::int into changes from maj;
  return next;
end $$;
revoke execute on function fg.changer_facturable(bigint[], boolean) from public;
grant execute on function fg.changer_facturable(bigint[], boolean) to fg_app;
