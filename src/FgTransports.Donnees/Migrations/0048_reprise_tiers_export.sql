-- 1.41.0 — Reprise de l'export Excel des tiers de Winfret (feuille « TmpExportXLSTiers »).
-- Les tiers arrivent par l'étape « tiers » habituelle. Cette étape complète ce que l'export donne en plus et que la
-- reprise par la base ne lisait pas : blocage (avec son motif), hayon, palettes Europe et ADR par défaut, service par
-- défaut, mode et délai de règlement fournisseur. Un champ absent de la ligne lue ne change rien à la fiche.

create or replace function fg.reprise_tiers_complements(p_execution bigint) returns jsonb
language plpgsql security definer set search_path = fg, pg_temp as $$
declare maj int := 0;
begin
  perform fg.exiger('reprise.executer', 'Seul l''administrateur peut lancer la reprise Winfret.');
  insert into fg.reprise_transactions values (pg_current_xact_id()) on conflict do nothing;
  perform set_config('fg.reprise', 'on', true);

  update fg.tiers t set
    bloque = case when l.j ? 'bloque' then fg.reprise_bool(l.j ->> 'bloque', t.bloque) else t.bloque end,
    motif_blocage = case when l.j ? 'motif_blocage' then fg.reprise_texte(l.j, 'motif_blocage') else t.motif_blocage end,
    hayon_defaut = case when l.j ? 'hayon_defaut' then fg.reprise_bool(l.j ->> 'hayon_defaut', t.hayon_defaut) else t.hayon_defaut end,
    palettes_europe_defaut = case when l.j ? 'palettes_europe_defaut'
                                  then fg.reprise_bool(l.j ->> 'palettes_europe_defaut', t.palettes_europe_defaut) else t.palettes_europe_defaut end,
    adr_defaut = case when l.j ? 'adr_defaut' then fg.reprise_bool(l.j ->> 'adr_defaut', t.adr_defaut) else t.adr_defaut end,
    service_defaut_id = coalesce((select s.id from fg.services s where s.code = fg.reprise_conv('SERVICE', fg.reprise_texte(l.j, 'service_defaut'))),
                                 t.service_defaut_id),
    mode_reglement_fournisseur_id = coalesce((select m.id from fg.modes_reglement m
                                               where m.code = fg.reprise_conv('MODE_REGLEMENT', fg.reprise_texte(l.j, 'mode_reglement_fournisseur'))),
                                             t.mode_reglement_fournisseur_id),
    delai_paiement_fournisseur_jours = least(greatest(coalesce(fg.reprise_num(l.j ->> 'delai_paiement_fournisseur_jours')::int,
                                                               t.delai_paiement_fournisseur_jours), 0), 120)
  from (select distinct on (cle) cle, donnees as j from fg.reprise_lignes
         where execution_id = p_execution and entite = 'tiers' order by cle, id) l
  join fg.reprise_correspondances c on c.entite = 'tiers' and c.cle = l.cle
  where t.id = c.cible_id and t.fusionne_dans_id is null;
  get diagnostics maj = row_count;

  update fg.reprise_executions set resultats = resultats || jsonb_build_object('tiers_complements', jsonb_build_object('crees', 0, 'maj', maj, 'ignores', 0))
   where id = p_execution;
  perform fg.ecrire_journal('reprise_executions', p_execution, 'INTEGRATION',
    format('Reprise des compléments des tiers (blocage, valeurs par défaut, règlement fournisseur) : %s tiers', maj), null);
  delete from fg.reprise_transactions where xid = pg_current_xact_id();
  perform set_config('fg.reprise', 'off', true);
  return jsonb_build_object('crees', 0, 'maj', maj, 'ignores', 0);
end $$;
revoke execute on function fg.reprise_tiers_complements(bigint) from public;
grant execute on function fg.reprise_tiers_complements(bigint) to fg_app;

-- Conversions de départ des valeurs de l'export des tiers (modifiables dans Paramètres > Reprise Winfret).
-- Mode de règlement Winfret : un code comme « C030F00T » (C chèque, V virement, L LCR, T traite ; 030 jours ;
-- F = fin de mois). La reprise lit la lettre du moyen de paiement ; le délai et la fin de mois vont dans la fiche.
insert into fg.reprise_conversions (domaine, valeur_winfret, valeur_fg, commentaire)
select x.d, x.w, x.f, x.c
from (values ('MODE_REGLEMENT', 'C', 'CHQ', 'Chèque (1re lettre du code de règlement Winfret)'),
             ('MODE_REGLEMENT', 'V', 'VIR', 'Virement (1re lettre du code de règlement Winfret)'),
             ('MODE_REGLEMENT', 'L', 'LCR', 'LCR (1re lettre du code de règlement Winfret)'),
             ('MODE_REGLEMENT', 'T', 'LCR', 'Traite (1re lettre du code de règlement Winfret)'),
             ('SERVICE', 'AFFT', 'AFFRETEMENT', 'Service par défaut des tiers « AFFT » dans Winfret'),
             ('PAYS', 'HOLLANDE', 'NL', 'Nom de pays de l''export des tiers'),
             ('PAYS', 'NEDERLAND', 'NL', 'Nom de pays de l''export des tiers'),
             ('PAYS', 'DANMARK', 'DK', 'Nom de pays de l''export des tiers'),
             ('PAYS', 'ITALY', 'IT', 'Nom de pays de l''export des tiers'),
             ('PAYS', 'ANGLETERRE', 'GB', 'Nom de pays de l''export des tiers'),
             ('PAYS', 'NORWAY', 'NO', 'Nom de pays de l''export des tiers')) x(d, w, f, c)
where not exists (select 1 from fg.reprise_conversions r where r.domaine = x.d and upper(btrim(r.valeur_winfret)) = x.w);
