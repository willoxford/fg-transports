-- 1.29.0 — Envoi facture / CMR selon la fiche client, étapes de recouvrement paramétrables, alerte du matin.

-- ---------------------------------------------------------------------- envoi des CMR
-- Sur chaque client : les CMR signées partent avec la facture (adresse de facturation)
-- ou dans un mail à part, à l'adresse de contact.
alter table fg.tiers add column cmr_mail_separe boolean not null default false;

insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('facture.objet_mail_cmr', 'CMR signées', 'Facture : objet du mail des CMR envoyées à part', 'Facturation'),
  ('facture.texte_mail_cmr', 'Bonjour,' || chr(10) || chr(10) || 'Veuillez trouver ci-joint les CMR signées correspondant à nos factures.' || chr(10) || chr(10) || 'Cordialement,',
   'Facture : texte du mail des CMR envoyées à part', 'Facturation')
on conflict (cle) do nothing;

-- ---------------------------------------------------------------------- étapes de recouvrement
-- Relance 1, 2, 3, mise en demeure, huissier… : nom, ordre, délai après l'échéance et texte de la lettre réglables par l'administrateur.
-- Une étape sans délai n'est jamais proposée toute seule : on la note à la main (huissier par exemple).
create table fg.etapes_recouvrement (
  id bigint generated always as identity primary key,
  code text not null unique,
  libelle text not null,
  ordre int not null default 0,
  jours int check (jours is null or jours >= 0),
  objet_lettre text,
  texte text,
  actif boolean not null default true,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);
