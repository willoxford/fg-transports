-- Onglets toujours visibles dans la fenêtre principale (décision de Ludovic, 11/12/2026 : Dossiers, Plannings, Tiers et
-- À facturer servent tous les jours). Les autres écrans s'ouvrent par les menus ; leur onglet apparaît alors.
insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('affichage.onglets_permanents', 'ACCUEIL,DOSSIERS,PLANNINGS,TIERS,A_FACTURER',
   'Affichage : onglets toujours visibles (codes séparés par des virgules : ACCUEIL, DOSSIERS, GROUPAGES, PLANNINGS, A_FACTURER, SUIVI_FACTURES, FOURNISSEURS, REGLEMENTS, PALETTES, GASOIL, STATISTIQUES, TIERS, PARAMETRES, JOURNAL). Les autres apparaissent quand on les ouvre par les menus.',
   'Affichage')
on conflict (cle) do nothing;
