-- Taux de TVA proposé à la saisie d'une facture de sous-traitant français : réglable (avant : 20 % écrit dans le logiciel).
-- Valeur de départ 20, comme avant. Vide ou illisible : aucune TVA n'est proposée, elle se tape à la main.
insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('fournisseurs.taux_tva', '20', 'Factures sous-traitants : taux de TVA proposé pour un sous-traitant français (%)', 'Facturation')
on conflict (cle) do nothing;
