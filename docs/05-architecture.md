# 05 — Architecture technique (S&Box)

> ⚠️ **S&Box évolue vite.** Les noms d'API cités ici ont été vérifiés dans la doc officielle en décembre 2026 quand c'est indiqué ✅. Ceux marqués 🔍 sont **à vérifier** avant implémentation, dans la doc (`https://sbox.game/dev/doc/`, chaque page existe aussi en `.md`) ou dans le code source du moteur (`github.com/Facepunch/sbox-public`).

## 1. Rappels sur S&Box

- Moteur Source 2, scripting en **C#**, code compilé à la volée avec **hotload** (les modifications sont appliquées sans redémarrage).
- **Scene System** : une scène contient des `GameObject`, auxquels on attache des `Component` (modèle proche d'Unity). Il n'y a plus d'« entités » à la Source 1 / GMod.
- Cycle de vie des composants : `OnAwake`, `OnStart`, `OnEnabled`, `OnUpdate`, `OnFixedUpdate`, `OnDisabled`, `OnDestroy`.
- UI en **Razor** (`.razor` + `.razor.scss`) via des `PanelComponent`.
- API .NET **sandboxée** : `System.IO.File` et d'autres API sont interdites (liste blanche). Pour les fichiers, il faut passer par `FileSystem.Data` ✅.

### Réseau (point critique pour un RP)
- Un `GameObject` devient réseau via `NetworkSpawn()` ✅. Ses propriétés `[Sync]` se répliquent ✅.
- **Seul le propriétaire** d'un objet peut écrire une propriété `[Sync]`. Une écriture faite alors que `IsProxy == true` est ignorée sans erreur ✅.
- `SyncFlags.FromHost` : la valeur appartient à l'hôte, qui est le seul à pouvoir la modifier ✅. C'est **la** brique de l'autorité serveur.
- `NetList<T>` / `NetDictionary<K,V>` sont synchronisables, avec un événement `OnChanged` ✅. `[Change(nameof(Callback))]` sert de callback de changement ✅.
- RPC : `[Rpc.Broadcast]`, `[Rpc.Owner]`, `[Rpc.Host]` ✅. Les arguments supportés sont les mêmes types que `[Sync]` : types valeur non managés, `string`, `GameObject`, `Component`, `GameResource`, `Connection` ✅.
- `Rpc.Caller` donne la connexion appelante, ce qui permet de valider côté hôte 🔍 (l'usage est attesté dans des exemples communautaires).
- Filtrage des destinataires d'un broadcast possible 🔍 (`Rpc.FilterInclude` / `Rpc.FilterExclude`).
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
│   ├── scenes/           # menu.scene, city.scene (maps), dev.scene (bac à sable)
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
│   │   ├── Economy/      # Wallet, VendorService
│   │   ├── Doors/        # DoorComponent, règles d'accès
│   │   ├── Interaction/  # Système « regarder + touche E », actions contextuelles, barres de progression
│   │   ├── Persistence/  # IPersistenceProvider, JsonFileProvider, HttpProvider, migrations
│   │   ├── Player/       # Pawn, contrôleur, arme levée/baissée, animations RP
│   │   └── UI/           # Composants Razor génériques (inventaire, chat, menu perso, notifications)
│   └── Schema/           # namespace Nexus.HL2.* — contenu Half-Life 2
│       ├── SchemaBootstrap.cs   # enregistre classes de chat, hooks, commandes HL2
│       ├── Identity/     # CID, Datafile, LoyaltyService, CivilStatus
│       ├── Combine/      # AlertLevel, CombineLock, Forcefield, Terminal, Biosignal, UnitNaming
│       ├── Rations/      # RationDispenser, RationService
│       ├── Cwu/          # Licences, commandes de stock
│       ├── Items/        # Bases d'items spécifiques (RationPackage, Radio…)
│       ├── Chat/         # /r, /dispatch, /broadcast, /request, /v
│       └── UI/           # HUD Combine (visière), terminaux, écran Breencast
├── Editor/               # outils d'éditeur optionnels (inspecteurs custom)
└── UnitTests/            # 🔍 vérifier le support des tests unitaires dans les projets S&Box
```

> Option ultérieure : extraire `Framework/` dans un **projet bibliothèque** S&Box séparé 🔍 (type de projet « Library »), pour forcer la frontière Framework/Schema au niveau de la compilation. Au départ, une convention de namespaces et une règle dans `CLAUDE.md` suffisent.

## 5. Bootstrap et services hôte

- Un `GameObject` **NexusServer** présent dans chaque scène de jeu porte les composants « service ». Sur un client, ces composants restent inactifs : leur premier geste dans `OnStart` est de tester s'ils tournent sur l'hôte 🔍 (`Networking.IsHost`).
- `NexusServer` implémente `Component.INetworkListener` ✅ :
  - `AcceptConnection` : vérification des bans ;
  - `OnActive(connection)` : chargement ou création du compte, puis envoi au client de l'état « menu principal » (liste de ses personnages) ;
  - `OnDisconnected` : sauvegarde du personnage actif, puis libération.
- Le pawn du joueur n'est spawné qu'**après** la sélection d'un personnage : `prefab.Clone(...)` puis `NetworkSpawn(connection)` 🔍 (la surcharge avec une connexion apparaît dans l'exemple `OnActive` de la doc).
- Alternative à évaluer : `GameObjectSystem` 🔍 pour les services globaux à la scène.

## 6. Hooks (extensibilité à la Helix)

Le framework expose des **points d'extension** que le schema implémente. Deux types :

- **Notification** (« il s'est passé X ») : `OnCharacterLoaded`, `OnItemUsed`, `OnPlayerDeath`…
- **Veto / modification** (« X peut-il se produire ? ») : `CanUseItem`, `CanOpenDoor`, `ModifyChatRecipients`… Le premier refus l'emporte et peut porter un message d'erreur.

Implémentation proposée : des interfaces C# (`ICharacterHooks`, `IInventoryHooks`…) implémentées par des composants du schema posés sur `NexusServer`, récupérés via `Scene.GetAll<T>()` 🔍 (ou `Scene.RunEvent<T>` 🔍). Pas d'événements `static` : le hotload peut conserver des abonnements fantômes.

## 7. Registres de contenu

- Les définitions (items, factions, rangs, recettes, vendeurs) sont des **ressources de jeu personnalisées** éditables dans l'éditeur 🔍 (classes dérivées de `GameResource` avec un attribut de type d'asset ; vérifier l'attribut exact, `[GameResource]` ou `[AssetType]` selon la version).
- Au démarrage, chaque registre charge toutes les ressources de son type 🔍 (`ResourceLibrary.GetAll<T>()`) et les indexe par **ID texte stable** (`"hl2.ration"`, `"hl2.cid"`). Les données persistées ne référencent **que** ces ID, jamais un chemin d'asset.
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

- **`JsonFileProvider`** (MVP) : un fichier JSON par document dans `FileSystem.Data` ✅ (`WriteJson` / `ReadJson<T>`). Suffisant pour le développement et un petit serveur.
- **`HttpProvider`** (P1) : API REST externe (backend maison avec PostgreSQL, ou PocketBase). S&Box peut faire des requêtes HTTP ✅ (page « Http Requests » de la doc réseau). Il permet les sauvegardes, un panel web et plusieurs serveurs.
- **Stratégie d'écriture** : suivi des documents *dirty*, flush périodique (60 s), flush immédiat à la déconnexion, à l'arrêt et après les transactions économiques importantes.
- **Versionnage** : chaque document porte `schemaVersion` et des migrations s'appliquent au chargement.

## 9. Configuration

- `NexusConfig` (ressource) contient les valeurs par défaut versionnées dans le repo.
- `FileSystem.Data/config.json` sur le serveur contient les surcharges de l'opérateur (fusion au démarrage), pour changer les portées du chat, les cooldowns ou les prix sans recompiler.
- Les valeurs modifiables à chaud passent par une commande admin `/config set <clé> <valeur>` (permission).

## 10. Sécurité et anti-abus

- **Toute** méthode `[Rpc.Host]` commence par : résoudre l'appelant, vérifier qu'il a un personnage chargé, vérifier ses permissions et son état (menotté, mort…), vérifier la distance pour toute interaction avec le monde, puis passer le **rate limiter** (par connexion et par type d'action).
- Ne jamais faire confiance à un ID d'item, une position ou un montant envoyé par le client sans le recouper avec l'état serveur.
- Le mouvement du joueur reste possédé par le client (choix S&Box par défaut). On ajoute des contrôles de cohérence côté hôte (vitesse maximale, téléportation suspecte) qui sont journalisés et non bloquants au MVP.

## 11. Performances

- Limiter les `[Sync]` aux données d'affichage nécessaires à tous (nom affiché, faction visible, arme levée).
- Ne pas répliquer les items au sol inutiles : nettoyage automatique (`04-mecaniques.md` §3.4).
- La visibilité réseau 🔍 (page « Network Visibility ») peut servir à ne pas envoyer les objets lointains (P2).
