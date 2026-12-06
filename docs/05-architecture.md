# 05 — Architecture technique (S&Box)

> ⚠️ **S&Box évolue vite.** Les noms d'API cités ici ont été vérifiés dans la doc officielle en décembre 2026 quand c'est indiqué ✅. Ceux marqués 🔍 sont **à vérifier** avant implémentation, dans la doc (`https://sbox.game/dev/doc/`, chaque page existe aussi en `.md`) ou dans le code source du moteur (`github.com/Facepunch/sbox-public`).

## 1. Rappels sur S&Box

- Moteur Source 2, scripting en **C#**, code compilé à la volée avec **hotload** (les modifications sont appliquées sans redémarrage).
- **Scene System** : une scène contient des `GameObject`, auxquels on attache des `Component` (modèle proche d'Unity). Il n'y a plus d'« entités » à la Source 1 / GMod.
- Cycle de vie des composants : `OnAwake`, `OnStart`, `OnEnabled`, `OnUpdate`, `OnFixedUpdate`, `OnDisabled`, `OnDestroy`.
- UI en **Razor** (`.razor` + `.razor.scss`) via des `PanelComponent`.
- API .NET **sandboxée** : `System.IO.File` et d'autres API sont interdites (liste blanche). Pour les fichiers, il faut passer par `FileSystem.Data` ✅. Réflexion : `System.Type.GetGenericArguments()` est interdit (SB500) ; passer par `TypeLibrary` ✅ (`TypeLibrary.GetType( type ).Properties`, `PropertyDescription.GetValue/SetValue`, `TypeLibrary.GetGenericArguments( type )`), qui indexe aussi les classes simples du jeu (utilisé par `ConfigEditor`).

### Réseau (point critique pour un RP)
- Un `GameObject` devient réseau via `NetworkSpawn()` ✅. Ses propriétés `[Sync]` se répliquent ✅.
- **Seul le propriétaire** d'un objet peut écrire une propriété `[Sync]`. Une écriture faite alors que `IsProxy == true` est ignorée sans erreur ✅.
- `SyncFlags.FromHost` : la valeur appartient à l'hôte, qui est le seul à pouvoir la modifier ✅. C'est **la** brique de l'autorité serveur.
- `NetList<T>` / `NetDictionary<K,V>` sont synchronisables, avec un événement `OnChanged` ✅. `[Change(nameof(Callback))]` sert de callback de changement ✅.
- RPC : `[Rpc.Broadcast]`, `[Rpc.Owner]`, `[Rpc.Host]` ✅. Les arguments supportés sont les mêmes types que `[Sync]` : types valeur non managés, `string`, `GameObject`, `Component`, `GameResource`, `Connection` ✅.
- `Rpc.Caller` donne la connexion appelante, ce qui permet de valider côté hôte ✅ (présent dans l'API du moteur 26.12.01, avec `Rpc.CallerId`).
- Filtrage des destinataires d'un broadcast ✅ : `using ( Rpc.FilterInclude( connection ) ) { MonRpc(); }` (surcharges : une connexion, une liste, un prédicat). C'est notre « RPC ciblé » (utilisé par `NexusServer.Notify`).
- RPC **statiques** possibles ✅ (`[Rpc.Broadcast] static void …`, utilisés par l'addon Sandbox du moteur).
- `NetFlags.HostOnly` ✅ : seul l'hôte peut appeler le RPC (`[Rpc.Owner( NetFlags.HostOnly | NetFlags.Reliable )]`, `[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]`). **Obligatoire** sur tout RPC qui modifie l'état d'un joueur depuis l'hôte (téléportation…), sinon n'importe quel client pourrait l'appeler.
- ⚠️ Nommer un `NetFlags` dans l'attribut **remplace** le défaut (`Reliable`) au lieu de s'y ajouter. Les valeurs sont des bits distincts ✅ (`Unreliable = 1`, `Reliable = 2`, `HostOnly = 16`, `OwnerOnly = 32`, moteur 26.12.01) : toujours écrire `HostOnly | Reliable` pour un message qui doit arriver.
- `[ConCmd( "nom", ConVarFlags.Server )] static void X( Connection source, string a, … )` ✅ : la commande tapée par un client s'exécute **sur l'hôte**, avec la connexion appelante en premier paramètre. Arguments découpés par espaces, guillemets respectés, arguments en trop ignorés (vérifié).
- `Component.INetworkListener` (callbacks hôte) : `AcceptConnection`, `OnConnected`, `OnDisconnected`, `OnActive(Connection)`, `OnBecameHost`, `OnHostChanged` ✅.
- **La doc officielle dit elle-même que le réseau de S&Box ne vise pas d'abord un modèle serveur-autoritaire « à toute épreuve »** : il privilégie la simplicité. Pour un RP avec économie, **c'est à nous d'imposer l'autorité de l'hôte**. Voir l'ADR 0001.

## 2. Principes d'architecture

1. **Serveur dédié obligatoire** en production (voir l'ADR 0002). En lobby P2P, l'hôte est un joueur, ce qui est incompatible avec un RP persistant et équitable.
2. **Autorité de l'hôte** sur tout état qui a de la valeur. Les clients **demandent** (`[Rpc.Host]`), l'hôte **valide** puis **applique** et **réplique** (`[Sync(SyncFlags.FromHost)]` ou RPC ciblé).
3. **Logique métier en C# pur**, séparée des composants. Les composants sont de minces **adaptateurs réseau et présentation**. On peut ainsi tester la logique et changer la couche réseau si l'API S&Box évolue.
4. **Données privées = RPC ciblé**, jamais `[Sync]`. `[Sync]` est visible par tous les clients. L'inventaire, le datafile ou les membres d'un groupe ne doivent pas s'y trouver.
5. **Contenu défini en données** (ressources éditables) : items, factions, rangs, recettes, vendeurs. Le code définit des *comportements*, les données définissent des *instances*.
6. **Framework générique / Schema HL2** (voir l'ADR 0003). Le framework n'importe jamais de type du schema.

## 3. Couches

```
┌──────────────────────────────────────────────────────────┐
│ UI (Razor PanelComponents)                               │  client
├──────────────────────────────────────────────────────────┤
│ Adaptateurs réseau (Components : [Sync], [Rpc.*])        │  client + hôte
├──────────────────────────────────────────────────────────┤
│ Services de domaine (C# pur, hôte uniquement)            │  hôte
│  CharacterService, InventoryService, ChatService, ...    │
├──────────────────────────────────────────────────────────┤
│ Registres de contenu (définitions chargées des assets)   │  client + hôte
├──────────────────────────────────────────────────────────┤
│ Persistance (IPersistenceProvider)                       │  hôte
└──────────────────────────────────────────────────────────┘
```

### Flux type : déplacer un item dans l'inventaire
1. Le client fait glisser l'item dans l'UI, ce qui appelle `InventoryNet.RequestMove(instanceId, targetInv, x, y)` marqué `[Rpc.Host]`.
2. Sur l'hôte : on résout le personnage de `Rpc.Caller`, puis `InventoryService.TryMove(...)` vérifie la propriété, la place libre, la distance (si conteneur du monde) et le rate limit.
3. En cas de succès, le service modifie le modèle, marque l'inventaire *dirty* pour la sauvegarde, écrit une entrée de log et notifie.
4. `InventoryNet` envoie l'état mis à jour **uniquement** aux connexions qui ont cet inventaire ouvert (RPC filtré, données sérialisées en JSON `string` au MVP).
5. En cas d'échec, une notification d'erreur est envoyée à l'appelant. Le client n'a rien modifié lui-même (pas d'optimisme au MVP).

## 4. Arborescence du projet (proposée)

```
half_life_2_roleplay/          # dossier du projet (nom de code : Nexus)
├── half_life_2_roleplay.sbproj  # ident S&Box : half_life_2_roleplay
├── Localization/         # dossier standard du template, inutilisé (on utilise les .lang, voir plus bas)
├── Assets/
│   ├── scenes/           # dev.scene (bac à sable, scène de démarrage), city.scene (map, à venir). Pas de scène de menu séparée (§5)
│   ├── prefabs/          # player.prefab, world_item.prefab, ration_dispenser.prefab…
│   ├── data/             # ressources de contenu (définitions)
│   │   ├── factions/
│   │   ├── items/
│   │   ├── recipes/
│   │   └── vendors/
│   ├── ui/               # styles partagés, polices, icônes
│   ├── models/ materials/ sounds/
│   └── localization/     # ressources .lang (ui.lang, err.lang…), toutes les langues dans le même fichier ✅
├── Code/
│   ├── Framework/        # namespace Nexus.*  — NE CONNAÎT PAS HL2
│   │   ├── Core/         # Bootstrap, NexusServer, Config, Log, EventBus/Hooks, RateLimiter
│   │   ├── Accounts/     # Account, Whitelist, Ban
│   │   ├── Characters/   # Character, CharacterService, Recognition
│   │   ├── Factions/     # FactionDefinition, ClassDefinition, RankDefinition, FactionRegistry
│   │   ├── Items/        # ItemDefinition, ItemInstance, ItemBehavior (+ bases), ItemRegistry
│   │   ├── Inventory/    # Inventory (grille), InventoryService, InventoryNet
│   │   ├── Chat/         # ChatClass, ChatService, ChatNet
│   │   ├── Commands/     # CommandRegistry, attributs, parsing d'arguments
│   │   ├── Permissions/  # Rôles, nœuds de permission
│   │   ├── Admin/        # Panneau admin F4 : AdminNet (RPC ciblés), AdminClient, instantanés
│   │   ├── Economy/      # Wallet, VendorService
│   │   ├── Doors/        # DoorComponent, règles d'accès
│   │   ├── Interaction/  # Système « regarder + touche E », actions contextuelles, barres de progression
│   │   ├── Persistence/  # IPersistenceProvider, JsonFileProvider, HttpProvider, migrations
│   │   ├── Player/       # Pawn, contrôleur, arme levée/baissée, animations RP
│   │   └── UI/           # Composants Razor génériques (inventaire, chat, menu perso, notifications)
│   └── Schema/           # namespace Nexus.HL2.* — contenu Half-Life 2
│       ├── SchemaBootstrap.cs   # (à venir) enregistre classes de chat et commandes HL2 ; les hooks sont des GameObjectSystem (§6)
│       ├── Identity/     # CID, Datafile, LoyaltyService, CivilStatus
│       ├── Combine/      # AlertLevel, CombineLock, Forcefield, Terminal, Biosignal, UnitNaming
│       ├── Rations/      # RationDispenser, RationService
│       ├── Cwu/          # Licences, commandes de stock
│       ├── Items/        # Bases d'items spécifiques (RationPackage, Radio…)
│       ├── Chat/         # /r, /dispatch, /broadcast, /request, /v
│       └── UI/           # HUD Combine (visière), terminaux, écran Breencast
├── Editor/               # outils d'éditeur optionnels (inspecteurs custom)
└── UnitTests/            # tests MSTest de la logique pure ✅ (csproj généré par l'éditeur, voir docs/tests/README.md)
```

> Option ultérieure : extraire `Framework/` dans un **projet bibliothèque** S&Box séparé 🔍 (type de projet « Library »), pour forcer la frontière Framework/Schema au niveau de la compilation. Au départ, une convention de namespaces et une règle dans `CLAUDE.md` suffisent.

## 5. Bootstrap et services hôte

> **Implémenté en M0** : `Code/Framework/Core/NexusServer.cs`. Le `GameObject` « NexusServer » est posé dans `dev.scene`.

- Un `GameObject` **NexusServer** présent dans chaque scène de jeu porte le composant `NexusServer`, qui construit les services (C# pur) sur l'hôte. Sur un client, rien n'est construit (`IsReady == false`).
- Démarrage dans `Task OnLoad()` ✅ : le chargement de la scène **attend** cette tâche. Les bans sont donc en mémoire avant toute connexion. Test d'hôte via `Networking.IsHost` ✅ (vrai aussi hors connexion, en jeu dans l'éditeur).
- Accès global : `NexusServer.Current` résout `Game.ActiveScene.Get<NexusServer>()` ✅ à chaque appel (pas d'état `static`).
- **Mode serveur** (ADR 0002) : `Application.IsDedicatedServer` ✅ → `Dedicated` (persistant) ; sinon dans l'éditeur avec `PersistInEditor` → `Editor` (persistant, pour le développement) ; sinon `Demo` (`MemoryPersistenceProvider`, rien n'est sauvegardé). `NexusServer` ouvre un lobby (`Networking.CreateLobby( new LobbyConfig() )` ✅) : hors dédié, pour que d'autres instances puissent rejoindre (propriété `StartLobby`) ; **sur un serveur dédié, toujours**, car c'est cet appel qui démarre le socket dédié (`Networking.CreateDedicatedServer` dans le moteur) et le moteur ne le fait pas à la place du jeu ✅ (vérifié dans `sbox-public` et sur `sbox-server.exe` 26.12.01 : « Server started! »).
- `NexusServer` implémente `Component.INetworkListener` ✅ :
  - `AcceptConnection( Connection, ref string reason )` ✅ : refus si le serveur n'est pas prêt (*fail closed*) ou si la SteamID a un ban actif. Le motif est localisé **côté serveur** (`Language.GetPhrase`), donc dans la langue du serveur : limitation connue, le client n'a pas encore chargé le jeu à ce stade ;
  - `OnActive(connection)` : chargement ou création du compte. Si le compte existe mais est illisible, le joueur est expulsé (`Connection.Kick` ✅) au lieu de repartir d'un compte vierge. Puis chargement de ses personnages et envoi de l'état du menu (M1) ;
  - `OnDisconnected` : sauvegarde du personnage joué (position comprise), suppression du pawn, puis sauvegarde du compte (`lastSeen`, temps de jeu) ;
  - `OnBecameHost` ✅ : migration d'hôte (activée par le template, `SandboxHostMigration`). Elle n'existe qu'en lobby, donc en mode démo : le nouvel hôte redémarre les services en mémoire.
- `Connection.SteamId` est un `SteamId` ✅ convertible implicitement en `ulong` ; `Connection.IsActive` ✅ sert à détecter un joueur parti pendant un chargement asynchrone.
- ⚠️ Plusieurs instances locales (test multijoueur sur une même machine) partagent la même SteamID, donc le même compte.
- **Pas de scène de menu séparée** : le menu des personnages (`CharacterMenu`) est une UI affichée dans la scène de jeu tant qu'aucun personnage n'est joué. Choisir un personnage demande d'être déjà connecté au serveur (la liste vient de l'hôte), donc une scène de menu hors ligne n'aurait rien à afficher. L'ancienne `menu.scene` (une caméra) a été supprimée en M5.5.
- Le pawn du joueur n'est spawné qu'**après** la sélection d'un personnage (implémenté en M1, `CharacterService.Load`) : `prefab.Clone( new CloneConfig { StartEnabled = false, Transform = … } )` puis `go.NetworkSpawn( true, connection )` ✅ (`PawnService`).
- **Personnages (M1)** : `CharacterService` (C# pur, hôte) charge les personnages d'un compte à la connexion (`OnActive`), garde le personnage joué par connexion, spawne le pawn à la position sauvegardée (si même scène, identifiée par `Scene.Source.ResourcePath`) ou à un `SpawnPoint`, et applique le modèle via `NexusPawn.CharacterModel` (`[Sync( FromHost )]`, posé **avant** `NetworkSpawn` pour faire partie de l'état initial). Positions recopiées chaque seconde depuis les pawns, sauvegarde automatique toutes les 60 s (`characters.autosaveSeconds`), à la déconnexion, au retour au menu et à l'arrêt.
- **Adaptateur réseau du menu** : `CharacterNet` (classe statique). RPC `[Rpc.Host]` **statiques** `RequestState/Create/Play/Delete/Restore/Menu`, arguments `string` uniquement (ID reparsés sur l'hôte, JSON de création limité à 8 Ko) ; réponse par RPC ciblé `ReceiveState` (JSON de `CharacterMenuState`) reçue par le composant `CharacterClient`, ajouté au GameObject NexusServer sur chaque machine. 🔍 `[Rpc.Host]` statique : la doc ne le mentionne pas explicitement ; vérifié seulement en local (hôte = appelant), à confirmer avec 2 clients.
- **Reconnaissance (M1)** :
  - `RecognitionService` (hôte) calcule, pour chaque connexion, les noms que connaît son personnage parmi les personnages joués : `Recognized` du personnage, plus les collègues si la faction a `MembersRecognizeEachOther`.
  - Les listes partent par RPC ciblé (`RecognitionNet.ReceiveKnownNames`, JSON `{ connectionId: nom }`) vers le composant `RecognitionClient`. Elles ne sont envoyées qu'aux joueurs concernés : à tous quand le roster change (`CharacterService.RosterVersion` : chargement, déchargement, `/setfaction`), seulement à la cible après un `/introduce`.
  - Un nom inconnu n'arrive donc jamais sur la machine d'un client. La description, publique, est sur le pawn (`NexusPawn.CharacterDescription`, `[Sync( FromHost )]`).
  - Clé = connexion qui joue le personnage, que le client retrouve par `GameObject.Network.OwnerId` 🔍 : supposé identique chez tous les clients, à confirmer avec 2 clients. Les ID de personnage ne quittent pas l'hôte.
  - `PawnLook.Find` (cône de 12°, ligne de vue par `Scene.Trace`) est la même règle sur l'hôte (cible de `/introduce`) et sur le client (étiquette `LookAtLabel`).
- **Chat (M2)** (`Code/Framework/Chat/`) :
  - `ChatClass` décrit une classe de chat (commandes, préfixes `//` et `.//`, portée, permission d'envoi et d'écoute, canal de la chatbox, clé de format, couleur, cooldown, étape `Prepare` facultative). `ChatRegistry` les indexe ; `DefaultChatClasses` enregistre celles du framework (IC par défaut, `/y`, `/w`, `/me`, `/it`, `/roll`, `/ooc` ou `//`, `/looc` ou `.//`, `/pm`, `/a`). Le schema ajoute les siennes par `IChatHooks.RegisterChatClasses` (une classe invalide est rejetée et journalisée en `content.invalid`, sans bloquer le démarrage).
  - `ChatService` (hôte) reçoit la ligne tapée : préfixe, puis commande de chat, sinon la ligne part dans `CommandRegistry` (les commandes se tapent donc dans le chat), sinon classe par défaut. Contrôles : longueur (`chat.maxLength`), limite de 2 messages par seconde, classe désactivée, permission, personnage et pawn requis, cooldown (`nexus.chat.bypass` ignore les deux derniers), `Prepare`, veto `IChatHooks.CanSendChat`.
  - **Destinataires calculés sur l'hôte** à partir des positions répliquées des pawns (distance entre les pieds, sans tenir compte des murs) ; un joueur au menu des personnages n'entend pas l'IC. Chaque destinataire reçoit **sa** ligne par RPC ciblé (`ChatNet.Send` → `ReceiveLine`, JSON de `ChatLine`) : le nom y est déjà celui qu'il connaît (reconnaissance, sinon extrait de la description). Les classes hors RP affichent le nom Steam, jamais le nom du personnage. Un client ne reçoit donc pas les messages qu'il ne doit pas entendre.
  - `/roll` est tiré une seule fois sur l'hôte (`Game.Random`) et le même résultat part à tous. `/pm` ne résout la cible que par nom Steam ou SteamID (un nom RP révélerait qui joue qui).
  - Client : `ChatClient` (sur l'objet NexusServer) traduit la clé de format à la réception et garde les 200 dernières lignes. `ChatNet.RequestCommands` renvoie la liste des commandes et classes autorisées pour l'autocomplétion.
  - UI : `Chatbox` (`PanelComponent`) s'appuie sur `TextEntry` ✅ (moteur 26.12.01) : événements `onsubmit` (Entrée, après un `Blur`) et `oncancel` (Échap), historique `AddToHistory` + `HistoryCookie` (flèches haut/bas sur une saisie vide), autocomplétion `AutoComplete` (`Func<string, object[]>`, entrées `TextEntry.AutocompleteEntry`, `Tab` pour parcourir). La saisie n'apparaît qu'une fois la boîte ouverte : le focus est redemandé chaque image jusqu'à `HasFocus`.
  - **Chat natif de la plateforme coupé** (`ProjectSettings/Platform.config` : `ChatEnabled: false`) ✅. `ChatShowUI: false` ne suffit pas : `Sandbox.Platform.Chat.Say` diffuserait encore à tous, sans portée ni log. L'action `Chat` (Entrée) reste liée et sert à ouvrir notre chatbox ; action `ChatOoc` (U) ajoutée dans `Input.config`. ⚠️ Ces fichiers ne sont pas surveillés par l'éditeur : après une modification hors éditeur, il faut le redémarrer.
- **Voix (M2)** : composant natif `Voice` ✅ (moteur 26.12.01, vérifié dans le code source de `sbox-public` et en jeu), qui capture le micro via Steam et envoie des paquets non fiables. Notre `ProximityVoice : Voice` (`Code/Framework/Player/`) est posé sur `prefabs/player.prefab` :
  - `Range` en `[Sync( FromHost )]`, écrit par l'hôte depuis `chat.voiceRange` ; `Distance` (atténuation du son) = 1,2 × `Range` ; `Renderer` = le modèle du `PlayerController`, pour la synchronisation labiale.
  - `ExcludeFilter()` s'exécute **chez l'émetteur** : il exclut les joueurs hors de portée, sans pawn (menu) ou tous si l'émetteur est observateur. Le client envoie alors un multicast dont l'hôte relaie le paquet **aux seules cibles listées** (vérifié dans `NetworkSystem`). `ShouldHearVoice()` s'exécute **chez chaque auditeur** et jette la voix d'un émetteur trop loin ou observateur.
  - ⚠️ **Écart avec l'ADR 0001** : l'hôte ne filtre pas la voix (aucun point d'accroche moteur). Un client modifié peut envoyer sa voix à tout le monde ; les clients honnêtes la jettent quand même, mais un client modifié peut aussi écouter ce qu'on lui envoie à tort. Accepté : la voix ne porte aucun état de valeur. Les logs ne couvrent pas la voix.
  - Dès qu'une scène contient un composant `Voice`, la voix « à tout le monde » de la plateforme s'arrête ; avant le premier spawn, elle est coupée par `Platform.config` (`VoiceChatEnabled: false`). La liste native des orateurs disparaît aussi : un indicateur maison viendra en P1.
- **Inventaire (M3)** (`Code/Framework/Inventory/`) :
  - `InventoryService` (C# pur, hôte) gère les inventaires en grille (`InventoryRecord`, `InventoryGrid`), le chargement/sauvegarde via `IPersistenceProvider` (`inventories/{id}.json`), la réplication ciblée par liste de spectateurs (`InventoryNet` → `InventoryClient`), la détection de cycles dans les sacs imbriqués et la **détection de duplication** (table globale `instanceId → emplacement`, alerte `item.duplicate_detected` + notification aux membres du staff ayant `nexus.admin.logs`).
  - L'inventaire d'un personnage est créé ou chargé automatiquement dans `CharacterService.Load` (`OnLoadedAsync`) et sauvegardé / détaché dans `Unload` (`OnUnloadedAsync`) ainsi qu'à la sauvegarde auto et à l'arrêt. Aucun client ne reçoit jamais l'inventaire d'un autre joueur qu'il n'a pas ouvert.
  - Hooks : `IInventoryHooks` (`CanMoveItem`, `OnItemTransferred`). Commande staff `/giveitem <joueur> <itemId> [qté]` (`nexus.admin.item.spawn`).
  - **Items au sol** (`WorldItem`, `WorldItemService`, `WorldItemNet`) : seuls l'ID de définition, la quantité, le modèle, l'échelle et la teinte sont `[Sync( FromHost )]`. L'`ItemInstance` complète (`Data` compris, donc `innerInventoryId` d'un sac) reste uniquement sur l'hôte. Physique simulée par l'hôte (`Rigidbody`), ramassage validé en distance et ligne de vue avec verrou contre le double-ramassage, nettoyage automatique des items non persistants après `inventory.worldItemLifetimeSeconds`.
  - **Conteneurs du monde** (`WorldContainer`, `WorldContainerService`, `WorldContainerNet`) : chaque conteneur posé sur la map porte un `ContainerId` stable (ex. `dev_locker_1` dans `dev.scene`), lié à son `InventoryId` dans `WorldStateRecord` (`world/{map}.json`). Ouverture validée en distance et verrouillage ; la grille se ferme automatiquement si le joueur s'éloigne (`ValidateOpenContainers`). Le contenu n'est jamais répliqué en `[Sync]`.
  - **Interaction contextuelle et barres de progression** (`Code/Framework/Interaction/`) : interface `IInteractable` (implémentée sur `WorldItem`, `WorldContainer` et `NexusPawn`) et `IInteractionHooks` (permettant au schema d'ajouter des options sur un joueur en M5). `InteractionTargetFinder` partage la visée entre l'hôte et le client (`LookAtLabel` affiche le nom et `[E]`). `InteractionService` envoie le menu d'options (`InteractionMenu`) si plusieurs choix existent ou lance directement l'action unique ; une action minutée (`DurationSeconds > 0`, par ex. l'ouverture d'un casier) affiche `ActionProgressBar`, s'interrompt si le joueur s'éloigne ou appuie sur `Échap`, et n'exécute son effet qu'au terme côté hôte. L'option « Examiner » sur un joueur affiche sa description complète en respectant la reconnaissance.
- **Pawn** (`prefabs/player.prefab`, `NetworkMode.Object`) : `PlayerController` natif ✅ (déplacement, caméra 1ʳᵉ/3ᵉ personne via `ToggleCameraModeButton = "view"`, touche C), modes `MoveModeWalk/Ladder/Swim` ✅, notre `ObserverMoveMode : MoveMode` ✅ (vol libre, adapté du `NoclipMoveMode` de l'addon Sandbox) et `NexusPawn` (état observateur `[Sync( FromHost )]`, `TeleportTo` en `[Rpc.Owner( NetFlags.HostOnly | NetFlags.Reliable )]`, arme équipée `EquippedWeaponId` et état `IsWeaponRaised` en `[Sync( FromHost )]`). Modèle `models/citizen_human/human.vmdl` ; pas de `Dresser` (l'apparence viendra de la faction, pas de l'avatar Steam). Les paramètres d'animation passent par `SkinnedModelRenderer.Animation.Parameters` (`TrySet` / `TryTrigger`, AnimGraph2 ✅ ; `CitizenAnimationHelper` et `SkinnedModelRenderer.Set` sont obsolètes en 26.12.01). Maintenir `B` (`ToggleRaise`, 0,35 s) demande à l'hôte de lever ou baisser l'arme (`WeaponNet`) ; tirer (`Attack1`) est refusé tant que l'arme est baissée.
- **Armes (M5.5)** (`Code/Framework/Player/`) : aucune classe par arme, tout vient des `BehaviorParams` de l'item, lus par `WeaponStats` de la même façon sur l'hôte et chez le client (cadence, portée, dispersion, chargeur, temps de rechargement, clic droit `shove`, viewmodel + AnimGraph, worldmodel, bodygroups, teinte, sons).
  - Hôte : `WeaponService` (C# pur, sur `NexusServer`) fait autorité sur la levée, le tir (cadence avec une tolérance d'un intervalle pour la latence, munitions via `InventoryService.TryConsumeEquippedAmmo`, dispersion en cône, trace depuis les yeux du pawn), le rechargement (consomme un chargeur compatible via l'action `reload` de l'item munitions, log `item.consume`, tir bloqué pendant `reloadSeconds`) et la poussée (log `combat.shove`). `DamageService` centralise les dégâts : santé, `CharacterNet.SendHealth`, log `combat.damage`, `ICombatHooks.OnCharacterDamaged`, mort via `DeathService`. `WeaponNet` : `RequestToggleRaise/Fire/Reload/Shove` (`[Rpc.Host]` statiques, limités en débit).
  - Toutes les machines : composant `PawnWeapon` sur le pawn. Il construit le modèle en main (enfant du GameObject du corps, donc masqué en 1ʳᵉ personne par le moteur, et recalé chaque frame sur l'os `hold_r` via `SkinnedModelRenderer.TryGetBoneTransform` ✅ : `GetBoneObject` renvoie `null` sans objets d'os) et rejoue les effets diffusés par l'hôte (`ShowAttack` non fiable, `ShowReload`, `ShowShove` : son, impact et décalcomanie par `Surface.PrefabCollection` / `SoundCollection` ✅, animation du corps).
  - Propriétaire seul : entrées (`R` recharge, `Attack2` repousse), prédiction locale (animation, son, recul, lumière de bouche) et `WeaponViewModel`. Viewmodel = modèle de l'arme + bras `v_first_person_arms_human` (`BodyGroups = 21`, `UseAnimGraph = false`, `BoneMergeTarget` = l'arme ✅), non réseau, dans le calque `Overlay` (`RenderOptions`) ✅, placé comme dans l'addon Sandbox (facteur de profondeur pour garder le cadrage à tout FOV). `PawnWeapon` est un `ICameraModifier` ✅ (`CameraOrder`, `ModifyCamera( CameraComponent, ref CameraView )`, `PostCameraSetup( CameraComponent, in CameraView )`, appelé pour **chaque** composant de la scène : filtrer `IsProxy` et `Scene.Camera`) : le recul ne touche que la vue (jamais la visée tracée par l'hôte), et le plan proche est ramené à 1 tant qu'un viewmodel est affiché (avec le `ZNear = 10` d'une caméra de map, les mains, à ~4 unités de l'œil, étaient coupées).
  - Animations de viewmodel (`weapons/usp/animations`, `weapons/crowbar/animations`) copiées de l'addon Sandbox (licence MIT, voir `Assets/weapons/ATTRIBUTION.md`).
- Le mouvement appartenant au client propriétaire, l'hôte téléporte un joueur en lui **demandant** de se déplacer (RPC vers le propriétaire). L'hôte lit les positions répliquées des pawns.
- L'observateur ignore les collisions via le tag `noclip` (règle `"noclip": "Ignore"` dans `ProjectSettings/Collision.config`) et ses renderers sont masqués chez les autres. 🔍 L'état reste répliqué à tous : un client modifié pourrait voir les observateurs (à corriger avec la visibilité réseau, P2).
- **UI locale** : `NexusUi.EnsureCreated( Scene )`, appelé par `NexusServer.OnAwake`, crée sur chaque client (pas sur un serveur dédié) un GameObject « Nexus UI » en `NetworkMode.Never` avec `ScreenPanel`, `UiPreferences` (persistées via `Game.Cookies` ✅), `MenuCameraController` et les `PanelComponent` du framework (`CharacterMenu` avec aperçu 3D `CharacterPreviewPanel` via `ScenePanel.RenderScene` ✅, `CitizenHud`, `InventoryPanel`, `VendorPanel`, `LookAtLabel`, `InteractionMenu`, `ActionProgressBar`, `WeaponStatusHud`, `Scoreboard`, `AdminPanel`, `Chatbox`, `NotificationToasts`). La santé active est poussée uniquement au client propriétaire par RPC ciblé (`CharacterNet.SendHealth`, jamais en `[Sync]`). Logique C# des panneaux dans un `.razor.cs` partiel avec `#nullable enable` (une annotation `string?` dans un `.razor` ne compile pas). Une map n'a donc besoin que de l'objet NexusServer.
- **Atmosphère locale (Schema)** (`Code/Schema/Atmosphere/`) : `CityAtmosphereSystem` (`GameObjectSystem`, local `NetworkMode.Never`) pilote `ColorAdjustments`, `Vignette`, `FilmGrain`, `DepthOfField` et `Fog` ✅ selon le niveau d'alerte urbaine, l'état du menu et les blessures, ainsi que `CitySoundscape` (ambiance urbaine procédurale via `SoundStream` ✅). `CombineVisorHud` projette les alertes tactiques en 3D via `CameraComponent.PointToScreenNormal` ✅. Note CSS Razor 26.12.01 : `repeating-linear-gradient` n'est pas supporté ; utiliser `background-image: linear-gradient(…)` avec `background-size` et `background-repeat: repeat`.
- **Ville et économie (M4)** :
  - `WorldStateService` centralise l'unique `WorldStateRecord` (`world/{map}.json`) partagé par `WorldContainerService`, `VendorService` et `DoorService` afin qu'aucun service n'écrase les données d'un autre.
  - **Porte-monnaie** (`WalletService`, `WalletNet`, `WalletClient`) : solde privé envoyé par RPC ciblé uniquement (jamais `[Sync]`), liasse physique `CurrencyBehavior` (`hl2.tokens`), `/givemoney`, `/pay`, `/withdraw`, logs `money.*` et alerte horaire `money.gain_alert`.
  - **CID (Schema)** (`CidSystem`) : délivre une seule fois la carte physique `hl2.cid` au premier chargement via `IInventoryHooks.OnPrimaryInventoryAttached` (`hl2.cid_card_issued`) afin qu'une carte perdue ou volée ne réapparaisse pas ; ajoute l'option « Montrer son CID » au menu `E` d'un joueur via `IInteractionHooks`, ouvrant la fenêtre d'inspection chez la cible (`CardBehavior.ShowCardWindow`).
  - **Rations (Schema)** (`RationSystem`, `RationService`, `RationDispenser`, `RationPackageBehavior`, `CivilStatusEvaluator`) : vérifie le CID physique porté, dérive le statut civique (`hl2.loyalty` + `hl2.flags`), refuse les Anticitoyens, impose le cooldown persisté par personnage (`hl2.last_ration_at`) et par CID, et délivre un paquet `RationPackage` dont le contenu (items + jetons) est crédité dans l'espace libéré à l'ouverture (`IItemHooks.OnItemActionExecuted`).
  - **Vendeurs** (`VendorDefinition` `.vendor`, `VendorRegistry`, `WorldVendor`, `VendorService`, `VendorNet`, `VendorClient`, `VendorPanel`, `IVendorHooks`) : stock persistant par instance de map avec réapprovisionnement périodique, restrictions par faction, permissions et hook schema (`CivilStatusVendorHook`).
  - **Salaires** (`SalaryDefinition` sur `FactionDefinition` + `SalaryOverride` sur `RankDefinition`, `SalaryService`) : crédités périodiquement en temps de jeu actif (hors menu et hors observateur) en `money.salary`.
  - **Portes et clés** (`DoorComponent`, `DoorService`, `IDoorHooks`, `KeyBehavior`, `DoorCommands`) : politiques `Public`, `Faction`, `Assigned`, permissions de dépassement (`hl2.doors.override` accordé à `hl2.cp` pour les perquisitions), clés physiques (`hl2.key`) liées à un `doorId` ou un `keyGroup`, persistance dans `WorldStateRecord.Doors`.
- **Combine (M5)** (`Code/Schema/Combine/`, `Code/Schema/Identity/`, `Code/Schema/Chat/`, `Code/Schema/Items/`, `Code/Schema/UI/`) :
  - **Extensions génériques du framework** (sans aucune dépendance HL2, ADR 0003) : `FactionDefinition.NameFormat`, `ICharacterHooks` (`OnCharacterRankChanged`, `OnCharacterClassChanged`, `GetDisplayName`), `ICommandHooks`, `ICombatHooks`, `IPersistenceProvider` documents personnalisés (`Load/Save/LoadAll/DeleteCustomDocument`), `ChatScope.Custom`, `ChatChannels.Radio` (+ onglet Radio dans `Chatbox`), `ToolBehavior`, états publics `[Sync( FromHost )]` sur `NexusPawn` (`IsRestrained`, `IsUnconscious`, `EscortedBy`, `VoiceFilter`) et validation de fouille d'inventaire joueur (`InventoryService.ValidateCharacterSearchAccess`, déséquipement automatique d'une arme confisquée).
  - **Nom d'unité et filtre audio de masque** (`UnitNamingSystem`) : génère 3 chiffres uniques (`Data["hl2.unitDigits"]`) et formate `Data["hl2.unitName"]` depuis `FactionDefinition.NameFormat` (ex. `C45.i4.UNION-312`, mis à jour au `/setrank` et `/setclass`). Applique un filtre passe-bande sur `ProximityVoice` via un sous-mixeur de `Mixer.Voice` ✅ (`HighPassProcessor` 520 Hz + `LowPassProcessor` 2300 Hz, vérifiés sur moteur 26.12.01).
  - **Contraintes physiques** (`RestraintService`, `RestraintSystem`, `IncapacitatedOverlay`) : menottes (`hl2.handcuffs`, barre de progression 2,5 s interruptible si la cible bouge), fouille et confiscation (immédiate sur cible menottée ou inconsciente, ou sur accord `/acceptsearch`), escorte (`EscortedBy`), assommage non létal à la matraque électrique (`hl2.stunstick`, `ICombatHooks.OnWeaponAttack`) et réveil automatique ou manuel (`/wakeup`, `/uncuff`).
  - **Niveau d'alerte urbaine** (`AlertService`, `AlertNet`, `AlertClient`, `AlertSystem`, `CombineAudio` via `SoundStream` ✅) : 5 niveaux persistés dans `WorldStateRecord.Data["hl2.alertLevel"]`, modifiables via `/alert` (`hl2.cp.alert.set` / `nexus.admin.event`) ou depuis le terminal Combine.
  - **Datafiles** (`DatafileRecord`, `DatafileService`, `DatafileNet`, `DatafileClient`, `DatafileSystem`) : stockés dans `datafiles/{cid}.json` via `IPersistenceProvider` ; entrées immuables par les joueurs (suppression staff `nexus.admin.datafile.delete` journalisée), synchronisation automatique des PL et drapeaux (`bol`, `anticitizen`) avec `Character.Data` et des rations délivrées ; réplication strictement par RPC ciblé (`Rpc.FilterInclude`), jamais `[Sync]`.
  - **Terminaux** (`CombineTerminal`, `CitizenTerminal`, `CombineTerminalSystem`, `CombineTerminalPanel`) : interface Razor Combine cyan/monospace (recherche CID/nom, fiche complète, ajout de notes/infractions, ajustement des PL, gestion BOL/Anticitoyen, niveau d'alerte et liste des unités actives) ; fermeture automatique en s'éloignant.
  - **Communications Combine** (`CombineChatSystem`, `RadioBehavior`, `CombineVoicelines`, `CombineAudioNet`) : `/r` (fréquence radio sur `hl2.radio` ou radio intégrée PC chiffrée `combine`, écoute locale à 260 u), `/freq`, `/dispatch`, `/request` (près d'un `CitizenTerminal`, relayé dans le HUD PC), `/v` (catalogue de répliques filtrées).
  - **Visière PC et Biosignal** (`CombineHudSystem`, `CombineHudNet`, `CombineHudClient`, `CombineVisorHud`) : HUD diégétique poussé uniquement aux personnages ayant `hl2.cp.hud` (désignation, alerte, fréquence, roster des unités et flux tactique avec distances en temps réel) ; perte ou affaiblissement de biosignal déclenchés via `ICombatHooks.OnCharacterDowned`.
  - **Verrous Combine et champs de force** (`CombineLockComponent`, `ForcefieldComponent`, `CombineSecuritySystem`, `ForcefieldNet`, `ForcefieldClient`) : règles faction/rang/CID via `IDoorHooks`, confinement GRID, effraction minutée au décodeur (`hl2.lockpick`) avec alarme visière PC ; champs de force à collision sélective par client pilotée par RPC ciblé + contrôle de limite côté hôte.
- **Mort et réapparition (M5.5)** (`Code/Framework/Player/`) :
  - `DeathService` (C# pur, hôte) : `Kill` (appelé par `WeaponNet` à `0 PV`, ou `/slay`), `TryRespawn` (délai revérifié), `Revive` (staff, sur place), `Tick` (réapparition automatique, oubli des joueurs partis), `OnCharacterUnloaded` (un mort qui quitte revient vivant au spawn). Point de spawn fourni par `NexusServer` (`Func<PlayerContext, Transform>`) : spawn de la faction du personnage.
  - `NexusPawn.IsDead` (`[Sync( FromHost )]`, inclus dans `IsIncapacitated`) ; sur chaque machine, `PlayerController.CreateRagdoll( string )` ✅ (moteur 26.12.01, vérifié en jeu : crée un `GameObject` racine **non réseau**, tag `ragdoll`, avec `SkinnedModelRenderer` + `ModelPhysics`, **sans** masquer le corps d'origine) ; le pawn masque donc ses `ModelRenderer` tant qu'il est mort. Les ragdolls peuvent se poser un peu différemment selon les clients : la position de référence reste celle du pawn.
  - Réseau : `DeathNet` (RPC ciblés `ReceiveDeath` / `ReceiveAlive` vers `DeathClient`, `[Rpc.Host] RequestRespawn` limité à 2/s), UI `DeathScreen`.
  - Hooks `ICombatHooks` ajoutés : `OnCharacterDied`, `OnCharacterRespawned`, `ShouldDropOnDeath` ; `OnCharacterDowned( "lethal" )` est désormais émis par `DeathService` (biosignal PC). Le schema s'en sert pour lever les fouilles et knockouts (`RestraintSystem`) et autoriser la fouille d'un corps.
  - Perte d'items : `InventoryService.TakeForDeathDrop` (retrait côté hôte, sans contrôle d'accès client, traçage anti-duplication conservé) puis `WorldItemService.Spawn` autour du corps.
- **Équipement de départ et spawns par faction (M5.5)** :
  - `StartingKitService` (`Code/Framework/Factions/`, C# pur, hôte) : remet `FactionDefinition.StartingItems` et `ClassDefinition.ExtraItems` une fois par kit (`CharacterRecord.IssuedKits`), via `InventoryService.GiveItem`, puis `SaveDirty` avant la sauvegarde du personnage (un crash perd le kit plutôt que de le dupliquer). Appelé par `NexusServer` après `InventoryService.AttachPlayer` (`CharacterService.OnLoadedAsync`) et par `CharacterService.OnAssignmentChangedAsync` (après les hooks de `/setfaction` et `/setclass`, avant la sauvegarde). `Validate()` signale au démarrage les items inconnus (`content.invalid`).
  - `PawnService.FindSpawn( fallback, tags )` : `SpawnPoint` actifs dont le GameObject a un des tags de la faction, sinon n'importe lequel. `CharacterService.Load` reçoit un `Func<CharacterRecord, Transform>` (spawn calculé une fois le personnage connu). `GameObject.Tags` ✅ : mis en minuscules à l'ajout et `Has` insensible à la casse (source `GameTags.cs` de `sbox-public`, vérifié en jeu sur 26.12.01 avec `spawn_cp` / `spawn_citizen`).
  - ⚠️ Éditeur : une ressource `.faction` / `.item` modifiée ou ajoutée pendant que l'éditeur est ouvert peut rester **périmée en mémoire** (`ResourceLibrary`) alors que le `_c` sur disque est à jour. Redémarrer l'éditeur, ou recharger via `run_csharp` (`Editor.AssetSystem.FindByPath( p ).LoadResource()` puis `GameResource.LoadFromJson`).
- `GameObjectSystem` existe ✅ ; utilisé pour les systèmes du schema (`CidSystem`, `RationSystem`, `UnitNamingSystem`, `RestraintSystem`, `AlertSystem`, `DatafileSystem`, `CombineTerminalSystem`, `CombineChatSystem`, `CombineHudSystem`, `CombineSecuritySystem`, `CombineUiSystem`).

## 6. Hooks (extensibilité à la Helix)

Le framework expose des **points d'extension** que le schema implémente. Deux types :

- **Notification** (« il s'est passé X ») : `OnCharacterLoaded`, `OnItemUsed`, `OnPlayerDeath`…
- **Veto / modification** (« X peut-il se produire ? ») : `CanUseItem`, `CanOpenDoor`, `ModifyChatRecipients`… Le premier refus l'emporte et peut porter un message d'erreur.

Implémentation : des interfaces C# (`ICharacterHooks`, puis `IInventoryHooks`…). Les méthodes ont une implémentation par défaut : un hook n'implémente que ce dont il a besoin. Un veto renvoie une clé d'erreur (`string?`), le premier refus l'emporte.

- **Côté schema**, un hook est de préférence un `GameObjectSystem<T>`. Le moteur en crée un dans chaque scène, sans rien poser sur les maps ni écrire de `SchemaBootstrap`. Exemple : `Nexus.HL2.Identity.CidSystem`. Un composant de la scène marche aussi.
- **Côté framework**, `NexusServer` les collecte avec `Scene.RunEvent<ICharacterHooks>( list.Add )`. Vérifié dans l'éditeur ✅ (26.12.01) : `Scene.RunEvent<T>` et `Scene.GetAll<T>()` acceptent une interface et renvoient **aussi les `GameObjectSystem`**, bien que la doc XML parle seulement de composants.
- Pièges : `Scene.GetSystems()` figure dans la doc XML mais n'est pas accessible au code de jeu ; `Enumerable.Concat` est refusé par la liste blanche (erreur `SB500`).

`ICharacterHooks` (M1) :
- `OnCharacterIndexed` : au démarrage, une fois par personnage stocké, supprimés compris. Sert à construire un index (unicité des CID).
- `CanCreateCharacter` : veto.
- `OnCharacterCreated` : avant la première sauvegarde, donc ce qu'il écrit dans `Data` est persisté.
- `OnCharacterLoaded` : persisté aussi.
- `OnCharacterUnloaded` : avant la sauvegarde.
- `OnCharacterFactionChanged` : après un `/setfaction`, avant la sauvegarde.

`IChatHooks` (M2) :
- `RegisterChatClasses` : au démarrage, après les classes du framework.
- `CanSendChat` : veto sur un message (bâillonné, inconscient…).

Pas d'événements `static` : le hotload peut conserver des abonnements fantômes.

## 7. Registres de contenu

- Les définitions (items, factions, rangs, recettes, vendeurs) sont des **ressources de jeu personnalisées** éditables dans l'éditeur ✅ : classe dérivée de `GameResource` avec `[AssetType( Name = "…", Extension = "…", Category = "Nexus" )]` (moteur 26.12.01 ; `[GameResource]` est l'ancien attribut). Les propriétés `[Property]` publiques sont sérialisées, y compris les listes de classes simples imbriquées et les références à d'autres ressources (`List<Model>` → chemins). ⚠️ Une propriété publique calculée (`=> …`) est aussi sérialisée : utiliser une méthode.
- Au démarrage, chaque registre charge toutes les ressources de son type ✅ (`ResourceLibrary.GetAll<T>()`) et les indexe par **ID texte stable** (`"hl2.ration"`, `"hl2.cid"`). Les données persistées ne référencent **que** ces ID, jamais un chemin d'asset. Une définition invalide (ID mal formé, doublon) est ignorée et signalée dans le log (`content.invalid`).
- **Implémenté en M1** : `FactionRegistry` (`Code/Framework/Factions/`), construit sur l'hôte **et** sur les clients (l'UI de création en a besoin) par `NexusServer.OnLoad`. Fichiers : `Assets/data/factions/*.faction`.
- **Implémenté en M3** : `ItemDefinition` (`.item` sous `Assets/data/items/`), `ItemRegistry`, `ItemBehavior` + `ItemBehaviorRegistry` et `IItemHooks`, construits sur l'hôte **et** sur les clients par `NexusServer.OnLoad` (l'UI interroge `GetActions` et `GetTooltipLines` localement ; seul l'hôte exécute `Execute` et `OnRemoved`). Bases du framework dans `Code/Framework/Items/Behaviors/` : `Consumable`, `Weapon`, `Ammo`, `Container`, `Card`, `Junk`.
- Création et modification des ressources : outils de l'éditeur `create_asset` / `asset_write` (via `sbox-cli`). ⚠️ Constaté en 26.12.01 : après ces outils, l'instance déjà chargée en mémoire dans l'éditeur peut rester vide ou périmée jusqu'au rechargement du projet ; le fichier compilé (`_c`) est pourtant correct.
- Les comportements d'items sont des classes C# (`ItemBehavior`) sélectionnées par nom dans la définition.

## 8. Persistance

Voir l'ADR 0002 et `06-modele-donnees.md`.

```csharp
public interface IPersistenceProvider
{
    Task<AccountRecord?> LoadAccount( ulong steamId );
    Task SaveAccount( AccountRecord account );
    Task<IReadOnlyList<CharacterRecord>> LoadCharacters( ulong steamId );
    Task SaveCharacter( CharacterRecord character );
    Task<InventoryRecord?> LoadInventory( Guid inventoryId );
    Task SaveInventory( InventoryRecord inventory );
    Task<WorldStateRecord?> LoadWorldState( string mapId );
    Task SaveWorldState( WorldStateRecord state );
    Task AppendLog( LogEntry entry );
    // … datafiles, groupes, bans, whitelists
}
```

> **Implémenté en M0** (`Code/Framework/Persistence/`) : comptes, liste des bans et logs. Les autres documents (personnages, inventaires…) seront ajoutés à l'interface avec leur jalon.

- **`JsonFileProvider`** (MVP) : un fichier JSON par document dans `FileSystem.Data` ✅. Suffisant pour le développement et un petit serveur.
  - Arborescence : `accounts/{steamId}.json`, `characters/{steamId}/{characterId}.json`, `bans.json`, `logs/{aaaa-mm-jj}.jsonl`. En jeu dans l'éditeur, `FileSystem.Data` pointe vers `<moteur>/data/local/half_life_2_roleplay/` ✅.
  - Sérialisation avec `System.Text.Json` ✅ (autorisé par la liste blanche) et nos propres options : camelCase, enums en texte. `Sandbox.Json` et `WriteJson` / `ReadJson<T>` écrivent en PascalCase, contraire à `06-modele-donnees.md`.
  - ⚠️ **Toujours passer des options explicites à `JsonSerializer`.** Le serveur dédié (`sbox-server.exe` 26.12.01) applique la liste blanche plus strictement que l'éditeur et a refusé de compiler des appels `JsonSerializer.Serialize( x )` sans options (« Prohibited API … JsonTypeInfo »), alors que l'éditeur les acceptait. Les charges utiles des RPC passent donc par `Nexus.NetJson` (`Serialize` / `Deserialize<T>` avec options par défaut explicites). Vérifier qu'un changement compile aussi sur `sbox-server.exe` (voir `docs/tests/serveur-dedie.md`).
  - Logs : ajout en fin de fichier via `BaseFileSystem.OpenWrite( path, FileMode.Append )` ✅.
  - `BaseFileSystem` n'a pas de renommage atomique ✅ (`WriteAllTextAtomic` existe dans le moteur 26.12.01 mais n'est **pas** accessible au code du jeu.) **Atténuation (M5.5)** : chaque document est écrit deux fois, d'abord dans `{chemin}.bak` puis dans `{chemin}` (sérialisé avant toute écriture) : quel que soit le moment du crash, l'un des deux fichiers est complet. À la lecture, un document absent ou qui n'est pas un objet JSON est restauré depuis un `.bak` valide (log `Warning`), l'original abîmé gardé en `{chemin}.corrupt`. Les documents custom (datafiles) suivent la même règle ; une suppression efface les deux fichiers. Limite : les listes de dossier (`*.json`) ne voient pas un document dont seul le `.bak` existe (crash avant la toute première écriture du fichier principal).
  - Lister un dossier : `FindFile( dossier, "*.json", false )` ✅ renvoie des noms **relatifs au dossier** ; `*.json` n'attrape pas les `*.json.vN.bak`. `FindDirectory` ✅ idem pour les sous-dossiers.
  - Personnages : `LoadCharacters( steamId )`, `LoadAllCharacters()` (index des noms au démarrage) et `SaveCharacter`. Un document illisible est signalé (`character.load_failed`) et ignoré, jamais réécrit.
- **`MemoryPersistenceProvider`** : mode démo, tout en mémoire.
- **`HttpProvider`** (P1) : API REST externe (backend maison avec PostgreSQL, ou PocketBase). S&Box peut faire des requêtes HTTP ✅ (page « Http Requests » de la doc réseau). Il permet les sauvegardes, un panel web et plusieurs serveurs.
- **Stratégie d'écriture** : suivi des documents *dirty*, flush périodique (60 s), flush immédiat à la déconnexion, à l'arrêt et après les transactions économiques importantes.
- **Versionnage** : chaque document porte `schemaVersion` et des migrations s'appliquent au chargement (`DocumentMigrator`, une étape enregistrée par type de document et par version). Un document migré est réécrit, l'original est gardé à côté (`*.vN.bak`). Un document **plus récent** que le code, sans version ou sans étape de migration est refusé et **laissé intact**.

## 9. Configuration

> **Implémenté en M0** (`Core/ServerConfig.cs`) : `config.json` lu et écrit via `IPersistenceProvider` (`LoadConfig` / `SaveConfig`). Au premier démarrage, il est créé avec les valeurs par défaut du code pour que l'opérateur ait un fichier à modifier. Contenu actuel : `owners` (SteamID) et `roles` (nœuds par rôle, héritage). Un `config.json` illisible bloque le démarrage (*fail closed*, comme les bans). En mode démo, la configuration par défaut s'applique.

- Écart avec la cible : les valeurs par défaut sont dans le code, pas encore dans une ressource `NexusConfig`. À revoir quand la config contiendra du réglage de gameplay (portées du chat, cooldowns, prix).
- `FileSystem.Data/config.json` sur le serveur contient les surcharges de l'opérateur, pour changer les portées du chat, les cooldowns ou les prix sans recompiler. Une clé absente du fichier prend la valeur par défaut.
- Les valeurs modifiables à chaud passent par une commande admin `/config set <clé> <valeur>` (permission).

## 10. Sécurité et anti-abus

- **Toute** méthode `[Rpc.Host]` commence par : résoudre l'appelant, vérifier qu'il a un personnage chargé, vérifier ses permissions et son état (menotté, mort…), vérifier la distance pour toute interaction avec le monde, puis passer le **rate limiter** (par connexion et par type d'action).
  - Implémenté en M0 : `NexusServer.Resolve( connection )` renvoie un `PlayerContext` (`ctx.Has( node )`, `ctx.RateLimit( action, max, perSeconds )`, `ctx.Notify( key, args )`). `RateLimiter` est un seau à jetons par connexion et par action, purgé à la déconnexion. Les commandes sont limitées à 5 par seconde.
  - `ctx.Notify` envoie une **clé de localisation** et ses arguments par RPC ciblé ; le client traduit, donc le message s'affiche dans la langue du joueur. Affichage en toast (`NotificationFeed` + `NotificationToasts`) et dans la console.
- Ne jamais faire confiance à un ID d'item, une position ou un montant envoyé par le client sans le recouper avec l'état serveur.
- Le mouvement du joueur reste possédé par le client (choix S&Box par défaut). On ajoute des contrôles de cohérence côté hôte (vitesse maximale, téléportation suspecte) qui sont journalisés et non bloquants au MVP. **Implémenté en M5.5** : `MovementMonitor` (C# pur, testé) reçoit toutes les `movement.sampleSeconds` (0,5 s) la position répliquée de chaque pawn et signale une vitesse horizontale > `maxHorizontalSpeed` (640 u/s, sprint = 210), une montée > `maxRiseSpeed` (520 u/s ; la chute n'est jamais contrôlée) ou un saut > `teleportDistance` (1000 u). Exemptés : observateur, mort, prisonnier escorté, et `graceSeconds` (3 s) après tout placement par l'hôte (`PawnService.HostMoved` levé au spawn et par `PawnService.Teleport`, que le Schema doit utiliser plutôt que `NexusPawn.TeleportTo`). Effet : log `anticheat.movement` (vitesse, distance, positions, alertes supprimées) et notification `ui.admin.movement_alert` aux porteurs de `nexus.admin.logs`, au plus une par joueur toutes les `alertCooldownSeconds` (30 s). Aucune correction de position.
- **Déplacements RP (M5.5)** : composant `PawnMovement` sur le pawn, exécuté chez le propriétaire (qui simule son mouvement), dans `PlayerController.IEvents.PreInput` ✅ (appelé à chaque frame, même quand `UseInputControls` est faux). Il fixe les vitesses du contrôleur : marche 100, sprint 210 (`Run`, Maj), marche lente 60 (`Walk`, Alt, qui n'affiche plus les jetons que si le joueur est immobile), saut 280. Il coupe le bunny hop, l'air strafing et le jump boost (`MoveModeWalk.EnableBunnyHopping` / `EnableAirStrafing`, `PlayerController.EnableJumpBoost` ✅), et applique les limites d'un pawn incapable (menotté, escorté, inconscient, mort), auparavant dans `NexusPawn`. L'endurance (`StaminaModel`, C# pur, testé) est **locale** : le sprint la vide, un saut en coûte une part (`IEvents.OnJumped` ✅), et le joueur vidé reste essoufflé jusqu'à 30 %. C'est cohérent avec un mouvement possédé par le client : un client modifié peut ignorer l'endurance comme il peut ignorer les vitesses, et c'est le `MovementMonitor` qui le repère. L'arme levée pointe vers le bas pendant le sprint (`PawnWeapon.LowerRequested`, visuel seulement). Balancement de vue et petite plongée à l'atterrissage (`IEvents.OnLanded` ✅) par `ICameraModifier` (ordre 10), désactivables dans les Options (`UiPreferences.ViewBob`). Jauge d'endurance dans `CitizenHud`, visible seulement quand elle n'est pas pleine.
- **Dégâts de chute (M5.5)** : calculés **sur l'hôte**, jamais déclarés par le client. Sur un proxy, `PlayerController.IsOnGround` et `Velocity` ne sont pas calculés ✅ : `FallDamageTracker` (C# pur, testé) déduit donc la vitesse verticale des positions répliquées, échantillonnées toutes les 0,05 s par `NexusServer`. Il garde la descente la plus rapide et la signale quand la chute s'arrête net pendant au moins 0,1 s (une position répétée entre deux mises à jour réseau ne compte pas). Ignorés : observateur, mort, `graceSeconds` (2 s) après un placement par l'hôte (`PawnService.HostMoved`), et tout déplacement plus rapide que `teleportSpeed` (téléportation). Dégâts linéaires entre `safeSpeed` (580 u/s, ~5 m) et `fatalSpeed` (1050 u/s, ~18 m), appliqués par `DamageService` (cause `fall`, log `combat.damage` avec `impactSpeed`). Section `fallDamage` de la config. Limite connue : l'hôte ne sait pas si le joueur tombe dans l'eau (pas d'eau sur les cartes actuelles).

## 11. Performances

- Limiter les `[Sync]` aux données d'affichage nécessaires à tous (nom affiché, faction visible, arme levée).
- Ne pas répliquer les items au sol inutiles : nettoyage automatique (`04-mecaniques.md` §3.4).
- La visibilité réseau 🔍 (page « Network Visibility ») peut servir à ne pas envoyer les objets lointains (P2).
