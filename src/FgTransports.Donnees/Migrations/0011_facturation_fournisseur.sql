-- =====================================================================================================
-- FG Transports — Lot 7 — Facturation fournisseur (sous-traitants)
-- Factures attendues d'après les prix d'achat des dossiers, factures reçues (PDF rattaché à une ou plusieurs
-- lignes), états attendue → reçue → écart → validée → payée, litige à tout moment, export des achats vers EBP.
-- Écart : montant HT de la facture ≠ total HT attendu, au centime près (choix de Ludovic).
-- =====================================================================================================

-- États : les codes portent les règles, les libellés et couleurs se règlent dans Paramètres.
create table fg.etats_factures_fournisseurs (
  id bigint generated always as identity primary key,
  code text not null unique,
  libelle text not null,
  couleur text not null,
  ordre int not null default 0,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);
insert into fg.etats_factures_fournisseurs (code, libelle, couleur, ordre) values
  ('ATTENDUE', 'Attendue', '#94A3B8', 1),
  ('RECUE', 'Reçue', '#3B82F6', 2),
  ('ECART', 'Écart', '#F59E0B', 3),
  ('VALIDEE', 'Validée (bon pour paiement)', '#8B5CF6', 4),
  ('PAYEE', 'Payée', '#16A34A', 5),
  ('LITIGE', 'Litige', '#DC2626', 6);
