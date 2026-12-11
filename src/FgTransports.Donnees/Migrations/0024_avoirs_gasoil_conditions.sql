-- FG Transports — 1.16.0 — réponses de Ludovic du 11/12/2026 aux questions de l'audit n°2.
-- 1. Remboursement d'un avoir : une vraie ligne « Remboursement » dans les règlements, avec son historique.
-- 2. Hausse gasoil : on peut ajouter (ou retirer) des clients à une hausse déjà appliquée ; la liste habituelle
--    des clients soumis n'est plus remplacée par la dernière sélection.
-- 3. Conditions de paiement : le texte imprimé suit l'échéance de la facture ({echeance}).

-- ---------------------------------------------------------------------- 1. remboursements
alter table fg.reglements add column sens text not null default 'ENCAISSEMENT'
  check (sens in ('ENCAISSEMENT', 'REMBOURSEMENT'));
alter table fg.reglements drop constraint reglements_montant_check;
-- Un encaissement est de l'argent qui entre (positif), un remboursement de l'argent qui sort (négatif).
alter table fg.reglements add constraint reglements_montant_check
  check ((sens = 'ENCAISSEMENT' and montant > 0) or (sens = 'REMBOURSEMENT' and montant < 0));

-- Remboursement au client du trop-payé laissé par un avoir. Les montants sont saisis en positif.
-- Il est pointé sur les factures « avoir à rembourser » (reste dû négatif) et les solde.
create function fg.enregistrer_remboursement(p_tiers bigint, p_date date, p_mode bigint, p_montant numeric, p_reference text,
                                             p_commentaire text, p_affectations jsonb) returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare rid bigint; a record; total numeric := 0; reste numeric; num text;
begin
  perform fg.exiger('reglements.saisir', 'Vous n''avez pas le droit de saisir des règlements.');
  if p_montant is null or p_montant <= 0 then raise exception using errcode = 'FG010', message = 'Le montant remboursé doit être positif.'; end if;
  if p_date is null then raise exception using errcode = 'FG010', message = 'Indiquez la date du remboursement.'; end if;
  perform 1 from fg.factures
   where id in (select (x->>'facture_id')::bigint from jsonb_array_elements(coalesce(p_affectations, '[]')) x)
   order by id for update;
  insert into fg.reglements (tiers_id, date_reglement, mode_reglement_id, montant, reference, commentaire, sens)
  values (p_tiers, p_date, p_mode, -round(p_montant, 2), nullif(trim(p_reference), ''), nullif(trim(p_commentaire), ''), 'REMBOURSEMENT')
  returning id into rid;
  for a in select (x->>'facture_id')::bigint as facture_id, round((x->>'montant')::numeric, 2) as montant
             from jsonb_array_elements(coalesce(p_affectations, '[]')) x loop
    if a.montant = 0 then continue; end if;
    if a.montant < 0 then raise exception using errcode = 'FG010', message = 'Saisissez les montants remboursés en positif.'; end if;
    select v.reste, v.numero into reste, num from fg.v_factures_suivi v where v.id = a.facture_id and v.tiers_id = p_tiers;
    if reste is null then raise exception using errcode = 'FG010', message = 'Une des factures n''est pas à ce client.'; end if;
    if reste >= 0 then
      raise exception using errcode = 'FG015', message = format('La facture %s n''a rien à rembourser au client.', num);
    end if;
    if a.montant > -reste then
      raise exception using errcode = 'FG015', message = format('Le remboursement pointé sur %s (%s €) dépasse ce qui est à rembourser (%s €).', num, a.montant, -reste);
    end if;
    insert into fg.reglements_affectations (reglement_id, facture_id, montant) values (rid, a.facture_id, -a.montant);
    perform fg.ecrire_journal('factures', a.facture_id, 'REMBOURSEMENT',
      format('Remboursement au client de %s € le %s', a.montant, to_char(p_date, 'DD/MM/YYYY')), jsonb_build_object('reglement_id', rid));
    total := total + a.montant;
  end loop;
  if total = 0 then
    raise exception using errcode = 'FG010', message = 'Indiquez la ou les factures dont l''avoir est remboursé.';
  end if;
  if total <> round(p_montant, 2) then
    raise exception using errcode = 'FG015', message = format('Vous avez pointé %s € pour un remboursement de %s €.', total, round(p_montant, 2));
  end if;
  return rid;
