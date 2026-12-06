# Serveur dédié local

Procédure vérifiée avec le moteur **26.12.01** ✅ (décembre 2026).

## 1. Où est le serveur

- `sbox-server.exe` est livré **avec le jeu**, à côté de `sbox.exe` (`<moteur>`, variable d'environnement `FACEPUNCH_ENGINE`). Pas besoin de SteamCMD pour tester en local.
- Pour une machine de production : SteamCMD, `app_update 1892930` (voir la page « Dedicated Servers » de la doc officielle, y compris le lien des binaires du client Steam).

## 2. Lancer le projet local

Depuis `<moteur>` (PowerShell) :

```powershell
.\sbox-server.exe +game "C:\chemin\vers\half_life_2_roleplay\half_life_2_roleplay.sbproj" +hostname "Nexus Dev" +net_allow_local 1
```

- `+game <chemin du .sbproj>` charge le projet local, compilé **par le serveur** depuis les sources. Sans carte, la scène de démarrage (`scenes/dev.scene`) est chargée.
- `+net_allow_local 1` ouvre une connexion TCP de loopback pour rejoindre depuis la même machine avec `connect local`.
- Signes d'un démarrage réussi dans la console :
  - `Loading game 'local.half_life_2_roleplay'` puis `[server.start] Nexus started in Dedicated mode (persistent: True)` ;
  - `Server started! (SteamID: …)` : le lobby dédié est ouvert. Sans cette ligne, personne ne peut se connecter (le jeu doit appeler `Networking.CreateLobby`, voir `05-architecture.md` §5).
- `status` dans la console du serveur donne l'ID du lobby (`connect <lobbyId>` depuis un client distant, sans le préfixe `steamid:`).

### Compilation plus stricte que l'éditeur ⚠️

Le serveur applique la liste blanche d'API plus strictement que l'éditeur : un code qui compile dans l'éditeur peut échouer ici (`Compile of 'local.half_life_2_roleplay' Failed` puis `Unable to load …sbproj`). Cas rencontré : `JsonSerializer.Serialize( x )` sans options → `Prohibited API … JsonTypeInfo` (d'où `Nexus.NetJson`). **Lancer le serveur après toute modification réseau, JSON ou d'API .NET**, même sans client : quelques secondes suffisent pour voir le résultat de la compilation.

## 3. Rejoindre le serveur

| Client | Résultat |
|---|---|
| **L'éditeur** : console → `connect local` | ✅ Se connecte : le serveur journalise `connection.connected` puis `account.login`, le compte est écrit dans `FileSystem.Data`. `disconnect` pour revenir à l'édition. |
| `sbox.exe +connect local` ou `sbox.exe -joinlocal` | ❌ `Package local.half_life_2_roleplay wasn't found!` : un client autonome cherche le paquet sur le backend, il ne peut rejoindre qu'un jeu **publié**. |

Conséquence : pour un test à plusieurs clients sur un dédié, il faut soit **publier** le paquet (même en privé), soit faire rejoindre plusieurs **éditeurs** (une machine par joueur, chaque testeur ouvrant le projet). Sur une seule machine, le dédié ne se teste qu'avec un client (l'éditeur).

## 4. Données du serveur

- `FileSystem.Data` d'un dédié = `<dossier du serveur>/data/<org>/<ident>/`, soit `data/local/half_life_2_roleplay/` pour le projet local ✅ (vérifié : `logs/aaaa-mm-jj.jsonl` et `accounts/{steamId}.json` écrits par `sbox-server.exe`).
- ⚠️ Lancé depuis l'installation du jeu, le dédié partage donc **le même dossier de données que l'éditeur** (mode `Editor` persistant). Sauvegarder ou vider ce dossier avant un test « premier démarrage ».
- Sauvegarder un serveur = copier ce dossier serveur arrêté (en attendant `HttpProvider`, M7).

## 5. Points réseau 🔍 encore à valider à plusieurs clients

Ces points demandent au moins **deux clients distincts** sur le dédié (donc paquet publié ou deux machines avec l'éditeur) :

| Point | Procédure | Attendu |
|---|---|---|
| `[Rpc.Host]` **statiques** (`CharacterNet`, `ChatNet`, `InventoryNet`…) appelés par un client non hôte | Client B ouvre le menu personnage, crée un personnage, parle en chat | Le serveur journalise `character.created` et `chat.*` avec la SteamID de B ; B reçoit sa réponse, A ne reçoit rien |
| `GameObject.Network.OwnerId` identique chez tous les clients | A et B se présentent (`/introduce`) | A voit le nom de B au-dessus de **son** pawn (et pas d'un autre) |
| RPC ciblés (`Rpc.FilterInclude`) | B ouvre son inventaire, A fait `/w` loin de B | A ne reçoit ni l'inventaire de B ni le `/w` (vérifier avec `net_debug 1` chez A) |
| Persistance au redémarrage | Arrêter le serveur (`quit` dans sa console, pas de kill), relancer | Personnage, position, inventaire et casier retrouvés |
| Bannissement | `/ban B 10m test` puis B tente de revenir | Connexion refusée avec le motif ; `/unban` la rétablit |

Une fois un point validé, le passer en ✅ dans `05-architecture.md` et cocher la ligne correspondante de [non-regression.md](non-regression.md).
