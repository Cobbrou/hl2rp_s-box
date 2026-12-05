# 08 — Administration, permissions et modération

## 1. Rôles de compte

| Rôle | Description |
|---|---|
| `user` | Joueur |
| `moderator` | Modération du chat, kick, téléportation, observateur, lecture des logs |
| `admin` | Plus whitelists, ban, modification des personnages, spawn d'items, outils d'event |
| `superadmin` | Plus configuration du serveur, gestion des rôles inférieurs, suppression de datafiles |
| `owner` | Tout, y compris la gestion des superadmins. Défini dans la config serveur (SteamID), pas en jeu |

## 2. Permissions par nœuds

- Une permission est une chaîne hiérarchique : `nexus.admin.teleport`, `nexus.admin.item.spawn`, `hl2.cp.datafile.edit`.
- Les rôles de compte reçoivent des listes de nœuds (joker `nexus.admin.*` autorisé).
- Les **rangs et classes de faction** donnent aussi des nœuds (ex. le rang OfC donne `hl2.cp.loyalty.modify`).
- Vérification unique : `Permissions.Has(character|account, "node")`, qui agrège rôle de compte, faction, classe et rang.
- Aucun `if (rank == "OfC")` dans le code : on vérifie toujours un nœud.

## 3. Commandes staff (MVP en gras)

| Commande | Rôle min. | Effet |
|---|---|---|
| **`/goto <joueur>`**, **`/bring <joueur>`** | moderator | Téléportation |
| **`/observer`** | moderator | Mode observateur (invisible, noclip) |
| **`/kick <joueur> <raison>`** | moderator | Expulsion |
| **`/ban <joueur> <durée> <raison>`** | admin | Bannissement (durée `0` = permanent) |
| **`/whitelist <add/remove> <joueur> <faction>`** | admin | Gestion des whitelists |
| **`/setfaction`**, **`/setrank`**, **`/setclass`** | admin | Modifier un personnage |
| **`/giveitem <joueur> <itemId> [qté]`** | admin | Donner un item |
| **`/givemoney <joueur> <montant>`** | admin | Donner des jetons |
| **`/charname`**, **`/chardesc`** | admin | Corriger un nom ou une description |
| **`/pk <joueur> <raison>`** | admin | Permakill (archive le personnage) |
| `/logs [filtre]` | moderator | Ouvre la recherche de logs |
| `/event <texte>` | admin | Message d'événement global (texte stylisé, hors IC/OOC) |
| `/alert <niveau>` | admin | Forcer le niveau d'alerte (schema) |
| `/config set <clé> <valeur>` | superadmin | Modification de la configuration à chaud |
| `/report <message>` | user | Ticket au staff (voir §5) |

- Chaque commande est déclarée avec : nom, alias, nœud de permission, signature d'arguments typée (joueur, entier, durée, texte restant), aide.
- Résolution de `<joueur>` : SteamID, nom Steam partiel ou nom RP partiel. En cas d'ambiguïté, on affiche la liste au lieu d'agir.
- **Toute commande staff est journalisée** (`admin.*`).

## 4. Logs

- Consultables en jeu (panneau admin), avec filtres : type, joueur, personnage, période, texte.
- Rétention configurable (ex. 30 jours en JSONL ; plus long avec le `HttpProvider`).
- Indispensables pour : les litiges de RP, la duplication d'items, les abus de pouvoir de la PC ou du staff.

## 5. Tickets (P1)

- `/report <message>` crée un ticket (auteur, position, horodatage, joueurs proches).
- Panneau staff : liste des tickets ouverts, réclamer, se téléporter, fermer avec une note.
- Notification sonore aux membres du staff connectés.

## 6. Anti-abus technique

- **Rate limiting** par connexion sur chaque RPC hôte (ex. 10 actions d'inventaire par seconde, 1 message de chat par 0,5 s).
- **Validation de distance** sur toutes les interactions avec le monde.
- **Détection de duplication** : chaque instance d'item a un `Guid` unique. Un ID qui apparaît à deux endroits déclenche une alerte staff et un log.
- **Journal économique** : chaque mouvement de jetons est tracé, avec une alerte si un compte gagne plus de X jetons par heure.

## 7. Règles du serveur

- Affichées au premier lancement (acceptation obligatoire), puis consultables depuis le menu principal.
- Texte configurable par l'opérateur (fichier dans `FileSystem.Data`).
