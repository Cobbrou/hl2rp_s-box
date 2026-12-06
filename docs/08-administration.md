# 08 — Administration, permissions et modération

## 1. Rôles de compte

| Rôle | Description |
|---|---|
| `user` | Joueur |
| `moderator` | Modération du chat, kick, téléportation, observateur, lecture des logs |
| `admin` | Plus whitelists, ban, modification des personnages, spawn d'items, outils d'event |
| `superadmin` | Plus configuration du serveur, gestion des rôles inférieurs, suppression de datafiles |
| `owner` | Tout, y compris la gestion des superadmins. Défini dans la config serveur (SteamID), pas en jeu |

**Implémentation (M0)** :
- Le rôle est stocké dans le compte (`role`). Les rôles et leurs nœuds sont définis dans `config.json` (section `roles`, avec `inherits`), créé avec les valeurs par défaut au premier démarrage.
- `owner` ne vient **que** de `config.json` (`owners`). Un `"owner"` écrit dans un compte est ignoré et traité comme `user`. Un rôle inconnu vaut `user`.
- **Hors serveur dédié** (éditeur, démo), l'hôte local est `owner` automatiquement, pour pouvoir tester les commandes staff sans configuration. Jamais sur un serveur dédié.

| Rôle | Hérite de | Nœuds par défaut |
|---|---|---|
| `user` | — | aucun |
| `moderator` | `user` | `nexus.admin.panel` (panneau `F4`, M5.5), `nexus.admin.teleport`, `nexus.admin.observer`, `nexus.admin.kick`, `nexus.admin.logs`, `nexus.chat.staff` (canal `/a`), `nexus.chat.bypass` (ignore cooldowns et classes de chat fermées) |
| `admin` | `moderator` | `nexus.admin.ban`, `nexus.admin.whitelist`, `nexus.admin.character.*`, `nexus.admin.item.*`, `nexus.admin.money.*`, `nexus.admin.event` |
| `superadmin` | `admin` | `nexus.admin.*`, `nexus.config.*` |
| `owner` | `superadmin` | `*` |

> Ces valeurs par défaut ne sont écrites que dans un `config.json` neuf. Un serveur créé avant M2 doit ajouter lui-même `nexus.chat.staff` et `nexus.chat.bypass` au rôle `moderator`. Un serveur créé avant M5.5 doit ajouter `nexus.admin.panel` au rôle `moderator` pour que ses modérateurs ouvrent le panneau `F4`.

## 2. Permissions par nœuds

- Une permission est une chaîne hiérarchique : `nexus.admin.teleport`, `nexus.admin.item.spawn`, `hl2.cp.datafile.edit`.
- Les rôles de compte reçoivent des listes de nœuds (joker `nexus.admin.*` autorisé).
- Les **rangs et classes de faction** donnent aussi des nœuds (ex. le rang OfC donne `hl2.cp.loyalty.modify`).
- Vérification unique : `Permissions.Has( ctx, "node" )` (`ctx` = `PlayerContext`), qui agrège rôle de compte, faction, classe et rang du personnage joué (implémenté en M1 ; sans personnage, seul le rôle compte). Les nœuds de faction, classe et rang sont listés dans le fichier `.faction`.
- Jokers : `*` couvre tout ; `a.b.*` couvre `a.b.c` et `a.b.c.d`, mais pas `a.b`.
- Aucun `if (rank == "OfC")` dans le code : on vérifie toujours un nœud.

## 3. Commandes staff (MVP en gras)

