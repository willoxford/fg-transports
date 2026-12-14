-- 1.38.0 — Audit de nuit n°5 (15/12/2026) : corrections après relecture des versions 1.35 à 1.37.

-- 1. Exception « facturation » du cadenas : elle ne pouvait être déclenchée que par un simple réglage de session,
--    que n'importe quelle connexion pouvait poser elle-même. Désormais, comme pour la reprise Winfret, la base note
--    la transaction d'émission dans une table que seul le propriétaire écrit, et exige le droit d'émettre.
create unlogged table if not exists fg.facturation_transactions (xid xid8 primary key);
revoke all on fg.facturation_transactions from public, fg_app;

create or replace function fg.debut_facturation() returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if session_user = 'fg_app' and not (fg.a_droit('factures.emettre') or fg.a_droit('factures.avoir')) then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit d''émettre des factures ou des avoirs.';
  end if;
  -- Ménage : transactions d'émission terminées (validées ou annulées).
  delete from fg.facturation_transactions where pg_xact_status(xid) in ('committed', 'aborted');
  insert into fg.facturation_transactions values (pg_current_xact_id()) on conflict do nothing;
end $$;
revoke all on function fg.debut_facturation() from public;
grant execute on function fg.debut_facturation() to fg_app;

create or replace function fg.en_facturation() returns boolean
language sql stable security definer set search_path = fg, pg_temp as $$
  select exists (select 1 from fg.facturation_transactions where xid = pg_current_xact_id_if_assigned())
$$;

-- 2. Paramétrage de son compte : un administrateur qui corrige la fiche pendant que la personne a la fenêtre ouverte
--    n'est plus écrasé sans prévenir (contrôle de version, comme partout). Session valide exigée.
drop function if exists fg.enregistrer_mon_compte(text, text, text, text);
create function fg.enregistrer_mon_compte(p_nom text, p_prenom text, p_telephone text, p_email text, p_version int)
returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare v_id bigint := fg.utilisateur_courant();
begin
  if v_id is null or not fg.session_valide() then
    raise exception using errcode = 'FG005', message = 'Session non valide : reconnectez-vous.';
  end if;
  perform fg.exiger_version('utilisateurs', v_id, p_version);
  if coalesce(btrim(p_nom), '') = '' then
    raise exception using errcode = 'FG008', message = 'Le nom est obligatoire.';
  end if;
  if coalesce(btrim(p_email), '') <> '' and btrim(p_email) !~ '^[^@\s]+@[^@\s]+\.[^@\s]+$' then
    raise exception using errcode = 'FG008', message = format('L''adresse e-mail « %s » n''est pas valable.', btrim(p_email));
  end if;
  update fg.utilisateurs
     set nom = btrim(p_nom), prenom = nullif(btrim(p_prenom), ''), telephone = nullif(btrim(p_telephone), ''),
         email = nullif(btrim(p_email), ''), parametrage_fait_le = now()
   where id = v_id;
  perform fg.ecrire_journal('utilisateurs', v_id, 'PARAMETRAGE', 'Paramétrage de son compte enregistré par l''utilisateur', null);
end $$;
revoke all on function fg.enregistrer_mon_compte(text, text, text, text, int) from public;
grant execute on function fg.enregistrer_mon_compte(text, text, text, text, int) to fg_app;

create or replace function fg.parametrage_a_faire() returns boolean
language sql stable security definer set search_path = fg, pg_temp as $$
  select u.parametrage_fait_le is null and not t.est_admin
    from fg.utilisateurs u join fg.types_compte t on t.id = u.type_compte_id
   where u.id = fg.utilisateur_courant() and fg.session_valide()
$$;

-- 3. Suivi des factures : la colonne « Débloqués » cherche les dossiers par facture ; index pour rester rapide
--    une fois l'historique Winfret repris.
create index if not exists dossiers_facture_id_idx on fg.dossiers (facture_id) where facture_id is not null;

-- 4. À facturer : un client dont le pays n'est pas dans la table des pays n'est plus facturé sans TVA en silence.
create or replace view fg.v_a_facturer with (security_invoker = true) as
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
         case when exists (select 1 from fg.dossiers_prefacturation p where p.dossier_id = d.id and p.prix_vente is null) then 'Prix de vente manquant' end,
         -- Décision de Ludovic (14/12/2026) : plus de TVA à 20 % par défaut sans prévenir.
         case when d.donneur_ordre_id is not null and fg.regime_tva_tiers(d.donneur_ordre_id) = 'FRANCE'
                   and exists (select 1 from fg.dossiers_prefacturation p join fg.articles a on a.id = p.article_id
                                where p.dossier_id = d.id and coalesce(p.prix_vente, 0) * p.quantite <> 0
                                  and p.taux_tva_id is null and a.taux_tva_id is null)
              then 'Taux de TVA manquant' end,
         -- Pays du client absent de la table des pays : on ne sait pas quel régime de TVA appliquer.
         case when d.donneur_ordre_id is not null and fg.regime_tva_tiers(d.donneur_ordre_id) is null
              then 'Pays du client inconnu (TVA)' end
       ) as anomalies
from fg.dossiers d
left join fg.tiers t on t.id = d.donneur_ordre_id
left join fg.tiers e on e.id = d.expediteur_id
left join fg.tiers x on x.id = d.destinataire_id
where d.livre_le is not null and d.facturable and d.facture_le is null
  and not exists (select 1 from fg.dossiers_archives a where a.dossier_id = d.id);

-- 5. Totaux des hausses gasoil : on ne réécrit la hausse que si ses totaux changent vraiment (sinon sa version
--    montait à chaque ligne touchée, et la personne qui la modifiait recevait un faux conflit).
create or replace function fg.gasoil_totaliser(p_hausse bigint) returns void
language sql security definer set search_path = fg, pg_temp as $$
  update fg.hausses_gasoil h set nb_dossiers = t.nb, montant_total = t.montant
    from (select count(distinct dossier_id) as nb, coalesce(sum(round(quantite * prix_vente, 2)), 0) as montant
            from fg.dossiers_prefacturation where hausse_gasoil_id = p_hausse) t
   where h.id = p_hausse and (h.nb_dossiers, h.montant_total) is distinct from (t.nb, t.montant)
$$;

-- 6. Étapes : quand une règle propre au sens du dossier existe, elle remplace l'étape (pas encore groupée) créée
--    par la règle « tous sens » de même nature.
create or replace function fg.generer_etapes(p_dossier bigint) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare d fg.dossiers%rowtype;
begin
  select * into d from fg.dossiers where id = p_dossier;
  if d.id is null then return; end if;
  delete from fg.etapes e where e.dossier_id = p_dossier and e.groupage_id is null
    and not exists (select 1 from (select distinct on (r.nature) r.nature, r.type_planning_id
                                     from fg.regles_etapes r
                                    where r.service_id = d.service_id and (r.sens_id is null or r.sens_id = d.sens_id)
                                    order by r.nature, r.sens_id nulls last, r.ordre, r.id) g
                     where g.nature = e.nature and g.type_planning_id = e.type_planning_id);
  insert into fg.etapes (dossier_id, ordre, nature, type_planning_id)
  select distinct on (r.nature) p_dossier, r.ordre, r.nature, r.type_planning_id
    from fg.regles_etapes r
   where r.service_id = d.service_id and (r.sens_id is null or r.sens_id = d.sens_id)
     and not exists (select 1 from fg.etapes e where e.dossier_id = p_dossier and e.nature = r.nature)
   order by r.nature, r.sens_id nulls last, r.ordre, r.id;
end $$;
