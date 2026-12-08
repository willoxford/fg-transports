-- =====================================================================================================
-- FG Transports — Lot 5 — Palettes Europe et hausse gasoil
-- =====================================================================================================

-- ---------------------------------------------------------------------- palettes Europe (§13)
-- Un mouvement par dossier (saisi au retour de la CMR signée), plus des régularisations sans dossier.
-- Solde avec le donneur d'ordre = palettes chargées − palettes rendues à l'expéditeur.
-- Positif : nous devons des palettes au donneur d'ordre. Négatif : c'est lui qui nous en doit.
create table fg.palettes_mouvements (
  id bigint generated always as identity primary key,
  tiers_id bigint not null references fg.tiers,              -- le donneur d'ordre
  dossier_id bigint unique references fg.dossiers on delete cascade,
  date_mouvement date not null default current_date,
  chargees int not null default 0 check (chargees >= 0),
  rendues int not null default 0 check (rendues >= 0),
  livrees int not null default 0 check (livrees >= 0),
  recues int not null default 0 check (recues >= 0),
  commentaire text,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);
create index on fg.palettes_mouvements (tiers_id, date_mouvement);

-- Le mouvement d'un dossier suit toujours le donneur d'ordre du dossier.
create function fg.palettes_suivre_donneur() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if new.donneur_ordre_id is not null and new.donneur_ordre_id is distinct from old.donneur_ordre_id then
    update fg.palettes_mouvements set tiers_id = new.donneur_ordre_id where dossier_id = new.id;
  end if;
  return new;
end $$;
create trigger y_palettes after update of donneur_ordre_id on fg.dossiers for each row execute function fg.palettes_suivre_donneur();

create function fg.palettes_completer() returns trigger
language plpgsql as $$
begin
  if new.dossier_id is not null then
    select donneur_ordre_id into new.tiers_id from fg.dossiers where id = new.dossier_id;
    if new.tiers_id is null then
      raise exception using errcode = 'FG010', message = 'Le dossier n''a pas de donneur d''ordre : impossible de suivre ses palettes.';
    end if;
  end if;
  return new;
end $$;
create trigger a0_completer before insert or update on fg.palettes_mouvements for each row execute function fg.palettes_completer();

call fg.equiper_table('fg.palettes_mouvements', 'palettes.saisir', 'palettes.saisir', 'palettes.saisir');

-- Soldes par donneur d'ordre.
create view fg.v_palettes_soldes with (security_invoker = true) as
select t.id as tiers_id, t.code, t.raison_sociale, t.email,
       sum(m.chargees) as chargees, sum(m.rendues) as rendues, sum(m.livrees) as livrees, sum(m.recues) as recues,
       sum(m.chargees - m.rendues) as solde, max(m.date_mouvement) as dernier_mouvement, count(*) as nb_mouvements
from fg.palettes_mouvements m join fg.tiers t on t.id = m.tiers_id
group by t.id, t.code, t.raison_sociale, t.email;

-- Palettes non apurées : dossiers « palettes consignées » dont le solde n'est pas à zéro,
-- ou livrés sans que la grille palettes ait été remplie.
create view fg.v_palettes_non_apurees with (security_invoker = true) as
select d.id as dossier_id, d.numero, d.date_enlevement, d.donneur_ordre_id as tiers_id, t.code as donneur_code,
       t.raison_sociale as donneur_nom, d.palettes_nombre,
       m.chargees, m.rendues, m.livrees, m.recues, m.chargees - m.rendues as solde,
       case when m.id is null then 'Grille non remplie' else 'Solde non nul' end as motif
from fg.dossiers d
left join fg.palettes_mouvements m on m.dossier_id = d.id
left join fg.tiers t on t.id = d.donneur_ordre_id
where (d.palettes_consignees or m.id is not null)
  and ((m.id is null and d.livre_le is not null) or (m.id is not null and m.chargees <> m.rendues));

grant select on fg.v_palettes_soldes, fg.v_palettes_non_apurees to fg_app, fg_sauvegarde;

-- ---------------------------------------------------------------------- hausse gasoil (§14)
alter table fg.tiers add column soumis_hausse_gasoil boolean not null default false;

create table fg.hausses_gasoil (
  id bigint generated always as identity primary key,
  periode_debut date not null,
  periode_fin date not null,
  pourcentage numeric(7,3) not null check (pourcentage > 0 and pourcentage < 100),
  article_base_id bigint not null references fg.articles,
  article_hausse_id bigint not null references fg.articles,
  annulee boolean not null default false,
  annulee_par bigint, annulee_le timestamptz,
  nb_dossiers int not null default 0,
  montant_total numeric(12,2) not null default 0,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz,
  check (periode_fin >= periode_debut)
);
create table fg.hausses_gasoil_tiers (
  hausse_id bigint not null references fg.hausses_gasoil on delete cascade,
  tiers_id bigint not null references fg.tiers,
  primary key (hausse_id, tiers_id)
);
alter table fg.dossiers_prefacturation add column hausse_gasoil_id bigint references fg.hausses_gasoil;
create index on fg.dossiers_prefacturation (hausse_gasoil_id);