call fg.equiper_table('fg.etapes_recouvrement', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');

do $$
declare
  j int[] := array[7, 15, 30, 45];
  p text := (select valeur from fg.parametres where cle = 'relance.jours');
  lu int[];
begin
  select array_agg(x::int) into lu from unnest(string_to_array(regexp_replace(coalesce(p, ''), '[ ,]', ';', 'g'), ';')) x where x ~ '^\d+$';
  if coalesce(array_length(lu, 1), 0) >= 4 then j := lu[1:4]; end if;
  insert into fg.etapes_recouvrement (code, libelle, ordre, jours, objet_lettre, texte) values
    ('RELANCE1', 'Relance 1', 10, j[1], 'Relance n° 1 — factures impayées', (select valeur from fg.parametres where cle = 'relance.texte1')),
    ('RELANCE2', 'Relance 2', 20, j[2], 'Relance n° 2 — factures impayées', (select valeur from fg.parametres where cle = 'relance.texte2')),
    ('RELANCE3', 'Relance 3', 30, j[3], 'Relance n° 3 — factures impayées', (select valeur from fg.parametres where cle = 'relance.texte3')),
    ('MISE_EN_DEMEURE', 'Mise en demeure', 40, j[4], 'MISE EN DEMEURE DE PAYER', (select valeur from fg.parametres where cle = 'relance.texte4')),
    ('HUISSIER', 'Huissier', 50, null, null, null);
end $$;

-- Étapes faites, facture par facture.
create table fg.factures_recouvrement (
  id bigint generated always as identity primary key,
  facture_id bigint not null references fg.factures on delete cascade,
  etape_id bigint not null references fg.etapes_recouvrement,
  fait_le date not null,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz,
  unique (facture_id, etape_id)
);
call fg.equiper_table('fg.factures_recouvrement', null, null, null, true);

insert into fg.factures_recouvrement (facture_id, etape_id, fait_le)
select f.id, e.id, x.le
  from fg.factures f
 cross join lateral (values ('RELANCE1', f.relance1_le), ('RELANCE2', f.relance2_le), ('RELANCE3', f.relance3_le), ('MISE_EN_DEMEURE', f.relance4_le)) x(code, le)
  join fg.etapes_recouvrement e on e.code = x.code
 where x.le is not null;

-- Les délais et textes sont désormais dans la table des étapes.
delete from fg.parametres where cle in ('relance.jours', 'relance.texte1', 'relance.texte2', 'relance.texte3', 'relance.texte4');

create function fg.noter_recouvrement(p_factures bigint[], p_etape bigint, p_le date default current_date) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare e fg.etapes_recouvrement%rowtype; fid bigint;
begin
  perform fg.exiger('factures.suivre', 'Vous n''avez pas le droit de suivre les factures.');
  select * into e from fg.etapes_recouvrement where id = p_etape;
  if not found then raise exception using errcode = 'FG010', message = 'Étape de recouvrement inconnue.'; end if;
  foreach fid in array p_factures loop
    insert into fg.factures_recouvrement (facture_id, etape_id, fait_le) values (fid, p_etape, p_le)
    on conflict (facture_id, etape_id) do update set fait_le = excluded.fait_le;
    perform fg.ecrire_journal('factures', fid, 'RECOUVREMENT', format('%s le %s', e.libelle, to_char(p_le, 'DD/MM/YYYY')), null);
  end loop;
end $$;

create function fg.retirer_recouvrement(p_factures bigint[], p_etape bigint) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare fid bigint;
begin
  perform fg.exiger('factures.suivre', 'Vous n''avez pas le droit de suivre les factures.');
  foreach fid in array p_factures loop
    if exists (select 1 from fg.factures_recouvrement where facture_id = fid and etape_id = p_etape) then
      delete from fg.factures_recouvrement where facture_id = fid and etape_id = p_etape;
      perform fg.ecrire_journal('factures', fid, 'RECOUVREMENT',
        'Étape retirée : ' || (select libelle from fg.etapes_recouvrement where id = p_etape), null);
    end if;
  end loop;
end $$;

revoke all on function fg.noter_recouvrement(bigint[], bigint, date), fg.retirer_recouvrement(bigint[], bigint) from public;
grant execute on function fg.noter_recouvrement(bigint[], bigint, date), fg.retirer_recouvrement(bigint[], bigint) to fg_app;

-- Suivi : on ajoute en fin de vue les étapes faites, l'adresse d'envoi actuelle du client et son choix pour les CMR.
create or replace view fg.v_factures_suivi with (security_invoker = true) as
select f.id, f.numero, f.nature, f.tiers_id, t.code as tiers_code, f.client->>'nom' as tiers_nom, f.client->>'email' as email,
       f.date_facture, f.date_echeance, f.total_ht, f.total_tva, f.total_ttc, f.regime_tva, f.cmr_jointes,
       f.envoyee_le, f.relance1_le, f.relance2_le, f.relance3_le, f.relance4_le, f.exportee_le, f.facture_origine_id,
       (select numero from fg.factures o where o.id = f.facture_origine_id) as facture_origine,
       coalesce((select sum(montant) from fg.reglements_affectations a where a.facture_id = f.id), 0) as regle,
       case when f.nature = 'AVOIR' and f.facture_origine_id is not null then 0
            else f.total_ttc - coalesce((select sum(montant) from fg.reglements_affectations a where a.facture_id = f.id), 0)
                 + coalesce((select sum(av.total_ttc - coalesce((select sum(montant) from fg.reglements_affectations a where a.facture_id = av.id), 0))
                               from fg.factures av where av.facture_origine_id = f.id), 0) end as reste,
       (select max(r.date_reglement) from fg.reglements_affectations a join fg.reglements r on r.id = a.reglement_id where a.facture_id = f.id) as dernier_reglement,
       (select count(distinct dossier_id) from fg.factures_lignes l where l.facture_id = f.id) as nb_dossiers,
       f.version, f.cree_le,
       coalesce((select sum(av.total_ttc) from fg.factures av where av.facture_origine_id = f.id), 0) as avoirs,
       coalesce((select jsonb_object_agg(r.etape_id::text, r.fait_le) from fg.factures_recouvrement r where r.facture_id = f.id), '{}'::jsonb)::text as etapes,
       coalesce(nullif(btrim(t.email_facturation), ''), nullif(btrim(t.email), ''), f.client->>'email') as email_facturation,
       nullif(btrim(t.email), '') as email_contact,
       t.cmr_mail_separe
from fg.factures f join fg.tiers t on t.id = f.tiers_id;

-- ---------------------------------------------------------------------- alerte du matin
-- Les types de compte qui reçoivent l'alerte se cochent dans « Types de compte » ; l'heure est un paramètre.
alter table fg.types_compte add column alerte_recouvrement boolean not null default false;
update fg.types_compte set alerte_recouvrement = true where nom in ('Compta', 'Secrétariat', 'Direction');

insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('recouvrement.alerte_heure', '08:00', 'Recouvrement : heure de l''alerte du matin (HH:MM ; vide = pas d''alerte)', 'Facturation')
on conflict (cle) do nothing;

-- Le type de compte de la personne connectée reçoit-il l'alerte ?
create function fg.alerte_recouvrement_pour_moi() returns boolean
language sql stable security definer set search_path = fg, pg_temp as $$
  select coalesce((select t.alerte_recouvrement from fg.utilisateurs u join fg.types_compte t on t.id = u.type_compte_id
                    where u.id = fg.utilisateur_courant()), false)
$$;
revoke all on function fg.alerte_recouvrement_pour_moi() from public;
grant execute on function fg.alerte_recouvrement_pour_moi() to fg_app;