| Commande | Rôle min. | Effet |
|---|---|---|
| **`/goto <joueur>`**, **`/bring <joueur>`** | moderator | Téléportation |
| **`/observer`** | moderator | Mode observateur (invisible, noclip) |
| **`/kick <joueur> <raison>`** | moderator | Expulsion |
| **`/ban <joueur> <durée> <raison>`** | admin | Bannissement (durée `0` = permanent) |
| **`/whitelist <add/remove> <joueur> <faction> [note]`** | admin | Gestion des whitelists |
| **`/setfaction <joueur> <faction>`**, **`/setrank <joueur> <rang>`**, **`/setclass <joueur> <classe/none>`** | admin | Modifier le personnage joué |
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
- **Implémenté en M0** : `CommandRegistry` (`Code/Framework/Commands/`). Types d'arguments : `Word`, `Integer`, `Player`, `Duration` (M5.5, `DurationParser`), `Text`. Le schema enregistre ses propres commandes dans le même registre.
- Les commandes se tapent **dans le chat** (M2) : une ligne qui commence par `/` et n'est pas une classe de chat part dans `CommandRegistry`. La commande console `nx` (`nx goto Bob`) reste disponible ; elle s'exécute sur l'hôte (`ConVarFlags.Server`).
- Commandes disponibles : `/goto`, `/bring` (`nexus.admin.teleport`), `/observer` ou `/obs` (`nexus.admin.observer`). Joueurs (sans permission) : `/charmenu` ou `/menu` (quitter le personnage joué, retour au menu des personnages), `/introduce [nom]` ou `/intro` (se présenter à la personne regardée, à 3 m au plus ; faux nom permis), `/introduceall [nom]` ou `/introall` (se présenter à tous à portée de voix).
- **Implémenté en M1** (`CharacterAdminCommands`) :
  - `/whitelist` ou `/wl` (`nexus.admin.whitelist`). La cible est un joueur en ligne ou un SteamID, ce qui permet de whitelister un compte hors ligne s'il s'est déjà connecté une fois. La faction s'écrit en entier (`hl2.cp`) ou par sa partie locale (`cp`) si elle n'est pas ambiguë, et elle doit être soumise à whitelist. Un retrait renvoie au menu les sessions qui jouent un personnage de cette faction : le personnage est verrouillé, pas supprimé. Journalisé en `admin.whitelist.grant` / `admin.whitelist.revoke`, avec la note.
  - `/setfaction` (`nexus.admin.character.faction`) : les règles de la création s'appliquent (whitelist, limite par compte). Le rang passe au plus bas de la faction et la classe est retirée. Si le modèle n'est pas proposé par la nouvelle faction, le premier modèle de celle-ci le remplace. Le hook `ICharacterHooks.OnCharacterFactionChanged` permet au schema de traiter le reste (CID, nom d'unité, items de faction). C'est l'option B de `03-factions-classes.md` §5, réservée au staff.
  - `/setrank` (`nexus.admin.character.rank`) et `/setclass` (`nexus.admin.character.class`, `none` pour retirer la classe) : l'ID doit exister dans la faction du personnage ; la liste des valeurs possibles est affichée en cas d'erreur.
  - Ces trois commandes portent sur le **personnage joué** par la cible. Journalisées en `admin.character.faction` / `.rank` / `.class` (avant → après). La cible est prévenue du changement.
- **Implémenté en M5.5** (promotions RP, `CharacterCommands`) : `/promote [joueur]` et `/demote [joueur]`, **sans permission staff** : l'autorité est celle du rang du personnage joué (`CanPromoteUpToOrder`, voir `03-factions-classes.md` §1). Le staff garde `/setrank` pour tout le reste.
- **Implémenté en M3** (`InventoryAdminCommands`) : `/giveitem <joueur> <itemId> [qté]` (`nexus.admin.item.spawn`), accepte l'ID complet (`hl2.water`) ou le suffixe local (`water`) s'il n'est pas ambigu, quantité de 1 à 50, journalisé en `item.give`. Détection de duplication par `Guid` actif dans `InventoryService` (`item.duplicate_detected` + alerte aux staffs connectés ayant `nexus.admin.logs`).
- **Implémenté en M4** (`EconomyCommands`, `DoorCommands`) : `/givemoney <joueur> <montant>` (`nexus.admin.money.give`, delta positif ou négatif, borné à ≥ 0, journalisé en `money.admin_give`), `/pay <montant>` (donner à la personne regardée, `money.transfer`) et `/withdraw <montant>` (sortir une liasse physique `Currency`, `money.withdraw`). Alerte horaire `money.gain_alert` vers les staffs (`nexus.admin.logs`) si un compte dépasse `economy.hourlyGainAlertThreshold`. Portes : `/doorassign <joueur>`, `/doorunassign`, `/doorgivekey <joueur>`, `/doorlock` (`nexus.doors.assign`, accordé aussi à `hl2.cp`), `/doorfaction <faction|none>` (`nexus.admin.doors`).
- **Implémenté en M5.5** (Schema Combine, `FineSystem`) : `/fine <montant> <motif>` ou `/amende` (`hl2.cp.fine`, rangs PC i5+), sur le citoyen regardé ; plafond `economy.maxFine` (modifiable à chaud par `/config set economy.maxFine <n>`, 0 = amendes désactivées). Journalisée en `money.fine` et en `admin.command`.
- **Implémenté en M5** (Schema Combine) : `/alert [niveau]` (`hl2.cp.alert.set` / `nexus.admin.event`), `/datafile <cid|nom>` et `/bol` (`hl2.cp.datafile.view`), `/freq [fréquence|combine]` (radio), `/acceptsearch` (accord de fouille volontaire), `/uncuff <joueur>` et `/wakeup <joueur>` (`nexus.admin.character.edit`), ainsi que les classes de chat `/r`, `/dispatch` (`hl2.cp.dispatch`), `/request` et `/v` (`hl2.cp.voicelines`). Suppression d'entrée de datafile réservée à `nexus.admin.datafile.delete` (`superadmin` via `nexus.admin.*`).
- **Implémenté en M5.5** (mort) : `/pk <joueur> <raison>` ou `/permakill` (`nexus.admin.character.pk`) archive le personnage joué par la cible et la renvoie au menu (log `admin.character.pk`) ; `/slay <joueur>` (tuer, pour tester ou sanctionner) et `/revive <joueur>` (ramener à la vie sur place) avec `nexus.admin.character.edit`.
- **Implémenté en M5.5** (modération, `ModerationCommands`) :
  - `/kick <joueur> <raison>` (`nexus.admin.kick`, log `admin.kick`).
  - `/ban <joueur|steamid> <durée> <raison>` (`nexus.admin.ban`) : bannit un joueur en ligne ou un SteamID hors ligne (même jamais vu), puis expulse toutes ses connexions. `/unban <steamid>` lève ses bannissements actifs ; l'historique est conservé (`ExpiresAt` passe à l'heure de levée).
  - Durée (`DurationParser`) : nombre seul = minutes ; sinon nombre + unité, chaînables (`s`, `m`, `h`, `d`/`j`, `w`/`sem`, `mo`, `y`/`a`, ex. `1d12h`) ; `0` ou `perm` = permanent ; 10 ans au plus.
  - **Hiérarchie** : on ne sanctionne qu'un rôle strictement inférieur au sien (profondeur dans la chaîne `inherits` ; `owner` toujours au-dessus et jamais sanctionnable). Un compte hors ligne est jugé sur son rôle enregistré.
  - Les staffs connectés ayant `nexus.admin.logs` sont prévenus de chaque expulsion et bannissement.
