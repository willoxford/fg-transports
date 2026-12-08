-- =====================================================================================================
-- FG Transports — Lot 6 — Facturation client : factures, avoirs, suivi, relances, règlements, export comptable
-- Une facture émise ne se modifie jamais : seules ses dates de suivi (envoi, relances, export) changent.
-- =====================================================================================================

alter table fg.societes add column iban text, add column bic text;

-- Régime de TVA : vide = déduit de la fiche (pays + n° de TVA). Modifiable client par client.
alter table fg.tiers add column regime_tva text check (regime_tva in ('FRANCE', 'UE', 'HORS_UE'));
-- Paiement à réception de facture par défaut (choix de Ludovic) : délai 0, modifiable par client.
alter table fg.tiers alter column delai_paiement_jours set default 0;
update fg.tiers set delai_paiement_jours = 0 where delai_paiement_jours = 30;

create table fg.factures (
  id bigint generated always as identity primary key,
  numero text not null unique,
  nature text not null check (nature in ('FACTURE', 'AVOIR')),
  societe_id bigint not null references fg.societes,
  tiers_id bigint not null references fg.tiers,
  client jsonb not null,                    -- identité du client au moment de l'émission
  date_facture date not null,
  date_echeance date not null,
  regime_tva text not null,
  mention_tva text,
  cmr_jointes boolean not null default false,
  total_ht numeric(12,2) not null,
  total_tva numeric(12,2) not null,
  total_ttc numeric(12,2) not null,
  facture_origine_id bigint references fg.factures,
  motif text,
  -- suivi (seules colonnes modifiables après l'émission)
  envoyee_le timestamptz,
  relance1_le date, relance2_le date, relance3_le date, relance4_le date,
  exportee_le timestamptz,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);
create index on fg.factures (tiers_id);
create index on fg.factures (date_facture);

create table fg.factures_lignes (
  id bigint generated always as identity primary key,
  facture_id bigint not null references fg.factures,
  ordre int not null,
  dossier_id bigint references fg.dossiers,
  dossier_numero text,
  detail text,                              -- date, référence, expéditeur → destinataire, colis
  article_code text,
  libelle text not null,
  quantite numeric(12,3) not null,
  prix_unitaire numeric(12,2) not null,
  montant_ht numeric(12,2) not null,
  taux_tva numeric(5,2) not null,
  compte_vente text
);
create index on fg.factures_lignes (facture_id);
create index on fg.factures_lignes (dossier_id);

-- Le PDF Factur-X tel qu'émis, conservé dans son format d'origine.
create table fg.factures_fichiers (
  facture_id bigint primary key references fg.factures,
  pdf bytea not null,
  empreinte_sha256 text not null,
  cree_le timestamptz not null default now()
);

alter table fg.dossiers add column facture_id bigint references fg.factures;

create table fg.reglements (
  id bigint generated always as identity primary key,
  tiers_id bigint not null references fg.tiers,
  date_reglement date not null,
  mode_reglement_id bigint references fg.modes_reglement,
  montant numeric(12,2) not null check (montant > 0),
  reference text,
  commentaire text,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);
create index on fg.reglements (tiers_id);
create table fg.reglements_affectations (
  id bigint generated always as identity primary key,
  reglement_id bigint not null references fg.reglements on delete cascade,
  facture_id bigint not null references fg.factures,
  montant numeric(12,2) not null check (montant <> 0),
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);
create index on fg.reglements_affectations (facture_id);

-- ---------------------------------------------------------------------- immuabilité
create function fg.facture_immuable() returns trigger
language plpgsql as $$
declare suivi text[] := array['envoyee_le', 'relance1_le', 'relance2_le', 'relance3_le', 'relance4_le', 'exportee_le', 'version', 'modifie_par', 'modifie_le',
                              'tiers_id'];  -- la fusion de deux tiers rattache les factures au tiers conservé (l'identité imprimée ne change pas)
begin
  -- les totaux sont posés juste après les lignes, dans la transaction même de l'émission
  if old.cree_le = now() then suivi := suivi || array['total_ht', 'total_tva', 'total_ttc']; end if;
  if tg_op = 'DELETE' then
    raise exception using errcode = 'FG014', message = 'Une facture émise ne se supprime jamais. Faites un avoir.';
  end if;
  if (to_jsonb(old) - suivi) <> (to_jsonb(new) - suivi) then
    raise exception using errcode = 'FG014', message = format('La facture %s est émise : elle ne se modifie jamais. Faites un avoir.', old.numero);
  end if;
  return new;
end $$;
create trigger a0_immuable before update or delete on fg.factures for each row execute function fg.facture_immuable();

create function fg.ligne_facture_immuable() returns trigger
language plpgsql as $$
begin
  raise exception using errcode = 'FG014', message = 'Une facture émise ne se modifie jamais. Faites un avoir.';
end $$;
create trigger a0_immuable before update or delete on fg.factures_lignes for each row execute function fg.ligne_facture_immuable();
create trigger a0_immuable before update or delete on fg.factures_fichiers for each row execute function fg.ligne_facture_immuable();

call fg.equiper_table('fg.factures', null, 'factures.suivre', null, true);
call fg.equiper_table('fg.reglements', 'reglements.saisir', 'reglements.saisir', 'reglements.saisir');
call fg.equiper_table('fg.reglements_affectations', 'reglements.saisir', 'reglements.saisir', 'reglements.saisir');
alter table fg.factures_lignes enable row level security;
create policy session_valide on fg.factures_lignes to fg_app using ((select fg.session_valide()));
alter table fg.factures_fichiers enable row level security;
create policy session_valide on fg.factures_fichiers to fg_app using ((select fg.session_valide()));
grant select on fg.factures_lignes, fg.factures_fichiers to fg_app, fg_sauvegarde;

-- ---------------------------------------------------------------------- règles
-- Régime de TVA du client : celui de la fiche, sinon France / UE (avec n° de TVA) / hors UE.
create function fg.regime_tva_tiers(p_tiers bigint) returns text
language sql stable security definer set search_path = fg, pg_temp as $$
  select coalesce(t.regime_tva,
    case when t.pays_code = 'FR' then 'FRANCE'
         when p.union_europeenne and nullif(trim(t.tva_intra), '') is not null then 'UE'
         when p.union_europeenne then 'FRANCE'
         else 'HORS_UE' end)
  from fg.tiers t join fg.pays p on p.code = t.pays_code where t.id = p_tiers
$$;

create function fg.parametre(p_cle text, p_defaut text default '') returns text
language sql stable security definer set search_path = fg, pg_temp as $$
  select coalesce((select valeur from fg.parametres where cle = p_cle), p_defaut)
$$;

-- Dossiers à facturer, avec leurs anomalies (CA à 0, référence obligatoire manquante, donneur d'ordre bloqué…).
create view fg.v_a_facturer with (security_invoker = true) as
select d.id as dossier_id, d.numero, d.date_enlevement, d.date_livraison, d.livre_le, d.ref_enlevement, d.ref_livraison,
       d.donneur_ordre_id as tiers_id, t.code as tiers_code, t.raison_sociale as tiers_nom, t.cmr_jointes_facture_defaut,
       coalesce(e.ville, d.expediteur_ponctuel->>'Ville') as exp_ville, coalesce(x.ville, d.destinataire_ponctuel->>'Ville') as des_ville,
       coalesce(x.raison_sociale, d.destinataire_ponctuel->>'Nom') as des_nom,
       d.quantite, d.poids_kg, d.total_vente, d.total_achat,
       concat_ws(' ; ',
         case when d.donneur_ordre_id is null then 'Pas de donneur d''ordre' end,
         case when d.total_vente <= 0 then 'CA à 0' end,
         case when t.ref_facture_obligatoire and nullif(trim(d.ref_enlevement), '') is null
              then coalesce(t.ref_facture_libelle, 'Référence client') || ' manquante' end,
         case when t.bloque then 'Client bloqué' end,
         case when exists (select 1 from fg.dossiers_prefacturation p where p.dossier_id = d.id and p.prix_vente is null) then 'Prix de vente manquant' end
       ) as anomalies
from fg.dossiers d
left join fg.tiers t on t.id = d.donneur_ordre_id
left join fg.tiers e on e.id = d.expediteur_id
left join fg.tiers x on x.id = d.destinataire_id
where d.livre_le is not null and d.facturable and d.facture_le is null;
grant select on fg.v_a_facturer to fg_app, fg_sauvegarde;

create function fg.exiger(p_droit text, p_message text) returns void
language plpgsql as $$
begin
  if session_user = 'fg_app' and not fg.a_droit(p_droit) then
    raise exception using errcode = 'FG005', message = p_message, detail = p_droit;
  end if;
end $$;

-- Calcule les totaux d'une facture à partir de ses lignes (TVA arrondie par taux).
create function fg.facture_totaliser(p_facture bigint) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare ht numeric; tva numeric;
begin
  select coalesce(sum(montant_ht), 0) into ht from fg.factures_lignes where facture_id = p_facture;
  select coalesce(sum(round(b * t / 100, 2)), 0) into tva
  from (select taux_tva t, sum(montant_ht) b from fg.factures_lignes where facture_id = p_facture group by taux_tva) x;
  update fg.factures set total_ht = ht, total_tva = tva, total_ttc = ht + tva where id = p_facture;
end $$;

-- Émission d'une facture : un client, ses dossiers livrés non facturés, un dossier par bloc de lignes.
-- Numéro attribué à l'émission, dans la transaction : jamais deux fois le même, jamais de trou.
-- Numérotation chronologique : une facture ne peut pas être datée avant la dernière émise.
-- Appelée après l'attribution du numéro (le compteur est alors verrouillé jusqu'à la fin de la transaction).
create function fg.exiger_date_chronologique(p_facture bigint, p_date date) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare derniere date;
begin
  select max(date_facture) into derniere from fg.factures where id <> p_facture;
  if derniere is not null and p_date < derniere then
    raise exception using errcode = 'FG015',
      message = format('La date (%s) est antérieure à celle de la dernière facture émise (%s) : la numérotation doit rester chronologique.',
                       to_char(p_date, 'DD/MM/YYYY'), to_char(derniere, 'DD/MM/YYYY'));
  end if;
end $$;

create function fg.emettre_facture(p_tiers bigint, p_dossiers bigint[], p_date date, p_cmr boolean) returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare t fg.tiers%rowtype; d record; regime text; fid bigint; n int := 0; soc bigint; mention text; nb int; statut_facture bigint;
        delai int; echeance date;
begin
  perform fg.exiger('factures.emettre', 'Vous n''avez pas le droit d''émettre des factures.');
  select * into t from fg.tiers where id = p_tiers;
  if not found then raise exception using errcode = 'FG010', message = 'Client introuvable.'; end if;
  if coalesce(array_length(p_dossiers, 1), 0) = 0 then
    raise exception using errcode = 'FG010', message = format('Aucun dossier à facturer pour %s.', t.code);
  end if;
  perform 1 from fg.dossiers where id = any(p_dossiers) order by id for update;
  for d in select v.* from fg.v_a_facturer v where v.dossier_id = any(p_dossiers) loop
    if d.tiers_id is distinct from p_tiers then
      raise exception using errcode = 'FG015', message = format('Le dossier %s n''est pas au client %s.', d.numero, t.code);
    end if;
    if d.anomalies <> '' then
      raise exception using errcode = 'FG015', message = format('Dossier %s : %s. Corrigez-le avant de facturer.', d.numero, d.anomalies);
    end if;
    n := n + 1;
  end loop;
  if n <> (select count(distinct x) from unnest(p_dossiers) x) then
    raise exception using errcode = 'FG015', message = 'Un des dossiers n''est plus à facturer (déjà facturé, non livré ou non facturable). Actualisez la liste.';
  end if;

  regime := fg.regime_tva_tiers(p_tiers);
  mention := case regime
    when 'FRANCE' then fg.parametre('facture.mention_france', 'TVA acquittée sur les encaissements.')
    when 'UE' then fg.parametre('facture.mention_ue', 'Autoliquidation : TVA due par le preneur.') || ' N° TVA du client : ' || coalesce(t.tva_intra, '')
    else fg.parametre('facture.mention_hors_ue', 'TVA non applicable.') end;
  select id into soc from fg.societes order by par_defaut desc, id limit 1;
  delai := t.delai_paiement_jours;
  echeance := p_date + delai;
  if t.fin_de_mois then echeance := (date_trunc('month', echeance) + interval '1 month - 1 day')::date; end if;

  insert into fg.factures (numero, nature, societe_id, tiers_id, client, date_facture, date_echeance, regime_tva, mention_tva, cmr_jointes,
                           total_ht, total_tva, total_ttc)
  values (fg.prochain_numero('FACTURE'), 'FACTURE', soc, p_tiers,
          jsonb_build_object('code', t.code,
            'nom', coalesce(t.fact_raison_sociale, t.raison_sociale),
            'adresse1', coalesce(t.fact_adresse1, t.adresse1), 'adresse2', coalesce(t.fact_adresse2, t.adresse2),
            'adresse3', coalesce(t.fact_adresse3, t.adresse3),
            'code_postal', coalesce(t.fact_code_postal, t.code_postal), 'ville', coalesce(t.fact_ville, t.ville),
            'pays', coalesce(t.fact_pays_code, t.pays_code), 'siren', t.siren, 'tva', t.tva_intra,
            'email', coalesce(t.email_facturation, t.email), 'reference_libelle', t.ref_facture_libelle,
            'compte', coalesce(t.compte_auxiliaire_client, '411' || t.code), 'compte_general', t.compte_general_client,
            'delai', delai),
          p_date, echeance, regime, mention, p_cmr, 0, 0, 0)
  returning id into fid;
  perform fg.exiger_date_chronologique(fid, p_date);

  n := 0;
  for d in select x.*, coalesce(e.ville, x.expediteur_ponctuel->>'Ville') exp_ville, coalesce(s.ville, x.destinataire_ponctuel->>'Ville') des_ville,
                  coalesce(s.raison_sociale, x.destinataire_ponctuel->>'Nom') des_nom
           from fg.dossiers x left join fg.tiers e on e.id = x.expediteur_id left join fg.tiers s on s.id = x.destinataire_id
           where x.id = any(p_dossiers) order by x.date_enlevement nulls last, x.numero loop
    insert into fg.factures_lignes (facture_id, ordre, dossier_id, dossier_numero, detail, article_code, libelle, quantite, prix_unitaire, montant_ht, taux_tva, compte_vente)
    select fid, n + row_number() over (order by p.ordre, p.id), d.id, d.numero,
           concat_ws(' — ', to_char(d.date_enlevement, 'DD/MM/YYYY'),
                     case when nullif(trim(d.ref_enlevement), '') is not null then coalesce(t.ref_facture_libelle, 'Réf.') || ' ' || d.ref_enlevement end,
                     concat_ws(' → ', d.exp_ville, coalesce(d.des_nom, '') || coalesce(' (' || d.des_ville || ')', '')),
                     trim(to_char(d.quantite, 'FM999990D##')) || ' colis' || coalesce(', ' || trim(to_char(d.poids_kg, 'FM999G999G990')) || ' kg', '')),
           a.code, coalesce(nullif(trim(p.libelle), ''), a.libelle), p.quantite, p.prix_vente, round(p.quantite * p.prix_vente, 2),
           case when regime = 'FRANCE' then coalesce(tp.taux, ta.taux, 20) else 0 end,
           a.compte_vente
    from fg.dossiers_prefacturation p
    join fg.articles a on a.id = p.article_id
    left join fg.taux_tva tp on tp.id = p.taux_tva_id
    left join fg.taux_tva ta on ta.id = a.taux_tva_id
    where p.dossier_id = d.id and coalesce(p.prix_vente, 0) * p.quantite <> 0
    order by p.ordre, p.id;
    get diagnostics nb = row_count;
    n := n + nb;
  end loop;
  perform fg.facture_totaliser(fid);

  select id into statut_facture from fg.statuts where code = 'FACTURE' and actif;
  update fg.dossiers set facture_le = now(), verrouille = true, facture_id = fid, statut_id = coalesce(statut_facture, statut_id)
  where id = any(p_dossiers);
  if statut_facture is not null then
    insert into fg.dossiers_statuts (dossier_id, statut_id, origine, par)
    select x, statut_facture, 'AUTOMATIQUE', fg.utilisateur_courant() from unnest(p_dossiers) x;
  end if;
  perform fg.ecrire_journal('factures', fid, 'EMISSION',
    (select format('Facture %s — %s — %s dossier(s) — %s € TTC', numero, t.code, array_length(p_dossiers, 1), total_ttc) from fg.factures where id = fid), null);
  return fid;
end $$;

-- Avoir : lignes négatives d'une facture (tous ses dossiers, ou certains), rattaché à la facture d'origine.
-- Les dossiers concernés sont débloqués et reviennent « à facturer » pour être refacturés. La facture d'origine reste intacte.
create function fg.emettre_avoir(p_facture bigint, p_dossiers bigint[], p_date date, p_motif text) returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare f fg.factures%rowtype; aid bigint; deja text; cibles bigint[]; af bigint;
begin
  perform fg.exiger('factures.avoir', 'Vous n''avez pas le droit de faire un avoir.');
  select * into f from fg.factures where id = p_facture;
  if not found or f.nature <> 'FACTURE' then
    raise exception using errcode = 'FG010', message = 'Un avoir se fait sur une facture.';
  end if;
  if nullif(trim(p_motif), '') is null then
    raise exception using errcode = 'FG010', message = 'Indiquez le motif de l''avoir.';
  end if;
  select array_agg(distinct dossier_id) into cibles from fg.factures_lignes
  where facture_id = p_facture and (p_dossiers is null or dossier_id = any(p_dossiers));
  if cibles is null then raise exception using errcode = 'FG010', message = 'Aucun dossier de cette facture n''est choisi.'; end if;
  select string_agg(distinct l.dossier_numero, ', ') into deja
  from fg.factures_lignes l join fg.factures a on a.id = l.facture_id
  where a.facture_origine_id = p_facture and l.dossier_id = any(cibles);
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
  from fg.factures_lignes where facture_id = p_facture and dossier_id = any(cibles) order by ordre;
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

-- Le PDF Factur-X est enregistré une seule fois, dans la transaction d'émission.
create function fg.enregistrer_pdf_facture(p_facture bigint, p_pdf bytea) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  perform fg.exiger('factures.emettre', 'Vous n''avez pas le droit d''émettre des factures.');
  insert into fg.factures_fichiers (facture_id, pdf, empreinte_sha256) values (p_facture, p_pdf, encode(ext.digest(p_pdf, 'sha256'), 'hex'));
end $$;

-- Suivi : date d'envoi, relances 1 à 4, export comptable.
create function fg.noter_suivi_facture(p_factures bigint[], p_quoi text, p_quand timestamptz default now()) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  perform fg.exiger('factures.suivre', 'Vous n''avez pas le droit de suivre les factures.');
  case p_quoi
    when 'ENVOI' then update fg.factures set envoyee_le = coalesce(envoyee_le, p_quand) where id = any(p_factures);
    when 'RELANCE1' then update fg.factures set relance1_le = p_quand::date where id = any(p_factures);
    when 'RELANCE2' then update fg.factures set relance2_le = p_quand::date where id = any(p_factures);
    when 'RELANCE3' then update fg.factures set relance3_le = p_quand::date where id = any(p_factures);
    when 'RELANCE4' then update fg.factures set relance4_le = p_quand::date where id = any(p_factures);
    when 'EXPORT' then update fg.factures set exportee_le = p_quand where id = any(p_factures);
    else raise exception using errcode = 'FG010', message = 'Suivi inconnu : ' || p_quoi;
  end case;
end $$;

-- Suivi des factures : réglé, reste dû, nombre de relances.
create view fg.v_factures_suivi with (security_invoker = true) as
select f.id, f.numero, f.nature, f.tiers_id, t.code as tiers_code, f.client->>'nom' as tiers_nom, f.client->>'email' as email,
       f.date_facture, f.date_echeance, f.total_ht, f.total_tva, f.total_ttc, f.regime_tva, f.cmr_jointes,
       f.envoyee_le, f.relance1_le, f.relance2_le, f.relance3_le, f.relance4_le, f.exportee_le, f.facture_origine_id,
       (select numero from fg.factures o where o.id = f.facture_origine_id) as facture_origine,
       coalesce((select sum(montant) from fg.reglements_affectations a where a.facture_id = f.id), 0) as regle,
       f.total_ttc - coalesce((select sum(montant) from fg.reglements_affectations a where a.facture_id = f.id), 0) as reste,
       (select max(r.date_reglement) from fg.reglements_affectations a join fg.reglements r on r.id = a.reglement_id where a.facture_id = f.id) as dernier_reglement,
       (select count(distinct dossier_id) from fg.factures_lignes l where l.facture_id = f.id) as nb_dossiers,
       f.version, f.cree_le
from fg.factures f join fg.tiers t on t.id = f.tiers_id;
grant select on fg.v_factures_suivi to fg_app, fg_sauvegarde;

-- Règlement client et son affectation sur les factures (pointage simple ; EBP reste la référence comptable).
create function fg.enregistrer_reglement(p_tiers bigint, p_date date, p_mode bigint, p_montant numeric, p_reference text,
                                         p_commentaire text, p_affectations jsonb) returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare rid bigint; a record; total numeric := 0; reste numeric;
begin
  perform fg.exiger('reglements.saisir', 'Vous n''avez pas le droit de saisir des règlements.');
  if p_montant is null or p_montant <= 0 then raise exception using errcode = 'FG010', message = 'Le montant du règlement doit être positif.'; end if;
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

create view fg.v_reglements with (security_invoker = true) as
select r.id, r.tiers_id, t.code as tiers_code, t.raison_sociale as tiers_nom, r.date_reglement, m.libelle as mode, r.montant, r.reference, r.commentaire,
       coalesce((select sum(a.montant) from fg.reglements_affectations a where a.reglement_id = r.id), 0) as affecte,
       (select string_agg(f.numero, ', ' order by f.numero) from fg.reglements_affectations a join fg.factures f on f.id = a.facture_id where a.reglement_id = r.id) as factures,
       r.version
from fg.reglements r join fg.tiers t on t.id = r.tiers_id left join fg.modes_reglement m on m.id = r.mode_reglement_id;
grant select on fg.v_reglements to fg_app, fg_sauvegarde;

grant execute on function fg.emettre_facture(bigint, bigint[], date, boolean), fg.emettre_avoir(bigint, bigint[], date, text),
  fg.enregistrer_pdf_facture(bigint, bytea), fg.noter_suivi_facture(bigint[], text, timestamptz),
  fg.enregistrer_reglement(bigint, date, bigint, numeric, text, text, jsonb), fg.regime_tva_tiers(bigint), fg.parametre(text, text) to fg_app;

-- ---------------------------------------------------------------------- droits, statut, paramètres
insert into fg.droits (code, libelle, ecran, ordre) values
  ('factures.consulter', 'Consulter les factures et les dossiers à facturer', 'Facturation', 700),
  ('factures.emettre', 'Émettre les factures', 'Facturation', 710),
  ('factures.avoir', 'Faire un avoir', 'Facturation', 720),
  ('factures.suivre', 'Suivre les factures (envoi, relances)', 'Facturation', 730),
  ('factures.exporter', 'Exporter vers la comptabilité (EBP)', 'Facturation', 740),
  ('reglements.saisir', 'Saisir les règlements clients', 'Facturation', 750);
insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, d.code from fg.types_compte t
cross join (values ('factures.consulter'), ('factures.emettre'), ('factures.avoir'), ('factures.suivre'), ('factures.exporter'), ('reglements.saisir')) d(code)
where t.nom = 'Compta';
insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, d.code from fg.types_compte t
cross join (values ('factures.consulter'), ('factures.emettre'), ('factures.avoir'), ('factures.suivre'), ('reglements.saisir')) d(code)
where t.nom = 'Secrétariat';

insert into fg.statuts (code, libelle, couleur, categorie_document_id, manuel, marque_livre, a_facturer, ordre)
select 'FACTURE', 'FACTURÉ', '#6B7280', null, false, false, false, 5
where not exists (select 1 from fg.statuts where code = 'FACTURE');

insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('facture.mention_france', 'TVA acquittée sur les encaissements.', 'Facture : mention de TVA pour un client français', 'Facturation'),
  ('facture.mention_ue', 'Autoliquidation : TVA due par le preneur (art. 283-2 du CGI, art. 196 de la directive 2006/112/CE).', 'Facture : mention pour un client professionnel de l''UE', 'Facturation'),
  ('facture.mention_hors_ue', 'TVA non applicable, article 259-1 du CGI.', 'Facture : mention pour un client hors UE', 'Facturation'),
  ('facture.conditions', 'Paiement à réception de facture. Pas d''escompte pour paiement anticipé. En cas de retard de paiement, pénalités au taux de 5 fois le taux d''intérêt légal et indemnité forfaitaire pour frais de recouvrement de 40 € (art. L441-10 du Code de commerce).',
   'Facture : conditions de paiement imprimées (échéance, pénalités, 40 €, escompte)', 'Facturation'),
  ('facture.objet_mail', 'Facture', 'Facture : objet du mail', 'Facturation'),
  ('facture.texte_mail', 'Bonjour,' || chr(10) || chr(10) || 'Veuillez trouver ci-joint notre facture et les CMR signées correspondantes.' || chr(10) || chr(10) || 'Cordialement,', 'Facture : texte du mail', 'Facturation'),
  ('relance.objet_mail', 'Relance : facture(s) impayée(s)', 'Relance : objet du mail', 'Facturation'),
  ('relance.jours', '7;15;30;45', 'Relances : nombre de jours après l''échéance pour les relances 1, 2, 3 et 4', 'Facturation'),
  ('relance.texte1', 'Sauf erreur de notre part, la ou les factures ci-dessous restent impayées à ce jour. Nous vous remercions de bien vouloir procéder à leur règlement dans les meilleurs délais.', 'Relance 1 : texte de la lettre', 'Facturation'),
  ('relance.texte2', 'Malgré notre précédent courrier, la ou les factures ci-dessous restent impayées. Nous vous prions de régulariser cette situation sous huit jours.', 'Relance 2 : texte de la lettre', 'Facturation'),
  ('relance.texte3', 'Malgré nos relances, la ou les factures ci-dessous restent impayées. Sans règlement de votre part sous huit jours, nous appliquerons les pénalités de retard et l''indemnité forfaitaire de 40 € prévues à nos conditions.', 'Relance 3 : texte de la lettre', 'Facturation'),
  ('relance.texte4', 'MISE EN DEMEURE. Malgré nos relances restées sans effet, la ou les factures ci-dessous restent impayées. Nous vous mettons en demeure de les régler sous huit jours, faute de quoi nous engagerons une procédure de recouvrement.', 'Relance 4 (mise en demeure) : texte de la lettre', 'Facturation'),
  ('ebp.journal', 'VE', 'Export EBP : code du journal des ventes', 'Facturation'),
  ('ebp.compte_vente', '706000', 'Export EBP : compte de vente par défaut (si l''article n''en a pas)', 'Facturation'),
  ('ebp.compte_tva', '445710', 'Export EBP : compte de TVA collectée', 'Facturation'),
  ('ebp.compte_client', '411000', 'Export EBP : compte collectif clients', 'Facturation');
