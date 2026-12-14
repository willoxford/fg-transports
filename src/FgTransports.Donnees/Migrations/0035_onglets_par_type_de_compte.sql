-- 1.30.0 — Onglets par type de compte (Ludovic, 14/12/2026) : l'administrateur voit tout ; pour les autres types de compte,
-- l'administrateur coche dans « Droits par type de compte » les onglets affichés en permanence.
-- Un écran sans onglet reste ouvrable par les menus si le type de compte a le droit de le consulter ;
-- un écran sans droit de consultation n'apparaît ni en onglet ni dans les menus (inchangé).
insert into fg.droits (code, libelle, ecran, ordre) values
  ('onglet.dossiers', 'Onglet affiché en permanence : Dossiers', 'Onglets', 1000),
  ('onglet.groupages', 'Onglet affiché en permanence : Groupages', 'Onglets', 1010),
  ('onglet.plannings', 'Onglet affiché en permanence : Plannings', 'Onglets', 1020),
  ('onglet.a_facturer', 'Onglet affiché en permanence : À facturer', 'Onglets', 1030),
  ('onglet.suivi_factures', 'Onglet affiché en permanence : Suivi des factures', 'Onglets', 1040),
  ('onglet.reglements', 'Onglet affiché en permanence : Règlements', 'Onglets', 1050),
  ('onglet.fournisseurs', 'Onglet affiché en permanence : Facturation fournisseur', 'Onglets', 1060),
  ('onglet.palettes', 'Onglet affiché en permanence : Palettes Europe', 'Onglets', 1070),
  ('onglet.gasoil', 'Onglet affiché en permanence : Hausse gasoil', 'Onglets', 1080),
  ('onglet.statistiques', 'Onglet affiché en permanence : Statistiques', 'Onglets', 1090),
  ('onglet.tiers', 'Onglet affiché en permanence : Tiers', 'Onglets', 1100),
  ('onglet.parametres', 'Onglet affiché en permanence : Paramètres', 'Onglets', 1110),
  ('onglet.journal', 'Onglet affiché en permanence : Journal', 'Onglets', 1120)
on conflict (code) do nothing;

-- On reprend la liste réglée jusqu'ici pour tous les types de compte (l'administrateur a tout, de toute façon).
insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, 'onglet.' || lower(c)
  from fg.types_compte t
 cross join unnest(string_to_array(upper(regexp_replace(
         coalesce(nullif(btrim((select valeur from fg.parametres where cle = 'affichage.onglets_permanents')), ''),
                  'ACCUEIL,DOSSIERS,PLANNINGS,TIERS,A_FACTURER'), '[ ;-]+', ',', 'g')), ',')) c
 where not t.est_admin and exists (select 1 from fg.droits d where d.code = 'onglet.' || lower(c))
on conflict do nothing;

delete from fg.parametres where cle = 'affichage.onglets_permanents';
