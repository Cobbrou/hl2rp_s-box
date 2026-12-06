# 06 — Modèle de données

Conventions :
- Les identifiants d'enregistrement sont des `Guid`, sauf le compte (clé = SteamID 64 bits).
- Les références au contenu passent par un **ID texte stable** (`"hl2.cid"`), jamais par un chemin d'asset.
- Chaque document racine porte `schemaVersion` (entier) pour les migrations.
- Les dates sont en UTC, au format ISO 8601.
- Les noms de champs sont en camelCase dans le JSON et en PascalCase en C#.

## 1. Account

```json
{
  "schemaVersion": 1,
  "steamId": 76561198000000000,
  "firstSeen": "2026-12-05T18:00:00Z",
  "lastSeen": "2026-12-05T20:30:00Z",
  "role": "user",                       // user | moderator | admin | superadmin | owner
  "whitelists": [
    { "faction": "hl2.cp", "grantedBy": 76561198000000001, "grantedAt": "…", "note": "Candidature #12" }
  ],
  "characterSlots": 3,
  "playTimeSeconds": 9000,
  "settings": { "language": "fr" }
}
```

## 2. Character

```json
{
  "schemaVersion": 1,
  "id": "a3f0…",
  "ownerSteamId": 76561198000000000,
  "name": "Viktor Haas",
  "description": "Un homme maigre, la quarantaine, des cernes profonds…",
  "age": 40,                             // apparent, cosmétique ; 0 = non renseigné
  "heightCm": 178,                       // cosmétique ; 0 = non renseigné
  "background": "…",                     // historique libre, lisible par le staff seulement
  "model": "models/citizen_human/human.vmdl",
  "faction": "hl2.citizen",
  "class": null,
  "rank": null,
  "createdAt": "…",
  "lastPlayedAt": "…",
  "status": "active",                    // active | archived (PK) | deleted (délai de grâce)
  "deletedAt": null,                     // début du délai de grâce d'un personnage supprimé
  "archivedAt": null,                    // date du PK (/pk), avec "archiveReason" (M5.5)
  "archiveReason": null,
  "position": { "map": "scenes/c45_city.scene", "x": 0, "y": 0, "z": 0, "yaw": 90 },
  "health": 100,
  "wallet": 35,
  "inventoryId": "b81c…",
  "recognized": { "c2d4…": "Marta" },    // characterId → nom sous lequel on le connaît
  "groups": ["e5f1…"],
  "issuedKits": ["hl2.cp", "hl2.cp/helix"], // kits de départ déjà remis (faction, puis faction/classe), M5.5
  "data": {                              // extension libre pour le schema (clés préfixées)
    "hl2.cid": "48213",
    "hl2.unitName": null,
    "hl2.vortState": null
  }
}
```

> **Règle :** le schema stocke ses données dans `data` avec des clés préfixées `hl2.`. Le framework ne lit jamais ces clés.

