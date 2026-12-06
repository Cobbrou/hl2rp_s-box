# 10 — Risques et questions ouvertes

## 1. Risques

### R1 — Propriété intellectuelle Half-Life (élevé)
- L'univers, les noms, les modèles et les sons de Half-Life 2 appartiennent à Valve. Un projet de fans non commercial est historiquement toléré (HL2RP sur GMod existe depuis 2009), mais **rien ne le garantit**.
- S&Box permet d'exporter un jeu en standalone sur Steam, et la plateforme intègre des mécanismes de monétisation. **Ne pas monétiser un gamemode HL2RP** (ni vente, ni avantages payants) sans accord explicite de Valve.
- **Atténuation :** assets originaux « inspirés de » (Cité générique, PC aux designs proches mais distincts) ou dépendance au contenu HL2 possédé par le joueur (voir R2). Garder tout le contenu HL2 dans le schema, pour qu'un « reskin » vers un univers original reste possible.

### R2 — Disponibilité des assets HL2 (élevé)
- S&Box a un **système de montage** de contenu d'autres jeux : il détecte via Steam qu'un jeu est installé et convertit ses assets à la volée. Le joueur doit donc avoir le jeu installé.
- 🔍 **Non vérifié :** à ce jour, rien ne confirme qu'un montage Half-Life 2 / Source 1 (VPK, MDL) existe et soit utilisable dans un jeu publié. Les montages se trouvent dans le repo `Facepunch/sbox-mounts`, à consulter.
- **Atténuation :** vérifier dès M0. Plan B : modèles originaux ou communautaires (sous licence compatible). Le système doit référencer les modèles via les définitions de contenu, pour les remplacer sans toucher au code.

### R3 — Évolution de S&Box (moyen)
- S&Box est sorti le 28 avril 2026. Fin 2026, Facepunch annonce un repositionnement : passage en **free-to-play**, nouveau mode Sandbox visant la parité avec Garry's Mod, et **remplacement du modèle « Citizen »** par un personnage plus humain.
- Impact : les API et les modèles de joueur peuvent changer. Le passage en F2P peut **augmenter** le public potentiel (point positif).
- **Atténuation :** couche d'adaptation (ADR 0001), modèles référencés par les données, veille sur le changelog `sbox.game/news`.

### R4 — Réseau non autoritaire par défaut (moyen)
- Traité par l'ADR 0001. Le risque résiduel est un oubli de validation dans une méthode `[Rpc.Host]`. Atténuation : un modèle de méthode imposé dans `CLAUDE.md` et une revue systématique.

### R5 — Persistance sur serveur dédié (moyen)
- `FileSystem.Data` sur serveur dédié : **emplacement vérifié** ✅ (`<dossier du serveur>/data/<org>/<ident>/`, lecture et écriture OK sur `sbox-server.exe` 26.12.01, voir `docs/tests/serveur-dedie.md` §4). 🔍 Reste à mesurer : performances avec des milliers de fichiers. Atténuation : abstraction (ADR 0002).

### R6 — Limites de joueurs et performances (moyen)
- 🔍 Nombre maximal de joueurs supporté confortablement par un serveur dédié S&Box. À mesurer avec un test de charge dès M3.

### R7 — Taille de la communauté (moyen)
- Un RP sérieux a besoin d'une masse critique de joueurs **et** de staff. Le gamemode doit être agréable même à 10 joueurs (events, PNJ d'ambiance).

## 2. Questions ouvertes (à trancher)

| # | Question | Options | Recommandation |
|---|---|---|---|
| Q1 | Contenu HL2 : montage ou assets originaux ? | Montage HL2 / originaux / mixte | Vérifier R2 en M0, puis décider |
| Q2 | Changement de faction d'un personnage | Nouveau personnage / transfert | Nouveau personnage en v1, architecture prête pour le transfert |
| Q3 | Faim et soif | Non / optionnel / activé | Optionnel, désactivé par défaut |
| Q4 | Jetons : numériques, physiques ou les deux ? | | Les deux (porte-monnaie + item « liasse ») |
| Q5 | Mort : perte d'items ? | Rien / armes / tout | ✅ Tranché en M5.5 : armes et items `illegal` par défaut, configurable (`death.*`, drapeaux `keep_on_death` / `drop_on_death`) |
| Q6 | Scoreboard : afficher les noms RP ? | | Non par défaut |
| Q7 | Nom de la Cité et lore local | | Cité 45 (placeholder) |
| Q8 | Taille cible du serveur | 32 / 64 / plus | 32 pour la bêta |
| Q9 | Vortigaunts : compréhension du vortigese | Personne / apprentissage / tous | Apprentissage via un drapeau de personnage |
| Q10 | Nom définitif du projet | | « Nexus » en nom de code |
| Q11 | Backend du `HttpProvider` | Maison (ASP.NET + Postgres) / PocketBase / Supabase | À décider en M6 |
| Q12 | Langue du jeu au lancement | FR / FR+EN | FR, avec les clés de localisation dès le départ |
