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
  "model": "models/citizen/male_07.vmdl",
  "faction": "hl2.citizen",
  "class": null,
  "rank": null,
  "createdAt": "…",
  "lastPlayedAt": "…",
  "status": "active",                    // active | locked | archived (PK) | deleted (délai de grâce)
  "position": { "map": "c45_city", "x": 0, "y": 0, "z": 0, "yaw": 90 },
  "health": 100,
  "wallet": 35,
  "inventoryId": "b81c…",
  "recognized": { "c2d4…": "Marta" },    // characterId → nom sous lequel on le connaît
  "groups": ["e5f1…"],
  "data": {                              // extension libre pour le schema (clés préfixées)
    "hl2.cid": "48213",
    "hl2.unitName": null,
    "hl2.vortState": null
  }
}
```

> **Règle :** le schema stocke ses données dans `data` avec des clés préfixées `hl2.`. Le framework ne lit jamais ces clés.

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
| `BehaviorParams` | dictionnaire | `{ "heal": 0, "thirst": -40 }` |
| `Flags` | liste | `["illegal"]`, `["faction:hl2.cp"]` |

## 5. Faction / Class / Rank (ressources)

Un fichier `.faction` par faction dans `Assets/data/factions/`. Les classes et les rangs sont des objets **imbriqués** dans la faction (ils n'ont de sens qu'à l'intérieur), avec un ID unique **dans la faction** seulement (`i4`, `union`). Un personnage stocke donc `faction` (ID global) + `class` / `rank` (ID locaux).

```
FactionDefinition                        (implémenté en M1)
  Id, DisplayName, Description, Color, IsDefault, RequiresWhitelist,
  MaxCharactersPerAccount (0 = pas de limite propre), Models[], Permissions[]
  Classes[] : ClassDefinition { Id, DisplayName, Models[], Permissions[] }
  Ranks[]   : RankDefinition  { Id, DisplayName, Order, Permissions[], CanPromoteUpToOrder (-1 = aucun) }

Plus tard (avec leur jalon) :
  MaxSlots par niveau d'alerte (M6), SpawnPoints (tag), StartingItems[] et ExtraItems[] (M3),
  Salary { amount, intervalMinutes } (M4), NameFormat (M5, ex. "{city}.{rank}.{division}-{digits:3}")
```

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
Types déjà émis (M0) : `server.start`, `server.stop`, `server.boot_failed`, `connection.connected`, `connection.disconnected`, `connection.refused`, `account.created`, `account.login`, `account.logout`, `account.load_failed`, `account.save_failed`, `admin.ban`, `admin.unban`, `admin.command` (toute commande soumise à permission, avec le rôle de l'auteur et la cible), `command.error`, `pawn.spawn_failed` ; M1 : `content.invalid` (définition de contenu ignorée ou suspecte).

## 11. ServerConfig (`config.json`)

```json
{
  "schemaVersion": 1,
  "owners": [76561198000000000],
  "roles": [
    { "name": "moderator", "inherits": "user", "permissions": ["nexus.admin.teleport", "nexus.admin.observer"] }
  ]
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
