-- =====================================================================================================
-- FG Transports — Lot 4 — Documents : historique des impressions, textes et formats paramétrables
-- =====================================================================================================

create table fg.impressions (
  id bigint generated always as identity primary key,
  objet_type text not null,          -- dossiers, groupages
  objet_id bigint not null,
  document text not null,            -- CMR, MANIFESTE, ETIQUETTES, CONFIRMATION
  mode text not null check (mode in ('IMPRESSION', 'APERCU', 'MAIL', 'PDF')),
  imprimante text,
  exemplaires int,
  destinataire text,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);
create index on fg.impressions (objet_type, objet_id);
call fg.equiper_table('fg.impressions');

-- Logo de la société (imprimé sur les documents).
create function fg.definir_logo(p_societe bigint, p_logo bytea) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if session_user = 'fg_app' and not fg.a_droit('parametres.modifier') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de modifier les paramètres.';
  end if;
  update fg.societes set logo = p_logo where id = p_societe;
  perform fg.ecrire_journal('societes', p_societe, 'LOGO', case when p_logo is null then 'Logo retiré' else 'Nouveau logo' end, null);
end $$;
grant execute on function fg.definir_logo(bigint, bytea) to fg_app;

insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('etiquette.largeur_mm', '100', 'Étiquettes : largeur (mm) de l''imprimante à étiquettes', 'Documents'),
  ('etiquette.hauteur_mm', '150', 'Étiquettes : hauteur (mm)', 'Documents'),
  ('cmr.exemplaires', '1', 'CMR : nombre d''exemplaires imprimés par défaut', 'Documents'),
  ('affretement.conditions',
   'Les instructions de ce document doivent être suivies dans le strict respect de la réglementation sociale (temps de conduite et de repos) et de la réglementation routière (limitation de vitesse). L''acceptation de ce contrat de transport implique l''engagement des moyens nécessaires à sa bonne exécution. En cas de litige, seul le tribunal situé le plus près de notre siège social sera compétent. Le transporteur reconnaît que le prix déterminé par les parties couvre ses coûts de revient tels que définis par l''article 3 de la loi 92-1445 du 31 décembre 1992. Le transporteur certifie avoir souscrit une assurance tant en responsabilité civile et professionnelle que contractuelle, et être inscrit au registre des transporteurs.

Dans le cas où les instructions inscrites ci-dessous ne correspondent pas à celles chargées effectivement, le transporteur doit immédiatement informer de cette variation, par tous moyens à sa convenance, l''OT. En cas d''inexécution par le transporteur de son obligation d''information, celui-ci ne pourra prétendre à aucune majoration du prix du transport initialement convenu.

En cas d''arrêt du véhicule, ce dernier devra impérativement stationner dans un lieu sous surveillance et sécurisé, votre responsabilité étant directement engagée.',
   'Confirmation d''affrètement : conditions générales (colonne de gauche)', 'Documents'),
  ('affretement.consignes',
   'NOS AGENCES SONT DES ENTITÉS DISTINCTES. ELLES DOIVENT ÊTRE FACTURÉES DISTINCTEMENT LES UNES DES AUTRES, EN PRÉCISANT LA RÉFÉRENCE.
Toute facture non accompagnée des preuves de livraison (bon ou CMR émargés…) ne pourra vous être réglée.
Nos règlements se font chaque fin de mois. Toute facture non parvenue avant le 06 du mois sera traitée et réglée sur le mois suivant.',
   'Confirmation d''affrètement : consignes de facturation (bas de page)', 'Documents'),
  ('outlook.objet_confirmation', 'Confirmation d''affrètement n° {numero}', 'Mail : objet de la confirmation d''affrètement ({numero} = n° de dossier)', 'Documents'),
  ('outlook.texte_confirmation', 'Bonjour,

Veuillez trouver ci-joint notre confirmation d''affrètement n° {numero}.
Merci de nous la retourner signée.

Cordialement,
{utilisateur}
Transports Mazzariol', 'Mail : texte de la confirmation d''affrètement', 'Documents');
