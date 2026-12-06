# 09 — Roadmap

Chaque jalon se termine par des **critères d'acceptation** testables à plusieurs (voir `11-conventions.md` §5 pour les tests multijoueur). Un jalon n'est pas terminé tant que ses critères ne sont pas validés **sur un serveur dédié**.

---

## M0 — Fondations techniques
**Objectif :** un squelette propre sur lequel tout le reste se branche.

- [x] Projet S&Box créé (`half_life_2_roleplay.sbproj`, nom de code Nexus), arborescence conforme à `05-architecture.md` §4
- [x] Scène `dev.scene` (petite map de test, scène de démarrage) et `menu.scene` (caméra seule pour l'instant, UI en M1)
- [x] `NexusServer` + `INetworkListener` : connexion, déconnexion, refus des bannis (comptes créés et retrouvés ; pas encore de commande `/ban`, elle viendra avec `CommandRegistry`)
- [x] Mode dédié / mode démo détecté (ADR 0002), plus un mode `Editor` persistant pour le développement
- [x] `IPersistenceProvider` + `JsonFileProvider` + versionnage des documents (+ `MemoryPersistenceProvider` pour la démo)
- [x] Logger structuré (console + fichier JSONL)
- [x] Rôles de compte + `Permissions.Has(...)` (rôles et owners dans `config.json`)
- [x] `CommandRegistry` avec 3 commandes de test (`/goto`, `/bring`, `/observer`), tapées dans la console sous la forme `nx goto <joueur>` en attendant le chat (M2)
- [x] `RateLimiter` générique
- [x] Pawn joueur basique (déplacement, caméra 1ʳᵉ / 3ᵉ personne avec la touche C) : `PlayerController` natif + `NexusPawn`, prefab `prefabs/player.prefab`

**Critères :** 2 clients rejoignent un serveur dédié et se voient bouger ; un admin (défini dans la config) se téléporte vers l'autre ; un compte est créé dans `FileSystem.Data` et retrouvé après redémarrage.

---

## M1 — Personnages
- [x] Ressources `FactionDefinition` (classes et rangs imbriqués : `ClassDefinition`, `RankDefinition`) + `FactionRegistry`
- [x] Factions HL2 de base en données : Citoyens (`hl2.citizen`), PC (`hl2.cp`), sans mécaniques spécifiques
- [x] Menu principal + création de personnage + sélection + suppression (délai de grâce) : `CharacterService`, `CharacterNet`, UI `CharacterMenu`, commande `/charmenu` (aperçu 3D du modèle et écran des règles reportés)
- [x] Spawn du pawn après sélection ; position sauvegardée à la déconnexion (+ sauvegarde auto toutes les 60 s)
- [x] Whitelists + commandes `/whitelist`, `/setfaction`, `/setrank` (+ `/setclass`, whitelist d'un compte hors ligne par SteamID)
- [x] Reconnaissance (se présenter, affichage nom / description) : `/introduce [nom]`, `RecognitionService` (noms envoyés uniquement à qui les connaît), étiquette `LookAtLabel`, faction `MembersRecognizeEachOther` (PC)
- [x] Hooks `ICharacterHooks` (`CanCreateCharacter`, `OnCharacterCreated`, `OnCharacterLoaded`, `OnCharacterUnloaded`)
- [x] Schema : génération du CID à la création d'un citoyen (dans `data`) : `CidSystem` (`GameObjectSystem` + `ICharacterHooks`), factions marquées `hl2.cid`

**Critères :** un joueur crée deux personnages, joue l'un, se déconnecte, revient et retrouve sa position ; un joueur non whitelisté ne peut pas créer de PC ; deux inconnus voient leurs descriptions, puis leurs noms après s'être présentés.

---

## M2 — Communication
- [x] `ChatService` + registre de classes de chat (IC, `/y`, `/w`, `/me`, `/it`, `/roll`, OOC, LOOC, PM, staff) : `ChatRegistry`, `DefaultChatClasses`, `IChatHooks`, section `chat` de `config.json`
- [x] Destinataires calculés côté serveur, noms selon la reconnaissance (une ligne personnalisée par destinataire, RPC ciblé `ChatNet`)
- [x] Chatbox Razor (onglets, historique, autocomplétion) : `Chatbox`, touches `Entrée` et `U` ; chat natif de la plateforme coupé
- [x] Logs `chat.*`
- [x] Voix de proximité : composant natif `Voice` ✅ dérivé en `ProximityVoice` (push-to-talk `V`, portée `chat.voiceRange`), voix globale de la plateforme coupée

**Critères :** un `/w` n'est reçu qu'à moins de 3 m (vérifier qu'il n'arrive même pas sur le réseau des autres clients) ; un `/roll` donne le même résultat chez tous.

---

## M3 — Items et inventaire
- [x] `ItemDefinition` (ressource) + `ItemRegistry` + bases : `Consumable`, `Weapon`, `Ammo`, `Container`, `Card`, `Junk`
- [x] Inventaire en grille côté serveur + `InventoryNet` (requêtes, réplication ciblée)
- [x] UI d'inventaire (glisser-déposer, menu contextuel, infobulle)
- [x] Items au sol (jeter / ramasser) + nettoyage auto
- [x] Conteneurs du monde (casier) persistants
- [x] Armes levées / baissées
- [x] Interaction contextuelle (touche E) + barres de progression
- [x] `/giveitem`, logs `item.*`, détection de duplication

**Critères :** deux joueurs s'échangent un item ; un sac contenant un item est jeté, ramassé par un autre joueur, et le contenu suit ; après redémarrage, le casier contient toujours ses items ; aucun client ne reçoit le contenu de l'inventaire d'un autre (vérification réseau).

---

## 🎯 MVP jouable = M0 → M3 + M4 (partiel) + M5 (partiel)

---

## M4 — Ville et économie
- [x] Porte-monnaie (jetons) + logs `money.*`
- [x] Item CID (P0) + action « Montrer son CID »
- [x] Distributeur de rations (CID, cooldown, contenu selon le statut)
- [x] Vendeurs (PNJ ou terminal) avec stock et restrictions
- [x] Salaires de faction
- [x] Portes : publiques, de faction, attribuées ; clés
- [ ] *(P1)* Travail, commerce UTC, licences, loyers

**Critères MVP :** un citoyen récupère sa ration, achète de l'eau chez un vendeur, refuse la ration avant la fin du cooldown ; un appartement attribué n'ouvre qu'à son occupant et à la PC.

---

## M5 — Combine
- [x] Nom d'unité généré pour la PC, voix et masque (filtre audio)
- [x] Menottes, fouille (P0), escorte, assommer (P1)
- [x] Datafile simple (P0 : notes et infractions) puis complet (P1 : PL, BOL, statut)
- [x] Terminal Combine (UI)
- [ ] HUD PC (visière), biosignal
- [x] Niveau d'alerte urbaine
- [x] `/dispatch`, `/request`, `/r` (radio), `/v` (répliques)
- [ ] Verrous Combine, champs de force

**Critères MVP :** une unité PC menotte un citoyen, le fouille, confisque une arme, ajoute une note à son datafile ; la note est visible par une autre unité via le terminal et invisible pour les citoyens.

---

## M6 — Profondeur RP (P1)
- [ ] UTC complète (classes, licences, commandes de stock)
- [ ] Groupes (organisations joueurs), fréquences radio privées
- [ ] Craft (établis + recettes en données)
- [ ] Contrebande (flag `illegal`, conséquences)
- [ ] Vortigaunts (états, capacités)
- [ ] OTA (slots selon l'alerte)
- [ ] Administration civile + Breencasts
- [ ] Animations RP
- [ ] Tickets staff, panneau admin complet

## M7 — Bêta publique
- [ ] `HttpProvider` + backend + sauvegardes automatiques
- [ ] Équilibrage de l'économie (télémétrie : jetons par heure et par faction)
- [ ] Localisation anglaise
- [ ] Map dédiée (voir `10-risques-questions.md`, contenu)
- [ ] Tests de charge (objectif : 32 joueurs ou plus)
- [ ] Documentation pour les opérateurs de serveur

## M8 — Plus tard (P2)
Outlands et récupération, caméras et scanners, blessures localisées, faim et soif (optionnel), notes écrites, éditeur d'events avancé, multi-serveur.
