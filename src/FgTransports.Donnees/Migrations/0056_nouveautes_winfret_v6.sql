-- 1.51.0 — Nouveautés de Winfret V.6 reprises à la demande de Ludovic (16/12/2026) :
--   n°06 préparation à la facture électronique (adresse électronique de facturation, tiers hors réforme, contrôle des SIREN) ;
--   n°13 appel en un clic (logiciel de téléphone du poste : Webex chez Mazzariol) ;
--   n°09 export des documents d'une période (CMR pour un contrôle DREAL, factures fournisseurs pour le comptable…) ;
--   n°14 « Confirmé par » dans la liste des dossiers (lu dans fg.impressions, rien à créer en base).

-- ---------------------------------------------------------------- n°06 facture électronique
-- Fiche tiers, onglet « Dématérialisation » : adresse électronique de facturation (vente et achat) quand elle diffère du
-- SIREN, et tiers hors du périmètre de la réforme (client étranger, particulier, organisme public) avec son motif.
alter table fg.tiers
  add column if not exists demat_adresse_vente text,
  add column if not exists demat_adresse_achat text,
  add column if not exists hors_reforme boolean not null default false,
  add column if not exists hors_reforme_motif text;

-- Notre propre adresse électronique de facturation, agence par agence.
alter table fg.agences add column if not exists adresse_facturation_electronique text;

-- ---------------------------------------------------------------- n°13 appel en un clic
insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('telephonie.actif', 'oui', 'Appel en un clic : un clic sur un numéro le passe au logiciel de téléphone du poste (oui / non)', 'Téléphonie'),
  ('telephonie.lien', 'tel:{numero}', 'Appel en un clic : modèle du lien ({numero} = le numéro). « tel:{numero} » convient à Webex et à la plupart des logiciels', 'Téléphonie')
on conflict (cle) do nothing;

-- ---------------------------------------------------------------- n°09 export des documents d'une période
insert into fg.droits (code, libelle, ecran, ordre) values
  ('documents.exporter', 'Exporter d''un coup les documents d''une période (CMR, factures…)', 'Documents', 90)
on conflict (code) do nothing;

insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, 'documents.exporter' from fg.types_compte t
where t.nom in ('Compta', 'Secrétariat', 'Direction')
on conflict do nothing;

-- Appelée avant chaque export : vérifie le droit et note l'export au journal (qui, quelle période, combien de fichiers).
create or replace function fg.noter_export_documents(p_du date, p_au date, p_nombre int, p_details jsonb)
returns void language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if session_user = 'fg_app' and not fg.a_droit('documents.exporter') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit d''exporter les documents d''une période.';
  end if;
  if p_du is null or p_au is null or p_au < p_du then
    raise exception using errcode = 'FG010', message = 'Indiquez une période (du … au …).';
  end if;
  perform fg.ecrire_journal('documents', null, 'EXPORT',
    format('Export de %s document(s) du %s au %s', p_nombre, to_char(p_du, 'DD/MM/YYYY'), to_char(p_au, 'DD/MM/YYYY')), p_details);
end $$;
revoke execute on function fg.noter_export_documents(date, date, int, jsonb) from public;
grant execute on function fg.noter_export_documents(date, date, int, jsonb) to fg_app;
