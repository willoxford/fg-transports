-- FG Transports — 1.17.1 — trouvé par la batterie de tests utilisateurs du 11/12/2026.
-- Un dossier rouvert par un avoir (ou débloqué) gardait la ligne de hausse gasoil de sa facture, même si son client
-- avait été retiré de la hausse ou si le pourcentage avait changé : il aurait été refacturé avec un mauvais montant.
-- Désormais, la ligne est remise en accord avec la hausse en vigueur dès que le dossier redevient modifiable.
create function fg.gasoil_apres_reouverture() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if pg_trigger_depth() = 1 and not fg.en_reprise()
     and (old.verrouille or old.facture_le is not null) and not new.verrouille and new.facture_le is null then
    perform fg.gasoil_recalculer_dossier(new.id);
  end if;
  return null;
end $$;
revoke all on function fg.gasoil_apres_reouverture() from public;
create trigger y_gasoil_reouverture after update of verrouille, facture_le on fg.dossiers
  for each row execute function fg.gasoil_apres_reouverture();
