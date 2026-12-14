-- 1.40.0 — Audit de nuit n°5 : TVA des avoirs.

-- 1. TVA par taux de chaque facture et avoir, enregistrée à l'émission (figée comme le reste de la facture).
--    Plusieurs avoirs partiels sur une même facture arrondissaient chacun leur TVA : au total, un centime d'écart
--    pouvait rester dû (ou à rembourser) sur une facture entièrement annulée. Désormais, l'avoir qui solde un taux
--    reprend exactement la TVA restante de ce taux.
create table fg.factures_tva (
  facture_id bigint not null references fg.factures,
  taux numeric(5,2) not null,
  base numeric(12,2) not null,
  montant numeric(12,2) not null,
  primary key (facture_id, taux)
);
alter table fg.factures_tva enable row level security;
create policy session_valide on fg.factures_tva to fg_app using ((select fg.session_valide()));
grant select on fg.factures_tva to fg_app;

create function fg.factures_tva_immuable() returns trigger
language plpgsql as $$
begin
  -- Seulement pendant la transaction d'émission de la facture.
  if exists (select 1 from fg.factures f where f.id = old.facture_id and f.cree_le = now()) then return old; end if;
  raise exception using errcode = 'FG014', message = 'Une facture émise ne se modifie jamais. Faites un avoir.';
end $$;
create trigger a0_immuable before update or delete on fg.factures_tva for each row execute function fg.factures_tva_immuable();

-- TVA par taux d'une facture, calculée sur ses lignes : celle enregistrée à l'émission quand elle porte bien sur la
-- même base, sinon (factures d'avant cette version, reprises Winfret) recalculée comme à l'émission.
create function fg.tva_facture(p_facture bigint) returns table (taux numeric, base numeric, montant numeric)
language sql stable security definer set search_path = fg, pg_temp as $$
  select l.taux_tva, sum(l.montant_ht),
         case when max(v.base) = sum(l.montant_ht) then max(v.montant) else round(sum(l.montant_ht) * l.taux_tva / 100, 2) end
    from fg.factures_lignes l
    left join fg.factures_tva v on v.facture_id = p_facture and v.taux = l.taux_tva
   where l.facture_id = p_facture
   group by l.taux_tva
$$;
revoke all on function fg.tva_facture(bigint) from public;
grant execute on function fg.tva_facture(bigint) to fg_app;

create or replace function fg.facture_totaliser(p_facture bigint) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare f fg.factures%rowtype; r record; m numeric; base_restante numeric; tva_deja numeric; ht numeric; tva numeric;
begin
  select * into f from fg.factures where id = p_facture;
  delete from fg.factures_tva where facture_id = p_facture;
  for r in select taux_tva as t, sum(montant_ht) as b from fg.factures_lignes where facture_id = p_facture group by taux_tva loop
    m := round(r.b * r.t / 100, 2);
    if f.nature = 'AVOIR' and f.facture_origine_id is not null then
      -- Base de ce taux sur la facture d'origine, moins tous ses avoirs (celui-ci compris) : zéro = taux soldé.
      select coalesce(sum(l.montant_ht), 0) into base_restante
        from fg.factures_lignes l join fg.factures a on a.id = l.facture_id
       where (a.id = f.facture_origine_id or (a.facture_origine_id = f.facture_origine_id and a.nature = 'AVOIR'))
         and l.taux_tva = r.t;
      if base_restante = 0 then
        select coalesce(sum(v.montant), 0) into tva_deja
          from fg.factures a cross join lateral fg.tva_facture(a.id) v
         where (a.id = f.facture_origine_id or (a.facture_origine_id = f.facture_origine_id and a.nature = 'AVOIR' and a.id <> p_facture))
           and v.taux = r.t;
        m := -tva_deja;
      end if;
    end if;
    insert into fg.factures_tva (facture_id, taux, base, montant) values (p_facture, r.t, r.b, m);
  end loop;
  select coalesce(sum(montant_ht), 0) into ht from fg.factures_lignes where facture_id = p_facture;
  select coalesce(sum(montant), 0) into tva from fg.factures_tva where facture_id = p_facture;
  update fg.factures set total_ht = ht, total_tva = tva, total_ttc = ht + tva where id = p_facture;
end $$;

-- 2. Avoir sans liste de dossiers = « le reste » de la facture : après un avoir partiel, les autres dossiers et les
--    lignes sans dossier (reprises Winfret, lignes à la main) peuvent encore être crédités.
create or replace function fg.emettre_avoir(p_facture bigint, p_dossiers bigint[], p_date date, p_motif text) returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare f fg.factures%rowtype; aid bigint; nb int; deja text; cibles bigint[]; af bigint; sans_dossier boolean := false;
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
  -- Sans liste : « le reste » de la facture, c'est-à-dire ce qui n'a pas encore eu d'avoir (dossiers et lignes sans dossier).
  select coalesce(array_agg(distinct l.dossier_id) filter (where l.dossier_id is not null), '{}') into cibles from fg.factures_lignes l
  where l.facture_id = p_facture and (p_dossiers is null or l.dossier_id = any(p_dossiers))
    and (p_dossiers is not null or not exists (select 1 from fg.factures_lignes x join fg.factures a on a.id = x.facture_id
                                               where a.facture_origine_id = p_facture and x.dossier_id = l.dossier_id));
  if p_dossiers is null then
    sans_dossier := not exists (select 1 from fg.factures_lignes x join fg.factures a on a.id = x.facture_id
                                where a.facture_origine_id = p_facture and x.dossier_id is null);
  end if;
  if p_dossiers is not null and cardinality(cibles) = 0 then
    raise exception using errcode = 'FG010', message = 'Aucun dossier de cette facture n''est choisi.';
  end if;
  perform 1 from fg.dossiers where id = any(cibles) order by id for update;
  select string_agg(distinct coalesce(l.dossier_numero, 'lignes sans dossier'), ', ') into deja
  from fg.factures_lignes l join fg.factures a on a.id = l.facture_id
  where a.facture_origine_id = p_facture and (l.dossier_id = any(cibles) or (sans_dossier and l.dossier_id is null));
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
  from fg.factures_lignes where facture_id = p_facture and (dossier_id = any(cibles) or (sans_dossier and dossier_id is null)) order by ordre;
  get diagnostics nb = row_count;
  if nb = 0 then raise exception using errcode = 'FG015', message = 'Il n''y a rien à créditer sur cette facture.'; end if;
  perform fg.facture_totaliser(aid);
  -- Le dossier rouvert reprend le statut « à facturer » s'il en existe un (paramétrage), sinon le statut « livré ».
  select id into af from fg.statuts where a_facturer and actif order by ordre limit 1;
  if af is null then select id into af from fg.statuts where marque_livre and actif order by ordre limit 1; end if;
  -- Seuls les dossiers réellement livrés prennent ce statut : un dossier jamais livré (ou annulé) garde le sien.
  update fg.dossiers set facture_le = null, verrouille = false, facture_id = null where id = any(cibles);
  if af is not null then
    with maj as (
      update fg.dossiers set statut_id = af where id = any(cibles) and livre_le is not null and statut_id is distinct from af returning id)
    insert into fg.dossiers_statuts (dossier_id, statut_id, origine, par)
    select id, af, 'AUTOMATIQUE', fg.utilisateur_courant() from maj;
  end if;
  perform fg.ecrire_journal('factures', aid, 'AVOIR',
    (select format('Avoir %s sur la facture %s — %s € TTC — %s', numero, f.numero, total_ttc, motif) from fg.factures where id = aid), null);
  return aid;
end $$;