end $$;
revoke all on function fg.enregistrer_remboursement(bigint, date, bigint, numeric, text, text, jsonb) from public;
grant execute on function fg.enregistrer_remboursement(bigint, date, bigint, numeric, text, text, jsonb) to fg_app;

create or replace view fg.v_reglements with (security_invoker = true) as
select r.id, r.tiers_id, t.code as tiers_code, t.raison_sociale as tiers_nom, r.date_reglement, m.libelle as mode, r.montant, r.reference, r.commentaire,
       coalesce((select sum(a.montant) from fg.reglements_affectations a where a.reglement_id = r.id), 0) as affecte,
       (select string_agg(f.numero, ', ' order by f.numero) from fg.reglements_affectations a join fg.factures f on f.id = a.facture_id where a.reglement_id = r.id) as factures,
       r.version, r.sens
from fg.reglements r join fg.tiers t on t.id = r.tiers_id left join fg.modes_reglement m on m.id = r.mode_reglement_id;
grant select on fg.v_reglements to fg_app, fg_sauvegarde;

-- ---------------------------------------------------------------------- 2. hausse gasoil
-- Appliquer une hausse coche ses clients dans la liste habituelle, sans décocher les autres.
create or replace function fg.appliquer_hausse_gasoil(p_tiers bigint[], p_debut date, p_fin date, p_pourcentage numeric,
                                                      p_article_base bigint, p_article_hausse bigint)
returns bigint language plpgsql security definer set search_path = fg, pg_temp as $$
declare hid bigint; conflit text; r record;
begin
  perform fg.gasoil_exiger_droit();
  if coalesce(array_length(p_tiers, 1), 0) = 0 then
    raise exception using errcode = 'FG010', message = 'Choisissez au moins un client soumis à la hausse.';
  end if;
  if p_article_base = p_article_hausse then
    raise exception using errcode = 'FG010', message = 'L''article de base et l''article de hausse doivent être différents.';
  end if;
  select string_agg(distinct format('%s (hausse du %s au %s)', t.code, to_char(h.periode_debut, 'DD/MM/YYYY'), to_char(h.periode_fin, 'DD/MM/YYYY')), ', ')
    into conflit
  from fg.hausses_gasoil h join fg.hausses_gasoil_tiers ht on ht.hausse_id = h.id join fg.tiers t on t.id = ht.tiers_id
  where not h.annulee and ht.tiers_id = any(p_tiers) and h.periode_debut <= p_fin and h.periode_fin >= p_debut;
  if conflit is not null then
    raise exception using errcode = 'FG013', message = format('Une hausse gasoil est déjà appliquée sur cette période pour : %s. Pour ajouter un client ou changer le pourcentage, modifiez cette hausse au lieu d''en créer une nouvelle.', conflit);
  end if;
  insert into fg.hausses_gasoil (periode_debut, periode_fin, pourcentage, article_base_id, article_hausse_id)
  values (p_debut, p_fin, p_pourcentage, p_article_base, p_article_hausse) returning id into hid;
  insert into fg.hausses_gasoil_tiers (hausse_id, tiers_id) select distinct hid, unnest(p_tiers);
  update fg.tiers set soumis_hausse_gasoil = true where id = any(p_tiers) and not soumis_hausse_gasoil and est_donneur_ordre;
  for r in select x.dossier_id from fg.gasoil_dossiers_concernes(p_tiers, p_debut, p_fin, p_pourcentage, p_article_base) x loop
    perform fg.gasoil_recalculer_dossier(r.dossier_id);
  end loop;
  perform fg.gasoil_totaliser(hid);
  perform fg.ecrire_journal('hausses_gasoil', hid, 'APPLICATION',
    (select format('Hausse gasoil %s %% du %s au %s : %s dossier(s), %s €', pourcentage, to_char(periode_debut, 'DD/MM/YYYY'),
                   to_char(periode_fin, 'DD/MM/YYYY'), nb_dossiers, montant_total) from fg.hausses_gasoil where id = hid),
    jsonb_build_object('tiers', p_tiers));
  return hid;
end $$;

