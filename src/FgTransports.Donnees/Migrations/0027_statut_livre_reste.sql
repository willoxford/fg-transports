-- Le statut « À FACTURER » n'est plus posé tout seul (décision de Ludovic, 11/12/2026) : un dossier livré reste
-- « LIVRÉ » dans Dossiers ; l'écran « À facturer » le liste parce qu'il est livré, facturable et pas encore facturé.
-- Le statut reste dans le paramétrage (désactivé) : l'administrateur peut le rallumer (cases « Actif » et « À facturer (auto) »).

update fg.statuts set a_facturer = false, actif = false where a_facturer;

-- Les dossiers déjà passés « À FACTURER » reviennent au statut « livré » (noté dans leur historique).
do $$
declare livre bigint;
begin
  select id into livre from fg.statuts where marque_livre and actif order by ordre limit 1;
  if livre is null then return; end if;
  with cibles as (
    select d.id from fg.dossiers d join fg.statuts s on s.id = d.statut_id
     where s.code = 'A_FACTURER' and d.livre_le is not null
  ), maj as (
    update fg.dossiers d set statut_id = livre from cibles where d.id = cibles.id returning d.id
  )
  insert into fg.dossiers_statuts (dossier_id, statut_id, origine, par)
  select id, livre, 'AUTOMATIQUE', null from maj;
end $$;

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
  -- Les lignes sans dossier (saisies à la main, reprises de Winfret) ne font pas partie des dossiers à remettre « à facturer ».
  select coalesce(array_agg(distinct dossier_id) filter (where dossier_id is not null), '{}') into cibles from fg.factures_lignes
  where facture_id = p_facture and (p_dossiers is null or dossier_id = any(p_dossiers));
  if p_dossiers is not null and cardinality(cibles) = 0 then
    raise exception using errcode = 'FG010', message = 'Aucun dossier de cette facture n''est choisi.';
  end if;
  perform 1 from fg.dossiers where id = any(cibles) order by id for update;
  select string_agg(distinct coalesce(l.dossier_numero, 'lignes sans dossier'), ', ') into deja
  from fg.factures_lignes l join fg.factures a on a.id = l.facture_id
  where a.facture_origine_id = p_facture and (l.dossier_id = any(cibles) or (p_dossiers is null and l.dossier_id is null));
  if deja is not null then
    raise exception using errcode = 'FG015', message = format('Un avoir a déjà été fait pour : %s.', deja);
  end if;
  insert into fg.factures (numero, nature, societe_id, tiers_id, client, date_facture, date_echeance, regime_tva, mention_tva, cmr_jointes,
                           total_ht, total_tva, total_ttc, facture_origine_id, motif)
  values (fg.numero_facture(), 'AVOIR', f.societe_id, f.tiers_id, f.client, p_date, p_date, f.regime_tva, f.mention_tva, false,
          0, 0, 0, p_facture, trim(p_motif))
  returning id into aid;
  perform fg.exiger_date_chronologique(aid, p_date);
  insert into fg.factures_lignes (facture_id, ordre, dossier_id, dossier_numero, detail, article_code, libelle, quantite, prix_unitaire, montant_ht, taux_tva, compte_vente)
  select aid, ordre, dossier_id, dossier_numero, detail, article_code, libelle, -quantite, prix_unitaire, -montant_ht, taux_tva, compte_vente
  from fg.factures_lignes where facture_id = p_facture and (dossier_id = any(cibles) or (p_dossiers is null and dossier_id is null)) order by ordre;
  get diagnostics nb = row_count;
  if nb = 0 then raise exception using errcode = 'FG015', message = 'Il n''y a rien à créditer sur cette facture.'; end if;
  perform fg.facture_totaliser(aid);
  -- Le dossier rouvert reprend le statut « à facturer » s'il en existe un (paramétrage), sinon le statut « livré ».
  select id into af from fg.statuts where a_facturer and actif order by ordre limit 1;
  if af is null then select id into af from fg.statuts where marque_livre and actif order by ordre limit 1; end if;
  update fg.dossiers set facture_le = null, verrouille = false, facture_id = null, statut_id = coalesce(af, statut_id) where id = any(cibles);
  if af is not null then
    insert into fg.dossiers_statuts (dossier_id, statut_id, origine, par)
    select x, af, 'AUTOMATIQUE', fg.utilisateur_courant() from unnest(cibles) x;
  end if;
  perform fg.ecrire_journal('factures', aid, 'AVOIR',
    (select format('Avoir %s sur la facture %s — %s € TTC — %s', numero, f.numero, total_ttc, motif) from fg.factures where id = aid), null);
  return aid;
end $$;

