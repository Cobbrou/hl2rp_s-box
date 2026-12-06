# Tests — Nexus

Trois niveaux, du plus rapide au plus complet :

| Niveau | Quoi | Où | Quand |
|---|---|---|---|
| Unitaire | Logique de domaine en C# pur (parsers, validateurs, grille, rate limiter…) | `UnitTests/` à la racine du projet | À chaque modification d'un service pur |
| Compilation dédiée | Le projet compile et démarre sur `sbox-server.exe` | [serveur-dedie.md](serveur-dedie.md) §2 | Avant chaque commit qui touche au réseau, au JSON ou à une API .NET nouvelle |
| Multijoueur manuel | Checklist de non-régression à 2-3 clients | [non-regression.md](non-regression.md) | Fin de jalon, avant une session de test publique |

## 1. Tests unitaires (`UnitTests/`) ✅

Support vérifié dans le moteur (`Project.Solution.cs` de `sbox-public`) : si un dossier `UnitTests/` existe **à la racine du projet** (à côté de `Code/`), l'éditeur génère `UnitTests/half_life_2_roleplay.unittest.csproj` (MSTest, `IsTestProject`) qui référence le projet du jeu. Le dossier n'est pas compilé dans le jeu.

- Framework : **MSTest** (`[TestClass]`, `[TestMethod]`, `[DataRow]`), comme les tests des outils du moteur.
- Le `.csproj` est généré par l'éditeur et ignoré par git (`*.csproj` dans `.gitignore`) : ouvrir le projet une fois dans l'éditeur pour le créer.
- Lancer : **Test Explorer** de Visual Studio / Rider sur la solution générée, ou `dotnet test UnitTests/half_life_2_roleplay.unittest.csproj` (demande le **SDK .NET 10** ; le runtime seul ne suffit pas).
- Règle : on ne teste ici que du **C# pur** (pas de `Scene`, pas de `GameObject`, pas de `FileSystem`). Ce qui dépend du moteur se vérifie dans l'éditeur ou à plusieurs clients.
- Couvert aujourd'hui : `DurationParser`, `CommandParser`, `ContentId`, `CharacterValidator`, `RateLimiter`. À ajouter en priorité : `InventoryGrid`, `CivilStatusEvaluator`, `DocumentMigrator`.

> Sans SDK .NET, on peut rejouer les mêmes assertions dans l'éditeur avec `sbox-cli --call run_csharp` (méthode utilisée pour valider la première série).

## 2. Plusieurs instances locales ✅

Page « Testing Multiplayer » de la doc officielle :

- En jeu dans l'éditeur, icône réseau de la barre d'en-tête → **Join via new instance** : une instance `sbox.exe -joinlocal` rejoint la session de l'éditeur. Le code modifié est rechargé à chaud chez tous les clients.
- Commande `reconnect` pour se reconnecter ; `connect local` depuis une instance ouverte à la main.
- Si l'instance ne se connecte jamais : `net_local_port 45333` dans la console de l'éditeur avant d'héberger (port de loopback réservé par Windows).
- ⚠️ Toutes les instances locales partagent la **même SteamID**, donc le même compte Nexus. Pour tester deux comptes distincts (whitelist, bans, reconnaissance), il faut deux comptes Steam sur deux machines.

## 3. Serveur dédié

Voir [serveur-dedie.md](serveur-dedie.md).
