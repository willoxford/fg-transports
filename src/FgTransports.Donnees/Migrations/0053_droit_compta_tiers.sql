-- 1.46.0 — Onglet « Compta » de la fiche tiers (décision de Ludovic, 16/12/2026) : seules la Compta et le Secrétariat
-- modifient les informations comptables d'un tiers (délais, fin de mois, modes de règlement, régime de TVA, comptes
-- général et auxiliaire client et fournisseur). Droit à part « tiers.compta », réglable par type de compte ;
-- l'administrateur a tous les droits. Un tiers créé par un autre compte garde les valeurs de départ (30 jours…).

insert into fg.droits (code, libelle, ecran, ordre) values
  ('tiers.compta', 'Modifier les informations comptables d''un tiers (onglet Compta)', 'Tiers', 56)
on conflict (code) do nothing;

insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, 'tiers.compta' from fg.types_compte t
where t.nom in ('Compta', 'Secrétariat')
on conflict do nothing;

-- (un texte vide vaut « rien » : enregistrer la fiche sans toucher à l'onglet ne compte pas comme un changement)
create or replace function fg.tiers_compta_droit() returns trigger
language plpgsql as $$
begin
  if fg.en_reprise() or session_user <> 'fg_app' or fg.en_fusion_tiers() then return new; end if;
  if (tg_op = 'INSERT' and (new.delai_paiement_jours, new.fin_de_mois, new.mode_reglement_id, nullif(btrim(new.regime_tva), ''),
                            nullif(btrim(new.compte_general_client), ''), nullif(btrim(new.compte_auxiliaire_client), ''), new.delai_paiement_fournisseur_jours,
                            new.mode_reglement_fournisseur_id, nullif(btrim(new.compte_general_fournisseur), ''), nullif(btrim(new.compte_auxiliaire_fournisseur), ''))
                           is distinct from (30, false, null::bigint, null::text, null::text, null::text, 30, null::bigint, null::text, null::text))
     or (tg_op = 'UPDATE' and (new.delai_paiement_jours, new.fin_de_mois, new.mode_reglement_id, nullif(btrim(new.regime_tva), ''),
                               nullif(btrim(new.compte_general_client), ''), nullif(btrim(new.compte_auxiliaire_client), ''), new.delai_paiement_fournisseur_jours,
                               new.mode_reglement_fournisseur_id, nullif(btrim(new.compte_general_fournisseur), ''), nullif(btrim(new.compte_auxiliaire_fournisseur), ''))
                              is distinct from
                              (old.delai_paiement_jours, old.fin_de_mois, old.mode_reglement_id, nullif(btrim(old.regime_tva), ''),
                               nullif(btrim(old.compte_general_client), ''), nullif(btrim(old.compte_auxiliaire_client), ''), old.delai_paiement_fournisseur_jours,
                               old.mode_reglement_fournisseur_id, nullif(btrim(old.compte_general_fournisseur), ''), nullif(btrim(old.compte_auxiliaire_fournisseur), ''))) then
    if not fg.a_droit('tiers.compta') then
      raise exception using errcode = 'FG001',
        message = 'Seules la Compta et le Secrétariat modifient les informations comptables d''un tiers (onglet Compta : délai, mode de règlement, TVA, comptes).';
    end if;
  end if;
  return new;
end $$;
revoke execute on function fg.tiers_compta_droit() from public;
drop trigger if exists b_compta_droit on fg.tiers;
create trigger b_compta_droit before insert or update on fg.tiers
  for each row execute function fg.tiers_compta_droit();
