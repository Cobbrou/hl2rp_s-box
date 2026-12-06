# Documentation — Nexus (HL2RP S&Box)

## Ordre de lecture conseillé

1. [Vision](01-vision.md) : pourquoi, pour qui, piliers, non-objectifs
2. [Lore et glossaire](02-lore-setting.md) : cadre, lieux, alertes, vocabulaire
3. [Factions, classes, rangs, groupes](03-factions-classes.md)
4. [Mécaniques de jeu](04-mecaniques.md) : tous les systèmes, priorisés P0 / P1 / P2
5. [Architecture technique](05-architecture.md) : S&Box, autorité de l'hôte, couches, arborescence
6. [Modèle de données](06-modele-donnees.md) : documents JSON persistés
7. [UI / UX](07-ui-ux.md) : écrans, identité visuelle, raccourcis
8. [Administration](08-administration.md) : rôles, permissions, commandes, logs
9. [Roadmap](09-roadmap.md) : jalons M0 → M8 et critères d'acceptation
10. [Risques et questions ouvertes](10-risques-questions.md)
11. [Conventions de développement](11-conventions.md)
12. [Tests](tests/README.md) : tests unitaires, serveur dédié local, checklist de non-régression

## Décisions d'architecture (ADR)

| # | Décision |
|---|---|
| [0001](adr/0001-autorite-host.md) | L'hôte fait autorité sur l'état de jeu |
| [0002](adr/0002-serveur-dedie-persistance.md) | Serveur dédié obligatoire, persistance abstraite |
| [0003](adr/0003-framework-schema.md) | Séparation Framework / Schema |
| [0004](adr/0004-resistance-groupe.md) | La Résistance est un groupe, pas une faction |

Modèle pour un nouvel ADR : copier un ADR existant, incrémenter le numéro, statut « Proposé ».

## Prochaine étape

Démarrer **M0** (`09-roadmap.md`) et, en parallèle, trancher **Q1** (contenu HL2 : montage ou assets originaux), car elle conditionne les modèles, les sons et la map.