call fg.equiper_table('fg.hausses_gasoil', 'gasoil.appliquer', 'gasoil.appliquer', 'gasoil.appliquer');
alter table fg.hausses_gasoil_tiers enable row level security;
create policy session_valide on fg.hausses_gasoil_tiers to fg_app using ((select fg.session_valide()));
grant select on fg.hausses_gasoil_tiers to fg_app;
grant select on fg.hausses_gasoil_tiers to fg_sauvegarde;

-- Montant de l'article de base d'un dossier (somme de ses lignes, hors lignes de hausse).
create function fg.gasoil_base(p_dossier bigint, p_article bigint) returns numeric
language sql stable security definer set search_path = fg, pg_temp as $$
  select coalesce(sum(round(quantite * coalesce(prix_vente, 0), 2)), 0)
  from fg.dossiers_prefacturation where dossier_id = p_dossier and article_id = p_article and hausse_gasoil_id is null
$$;

-- Ligne de hausse = % × montant de l'article de base, arrondi au centime.
create function fg.gasoil_montant(p_base numeric, p_pourcentage numeric) returns numeric
language sql immutable as $$ select round(p_base * p_pourcentage / 100, 2) $$;

-- La hausse active qui s'applique à un dossier (aucune s'il est facturé, non facturable, ou hors période).
create function fg.gasoil_hausse_du_dossier(p_dossier bigint) returns bigint
language sql stable security definer set search_path = fg, pg_temp as $$
  select h.id from fg.dossiers d
  join fg.hausses_gasoil_tiers ht on ht.tiers_id = d.donneur_ordre_id
  join fg.hausses_gasoil h on h.id = ht.hausse_id and not h.annulee
  where d.id = p_dossier and d.facturable and d.facture_le is null and not d.verrouille
    and d.date_enlevement between h.periode_debut and h.periode_fin
  order by h.id desc limit 1
$$;

-- Met la ligne de hausse d'un dossier en accord avec les règles. Ne touche jamais un dossier facturé.
create function fg.gasoil_recalculer_dossier(p_dossier bigint) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare d fg.dossiers%rowtype; h fg.hausses_gasoil%rowtype; hid bigint; base numeric; montant numeric; tva bigint; lib text;
        existante fg.dossiers_prefacturation%rowtype;
begin
  select * into d from fg.dossiers where id = p_dossier;
  if not found or d.facture_le is not null or d.verrouille then return; end if;
  hid := fg.gasoil_hausse_du_dossier(p_dossier);
  if hid is not null then
    select * into h from fg.hausses_gasoil where id = hid;
    base := fg.gasoil_base(p_dossier, h.article_base_id);
    montant := fg.gasoil_montant(base, h.pourcentage);
  end if;
  if hid is null or montant = 0 then
    delete from fg.dossiers_prefacturation where dossier_id = p_dossier and hausse_gasoil_id is not null;
    return;
  end if;
  delete from fg.dossiers_prefacturation where dossier_id = p_dossier and hausse_gasoil_id is not null and hausse_gasoil_id <> hid;
  select * into existante from fg.dossiers_prefacturation where dossier_id = p_dossier and hausse_gasoil_id = hid order by id limit 1;
  delete from fg.dossiers_prefacturation where dossier_id = p_dossier and hausse_gasoil_id = hid and id <> existante.id;
  lib := format('%s %s %%', (select libelle from fg.articles where id = h.article_hausse_id), trim(to_char(h.pourcentage, 'FM990D099')));
  if existante.id is null then
    select coalesce(p.taux_tva_id, a.taux_tva_id) into tva from fg.dossiers_prefacturation p join fg.articles a on a.id = p.article_id
    where p.dossier_id = p_dossier and p.article_id = h.article_base_id and p.hausse_gasoil_id is null order by p.ordre, p.id limit 1;
    insert into fg.dossiers_prefacturation (dossier_id, ordre, article_id, libelle, quantite, prix_vente, taux_tva_id, hausse_gasoil_id)
    values (p_dossier, coalesce((select max(ordre) + 1 from fg.dossiers_prefacturation where dossier_id = p_dossier), 0),
            h.article_hausse_id, lib, 1, montant, coalesce(tva, (select taux_tva_id from fg.articles where id = h.article_hausse_id)), hid);
  elsif existante.prix_vente is distinct from montant or existante.quantite <> 1 or existante.prix_achat is not null
        or existante.libelle is distinct from lib or existante.article_id <> h.article_hausse_id then
    update fg.dossiers_prefacturation set prix_vente = montant, quantite = 1, prix_achat = null, sous_traitant_id = null,
      libelle = lib, article_id = h.article_hausse_id
    where id = existante.id;
  end if;
