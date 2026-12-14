-- 1.34.0 — Envoi des factures, idées reprises de l'outil « Envoi CMR » de Ludovic (14/12/2026) :
-- les pièces jointes d'un client sont réparties sur plusieurs mails au-delà d'une taille maximale,
-- et un bilan (CMR manquantes, mails prévus) s'affiche avant de préparer les brouillons.
insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('facture.taille_max_mail_mo', '15',
   'Facture : taille maximale d''un mail en Mo (au-delà, les pièces jointes sont réparties sur plusieurs mails « (1/2) », « (2/2) » ; 0 = pas de limite)',
   'Facturation')
on conflict (cle) do nothing;
