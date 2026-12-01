-- Correction du SIRET de Transports Mazzariol, confirmé par Ludovic le 01/12/2026 : 347 574 857 00046
-- (cohérent avec le n° de TVA FR 94 347 574 857). Le SIRET imprimé par Winfret (347 674 857 00046) était faux.
-- Seule la valeur d'origine est corrigée : une valeur déjà modifiée dans les Paramètres n'est pas touchée.
update fg.societes
   set siren = '347574857', siret = '34757485700046'
 where siret = '34767485700046';
