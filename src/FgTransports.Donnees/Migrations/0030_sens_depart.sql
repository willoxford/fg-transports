-- Sens « DEPART » de Winfret (décision de Ludovic, 11/12/2026) : rangé en Lille livraison ou Bordeaux livraison selon le
-- département de livraison. Les départements (et pays) rangés en Lille livraison sont un paramètre ; le reste va en
-- Bordeaux livraison. Vaut aussi pour les reprises suivantes.
insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('reprise.depart_lille', '02,59,60,62,80,BE',
   'Reprise Winfret : sens « DEPART » — départements (ou codes pays) de livraison rangés en Lille livraison ; les autres vont en Bordeaux livraison',
   'Reprise Winfret')
on conflict (cle) do nothing;

create function fg.sens_selon_livraison(p_cp text, p_pays text) returns bigint
language sql stable security definer set search_path = fg, pg_temp as $$
  with liste as (
    select array_agg(upper(btrim(x))) as v
      from regexp_split_to_table(coalesce((select valeur from fg.parametres where cle = 'reprise.depart_lille'), ''), '[,; ]+') x
     where btrim(x) <> ''),
  cle as (
    select case when coalesce(nullif(upper(btrim(p_pays)), ''), 'FR') <> 'FR' then upper(btrim(p_pays))
                else left(regexp_replace(coalesce(p_cp, ''), '\s', '', 'g'), 2) end as k)
  select id from fg.sens
   where code = case when (select k from cle) = any(coalesce((select v from liste), array[]::text[])) then 'LILLE_LIV' else 'BORD_LIV' end
$$;
revoke all on function fg.sens_selon_livraison(text, text) from public;

create function fg.dossier_sens_depart() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
declare cp text; pays text; s bigint;
begin
  if new.sens_id is null or new.sens_id is distinct from (select id from fg.sens where code = 'DEPART') then return new; end if;
  if new.destinataire_id is not null then
    select code_postal, pays_code into cp, pays from fg.tiers where id = new.destinataire_id;
  else
    cp := new.destinataire_ponctuel ->> 'CodePostal';
    pays := new.destinataire_ponctuel ->> 'PaysCode';
  end if;
  s := fg.sens_selon_livraison(cp, pays);
  if s is not null then new.sens_id := s; end if;
  return new;
end $$;
revoke all on function fg.dossier_sens_depart() from public;
create trigger b_sens_depart before insert or update of sens_id, destinataire_id, destinataire_ponctuel on fg.dossiers
  for each row execute function fg.dossier_sens_depart();

-- Dossiers déjà repris avec le sens DEPART.
update fg.dossiers set sens_id = sens_id where sens_id = (select id from fg.sens where code = 'DEPART');
delete from fg.sens sn where code = 'DEPART'
   and not exists (select 1 from fg.dossiers where sens_id = sn.id)
   and not exists (select 1 from fg.groupages where sens_id = sn.id)
   and not exists (select 1 from fg.regles_etapes where sens_id = sn.id);