call fg.equiper_table('fg.etats_factures_fournisseurs', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
create function fg.etat_fournisseur_fixe() returns trigger
language plpgsql as $$
begin
  if tg_op = 'INSERT' or tg_op = 'DELETE' or new.code <> old.code then
    raise exception using errcode = 'FG010', message = 'Les états des factures fournisseurs sont fixes : seuls leur libellé et leur couleur se modifient.';
  end if;
  return new;
end $$;
create trigger a0_fixe before insert or update or delete on fg.etats_factures_fournisseurs
  for each row when (session_user = 'fg_app') execute function fg.etat_fournisseur_fixe();

create table fg.factures_fournisseurs (
  id bigint generated always as identity primary key,
  tiers_id bigint not null references fg.tiers,
  numero text not null,                     -- numéro de la facture chez le sous-traitant
  date_facture date not null,
  date_echeance date,
  montant_ht numeric(12,2) not null,
  montant_tva numeric(12,2) not null default 0,
  montant_ttc numeric(12,2) generated always as (montant_ht + montant_tva) stored,
  etat text not null default 'RECUE' check (etat in ('RECUE', 'VALIDEE', 'PAYEE', 'LITIGE')),
  etat_avant_litige text,
  commentaire text,
  validee_par bigint, validee_le timestamptz,
  payee_le date,
  exportee_le timestamptz,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz,
  unique (tiers_id, numero)
);
create index on fg.factures_fournisseurs (date_facture);

-- Une ligne attendue = un dossier × un sous-traitant ; elle n'est rattachée qu'à une seule facture.
create table fg.factures_fournisseurs_dossiers (
  id bigint generated always as identity primary key,
  facture_fournisseur_id bigint not null references fg.factures_fournisseurs on delete cascade,
  dossier_id bigint not null references fg.dossiers,
  tiers_id bigint not null references fg.tiers,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz,
  unique (dossier_id, tiers_id)
);
create index on fg.factures_fournisseurs_dossiers (facture_fournisseur_id);

-- Toutes les écritures passent par les fonctions ci-dessous (droits et règles d'état).
call fg.equiper_table('fg.factures_fournisseurs', null, null, null, true);
call fg.equiper_table('fg.factures_fournisseurs_dossiers', null, null, null, true);

-- ---------------------------------------------------------------------- attendu
-- Le sous-traitant d'une ligne d'achat : celui de la ligne, sinon « Livraison par » ou « Enlèvement par » s'il est sous-traitant.
create view fg.v_achats_attendus with (security_invoker = true) as
select p.dossier_id,
       coalesce(p.sous_traitant_id,
                case when lp.est_sous_traitant and not lp.est_chauffeur and not coalesce(lp.est_agence, false) then d.livraison_par_id end,
                case when ep.est_sous_traitant and not ep.est_chauffeur and not coalesce(ep.est_agence, false) then d.enlevement_par_id end) as tiers_id,
       sum(round(p.quantite * p.prix_achat, 2)) as montant_attendu
from fg.dossiers_prefacturation p
join fg.dossiers d on d.id = p.dossier_id
left join fg.tiers lp on lp.id = d.livraison_par_id
left join fg.tiers ep on ep.id = d.enlevement_par_id
where coalesce(p.prix_achat, 0) <> 0
group by 1, 2;

-- Total attendu des lignes rattachées à une facture.
create function fg.attendu_facture_fournisseur(p_facture bigint) returns numeric
language sql stable security definer set search_path = fg, pg_temp as $$
  select coalesce(sum(a.montant_attendu), 0)
  from fg.factures_fournisseurs_dossiers l
  join fg.v_achats_attendus a on a.dossier_id = l.dossier_id and a.tiers_id = l.tiers_id
  where l.facture_fournisseur_id = p_facture
$$;

-- État affiché : une facture reçue dont le HT diffère de l'attendu est en ÉCART (recalculé à tout moment).
create function fg.etat_affiche_fournisseur(p_etat text, p_ht numeric, p_attendu numeric) returns text
language sql immutable as $$
  select case when p_etat is null then 'ATTENDUE'
              when p_etat = 'RECUE' and p_ht <> p_attendu then 'ECART'
              else p_etat end
$$;

create view fg.v_factures_fournisseurs with (security_invoker = true) as
select f.id, f.tiers_id, t.code as tiers_code, t.raison_sociale as tiers_nom, f.numero, f.date_facture, f.date_echeance,
       f.montant_ht, f.montant_tva, f.montant_ttc, f.etat as etat_enregistre, x.attendu,
       f.montant_ht - x.attendu as ecart,
       fg.etat_affiche_fournisseur(f.etat, f.montant_ht, x.attendu) as etat,
       e.libelle as etat_libelle, e.couleur as etat_couleur,
       (select count(*) from fg.factures_fournisseurs_dossiers l where l.facture_fournisseur_id = f.id) as nb_dossiers,
       (select string_agg(d.numero, ', ' order by d.numero) from fg.factures_fournisseurs_dossiers l join fg.dossiers d on d.id = l.dossier_id
         where l.facture_fournisseur_id = f.id) as dossiers,
       f.commentaire, f.validee_le, f.payee_le, f.exportee_le,
       (select u.login from fg.utilisateurs u where u.id = f.validee_par) as validee_par,
       (select doc.id from fg.documents doc where doc.objet_type = 'factures_fournisseurs' and doc.objet_id = f.id order by doc.id desc limit 1) as document_id,
       f.version, f.cree_le
from fg.factures_fournisseurs f
join fg.tiers t on t.id = f.tiers_id
cross join lateral (select fg.attendu_facture_fournisseur(f.id) as attendu) x
join fg.etats_factures_fournisseurs e on e.code = fg.etat_affiche_fournisseur(f.etat, f.montant_ht, x.attendu);

-- Le tableau : une ligne par dossier × sous-traitant (attendue, ou rattachée à une facture).
create view fg.v_achats with (security_invoker = true) as
with lignes as (
  select coalesce(a.dossier_id, l.dossier_id) as dossier_id, coalesce(a.tiers_id, l.tiers_id) as tiers_id,
         coalesce(a.montant_attendu, 0) as montant_attendu, l.facture_fournisseur_id
  from fg.v_achats_attendus a
  full join fg.factures_fournisseurs_dossiers l on l.dossier_id = a.dossier_id and l.tiers_id = a.tiers_id
)
select x.dossier_id, d.numero, d.date_enlevement, d.date_livraison, sd.libelle as statut_dossier,
       o.code as donneur_code, x.tiers_id, t.code as tiers_code, t.raison_sociale as tiers_nom, x.montant_attendu,
       x.facture_fournisseur_id, f.numero as facture_numero, f.date_facture, f.montant_ht as facture_ht, f.attendu as facture_attendu,
       f.ecart as facture_ecart, coalesce(f.etat, 'ATTENDUE') as etat,
       coalesce(f.etat_libelle, e.libelle) as etat_libelle, coalesce(f.etat_couleur, e.couleur) as etat_couleur,
       f.document_id, f.version as facture_version,
       coalesce(ex.ville, d.expediteur_ponctuel->>'Ville') as exp_ville, coalesce(de.ville, d.destinataire_ponctuel->>'Ville') as des_ville
from lignes x
join fg.dossiers d on d.id = x.dossier_id
left join fg.statuts sd on sd.id = d.statut_id
left join fg.tiers o on o.id = d.donneur_ordre_id
left join fg.tiers t on t.id = x.tiers_id
left join fg.tiers ex on ex.id = d.expediteur_id
left join fg.tiers de on de.id = d.destinataire_id
left join fg.v_factures_fournisseurs f on f.id = x.facture_fournisseur_id
join fg.etats_factures_fournisseurs e on e.code = 'ATTENDUE';

grant select on fg.v_achats_attendus, fg.v_factures_fournisseurs, fg.v_achats to fg_app, fg_sauvegarde;

-- ---------------------------------------------------------------------- écritures
create function fg.verifier_version_fournisseur(f fg.factures_fournisseurs, p_version int) returns void
language plpgsql as $$
begin
  if p_version is not null and f.version <> p_version then
    raise exception using errcode = 'FG001', message = format('La facture %s a été modifiée entre-temps par quelqu''un d''autre. Actualisez.', f.numero);
  end if;
end $$;

-- Crée ou modifie une facture reçue et ses lignes rattachées. Modifiable tant qu'elle n'est pas validée.
create function fg.enregistrer_facture_fournisseur(p_id bigint, p_version int, p_tiers bigint, p_numero text, p_date date, p_echeance date,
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
    if f.etat not in ('RECUE', 'LITIGE') then
      raise exception using errcode = 'FG015', message = format('La facture %s est %s : remettez-la en « reçue » pour la modifier.', f.numero, lower(f.etat));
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

-- Changement d'état : RECUE (retour), VALIDEE (bon pour paiement), PAYEE, LITIGE, ou sortie de litige.
create function fg.changer_etat_facture_fournisseur(p_id bigint, p_version int, p_etat text, p_commentaire text, p_date date default current_date)
returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare f fg.factures_fournisseurs%rowtype; attendu numeric; com text := nullif(trim(p_commentaire), '');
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
        perform fg.exiger('fournisseurs.saisir', 'Vous n''avez pas le droit de modifier les factures des sous-traitants.');
        update fg.factures_fournisseurs set etat = 'RECUE', etat_avant_litige = null, commentaire = coalesce(com, commentaire) where id = p_id;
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
  perform fg.ecrire_journal('factures_fournisseurs', p_id, 'ETAT_' || p_etat,
    format('Facture %s : %s → %s%s', f.numero, f.etat, p_etat, coalesce(' — ' || com, '')), null);
end $$;

-- Suppression (saisie erronée) : seulement si elle n'est ni validée, ni payée, ni exportée. Le PDF reste sur le serveur.
create function fg.supprimer_facture_fournisseur(p_id bigint, p_version int) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare f fg.factures_fournisseurs%rowtype;
begin
  perform fg.exiger('fournisseurs.saisir', 'Vous n''avez pas le droit de supprimer les factures des sous-traitants.');
  select * into f from fg.factures_fournisseurs where id = p_id for update;
  if not found then return; end if;
  perform fg.verifier_version_fournisseur(f, p_version);
  if f.etat not in ('RECUE', 'LITIGE') or f.exportee_le is not null then
    raise exception using errcode = 'FG015', message = 'Une facture validée, payée ou exportée ne se supprime pas.';
  end if;
  delete from fg.documents where objet_type = 'factures_fournisseurs' and objet_id = p_id;
  delete from fg.factures_fournisseurs where id = p_id;
  perform fg.ecrire_journal('factures_fournisseurs', p_id, 'SUPPRESSION', format('Facture %s supprimée (lignes de nouveau attendues)', f.numero), null);
end $$;

create function fg.noter_export_factures_fournisseurs(p_factures bigint[]) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  perform fg.exiger('fournisseurs.exporter', 'Vous n''avez pas le droit d''exporter vers la comptabilité.');
  update fg.factures_fournisseurs set exportee_le = now() where id = any(p_factures);
end $$;

revoke execute on function fg.enregistrer_facture_fournisseur(bigint, int, bigint, text, date, date, numeric, numeric, text, bigint[]),
  fg.changer_etat_facture_fournisseur(bigint, int, text, text, date), fg.supprimer_facture_fournisseur(bigint, int),
  fg.noter_export_factures_fournisseurs(bigint[]) from public;
grant execute on function fg.enregistrer_facture_fournisseur(bigint, int, bigint, text, date, date, numeric, numeric, text, bigint[]),
  fg.changer_etat_facture_fournisseur(bigint, int, text, text, date), fg.supprimer_facture_fournisseur(bigint, int),
  fg.noter_export_factures_fournisseurs(bigint[]), fg.attendu_facture_fournisseur(bigint), fg.etat_affiche_fournisseur(text, numeric, numeric) to fg_app;

-- ---------------------------------------------------------------------- droits et paramètres
insert into fg.droits (code, libelle, ecran, ordre) values
  ('fournisseurs.consulter', 'Consulter les factures des sous-traitants', 'Facturation', 800),
  ('fournisseurs.saisir', 'Enregistrer les factures reçues des sous-traitants (PDF, litige)', 'Facturation', 810),
  ('fournisseurs.valider', 'Valider les factures des sous-traitants (bon pour paiement)', 'Facturation', 820),
  ('fournisseurs.payer', 'Noter les factures des sous-traitants payées', 'Facturation', 830),
  ('fournisseurs.exporter', 'Exporter les achats vers la comptabilité (EBP)', 'Facturation', 840);
insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, d.code from fg.types_compte t
cross join (values ('fournisseurs.consulter'), ('fournisseurs.saisir'), ('fournisseurs.valider'), ('fournisseurs.payer'), ('fournisseurs.exporter')) d(code)
where t.nom = 'Compta';
insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, d.code from fg.types_compte t
cross join (values ('fournisseurs.consulter'), ('fournisseurs.saisir')) d(code)
where t.nom = 'Secrétariat';
insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, 'fournisseurs.consulter' from fg.types_compte t where t.nom = 'Exploitation';

insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('ebp.journal_achats', 'HA', 'Export EBP : code du journal des achats', 'Facturation'),
  ('ebp.compte_achat', '611000', 'Export EBP : compte de charge de la sous-traitance', 'Facturation'),
  ('ebp.compte_tva_deductible', '445660', 'Export EBP : compte de TVA déductible', 'Facturation'),
  ('ebp.compte_fournisseur', '401000', 'Export EBP : compte collectif fournisseurs', 'Facturation'),
  ('ebp.compte_autoliq_deductible', '445662', 'Export EBP : TVA déductible sur autoliquidation (sous-traitant UE)', 'Facturation'),
  ('ebp.compte_autoliq_due', '445200', 'Export EBP : TVA due intracommunautaire (autoliquidation)', 'Facturation'),
  ('ebp.taux_autoliquidation', '20', 'Export EBP : taux de TVA de l''autoliquidation (%)', 'Facturation'),
  ('fournisseurs.delai_jours', '30', 'Factures sous-traitants : échéance proposée (jours après la date de facture)', 'Facturation');
