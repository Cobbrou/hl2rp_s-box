# ADR 0004 — La Résistance est un groupe, pas une faction

- **Statut :** Accepté
- **Date :** 2026-12-05

## Contexte

Sur beaucoup de serveurs HL2RP, la Résistance est une faction visible : elle a sa couleur au scoreboard et son nom affiché. La PC sait alors qui arrêter sans enquête, ce qui détruit le RP d'infiltration et de contrôle.

## Décision

- Les résistants sont des personnages de la faction **Citoyens** membres d'un **groupe** (organisation joueur).
- L'appartenance à un groupe est une donnée **privée**. Elle n'est répliquée qu'aux membres du même groupe.
- Les tenues de résistant, armes et autres signes visibles sont des **items** : c'est l'équipement qui trahit un résistant, pas son étiquette.
- Le scoreboard n'affiche ni faction ni nom RP par défaut.

## Conséquences

- ➕ La PC doit enquêter, contrôler, fouiller : c'est le cœur du gameplay HL2RP.
- ➕ Les doubles jeux deviennent possibles (informateurs, agents infiltrés).
- ➖ Le staff a besoin d'un outil pour voir les groupes (panneau admin), sous permission.