- **Implémenté en M5.5** (corrections, `CharacterAdminCommands`) : `/charname <joueur> <nom>` (`nexus.admin.character.name`) et `/chardesc <joueur> <description>` (`nexus.admin.character.description`) corrigent le **personnage joué** par la cible, avec les règles de la création (caractères, longueurs, unicité du nom). Le nom corrigé remplace l'ancien chez les personnages joués qui connaissaient le **vrai** nom (un faux nom donné en se présentant reste tel quel ; les personnages hors ligne gardent l'ancien). Logs `admin.character.name` / `admin.character.description` (avant → après) ; la cible est prévenue.
- **Implémenté en M5.5** (événements) : `/event <texte>` est une classe de chat globale (`DefaultChatClasses`, `nexus.admin.event`) : tout le monde la reçoit, y compris au menu des personnages, sans nom d'auteur, dans un cadre doré distinct de la parole (classe CSS `class-event` de la chatbox). Journalisée en `chat.event` (texte, auteur, destinataires).
- **Implémenté en M5.5** (configuration, `ConfigCommands` + `ConfigEditor`) : `/config get [clé]` (`nexus.config.view`) affiche une valeur ou toutes celles d'une section (`/config get death`, `/config get` seul liste les sections) ; `/config set <clé> <valeur>` (`nexus.config.edit`, les deux via `nexus.config.*` du `superadmin`) modifie l'objet de configuration **vivant** puis enregistre `config.json`.
  - Clés en chemin pointé, insensible à la casse : `death.respawnSeconds`, `economy.startingTokens`, `chat.maxLength`.
  - Valeurs : nombres positifs (culture invariante), `true`/`false` (`on`/`off`, `oui`/`non`), texte, énumérations. Entrée de dictionnaire numérique : `chat.cooldowns.ooc 5` (`-` la retire). Liste de textes : `chat.disabled looc,ooc` (`-` la vide).
  - **Protégés** : `owners`, `roles` et `schemaVersion` ne se modifient que dans le fichier (ils décident de qui est staff).
  - Les services gardent une référence vers leur section : le changement s'applique immédiatement. Les rares valeurs recopiées au démarrage sont recalculées (`death.respawnHealth`). Les rôles et permissions restent chargés au démarrage.
