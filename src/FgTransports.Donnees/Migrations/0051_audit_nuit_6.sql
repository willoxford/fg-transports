-- 1.44.0 — Corrections de l'audit de nuit n°6 (nuit du 15 au 16/12/2026).

-- ------------------------------------------------------------------ fusion de tiers et fiche bloquée
-- La fusion rattache les dossiers de la fiche absorbée à la fiche gardée. Si la fiche gardée est bloquée (ou le devient
-- en absorbant une fiche bloquée), le contrôle « tiers bloqué » refusait ce rattachement : la fusion échouait, et dans
-- « Fusionner les groupes cochés » un groupe pouvait rester fusionné à moitié. Une fusion n'est pas un choix de tiers.
create or replace function fg.dossier_tiers_bloques() returns trigger
language plpgsql as $$
declare m text;
begin
  if fg.en_reprise() or fg.en_fusion_tiers() then return new; end if;
  if tg_op = 'INSERT' or new.donneur_ordre_id is distinct from old.donneur_ordre_id then
    m := fg.tiers_bloque_message(new.donneur_ordre_id); if m is not null then raise exception using errcode = 'FG001', message = m; end if;
  end if;
  if tg_op = 'INSERT' or new.expediteur_id is distinct from old.expediteur_id then
    m := fg.tiers_bloque_message(new.expediteur_id); if m is not null then raise exception using errcode = 'FG001', message = m; end if;
  end if;
  if tg_op = 'INSERT' or new.destinataire_id is distinct from old.destinataire_id then
    m := fg.tiers_bloque_message(new.destinataire_id); if m is not null then raise exception using errcode = 'FG001', message = m; end if;
  end if;
  if tg_op = 'INSERT' or new.enlevement_par_id is distinct from old.enlevement_par_id then
    m := fg.tiers_bloque_message(new.enlevement_par_id); if m is not null then raise exception using errcode = 'FG001', message = m; end if;
  end if;
  if tg_op = 'INSERT' or new.livraison_par_id is distinct from old.livraison_par_id then
    m := fg.tiers_bloque_message(new.livraison_par_id); if m is not null then raise exception using errcode = 'FG001', message = m; end if;
  end if;
  return new;
end $$;

-- La marque de fusion est retirée dès la fin de la fusion (elle restait valable jusqu'à la fin de la transaction).
do $$
declare def text := pg_get_functiondef('fg.fusionner_tiers(bigint,bigint)'::regprocedure);
        avant constant text := 'perform set_config(''fg.fusion_tiers'', ''off'', true);';
begin
  if position(avant in def) = 0 then raise exception 'fusionner_tiers : fin de fusion introuvable'; end if;
  execute replace(def, avant, 'delete from fg.fusion_transactions where xid = pg_current_xact_id();');
end $$;

-- ------------------------------------------------------------------ reprise des tiers : un champ absent ne change rien
-- L'export Excel des tiers ne contient ni contact, ni horaires, ni adresse de facturation, ni comptes généraux… : chaque
-- reprise de cet export les effaçait. Un champ n'est désormais écrit que s'il est présent dans la ligne lue (la reprise
-- par la base Winfret, elle, donne toujours tous les champs, éventuellement vides : rien ne change pour elle).
do $$
declare def text; debut int; fin int; bloc text; nouveau text;
begin
  select pg_get_functiondef(p.oid) into def from pg_proc p join pg_namespace n on n.oid = p.pronamespace
   where n.nspname = 'fg' and p.proname = 'reprise_integrer';
  debut := position('elsif p_entite = ''tiers'' then' in def);
  fin := position('elsif p_entite = ''dossiers'' then' in def);
  if debut = 0 or fin <= debut then raise exception 'reprise_integrer : étape tiers introuvable'; end if;
  bloc := substr(def, debut, fin - debut);
  nouveau := regexp_replace(bloc, '(\w+) = fg\.reprise_texte\(j, ''(\w+)''\)',
                            '\1 = case when j ? ''\2'' then fg.reprise_texte(j, ''\2'') else \1 end', 'g');
  nouveau := regexp_replace(nouveau, '(\w+) = fg\.reprise_bool\(j ->> ''(\w+)''\)',
                            '\1 = case when j ? ''\2'' then fg.reprise_bool(j ->> ''\2'') else \1 end', 'g');
  nouveau := regexp_replace(nouveau, '(\w+) = fg\.reprise_num\(j ->> ''(\w+)''\)',
                            '\1 = case when j ? ''\2'' then fg.reprise_num(j ->> ''\2'') else \1 end', 'g');
  nouveau := replace(nouveau, 'actif = fg.reprise_bool(j ->> ''actif'', true)',
                     'actif = case when j ? ''actif'' then fg.reprise_bool(j ->> ''actif'', true) else actif end');
  if nouveau = bloc or position('else contact end' in nouveau) = 0 or position('else latitude end' in nouveau) = 0
     or position('else actif end' in nouveau) = 0 or position('else est_donneur_ordre end' in nouveau) = 0 then
    raise exception 'reprise_integrer : réécriture de l''étape tiers incomplète';
  end if;
  execute replace(def, bloc, nouveau);
end $$;

-- ------------------------------------------------------------------ Claude et la hausse gasoil
-- Quand Claude change la date d'enlèvement d'un dossier, la base recalcule la ligne de hausse gasoil (999). Ce calcul
-- automatique était refusé à une session Claude, et l'enregistrement échouait. Les écritures faites par les calculs
-- de la base (déclencheurs) sont permises, ainsi que la suppression d'une ligne de hausse gasoil (la base la refait
-- aussitôt). Les lignes ne s'ajoutent qu'à un dossier créé dans la même opération (et non plus simplement modifié).
do $$
declare def text := pg_get_functiondef('fg.claude_sans_facturation()'::regprocedure);
        avant1 constant text := 'if session_user <> ''fg_app'' or not fg.session_claude() then return coalesce(new, old); end if;';
        avant2 constant text := 'd.xmin = pg_current_xact_id()::xid)';
        avant3 constant text := 'raise exception using errcode = ''FG005'', message = refus;
  end if;
  if tg_table_name = ''tiers_prefacturation_defaut''';
begin
  if position(avant1 in def) = 0 or position(avant2 in def) = 0 or position(avant3 in def) = 0 then
    raise exception 'claude_sans_facturation : texte attendu introuvable';
  end if;
  def := replace(def, avant1,
    'if session_user <> ''fg_app'' or not fg.session_claude() or pg_trigger_depth() > 1 then return coalesce(new, old); end if;');
  def := replace(def, avant2, 'd.xmin = pg_current_xact_id()::xid and d.cree_le = now())');
  def := replace(def, avant3,
    'if tg_op = ''DELETE'' and old.hausse_gasoil_id is not null then return old; end if;   -- refaite aussitôt par la base
    raise exception using errcode = ''FG005'', message = refus;
  end if;
  if tg_table_name = ''tiers_prefacturation_defaut''');
  execute def;
end $$;
