# Skills de design (conseillers)

Copies **figées** et **en lecture seule** de skills de design publics. Ce sont des conseillers :
`CLAUDE.md` et `docs/cahier-des-charges.md` passent toujours avant eux.

Seuls les textes (fichiers `.md`, `.json`, licence) sont copiés. Les dossiers `scripts/`
et `assets/` (programmes, images) **ne sont pas copiés et ne doivent jamais être lancés**.
Les passages des skills qui renvoient à ces scripts sont donc sans objet ici.

| Dossier | Source | Version figée | Licence |
|---|---|---|---|
| `impeccable/` | github.com/pbakaus/impeccable, `.claude/skills/impeccable` | tag `skill-v4.13.2`, commit `179c3919db60d1b097268e241c96cd198698a929` | Apache-2.0 |
| `hallmark/` | github.com/nutlope/hallmark, `skills/hallmark` | commit `04977e15f3dfd6ee4b74c887dac3eb52665d6c92` | MIT |
| `design-taste-frontend/` | github.com/Leonxlnx/taste-skill, `skills/taste-skill` | 2.5.1, commit `952435f63acece7d2fcb4b4d3c1786c1c43603e0` | MIT |

`frontend-design` et `dataviz` sont fournis avec Claude Code : rien à copier.

## Adaptation à FG Transports

Ces skills visent surtout des sites web. FG Transports est un logiciel Windows (WPF) de saisie
intensive. On n'en retient que ce qui s'applique à un écran de bureau :
- écrans compacts « clic d'abord », tableaux denses, détail sur un clic ;
- hiérarchie visuelle, contrastes, espacements et alignements cohérents (via `Styles.xaml`) ;
- jamais le nom, le logo ou le style d'un autre produit.

Les effets propres au web (animations de page, photos, sections marketing, mise en page
téléphone) ne s'appliquent pas.

Pour mettre à jour une skill : la recopier depuis une nouvelle version, sans scripts, et
modifier ce tableau. On ne retouche jamais les fichiers copiés à la main.
