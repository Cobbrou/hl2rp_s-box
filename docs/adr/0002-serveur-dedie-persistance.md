# ADR 0002 — Serveur dédié obligatoire et persistance abstraite

- **Statut :** Accepté
- **Date :** 2026-12-05

## Contexte

S&Box permet de jouer en lobby P2P (un joueur héberge) ou sur un serveur dédié (S&Box fournit notamment un serveur dédié Linux depuis sa sortie). S&Box n'a pas de notion intégrée de « sauvegarde serveur » : c'est au gamemode de décider quoi stocker et où.

## Décision

1. En production, le gamemode **refuse de démarrer en mode persistant** s'il n'est pas sur un serveur dédié. En lobby P2P, il démarre en **mode démo** sans persistance, utile pour tester à plusieurs.
2. Toute la persistance passe par `IPersistenceProvider` :
   - `JsonFileProvider` (MVP) : fichiers JSON via `FileSystem.Data` ;
   - `HttpProvider` (P1) : API externe (backend maison ou PocketBase), pour les sauvegardes, un panel web et plusieurs serveurs.
3. Les documents sont versionnés (`schemaVersion`) et migrés au chargement.

## Conséquences

- ➕ On peut changer de stockage sans toucher au gameplay.
- ➕ On peut développer et jouer en local sans base de données.
- ➖ Le `JsonFileProvider` ne gère pas les écritures concurrentes de plusieurs serveurs (non requis au départ).
- ✅ Emplacement vérifié en M5.5 : `<dossier du serveur>/data/<org>/<ident>/`. 🔍 Restent à mesurer : taille et performances avec des milliers de fichiers. Prévoir un regroupement (ex. un fichier par compte) si nécessaire.