end $$;

-- Recalcul automatique : dossier créé ou modifié dans la période, montant de l'article de base changé.
create function fg.gasoil_apres_prefacturation() returns trigger
language plpgsql as $$
begin
  if pg_trigger_depth() = 1 then
    perform fg.gasoil_recalculer_dossier(coalesce(new.dossier_id, old.dossier_id));
  end if;
  return null;
end $$;
create trigger y_gasoil after insert or update or delete on fg.dossiers_prefacturation
  for each row execute function fg.gasoil_apres_prefacturation();

create function fg.gasoil_apres_dossier() returns trigger
language plpgsql as $$
begin
  if pg_trigger_depth() = 1 then perform fg.gasoil_recalculer_dossier(new.id); end if;
  return null;
end $$;
create trigger y_gasoil after update of date_enlevement, donneur_ordre_id, facturable on fg.dossiers
  for each row execute function fg.gasoil_apres_dossier();

-- Dossiers concernés (pour l'aperçu et l'application) : même règle que le recalcul.
create function fg.gasoil_dossiers_concernes(p_tiers bigint[], p_debut date, p_fin date, p_pourcentage numeric, p_article_base bigint)
returns table (dossier_id bigint, numero text, date_enlevement date, tiers_id bigint, tiers_code text, tiers_nom text,
               base numeric, montant numeric, deja_soumis boolean)
language sql stable security definer set search_path = fg, pg_temp as $$
  select d.id, d.numero, d.date_enlevement, t.id, t.code, t.raison_sociale,
         fg.gasoil_base(d.id, p_article_base), fg.gasoil_montant(fg.gasoil_base(d.id, p_article_base), p_pourcentage),
         fg.gasoil_hausse_du_dossier(d.id) is not null
  from fg.dossiers d join fg.tiers t on t.id = d.donneur_ordre_id
  where d.donneur_ordre_id = any(p_tiers) and d.date_enlevement between p_debut and p_fin
    and d.facturable and d.facture_le is null and not d.verrouille
  order by t.code, d.date_enlevement, d.numero
$$;

create function fg.gasoil_totaliser(p_hausse bigint) returns void
language sql security definer set search_path = fg, pg_temp as $$
  update fg.hausses_gasoil set
    nb_dossiers = (select count(distinct dossier_id) from fg.dossiers_prefacturation where hausse_gasoil_id = p_hausse),
    montant_total = coalesce((select sum(round(quantite * prix_vente, 2)) from fg.dossiers_prefacturation where hausse_gasoil_id = p_hausse), 0)
  where id = p_hausse
$$;

create function fg.gasoil_exiger_droit() returns void
language plpgsql as $$
begin
  if session_user = 'fg_app' and not fg.a_droit('gasoil.appliquer') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit d''appliquer la hausse gasoil.';
  end if;
end $$;

