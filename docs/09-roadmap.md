# 09 — Roadmap

Chaque jalon se termine par des **critères d'acceptation** testables à plusieurs (voir `11-conventions.md` §5 pour les tests multijoueur). Un jalon n'est pas terminé tant que ses critères ne sont pas validés **sur un serveur dédié**.

---

## M0 — Fondations techniques
**Objectif :** un squelette propre sur lequel tout le reste se branche.

- [x] Projet S&Box créé (`half_life_2_roleplay.sbproj`, nom de code Nexus), arborescence conforme à `05-architecture.md` §4
- [x] Scène `dev.scene` (petite map de test, scène de démarrage). *(`menu.scene`, une caméra seule, a été supprimée en M5.5 : le menu des personnages s'affiche dans la scène de jeu, voir `05-architecture.md` §5)*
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
- [x] Menu principal + création de personnage + sélection + suppression (délai de grâce) : `CharacterService`, `CharacterNet`, UI `CharacterMenu`, commande `/charmenu` (refondu avec aperçu 3D rotatif `CharacterPreviewPanel`, caméra animée `MenuCameraController`, onglets Options et Règles)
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

## M4 — Ville et économie
- [x] Porte-monnaie (jetons) + logs `money.*`
- [x] Item CID (P0) + action « Montrer son CID »
- [x] Distributeur de rations (CID, cooldown, contenu selon le statut)
- [x] Vendeurs (PNJ ou terminal) avec stock et restrictions
- [x] Salaires de faction
- [x] Portes : publiques, de faction, attribuées ; clés
- [ ] *(Reporté en M6A)* Travail, commerce UTC, licences, loyers

**Critères MVP :** un citoyen récupère sa ration, achète de l'eau chez un vendeur, refuse la ration avant la fin du cooldown ; un appartement attribué n'ouvre qu'à son occupant et à la PC.

---

## M5 — Combine
- [x] Nom d'unité généré pour la PC, voix et masque (filtre audio)
- [x] Menottes, fouille (P0), escorte, assommer (P1)
- [x] Datafile simple (P0 : notes et infractions) puis complet (P1 : PL, BOL, statut)
- [x] Terminal Combine (UI) + Terminal citoyen
- [x] HUD PC (visière diégétique, séquence de boot, waypoints 3D), biosignal, bannière d'alerte urbaine
- [x] Niveau d'alerte urbaine + atmosphère dynamique (post-processing, brouillard, ambiance sonore)
- [x] `/dispatch`, `/request`, `/r` (radio), `/v` (répliques)
- [x] Verrous Combine, champs de force

**Critères MVP :** une unité PC menotte un citoyen, le fouille, confisque une arme, ajoute une note à son datafile ; la note est visible par une autre unité via le terminal et invisible pour les citoyens.

---

## 🎯 MVP jouable complet = M0 → M5 + M5.5

---

## M5.5 — Finalisation MVP & Validation serveur dédié
**Objectif :** combler les manques identifiés dans M0 → M5 et valider le MVP en conditions réelles avant d'empiler les systèmes P1 (objectif : session de 2 h à 20 joueurs sans intervention technique, `01-vision.md` §6).

### Bloquants MVP
- [x] **Cycle de mort, réapparition (NLR) et `/pk`** *(M1 / M3 / M4)* : état mort à `0 PV`, écran/timer de respawn avec rappel NLR, log `combat.death`, perte configurable d'items à la mort (Q5), commande `/pk` (archivage du personnage) — `DeathService`, `DeathScreen`, ragdoll local, corps fouillable, `/slay`, `/revive` (voir `04-mecaniques.md` §1.3)
- [x] **Commandes staff MVP** *(M0 / M1 / M4)* : `/kick`, `/ban` (avec parsing de durée), `/unban`, `/charname`, `/chardesc`, `/event`, `/logs` (minimal), `/config set`, panneau admin P0 minimal (`F4`) — `ModerationCommands` (hiérarchie des rôles, ban hors ligne par SteamID), `DurationParser`, classe de chat `event`, `ConfigEditor` (`/config get|set` à chaud, owners/rôles protégés), tampon de logs en mémoire, `AdminPanel` + `AdminNet` (voir `08-administration.md` §3-4)
- [x] **Équipement de départ et spawns par faction** *(M1 / M3 / M5)* : `StartingItems` / `ExtraItems` et tags `SpawnPoint` sur `FactionDefinition` (ex. matraque/menottes pour la PC, spawn gare pour citoyens / Nexus pour PC) — `StartingItem`, `FactionDefinition.StartingItems` / `SpawnTags`, `ClassDefinition.ExtraItems`, `StartingKitService` (remise unique par kit tracée dans `CharacterRecord.IssuedKits`, au premier chargement, après `/setfaction` et `/setclass`, log `character.kit_issued`), `PawnService.FindSpawn( tags )` pour le premier spawn et la réapparition ; PC : matraque + menottes + radio (+ 2 kits médicaux pour `helix`), spawns `spawn_citizen` / `spawn_cp` dans `dev.scene`
- [ ] **Validation multijoueur sur serveur dédié & tests** *(M0 → M5)* : vérifier tous les points 🔍 (`[Rpc.Host]` statiques à 2+ clients, unicité de `Network.OwnerId` entre clients, `FileSystem.Data` sur dédié), documenter le lancement d'un serveur dédié local, créer la checklist de non-régression `docs/tests/` (`11-conventions.md` §5) et un projet `UnitTests/` pour la logique de domaine C# pure — *en cours* : ✅ lancement d'un dédié local documenté (`docs/tests/serveur-dedie.md`), le gamemode y démarre (2 bloquants corrigés : `CreateLobby` jamais appelé en dédié, JSON refusé par la liste blanche du dédié → `NetJson`), connexion + `account.login` validés avec l'éditeur en client, `FileSystem.Data` sur dédié ✅ ; ✅ checklist `docs/tests/non-regression.md` ; ✅ projet `UnitTests/` (MSTest). **Reste** : les points 🔍 à 2+ clients distincts (paquet publié ou deux machines, voir `serveur-dedie.md` §5)

### Raccords fonctionnels et dette M0 → M5
- [x] *(M0)* Contrôles de cohérence de mouvement côté hôte (vitesse max / téléportation suspecte journalisés, ADR 0001 §4) — `MovementMonitor` (pur, testé) + échantillonnage dans `NexusServer`, exemptions (observateur, mort, escorte, placements de l'hôte via `PawnService.HostMoved`), log `anticheat.movement` + alerte staff, section `movement` de la config
- [x] *(M0)* Sauvegarde résiliente dans `JsonFileProvider` (copie `.bak` avant écrasement pour limiter le risque de troncature sur crash) + nettoyage ou clarification du rôle de `menu.scene` — écriture en deux temps `{doc}.bak` puis `{doc}`, relecture qui restaure depuis le `.bak` un document absent ou tronqué (l'abîmé est gardé en `.corrupt`), suppression des deux fichiers ; `menu.scene` supprimée (inutilisée)
- [x] *(M1)* Commandes de promotion en RP (`/promote`, `/demote`) exploitant `RankDefinition.CanPromoteUpToOrder` (déjà configuré sur `dvl` et `sec`) — `RankPromotion` (règles pures + tests), `CharacterService.ChangeRankInCharacter`, cible regardée ou nommée, logs `character.rank.promoted` / `.demoted`
- [ ] *(M1)* Se présenter à toutes les personnes à portée de voix (`/introduce` de zone) + menu personnage `F1` (infos, modification de la description, reconnaissances) — *en cours* : ✅ `/introduceall` ; **reste** le menu `F1`
- [ ] *(M1)* Règles du serveur configurables depuis `FileSystem.Data` avec acceptation obligatoire au premier lancement + récapitulatif CID dans la création de personnage
- [ ] *(M2)* Indicateur 3D au-dessus de la tête (« en train d'écrire / de parler »), son discret à la mention de son nom en chat, commandes de modération chat (mute OOC, toggle OOC global)
- [ ] *(M3)* Items persistants au sol dans `WorldStateRecord` (rechargement au redémarrage + commande staff pour épingler/désépingler un item)
- [ ] *(M3)* Soins applicables sur un autre joueur (interaction `E` / item médical) afin de rendre jouables `HELIX` et UTC Médical
- [x] *(M3)* Retour visuel et sonore des armes : rechargement rapide (touche `R`), effets/sons de tir et d'impact, attachement du worldmodel en main (en lien avec la piste Assets) — matraque et USP jouables : `WeaponStats` (paramètres de l'item), `WeaponService` + `DamageService` sur l'hôte (cadence, munitions, dispersion, rechargement qui consomme un chargeur, poussée au clic droit de la matraque), `PawnWeapon` (viewmodel avec bras, modèle sur l'os `hold_r`, effets diffusés, recul, pose baissée), voir `05-architecture.md` §5. Modèles provisoires : la matraque réutilise le pied-de-biche teinté
- [x] *(hors jalon, ajouté en M5.5)* Déplacements RP du player controller : vitesses lentes (marche 100, sprint 210, marche lente sur `Alt`), endurance consommée par le sprint et le saut (jauge discrète), bunny hop / air strafing / jump boost désactivés, arme pointée vers le bas en sprint, balancement de vue désactivable dans les Options, dégâts de chute calculés sur l'hôte — `PawnMovement` (reprend les limites de mouvement de `NexusPawn`), `StaminaModel` et `FallDamageTracker` (purs, testés), section `fallDamage` de la config, voir `05-architecture.md` §10
- [x] *(M4)* Lien automatique **Logement ↔ Datafile** (`/doorassign` / `/doorunassign` met à jour `DatafileRecord.Housing` et journalise l'entrée) + amendes PC (puits de jetons) — lien logement (`IDoorHooks.OnDoorAssigned/OnDoorUnassigned` + `HousingDatafileSystem`) ; `/fine` (`FineService` + `FineSystem`, plafond `economy.maxFine`, log `money.fine`, entrée `infraction` au dossier)
- [x] *(M5)* Suppression des chaînes FR codées en dur dans le Schema : flux de la visière PC (clés + arguments traduits chez chaque client, un argument `#clé` est lui-même traduit), étiquettes de la visière, terminal citoyen, entrées système des dossiers (dans la langue de l'hôte : le dossier est un document en jeu), répliques `/v` (`hl2.vo.<code>`)
- [ ] *(M5)* Procédure RP de déclaration de perte / réémission de CID, bascule mode non létal / létal de la matraque électrique, ragdoll lors de l'inconscience, annonces ambiantes automatiques d'Overwatch

**Critères :** sur un serveur dédié avec au moins 3 clients, un joueur tué réapparaît proprement après délai avec log `combat.death` ; un admin `/kick` et `/ban` un joueur ; une recrue PC spawne au Nexus avec son équipement de départ ; un appartement attribué apparaît dans le datafile ; tous les points 🔍 réseau de M0 → M5 sont vérifiés et passés en ✅.

---

## M6A — Vie civile, Travail & Économie vivante (P1)
**Objectif :** donner aux citoyens une boucle quotidienne riche, légale et créatrice d'interactions RP.

- [ ] **Travail sur map** : points d'activité (usine, nettoyage, tri de colis) avec mini-interaction minutée, rémunération en jetons / PL, cooldowns et plafonds horaires anti-farm
- [ ] **UTC complète** : faction `hl2.cwu`, classes **Commerce**, **Médical**, **Maintenance**, **Administration**, rangs (Employé → Superviseur → Directeur) et promotions déléguées en RP
- [ ] **Commerce joueur & licences** : licences (`Card`) délivrées par l'UTC Administration, boutiques gérées par des joueurs (prix libres, commande de stock avec livraison différée)
- [ ] **Logements & loyers** : baux récurrents avec loyer en jetons, relance / expulsion automatique ou signalement PC en cas d'impayé, copie de clés par un serrurier UTC
- [ ] **Base d'item `Outfit`** : changement de modèle / bodygroups à l'équipement (uniformes UTC, tenues civiles variées, équipements spécialisés)
- [ ] **Animations RP (`F3`)** : mains en l'air, mains derrière la tête, s'agenouiller, s'asseoir, salut, poses d'attente (essentiel pour les contrôles PC)

**Critères :** un citoyen travaille à l'usine jusqu'au plafond horaire, paie son loyer, obtient une licence UTC et ouvre une boutique approvisionnée par commandes de stock ; lors d'un contrôle PC, il met les mains en l'air via `F3`.

---

## M6B — Clandestinité, Contrebande & Survie (P1)
**Objectif :** activer le contre-pouvoir citoyen sans casser l'anti-métagaming (ADR 0004).

- [ ] **Groupes (organisations joueurs)** : création sous conditions, rôles internes (Chef, Membre, Recrue), invitations, panneau de groupe dans `F1`, réplication strictement réservée aux membres (jamais de fuite aux non-membres)
- [ ] **Infrastructures clandestines** : coffres / planques partagés persistants de groupe, fréquences radio privées réservées ou partagées
- [ ] **Contrebande** : exploitation complète du flag `illegal` (signalement lors d'une fouille, visibilité d'arme équipée, conséquences automatiques ou assistées dans le datafile), **faux CID** (numéro falsifié détectable au terminal Combine)
- [ ] **Craft** : établis (`WorldWorkbench`) + ressources de recettes `.recipe` dans `Assets/data/recipes/` (entrées, sorties, outil requis, durée, restriction faction/groupe, UI dédiée avec ingrédients manquants surlignés)
- [ ] **Système médical P1** (`04-mecaniques.md` §8) : saignement stoppé par bandage, inconscience automatique sous un seuil de PV avant la mort (permettant secours ou arrestation), efficacité de soin accrue pour `HELIX` et UTC Médical

**Critères :** deux citoyens forment un groupe secret avec coffre et fréquence radio privés invisibles pour la PC ; un citoyen fabrique un crochet sur un établi, porte un faux CID et de la contrebande détectée à la fouille ; un joueur gravement blessé tombe inconscient avant de mourir et peut être stabilisé par un médecin.

---

## M6C — Factions avancées & Appareil Combine (P1)
**Objectif :** compléter l'écosystème des factions HL2 et l'oppression bureaucratique/militaire de la Cité.

- [ ] **Administration Civile & Breencasts** : faction `hl2.admin` (1 à 3 slots), commande `/broadcast`, écrans Breencast 3D dans la map (texte/visuel piloté par `/broadcast` ou planning automatique), leviers politiques (rations doublées/réduites, budget UTC)
- [ ] **OTA (Unité transhumaine)** : faction `hl2.ota`, classes (Soldat, Garde Nova Prospekt, Élite), slots dynamiques pilotés par le niveau d'alerte urbaine (`MaxSlots` par alerte sur `FactionDefinition`), filtre vocal et répliques Overwatch
- [ ] **Vortigaunts** : faction `hl2.vortigaunt`, états `Asservi` / `Libre` dans `Character.Data` (bio-entraves désactivant les capacités), capacités vortales (soin, décharge) à cooldown, langue vortigese transformée pour les non-initiés avec drapeau d'apprentissage (Q9)
- [ ] **Détention & cellules du Nexus** : mise en cellule avec timer d'incarcération, suivi dans le datafile, libération automatique ou anticipée par la PC

**Critères :** l'Administrateur diffuse un Breencast visible sur les écrans de la place centrale ; le passage en Jugement autonome débloque les slots OTA ; un Vortigaunt asservi ne peut pas utiliser ses capacités et parle en vortigese incompréhensible aux non-initiés.

---

## M6D — Administration, Mapping en jeu & Outils d'Événements (P1)
**Objectif :** livrer des outils staff et d'événement de premier ordre (`01-vision.md` pilier #6) et permettre d'aménager n'importe quelle map sans recompiler.

- [ ] **Panneau Admin complet (`F4`)** : joueurs connectés, actions rapides (TP, heal, observateur, kick/ban, édition perso/inventaire), gestion des whitelists, vue staff des groupes privés (ADR 0004)
- [ ] **Tickets staff (`/report`)** : création avec position, horodatage et joueurs proches ; file de tickets dans le panneau staff (réclamer, TP, fermer avec note) + notification sonore
- [ ] **Lecteur de logs en jeu** : consultation filtrable par type, joueur, personnage, période et texte
- [ ] **Outils d'aménagement de map en jeu** : poser, configurer et persister vendeurs, portes, verrous Combine, champs de force, distributeurs, terminaux, conteneurs, points de travail et spawns depuis le jeu (sans toucher à la `.scene`)
- [ ] **Outils d'événements** : spawn contrôlé de props et PNJ d'event, déclenchement manuel d'effets sonores/visuels d'alerte, narration globale `/event`

**Critères :** un joueur ouvre un ticket `/report`, un modérateur le réclame, consulte les logs récents filtrés sur un litige et résout la situation ; un admin aménage un nouveau point vendeur et un casier persistant en jeu puis lance un mini-event sans redémarrer.

---

## Piste parallèle — Direction Artistique, Assets & Map (Q1 / R2)
**Objectif :** lever le risque contenu (`10-risques-questions.md` R1/R2/Q1) en parallèle de M6 pour ne pas bloquer M7.

- [ ] **Trancher Q1 / R2** : vérifier le support de montage HL2 (`Facepunch/sbox-mounts`) ou acter un pipeline d'assets originaux/communautaires sous licence compatible (ADR dédié)
- [ ] **Modèles de personnages & équipements** : modèles distincts pour Citoyens, UTC, PC, OTA et Vortigaunts ; worldmodels d'armes visibles en main
- [ ] **Identité sonore diégétique** : sons dédiés pour portes, verrous Combine, champs de force, menottes, distributeur de rations, tirs/rechargement, voix PC/Overwatch
- [ ] **Map dédiée (Cité 45)** : intégration des lieux types (`02-lore-setting.md` §2) — gare d'arrivée, place centrale + écran Breencast, blocs d'appartements, distribution de rations, locaux UTC, usine, Nexus PC (cellules/armurerie), canaux/égouts

**Critères :** chaque faction est reconnaissable visuellement au premier coup d'œil sans étiquette ; la map dédiée supporte toute la boucle M0 → M6 sans zones vides ni erreurs de collision.

---

## M7 — Production, Backend & Bêta publique
**Objectif :** fiabiliser le gamemode pour une exploitation continue à 32+ joueurs.

- [ ] **`HttpProvider` + backend externe** (Q11 : ASP.NET + PostgreSQL / PocketBase / Supabase) + sauvegardes automatiques horodatées et procédure de restauration testée
- [ ] **Équilibrage de l'économie** : télémétrie (jetons générés/dépensés par heure et par faction), ajustement des rations, salaires, loyers et prix vendeurs
- [ ] **Audit sécurité & anti-métagaming** : revue systématique de tous les `[Rpc.Host]` et `[Sync]`, masquage réseau des observateurs (`Network Visibility`), validation anti-duplication sous charge
- [ ] **Audit i18n (FR / EN)** : vérification de l'absence de chaînes en dur et relecture complète des fichiers `.lang` anglais (parité déjà posée en M0–M5)
- [ ] **Outils opérateurs & intégration communauté** : webhooks Discord (logs critiques, tickets sans staff en ligne, alertes duplication/économie), import/export de configuration de map (`WorldState`), documentation complète pour les opérateurs de serveur
- [ ] **Onboarding joueur** : expérience de premier spawn à la gare d'arrivée (guide discret / premier contrôle)
- [ ] **Tests de charge** : objectif 32 joueurs ou plus sur serveur dédié Linux/Windows, profilage réseau et serveur

**Critères :** un serveur dédié tourne 48 h en bêta publique à 32 joueurs sans perte de données, sans fuite d'information privée vérifiée au réseau et avec une économie stable mesurée par télémétrie.

---

## M8 — Post-v1 / Écosystème (P2)
Idées et extensions après la v1.0, à prioriser selon les retours communautaires :

- **Outlands & récupération** : points de fouille aléatoires hors des murs, danger contrôlé (PNJ headcrabs / zombies)
- **Surveillance & guerre électronique** : caméras et scanners Combine (détection anticitoyens / armes visibles → alerte HUD PC), scanner de fréquences PC, brouilleurs radio de résistance, piratage de terminaux
- **Simulation avancée** : blessures localisées (jambe/bras), faim et soif (module optionnel désactivé par défaut, Q3), notes écrites / affiches murales (`Readable`)
- **Aménagement de logement encadré** : mobilier persistant achetable dans son appartement attribué (strictement borné, sans dérive prop-building DarkRP)
- **Architecture & écosystème** : extraction de `Code/Framework/` en **Library** S&Box dédiée (`05-architecture.md` §4), système de plugins communautaires, panel web d'administration adossé au backend `HttpProvider`
- **Exploitation avancée** : éditeur d'events avancé, instantanés narratifs de Cité, multi-serveur partagé
