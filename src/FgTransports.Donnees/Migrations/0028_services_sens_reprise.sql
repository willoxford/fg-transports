-- Ménage des services et des sens créés par la reprise des exports Winfret (demande de Ludovic, 11/12/2026) :
-- services = STANDARD, RÉGIONAL, STOCK IN, STOCK OUT, AFFRÈTEMENT, PRESTA ; sens = Lille livraison, Bordeaux livraison.

-- Conversions manquantes (modifiables dans Paramètres > Reprise Winfret > Conversions).
insert into fg.reprise_conversions (domaine, valeur_winfret, valeur_fg, service_fg, commentaire)
select x.d, x.w, x.f, null, x.c
from (values ('SERVICE', 'LILLEINTRA', 'REGIONAL', 'Ancien régional Lille'),
             ('SERVICE', 'HAYON', 'STANDARD', 'Service « HAYON » de Winfret : le hayon est une case du dossier')) x(d, w, f, c)
where not exists (select 1 from fg.reprise_conversions r where r.domaine = x.d and upper(btrim(r.valeur_winfret)) = x.w);

-- Services créés automatiquement par la reprise (libellé = code) : les dossiers et tiers passent sur le service converti,
-- puis le service est supprimé (ou désactivé s'il sert encore ailleurs).
do $$
declare s record; cible bigint;
begin
  for s in select sv.id, sv.code from fg.services sv where sv.libelle = sv.code loop
    select t.id into cible
      from fg.reprise_conversions c join fg.services t on t.code = c.valeur_fg
     where c.domaine = 'SERVICE' and upper(btrim(c.valeur_winfret)) = upper(s.code) and t.id <> s.id;
    if cible is not null then
      update fg.dossiers set service_id = cible where service_id = s.id;
      update fg.tiers set service_defaut_id = cible where service_defaut_id = s.id;
    end if;
    if not exists (select 1 from fg.dossiers where service_id = s.id)
       and not exists (select 1 from fg.tiers where service_defaut_id = s.id)
       and not exists (select 1 from fg.regles_etapes where service_id = s.id) then
      delete from fg.services where id = s.id;
    else
      update fg.services set actif = false where id = s.id;
    end if;
  end loop;
  -- Sens créés par la reprise (ex. DEPART) : retirés des listes ; leurs dossiers restent consultables.
  update fg.sens set actif = false where libelle = code and actif;
  delete from fg.sens sn where libelle = code
     and not exists (select 1 from fg.dossiers where sens_id = sn.id)
     and not exists (select 1 from fg.groupages where sens_id = sn.id)
     and not exists (select 1 from fg.regles_etapes where sens_id = sn.id);
end $$;
