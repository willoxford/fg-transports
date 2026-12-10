-- =====================================================================================================
-- FG Transports — 0020 — Retours de Ludovic sur l'audit de nuit (version 1.12.1).
-- 1. Codes postaux français à 4 chiffres : le zéro de tête perdu (souvent par Excel) est remis (1000 → 01000),
--    quelle que soit l'origine (saisie, reprise Winfret, import) ; les données existantes sont corrigées.
-- 2. Date de facture : jamais dans le futur (facturation électronique). Ce n'est pas un réglage : le paramètre est retiré.
-- =====================================================================================================

create function fg.cp_france(p_pays text, p_cp text) returns text
language sql immutable as $$
  select case when coalesce(nullif(upper(trim(p_pays)), ''), 'FR') = 'FR' and trim(p_cp) ~ '^[0-9]{4}$'
              then '0' || trim(p_cp) else p_cp end
$$;

create function fg.tiers_codes_postaux() returns trigger
language plpgsql as $$
begin
  new.code_postal := fg.cp_france(new.pays_code, new.code_postal);
  new.fact_code_postal := fg.cp_france(coalesce(nullif(new.fact_pays_code, ''), new.pays_code), new.fact_code_postal);
  return new;
end $$;
create trigger b_code_postal before insert or update of code_postal, pays_code, fact_code_postal, fact_pays_code on fg.tiers
  for each row execute function fg.tiers_codes_postaux();

create function fg.ponctuel_code_postal(p jsonb) returns jsonb
language sql immutable as $$
  select case when p is null or p->>'CodePostal' is null then p
              else jsonb_set(p, '{CodePostal}', to_jsonb(fg.cp_france(p->>'PaysCode', p->>'CodePostal'))) end
$$;

create function fg.dossiers_codes_postaux() returns trigger
language plpgsql as $$
begin
  new.expediteur_ponctuel := fg.ponctuel_code_postal(new.expediteur_ponctuel);
  new.destinataire_ponctuel := fg.ponctuel_code_postal(new.destinataire_ponctuel);
  return new;
end $$;
create trigger b_code_postal before insert or update of expediteur_ponctuel, destinataire_ponctuel on fg.dossiers
  for each row execute function fg.dossiers_codes_postaux();

-- Données existantes.
update fg.tiers set code_postal = code_postal
 where fg.cp_france(pays_code, code_postal) is distinct from code_postal
    or fg.cp_france(coalesce(nullif(fact_pays_code, ''), pays_code), fact_code_postal) is distinct from fact_code_postal;
update fg.dossiers set expediteur_ponctuel = expediteur_ponctuel
 where fg.ponctuel_code_postal(expediteur_ponctuel) is distinct from expediteur_ponctuel
    or fg.ponctuel_code_postal(destinataire_ponctuel) is distinct from destinataire_ponctuel;

-- ---------------------------------------------------------------------- date de facture
create or replace function fg.exiger_date_chronologique(p_facture bigint, p_date date) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare derniere date;
begin
  if p_date is null then
    raise exception using errcode = 'FG010', message = 'Indiquez la date de la facture.';
  end if;
  -- Facturation électronique : une facture est datée au plus tard du jour où elle est émise.
  if p_date > current_date then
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
delete from fg.parametres where cle = 'facture.jours_avance_max';