- **Implémenté en M5.5** (anti-triche mouvement, `MovementMonitor`) : log `anticheat.movement` (vitesse excessive, montée anormale, téléportation) et toast `[Anti-triche]` aux porteurs de `nexus.admin.logs`, au plus un par joueur toutes les 30 s. **Jamais bloquant** : c'est un signal pour le staff (à recouper avant toute sanction, un lag réseau peut produire un faux positif isolé). Réglages dans la section `movement` (`/config set movement.maxHorizontalSpeed 700`, `movement.enabled false`…).
- **Dégâts de chute** (M5.5) : section `fallDamage` (`/config set fallDamage.enabled false`, `fallDamage.safeSpeed 650`, `fallDamage.fatalSpeed`, `fallDamage.fatalDamage`, `fallDamage.graceSeconds`). Chaque chute qui blesse est journalisée `combat.damage` (cause `fall`, vitesse d'impact).
  - Journalisé en `admin.config` (clé, avant → après) ; `config.save_failed` si l'écriture échoue (le changement reste actif jusqu'au redémarrage).
- **Implémenté en M5.5** (logs et panneau admin, `Code/Framework/Admin/`) :
  - `/logs [filtre]` (`nexus.admin.logs`) ouvre le panneau `F4` sur l'onglet Logs avec ce filtre.
  - Panneau `F4` (`AdminPanel`, voir `07-ui-ux.md` §1) : il demande un instantané à l'hôte (`AdminNet.RequestSnapshot`), qui ne répond qu'aux porteurs de `nexus.admin.panel`, par RPC ciblé. L'instantané contient les joueurs en ligne (avec le **vrai** nom du personnage : réservé au staff) et les actions permises par les nœuds de l'appelant (affichage seulement).
  - Les actions du panneau **ne sont pas des RPC dédiés** : il tape la commande (`/kick #<connexion> motif`) via le chat, qui repasse par `CommandRegistry` (permission, hiérarchie, log). La cible `#<id de connexion>` désigne une connexion précise, même quand plusieurs instances locales partagent un SteamID.
- Résolution de `<joueur>` : `#<id de connexion>`, SteamID, nom Steam partiel ou nom RP partiel. En cas d'ambiguïté, on affiche la liste au lieu d'agir.
- **Toute commande staff est journalisée** (`admin.*`).

## 4. Logs

- Consultables en jeu (panneau admin), avec filtres : type, joueur, personnage, période, texte.
- **Implémenté en M5.5 (minimal)** : `NexusLogger` garde les 4 000 dernières entrées depuis le démarrage en mémoire (`Search`). Filtre : mots qui doivent tous apparaître dans le type, le message, le nom, le SteamID ou l'ID de personnage (acteur ou cible), plus `type:<préfixe>` (ex. `type:admin. Bob`). Le panneau reçoit les 150 plus récentes. L'historique complet reste dans `logs/*.jsonl` ; la recherche par période et la lecture des anciens fichiers viendront avec le lecteur de logs de M6D.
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