- Implémenté en M1 (`Code/Framework/Characters/`). Stockage : `characters/{steamId}/{id}.json`.
- « Verrouillé » n'est **pas** un statut stocké : un personnage dont la whitelist de faction a été retirée reste `active` mais n'est pas jouable (calculé à l'affichage et à la sélection). Rendre la whitelist le déverrouille.
- Suppression : `deleted` + `deletedAt`. Restaurable pendant `characters.deleteGraceDays` (7 j) s'il reste un emplacement ; ensuite il disparaît du menu mais le fichier est conservé. Un personnage supprimé ne compte pas dans les emplacements.
- Nom : unique sans tenir compte de la casse ni des accents (« Viktor Haas » = « viktor haäs »). Il reste réservé tant que le personnage est actif, archivé ou restaurable (index construit au démarrage).
- `rank` reçoit le rang le plus bas de la faction à la création ; `class` reste vide (attribuée en RP ou par le staff).
- `data` est un dictionnaire `string → string`.

## 3. Inventory et ItemInstance

```json
{
  "schemaVersion": 1,
  "id": "b81c…",
  "owner": { "type": "character", "id": "a3f0…" },   // character | container | group | world
  "width": 6,
  "height": 4,
  "items": [
    {
      "id": "0f9e…",
      "definition": "hl2.cid",
      "x": 0, "y": 0,
      "quantity": 1,
      "data": { "number": "48213", "name": "Viktor Haas", "issuedAt": "…" }
    },
    {
      "id": "77aa…",
      "definition": "hl2.bag_small",
      "x": 1, "y": 0,
      "quantity": 1,
      "data": { "innerInventoryId": "c9d0…" }
    }
  ]
}
```

- Un sac référence son inventaire interne via `data.innerInventoryId`. Le service interdit les cycles (un sac dans lui-même ou dans son propre contenu).
- `quantity > 1` seulement si la définition est empilable.

## 4. ItemDefinition (ressource de contenu, pas de persistance)

| Champ | Type | Exemple |
|---|---|---|
| `Id` | string | `hl2.water` |
| `DisplayName` | string (clé de loc) | `#item.hl2.water.name` |
| `Description` | string (clé de loc) | `#item.hl2.water.desc` |
| `Model` | Model | `models/props/water_can.vmdl` |
| `Icon` | Texture | |
| `Width` / `Height` | int | 1 / 1 |
| `MaxStack` | int | 1 |
| `Category` | string | `food` |
| `BasePrice` | int | 5 |
| `Behavior` | string | `Consumable` |
| `BehaviorParams` | dictionnaire | `{ "heal": "5" }` |
| `Flags` | liste | `["illegal"]`, `["faction:hl2.cp"]` |

- Implémenté en M3 (`Code/Framework/Items/`). Ajout de `WorldScale` (échelle du prop au sol) et `Tint` (teinte de secours dans la grille et le monde). `BehaviorParams` est un `Dictionary<string, string>` (sérialisé nativement dans les `.item` ✅). Items de base livrés dans `Assets/data/items/` : `hl2.water`, `hl2.ration_bar`, `hl2.medkit`, `hl2.usp`, `hl2.ammo_9mm`, `hl2.bag_small`, `hl2.cid`, `hl2.scrap_metal` ; textes dans `Assets/localization/item.lang`.

## 5. Faction / Class / Rank (ressources)

Un fichier `.faction` par faction dans `Assets/data/factions/`. Les classes et les rangs sont des objets **imbriqués** dans la faction (ils n'ont de sens qu'à l'intérieur), avec un ID unique **dans la faction** seulement (`i4`, `union`). Un personnage stocke donc `faction` (ID global) + `class` / `rank` (ID locaux).

```
FactionDefinition                        (implémenté en M1)
  Id, DisplayName, Description, Color, IsDefault, RequiresWhitelist,
  MaxCharactersPerAccount (0 = pas de limite propre), MembersRecognizeEachOther (les membres se connaissent sans se présenter), Models[], Permissions[], Tags[] (marqueurs lus par le schema seulement, ex. `hl2.cid`)
  Classes[] : ClassDefinition { Id, DisplayName, Models[], Permissions[], ExtraItems[] }
  Ranks[]   : RankDefinition  { Id, DisplayName, Order, Permissions[], CanPromoteUpToOrder (-1 = aucun), SalaryOverride }
  Salary { Amount, IntervalMinutes } (M4), NameFormat (M5, ex. "{city}.{rank}.{division}-{digits:3}")
  StartingItems[] : StartingItem { Item, Quantity }   (M5.5, kit remis une fois)
  SpawnTags[]  (M5.5, tags de GameObject des SpawnPoint de la faction, ex. "spawn_cp")

Plus tard (avec leur jalon) :
  MaxSlots par niveau d'alerte (M6C)
```

- **Kits de départ (M5.5)** : `StartingItems` de la faction et `ExtraItems` de la classe sont remis **une seule fois** chacun (clés `hl2.cp` et `hl2.cp/helix` dans `Character.issuedKits`) : au premier chargement du personnage, après `/setfaction` et après `/setclass`. Quitter une faction ne retire rien et ne réinitialise pas la clé (pas de farm par allers-retours). Un personnage créé avant M5.5 reçoit son kit au prochain chargement. Si l'inventaire est plein, les items manquants sont signalés au joueur et journalisés (`character.kit_issued`, champ `missing`) pour que le staff les remette (`/giveitem`). Un item inconnu dans un kit est signalé au démarrage (`content.invalid`).
- **Spawns par faction (M5.5)** : un `SpawnPoint` dont le GameObject porte un des `SpawnTags` de la faction sert au premier spawn (pas de position sauvegardée sur cette scène) et à la réapparition. Aucun tag ou aucun point correspondant : n'importe quel `SpawnPoint`. Tags en minuscules avec `_` (le moteur les met en minuscules et les compare sans tenir compte de la casse).

- Les nœuds d'un personnage = faction + classe + rang (non cumulatifs entre rangs : un rang liste ce dont il a besoin, jokers permis).
- Un nouveau membre reçoit le rang d'`Order` le plus bas.
- Factions livrées : `hl2.citizen` (défaut, ouverte) et `hl2.cp` (whitelist, 1 personnage par compte, divisions `union` / `helix` / `grid` / `jury`, rangs `rct` → `i5`…`i1` → `ofc` → `epu` → `dvl` → `sec`). Textes dans `Assets/localization/faction.lang`.

## 6. Datafile (Schema HL2)

```json
{
  "schemaVersion": 1,
  "cid": "48213",
  "characterId": "a3f0…",
  "loyaltyPoints": 12,
  "flags": ["bol"],                       // bol | anticitizen | ...
  "housing": "door_group:block_b_apt_12",
  "entries": [
    { "id": "…", "at": "…", "author": "C45.i4.UNION-312", "type": "note",       "text": "Vu près des canaux après le couvre-feu." },
    { "id": "…", "at": "…", "author": "C45.i4.UNION-312", "type": "loyalty",    "delta": -5, "reason": "Refus d'obtempérer" },
    { "id": "…", "at": "…", "author": "SYSTEM",           "type": "ration",     "text": "Ration délivrée (statut : Citoyen)" }
  ]
}
```

- Le statut civique **n'est pas stocké** : il est calculé à partir de `loyaltyPoints` et `flags`, ce qui évite les incohérences.
- Les entrées ne sont jamais supprimées par un joueur. Une correction s'ajoute comme une nouvelle entrée. Le staff peut supprimer (action journalisée).

## 7. Group

```json
{
  "schemaVersion": 1,
  "id": "e5f1…",
  "name": "Lambda-7",
  "description": "…",
  "createdBy": "a3f0…",
  "members": [ { "characterId": "a3f0…", "role": "leader", "joinedAt": "…" } ],
  "inventoryId": null,
  "radioFrequency": "103.7"
}
```

## 8. WorldState (par map)

```json
{
  "schemaVersion": 1,
  "map": "c45_city",
  "doors": [ { "doorId": "door_b12", "access": { "type": "assigned", "characterIds": ["a3f0…"] }, "locked": true } ],
  "containers": [ { "id": "…", "prefab": "locker", "position": {…}, "inventoryId": "…" } ],
  "persistentItems": [ { "itemInstance": {…}, "position": {…} } ],
  "vendors": [ { "id": "…", "stock": [ { "definition": "hl2.water", "qty": 10 } ] } ],
  "hl2.alertLevel": "civil_stability"
}
```

> Les portes sont identifiées par un **ID stable posé dans la map** (propriété du `DoorComponent`), pas par l'ID du `GameObject`, qui peut changer.

## 9. LogEntry

```json
{ "at": "…", "type": "item.transfer", "message": "Texte lisible pour la console",
  "actor": { "steamId": …, "characterId": "…", "name": "…" },
  "target": { "characterId": "…" }, "payload": { "item": "hl2.usp", "instance": "…", "from": "…", "to": "…" } }
```

Types minimaux : `chat.*`, `item.*`, `money.*`, `combat.damage`, `combat.death`, `admin.*`, `character.*`, `datafile.*`.
Types déjà émis (M0) : `server.start`, `server.stop`, `server.boot_failed`, `connection.connected`, `connection.disconnected`, `connection.refused`, `account.created`, `account.login`, `account.logout`, `account.load_failed`, `account.save_failed`, `admin.ban`, `admin.unban`, `admin.command` (toute commande soumise à permission, avec le rôle de l'auteur et la cible), `command.error`, `pawn.spawn_failed` ; M1 : `content.invalid` (définition de contenu ignorée ou suspecte), `character.created`, `character.deleted`, `character.restored`, `character.loaded`, `character.unloaded`, `character.load_failed`, `character.save_failed`, `character.error`, `character.introduced` (nom donné, et s'il est vrai), `hl2.cid.issued`, `hl2.cid.exhausted`, `admin.whitelist.grant`, `admin.whitelist.revoke`, `admin.character.faction`, `admin.character.rank`, `admin.character.class`. M2 : `chat.<classe>` (`chat.ic`, `chat.yell`, `chat.whisper`, `chat.me`, `chat.it`, `chat.roll`, `chat.ooc`, `chat.looc`, `chat.pm`, `chat.staff`, `chat.event` (M5.5), puis `chat.hl2.…` pour les classes du schema), avec le texte, les SteamID de ceux qui l'ont reçu (`heardBy`), la cible d'un MP et le résultat d'un `/roll`. M3 : `item.give`, `item.move`, `item.transfer`, `item.use`, `item.consume`, `item.drop`, `item.pickup`, `item.cleanup`, `item.duplicate_detected`, `inventory.save_failed`, `container.open`, `world.load_failed`, `combat.damage`. M4 : `money.add`, `money.spend`, `money.admin_give`, `money.transfer`, `money.withdraw`, `money.deposit`, `money.gain_alert`, `money.ration`, `money.vendor_buy`, `money.vendor_sell`, `money.salary`, `hl2.cid.card_issued`, `hl2.cid.shown`, `hl2.ration.dispensed`, `hl2.ration.opened`, `hl2.ration.cooldown`, `hl2.ration.refused`, `door.lock`, `door.unlock`, `door.assign`, `door.unassign`, `door.faction`, `door.key_issued`. M5 : `hl2.unit.named`, `hl2.restraint.cuff`, `hl2.restraint.uncuff`, `hl2.search.open`, `hl2.escort.start`, `hl2.escort.stop`, `hl2.stun.hit`, `hl2.stun.knockout`, `hl2.alert.changed`, `datafile.view`, `datafile.entry_add`, `datafile.loyalty`, `datafile.bol`, `datafile.anticitizen`, `datafile.entry_delete`, `datafile.load_failed`, `hl2.biosignal.lost`, `hl2.biosignal.weak`, `hl2.lock.lockdown`, `hl2.lock.breached`, `hl2.forcefield.mode`, `chat.hl2.radio`, `chat.hl2.dispatch`, `chat.hl2.request`, `chat.hl2.voiceline`. M5.5 : `combat.death` (cause, tueur, position, `droppedItems`), `combat.respawn` (`inPlace`), `item.death_drop`, `admin.character.pk`, `admin.character.slay`, `admin.character.revive`, `admin.kick`, `admin.character.name`, `admin.character.description`, `admin.config`, `config.save_failed`, `hook.error`, `character.kit_issued` (kit, items remis `given`, items non remis `missing`).

## 11. ServerConfig (`config.json`)

```json
{
  "schemaVersion": 1,
  "owners": [76561198000000000],
  "roles": [
    { "name": "moderator", "inherits": "user", "permissions": ["nexus.admin.teleport", "nexus.admin.observer"] }
  ],
  "characters": {
    "nameMinLength": 3, "nameMaxLength": 32,
    "descriptionMinLength": 20, "descriptionMaxLength": 512, "backgroundMaxLength": 2000,
    "ageMin": 18, "ageMax": 90, "heightMinCm": 140, "heightMaxCm": 215,
    "deleteGraceDays": 7, "autosaveSeconds": 60,
    "introduceRange": 120                       // unités monde (≈ 3 m) pour /introduce
  },
  "chat": {
    "maxLength": 256,
    "ranges": { "ic": 400, "whisper": 120 },    // surcharges par ID de classe, unités monde (≈ 40 par mètre)
    "cooldowns": { "ooc": 10 },                 // secondes entre deux messages de la classe
    "disabled": [ "ooc" ]                       // classes fermées (ici l'OOC global),
    "voiceRange": 600                           // portée de la voix de proximité (≈ 15 m)
  },
  "inventory": {
    "defaultWidth": 6, "defaultHeight": 4,
    "interactRange": 140, "giveRange": 120,
    "worldItemLifetimeSeconds": 1800
  },
  "death": {                                    // M5.5
    "respawnSeconds": 30,                       // délai avant de pouvoir réapparaître
    "autoRespawnSeconds": 180,                  // réapparition automatique (0 = jamais)
    "respawnHealth": 100,
    "dropWeapons": true,                        // Q5 : armes et contrebande par défaut
    "dropFlags": [ "illegal" ],
    "dropAll": false                            // tout l'inventaire, sauf les items "keep_on_death"
  }
}
```

Voir `08-administration.md` §1 pour les rôles par défaut.

## 10. BanList (un seul document : `bans.json`)

```json
{
  "schemaVersion": 1,
  "bans": [
    { "id": "…", "steamId": 76561198000000000, "reason": "Metagaming répété",
      "bannedBy": 76561198000000001,            // null = console serveur
      "createdAt": "…", "expiresAt": "…" }      // null = permanent
  ]
}
```

- Un ban n'est jamais supprimé. Le lever fixe `expiresAt` à l'heure de levée, ce qui garde l'historique.
- Toute la liste est chargée en mémoire au démarrage : `AcceptConnection` doit répondre sans attendre.
Stockage : JSONL quotidien (`logs/2026-12-05.jsonl`) avec le `JsonFileProvider`, table dédiée avec le `HttpProvider`.
