-- Version 1.60.0 : quatre protections de facturation proposées par l'audit du 18/12 et acceptées par Ludovic.
-- (Le contrôle « facture émise au montant affiché » est fait par le logiciel, dans la transaction d'émission.)

-- ====================================================== 1. Export EBP : jamais deux fois la même facture
-- Avant, deux postes qui exportaient en même temps « les factures pas encore exportées » recevaient la même liste :
-- les factures arrivaient deux fois dans EBP. Les factures sont maintenant réservées d'abord (une seule requête, ligne
-- par ligne verrouillée) : le second poste attend, puis ne voit plus que celles qui restent.
create function fg.reserver_export_factures(p_du date, p_au date)
returns table (facture_id bigint, reservee_le timestamptz)
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if session_user = 'fg_app' and not fg.session_valide() then
    raise exception using errcode = 'FG004', message = 'Session expirée : reconnectez-vous.';
  end if;
  perform fg.exiger('factures.exporter', 'Vous n''avez pas le droit d''exporter vers la comptabilité.');
  return query
    update fg.factures f set exportee_le = now()   -- même date pour toutes (sert à annuler)
     where f.date_facture between p_du and p_au and f.exportee_le is null
    returning f.id, f.exportee_le;
end $$;

-- Fichier abandonné (enregistrement annulé ou impossible) : les factures redeviennent « à exporter », sauf si
-- quelqu'un les a exportées entre-temps (la date ne correspond plus).
create function fg.annuler_export_factures(p_factures bigint[], p_reservee_le timestamptz) returns integer
language plpgsql security definer set search_path = fg, pg_temp as $$
declare n integer;
begin
  if session_user = 'fg_app' and not fg.session_valide() then
    raise exception using errcode = 'FG004', message = 'Session expirée : reconnectez-vous.';
  end if;
  perform fg.exiger('factures.exporter', 'Vous n''avez pas le droit d''exporter vers la comptabilité.');
  update fg.factures set exportee_le = null where id = any(p_factures) and exportee_le = p_reservee_le;
  get diagnostics n = row_count;
  return n;
end $$;

revoke all on function fg.reserver_export_factures(date, date), fg.annuler_export_factures(bigint[], timestamptz) from public;
grant execute on function fg.reserver_export_factures(date, date), fg.annuler_export_factures(bigint[], timestamptz) to fg_app;

-- ====================================================== 2. Suppression de test : seulement la dernière facture
-- Supprimer une facture du milieu laissait un trou dans la numérotation (qui doit être continue). On ne peut plus
-- supprimer que la dernière facture (ou le dernier avoir) émise, et son numéro est rendu : la prochaine le reprend.
do $$
declare def text := pg_get_functiondef('fg.supprimer_facture_test(bigint)'::regprocedure);
        avant constant text := '  delete from fg.factures_tva where facture_id = p_facture;';
        controle constant text := $c$
  -- Version 1.60.0 : seulement la dernière de la numérotation ; son numéro est rendu. La numérotation est verrouillée
  -- (après les dossiers, dans le même ordre que l'émission) : une émission en cours ne peut pas prendre le numéro entre-temps.
  perform 1 from fg.numerotations where code = 'FACTURE' for update;
  if not exists (select 1 from fg.numerotations n where n.code = 'FACTURE' and f.numero = n.prefixe || (n.prochain - 1)::text) then
    raise exception using errcode = 'FG015',
      message = format('%s n''est pas la dernière facture émise : on ne supprime que la dernière, pour garder une numérotation sans trou. Supprimez d''abord les suivantes, ou faites un avoir.', f.numero);
  end if;
  -- Déjà dans EBP : son numéro repris par une autre facture ferait deux ventes au même numéro en comptabilité.
  if f.exportee_le is not null then
    raise exception using errcode = 'FG015',
      message = format('%s a déjà été exportée vers EBP : on ne la supprime pas (son numéro serait repris). Faites un avoir.', f.numero);
  end if;
  update fg.numerotations set prochain = prochain - 1 where code = 'FACTURE';
$c$;
begin
  if position(avant in def) = 0 then raise exception 'supprimer_facture_test : suppression des lignes de TVA introuvable'; end if;
  execute replace(def, avant, controle || avant);
end $$;

-- ====================================================== 3. Liste des dossiers : 5 000 lignes au plus
-- 100 000 lignes figeaient le poste. Au-delà de 5 000, la liste demande déjà d'affiner la période. Le réglage reste
-- modifiable (Paramètres divers) ; on ne touche pas une valeur choisie par l'administrateur.
update fg.parametres set valeur = '5000' where cle = 'dossiers.limite_liste' and valeur = '100000';
