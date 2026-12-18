-- Alerte « pas de sauvegarde » (audit du 16-17/12/2026, question 5, validée le 18/12/2026) : nombre d'heures sans
-- sauvegarde réussie au-delà duquel le bandeau rouge s'affiche chez les administrateurs. Réglable dans
-- Paramètres > Sauvegardes ; 0 éteint cette alerte (l'alerte d'échec, elle, reste toujours).
alter table fg.sauvegarde_parametres
  add column alerte_heures int not null default 26 check (alerte_heures between 0 and 720);
