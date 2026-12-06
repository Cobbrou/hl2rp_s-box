# ADR 0001 — L'hôte fait autorité sur l'état de jeu

- **Statut :** Accepté
- **Date :** 2026-12-05

## Contexte

Le réseau de S&Box est conçu pour être simple. Par défaut, le propriétaire d'un objet (souvent le client qui l'a spawné) écrit ses propriétés `[Sync]`. La documentation officielle indique que l'objectif initial n'est pas un modèle serveur-autoritaire « à toute épreuve ».

Un serveur RP manipule pourtant des données qui ont de la valeur pour les joueurs (jetons, items, rangs, dossiers). Un client modifié ne doit pas pouvoir les altérer.

## Décision

1. Tout état qui a de la valeur est **calculé et possédé par l'hôte**.
2. Côté client, il est exposé :
   - soit par des propriétés `[Sync(SyncFlags.FromHost)]` quand il est **public** (nom affiché, arme levée, faction visible) ;
   - soit par des **RPC ciblés** vers les seules connexions autorisées quand il est **privé** (inventaire, datafile, membres de groupe).
3. Les clients agissent **uniquement** via des méthodes `[Rpc.Host]` qui :
   1. identifient l'appelant (`Rpc.Caller`) ;
   2. valident (personnage chargé, permissions, état, distance, rate limit) ;
   3. délèguent à un service de domaine en C# pur ;
   4. ne font **rien** si la validation échoue (notification d'erreur à l'appelant uniquement).
4. Le mouvement du pawn reste possédé par le client (comportement par défaut de S&Box, pour la réactivité), avec des contrôles de cohérence côté hôte. *(Mis en œuvre en M5.5 : `MovementMonitor`, journalisation `anticheat.movement` et alerte staff, sans blocage ; voir `05-architecture.md` §10.)*

## Conséquences

- ➕ Résistance à la triche sur l'économie et les données.
- ➕ Logique métier testable hors moteur.
- ➖ Un aller-retour réseau pour chaque action (pas de prédiction au MVP). C'est acceptable pour un RP, qui n'est pas un jeu de tir compétitif.
- ➖ Plus de code d'infrastructure (couche adaptateur réseau).
