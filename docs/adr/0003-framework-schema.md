# ADR 0003 — Séparation Framework / Schema

- **Statut :** Accepté
- **Date :** 2026-12-05

## Contexte

Helix et Clockwork ont prouvé l'intérêt d'un framework RP générique sur lequel on branche un « schema » (HL2RP, mais aussi d'autres univers). Cela garde le cœur propre et réutilisable.

## Décision

- `Code/Framework/` (namespace `Nexus.*`) contient les systèmes génériques : comptes, personnages, factions, items, inventaire, chat, commandes, permissions, économie de base, portes, interaction, persistance, UI générique.
- `Code/Schema/` (namespace `Nexus.HL2.*`) contient tout ce qui touche à Half-Life 2 : CID, datafile, PL, rations, Combine, UTC, Vortigaunts, chat radio et dispatch, HUD Combine.
- **Règle de dépendance :** le schema dépend du framework, **jamais l'inverse**. Le framework n'a aucun `using Nexus.HL2`.
- Le schema s'intègre via : des hooks (interfaces), des enregistrements dans les registres (classes de chat, commandes, comportements d'items), des ressources de contenu et le dictionnaire `data` des personnages (clés préfixées `hl2.`).

## Conséquences

- ➕ Un futur schema (autre univers) est possible sans réécriture.
- ➕ Frontière claire pour Claude Code et pour les contributeurs.
- ➖ Il faut parfois ajouter un hook au framework pour un besoin du schema. C'est voulu : le hook doit rester générique.