-- Applique une hausse : enregistre l'opération, mémorise les tiers soumis, ajoute la ligne à tous les dossiers de la période.
-- Pas de doublon : si une hausse active couvre déjà une partie de la période pour un des tiers, on refuse (modifier son % à la place).
create function fg.appliquer_hausse_gasoil(p_tiers bigint[], p_debut date, p_fin date, p_pourcentage numeric,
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
    raise exception using errcode = 'FG013', message = format('Une hausse gasoil est déjà appliquée sur cette période pour : %s. Pour changer le pourcentage, modifiez cette hausse au lieu d''en créer une nouvelle.', conflit);
  end if;
  insert into fg.hausses_gasoil (periode_debut, periode_fin, pourcentage, article_base_id, article_hausse_id)
  values (p_debut, p_fin, p_pourcentage, p_article_base, p_article_hausse) returning id into hid;
  insert into fg.hausses_gasoil_tiers (hausse_id, tiers_id) select hid, unnest(p_tiers);
  update fg.tiers set soumis_hausse_gasoil = (id = any(p_tiers)) where soumis_hausse_gasoil <> (id = any(p_tiers)) and est_donneur_ordre;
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

-- Nouveau % pour une hausse : recalcul de toute la période, sans toucher aux dossiers facturés.
create function fg.modifier_hausse_gasoil(p_hausse bigint, p_pourcentage numeric) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare h fg.hausses_gasoil%rowtype; r record; ancien numeric;
begin
  perform fg.gasoil_exiger_droit();
  select * into h from fg.hausses_gasoil where id = p_hausse for update;
  if not found or h.annulee then
    raise exception using errcode = 'FG010', message = 'Cette hausse gasoil a été annulée : elle ne peut plus être modifiée.';
  end if;
  ancien := h.pourcentage;
  update fg.hausses_gasoil set pourcentage = p_pourcentage where id = p_hausse;
  for r in select x.dossier_id from fg.gasoil_dossiers_concernes((select array_agg(tiers_id) from fg.hausses_gasoil_tiers where hausse_id = p_hausse),
                                   h.periode_debut, h.periode_fin, p_pourcentage, h.article_base_id) x loop
    perform fg.gasoil_recalculer_dossier(r.dossier_id);
  end loop;
  perform fg.gasoil_totaliser(p_hausse);
  perform fg.ecrire_journal('hausses_gasoil', p_hausse, 'MODIFICATION',
    format('Hausse gasoil du %s au %s : %s %% → %s %% (recalcul de la période)', to_char(h.periode_debut, 'DD/MM/YYYY'),
           to_char(h.periode_fin, 'DD/MM/YYYY'), ancien, p_pourcentage), null);
end $$;

-- Annulation en une fois : les lignes des dossiers non facturés sont retirées ; celles des dossiers facturés restent.
create function fg.annuler_hausse_gasoil(p_hausse bigint) returns int
language plpgsql security definer set search_path = fg, pg_temp as $$
declare n int := 0; r record; h fg.hausses_gasoil%rowtype;
begin
  perform fg.gasoil_exiger_droit();
  select * into h from fg.hausses_gasoil where id = p_hausse for update;
  if not found or h.annulee then return 0; end if;
  update fg.hausses_gasoil set annulee = true, annulee_par = fg.utilisateur_courant(), annulee_le = now() where id = p_hausse;
  for r in select distinct p.dossier_id from fg.dossiers_prefacturation p join fg.dossiers d on d.id = p.dossier_id
           where p.hausse_gasoil_id = p_hausse and d.facture_le is null and not d.verrouille loop
    perform fg.gasoil_recalculer_dossier(r.dossier_id);
    n := n + 1;
  end loop;
  perform fg.gasoil_totaliser(p_hausse);
  perform fg.ecrire_journal('hausses_gasoil', p_hausse, 'ANNULATION',
    format('Annulation de la hausse gasoil %s %% du %s au %s : retirée de %s dossier(s) ; %s dossier(s) déjà facturé(s) gardent la leur',
           h.pourcentage, to_char(h.periode_debut, 'DD/MM/YYYY'), to_char(h.periode_fin, 'DD/MM/YYYY'), n,
           (select count(distinct dossier_id) from fg.dossiers_prefacturation where hausse_gasoil_id = p_hausse)), null);
  return n;
end $$;

grant execute on function fg.gasoil_dossiers_concernes(bigint[], date, date, numeric, bigint),
  fg.appliquer_hausse_gasoil(bigint[], date, date, numeric, bigint, bigint),
  fg.modifier_hausse_gasoil(bigint, numeric), fg.annuler_hausse_gasoil(bigint) to fg_app;

-- ---------------------------------------------------------------------- droits et paramètres
insert into fg.droits (code, libelle, ecran, ordre) values
  ('palettes.consulter', 'Consulter les soldes de palettes Europe', 'Palettes Europe', 600),
  ('palettes.saisir', 'Saisir les palettes Europe (retour de CMR, régularisations)', 'Palettes Europe', 610),
  ('gasoil.consulter', 'Consulter les hausses gasoil', 'Hausse gasoil', 620),
  ('gasoil.appliquer', 'Appliquer, modifier ou annuler une hausse gasoil', 'Hausse gasoil', 630);
insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, d.code from fg.types_compte t
cross join (values ('palettes.consulter'), ('palettes.saisir'), ('gasoil.consulter')) d(code)
where t.nom in ('Compta', 'Secrétariat');
insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, d.code from fg.types_compte t
cross join (values ('palettes.consulter'), ('gasoil.consulter')) d(code)
where t.nom = 'Exploitation';

insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('gasoil.article_hausse', '999', 'Hausse gasoil : code de l''article de la ligne ajoutée', 'Hausse gasoil'),
  ('gasoil.article_base', '301', 'Hausse gasoil : code de l''article de base proposé', 'Hausse gasoil'),
  ('palettes.grille_auto', 'oui', 'Palettes Europe : ouvrir la grille en joignant la CMR signée (oui / non)', 'Palettes Europe'),
  ('palettes.objet_recap', 'Récapitulatif palettes Europe', 'Palettes Europe : objet du mail du récapitulatif', 'Palettes Europe'),
  ('palettes.texte_recap', 'Bonjour,' || chr(10) || chr(10) || 'Veuillez trouver ci-joint le récapitulatif de vos palettes Europe.' || chr(10) || chr(10) || 'Cordialement,',
   'Palettes Europe : texte du mail du récapitulatif', 'Palettes Europe');