-- Change la liste des clients d'une hausse déjà appliquée : les clients ajoutés reçoivent la ligne de hausse sur
-- leurs dossiers non facturés de la période ; les clients retirés la perdent. Les dossiers facturés ne bougent jamais.
create function fg.modifier_clients_hausse_gasoil(p_hausse bigint, p_tiers bigint[]) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare h fg.hausses_gasoil%rowtype; conflit text; ajoutes bigint[]; retires bigint[]; r record;
begin
  perform fg.gasoil_exiger_droit();
  select * into h from fg.hausses_gasoil where id = p_hausse for update;
  if not found or h.annulee then
    raise exception using errcode = 'FG010', message = 'Cette hausse gasoil a été annulée : elle ne peut plus être modifiée.';
  end if;
  if coalesce(array_length(p_tiers, 1), 0) = 0 then
    raise exception using errcode = 'FG010', message = 'Gardez au moins un client (ou annulez la hausse).';
  end if;
  select array_agg(distinct x) into ajoutes from unnest(p_tiers) x
   where not exists (select 1 from fg.hausses_gasoil_tiers where hausse_id = p_hausse and tiers_id = x);
  select array_agg(tiers_id) into retires from fg.hausses_gasoil_tiers where hausse_id = p_hausse and tiers_id <> all(p_tiers);
  if ajoutes is null and retires is null then return; end if;

  select string_agg(distinct format('%s (hausse du %s au %s)', t.code, to_char(o.periode_debut, 'DD/MM/YYYY'), to_char(o.periode_fin, 'DD/MM/YYYY')), ', ')
    into conflit
  from fg.hausses_gasoil o join fg.hausses_gasoil_tiers ht on ht.hausse_id = o.id join fg.tiers t on t.id = ht.tiers_id
  where o.id <> p_hausse and not o.annulee and ht.tiers_id = any(coalesce(ajoutes, '{}'))
    and o.periode_debut <= h.periode_fin and o.periode_fin >= h.periode_debut;
  if conflit is not null then
    raise exception using errcode = 'FG013', message = format('Une autre hausse gasoil s''applique déjà sur cette période pour : %s.', conflit);
  end if;

  delete from fg.hausses_gasoil_tiers where hausse_id = p_hausse and tiers_id = any(coalesce(retires, '{}'));
  insert into fg.hausses_gasoil_tiers (hausse_id, tiers_id) select p_hausse, unnest(coalesce(ajoutes, '{}'));
  update fg.tiers set soumis_hausse_gasoil = true where id = any(coalesce(ajoutes, '{}')) and not soumis_hausse_gasoil and est_donneur_ordre;
  update fg.tiers set soumis_hausse_gasoil = false where id = any(coalesce(retires, '{}')) and soumis_hausse_gasoil;

  for r in select d.id from fg.dossiers d
            where d.donneur_ordre_id = any(coalesce(ajoutes, '{}') || coalesce(retires, '{}'))
              and d.date_enlevement between h.periode_debut and h.periode_fin
              and d.facture_le is null and not d.verrouille loop
    perform fg.gasoil_recalculer_dossier(r.id);
  end loop;
  perform fg.gasoil_totaliser(p_hausse);
  perform fg.ecrire_journal('hausses_gasoil', p_hausse, 'MODIFICATION',
    format('Hausse gasoil %s %% du %s au %s : clients ajoutés : %s ; retirés : %s', h.pourcentage, to_char(h.periode_debut, 'DD/MM/YYYY'),
           to_char(h.periode_fin, 'DD/MM/YYYY'),
           coalesce((select string_agg(code, ', ' order by code) from fg.tiers where id = any(ajoutes)), 'aucun'),
           coalesce((select string_agg(code, ', ' order by code) from fg.tiers where id = any(retires)), 'aucun')),
    jsonb_build_object('ajoutes', ajoutes, 'retires', retires));
end $$;
revoke all on function fg.modifier_clients_hausse_gasoil(bigint, bigint[]) from public;
grant execute on function fg.modifier_clients_hausse_gasoil(bigint, bigint[]) to fg_app;

-- ---------------------------------------------------------------------- 3. conditions de paiement
update fg.parametres
   set valeur = 'Paiement {echeance}.' || substr(valeur, length('Paiement à réception de facture.') + 1)
 where cle = 'facture.conditions' and valeur like 'Paiement à réception de facture.%';
update fg.parametres
   set libelle = 'Conditions de paiement imprimées sur les factures ({echeance} = « à réception de facture » ou « au plus tard le JJ/MM/AAAA », selon le client)'
 where cle = 'facture.conditions';
