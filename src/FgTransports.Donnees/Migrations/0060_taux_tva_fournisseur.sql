-- Factures des sous-traitants : le taux de TVA proposé à la saisie (sous-traitant français) devient un paramètre.
-- Avant : 20 % écrit dans le logiciel. Réglable dans Paramètres > Système > Paramètres divers (groupe Facturation).

insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('fournisseurs.taux_tva', '20', 'Factures sous-traitants : taux de TVA proposé pour un sous-traitant français (%)', 'Facturation')
on conflict (cle) do nothing;

-- La valeur est un taux entre 0 et 100 (virgule ou point acceptés, « % » toléré) : une faute de frappe est refusée
-- à l'enregistrement au lieu de proposer silencieusement 20 % à la saisie des factures.
create or replace function fg.verifier_taux_tva_fournisseur() returns trigger
language plpgsql set search_path = fg, pg_temp as $$
declare v text := replace(btrim(rtrim(btrim(coalesce(new.valeur, '')), '%')), ',', '.');
begin
  if new.cle = 'fournisseurs.taux_tva'
     and (v !~ '^[0-9]+(\.[0-9]+)?$' or v::numeric > 100) then
    raise exception using errcode = 'FG010',
      message = format('Taux de TVA des sous-traitants invalide : « %s ». Tapez un pourcentage entre 0 et 100, par exemple 20 ou 5,5.', new.valeur);
  end if;
  return new;
end $$;
revoke all on function fg.verifier_taux_tva_fournisseur() from public;
drop trigger if exists verifier_taux_tva_fournisseur on fg.parametres;
create trigger verifier_taux_tva_fournisseur before insert or update of valeur on fg.parametres
  for each row execute function fg.verifier_taux_tva_fournisseur();
