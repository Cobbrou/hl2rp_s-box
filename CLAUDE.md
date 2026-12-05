# CLAUDE.md — Nexus (HL2RP pour S&Box)

Gamemode roleplay sérieux dans l'univers de Half-Life 2, en C# sur **S&Box** (Source 2, Facepunch). Inspiré de Helix / Clockwork HL2RP. Nom de code : **Nexus**.

## Sources de vérité

Lis le document pertinent **avant** d'implémenter quelque chose :

| Sujet | Fichier |
|---|---|
| Vision, piliers, non-objectifs | `docs/01-vision.md` |
| Lore, glossaire FR/EN | `docs/02-lore-setting.md` |
| Factions, classes, rangs, groupes | `docs/03-factions-classes.md` |
| Mécaniques (priorités P0/P1/P2) | `docs/04-mecaniques.md` |
| **Architecture technique** | `docs/05-architecture.md` |
| Modèle de données / JSON | `docs/06-modele-donnees.md` |
| UI / UX | `docs/07-ui-ux.md` |
| Admin, permissions, commandes | `docs/08-administration.md` |
| **Roadmap et jalon en cours** | `docs/09-roadmap.md` |
| Risques, questions ouvertes | `docs/10-risques-questions.md` |
| Conventions de code | `docs/11-conventions.md` |
| Décisions d'architecture | `docs/adr/*.md` |

Si une demande contredit un ADR ou la doc, **signale-le** avant de coder.

## API S&Box : ne pas deviner

S&Box évolue vite et tes connaissances peuvent être obsolètes ou confondues avec Unity / GMod.
- Doc officielle : `https://sbox.game/dev/doc/` (chaque page existe en `.md`, par ex. `https://sbox.game/dev/doc/networking/sync-properties.md`).
- Code source du moteur : `https://github.com/Facepunch/sbox-public`.
- Dans `docs/05-architecture.md`, ✅ = vérifié, 🔍 = à vérifier. **Vérifie une API 🔍 avant de l'utiliser**, puis mets la doc à jour.
- Pas de Unity (`MonoBehaviour`, `Update()`), pas de GMod (`hook.Add`, `net.Start`), pas d'ancien S&Box à entités (`Entity`, `[Net]`, `ClientRpc`). On utilise le **Scene System** : `GameObject` + `Component`, `[Sync]`, `[Rpc.*]`.
- .NET est sandboxé : pas de `System.IO.File`, on utilise `FileSystem.Data`. Si une API .NET refuse de compiler, c'est probablement la liste blanche : cherche l'équivalent S&Box.

## Règles d'architecture (non négociables)

1. **L'hôte fait autorité** (ADR 0001). Tout état qui a de la valeur (jetons, items, rangs, datafiles, PL) est modifié **uniquement sur l'hôte**.
   - Public : `[Sync( SyncFlags.FromHost )]`.
   - Privé (inventaire, datafile, membres de groupe) : RPC **ciblé**, jamais `[Sync]` (visible par tous).
   - Les clients agissent via `[Rpc.Host]` en suivant le modèle de `docs/11-conventions.md` §3 : résoudre l'appelant → rate limit → valider → déléguer au service.
2. **Framework ≠ Schema** (ADR 0003). `Code/Framework/` (`Nexus.*`) ne référence **jamais** `Code/Schema/` (`Nexus.HL2.*`). Un besoin du schema passe par un hook générique, un registre ou `Character.Data["hl2.*"]`.
3. **Logique métier en C# pur** dans des services. Les `Component` sont de minces adaptateurs réseau et UI.
4. **Contenu = données.** Items, factions, rangs, recettes, vendeurs = ressources éditables avec un ID stable (`hl2.water`). Pas de liste d'items codée en dur.
5. **Permissions par nœuds** (`Permissions.Has( ctx, "hl2.cp.datafile.edit" )`). Jamais de `if ( rank == "OfC" )`.
6. **Pas d'état `static` mutable** (hotload). Les services vivent sur le GameObject `NexusServer`.
7. **Résistance = groupe privé, pas faction** (ADR 0004). Ne jamais exposer l'appartenance à un groupe aux non-membres.
8. **Persistance via `IPersistenceProvider`** uniquement (ADR 0002). Documents versionnés (`schemaVersion`).
9. **Texte joueur = clés de localisation** (`#ui.…`), avec le français par défaut.
10. **Journaliser** toute action économique, de transfert d'item et d'administration.

## Conventions rapides

- Code et commits en anglais ; doc `docs/` en français.
- Style Facepunch : tabulations, accolades sur une nouvelle ligne, `Foo( bar )`, pas de préfixe `_`.
- Composants `sealed` par défaut. Un type public par fichier.
- Conventional Commits : `feat(inventory): …`, `fix(chat): …`, `docs: …`.
- **Une feature / un fix / une autre unité de travail = un commit** (doc comprise). Crée les commits **automatiquement**, sans demander, dès qu'une unité est terminée et compile. Ne pousse pas sans demande. Pour l'instant, on travaille sur `main` (voir `docs/11-conventions.md` §4).
- Arborescence : voir `docs/05-architecture.md` §4.

## Workflow attendu

1. Identifie le jalon concerné dans `docs/09-roadmap.md`. Ne développe pas une feature d'un jalon futur sans le signaler.
2. Lis la ou les sections de doc liées. Vérifie les API 🔍 nécessaires.
3. Pour une tâche non triviale, propose un plan court (fichiers touchés, types créés) avant d'écrire.
4. Implémente : service de domaine → adaptateur réseau → UI.
5. Explique comment tester à plusieurs clients (critères d'acceptation du jalon).
6. Mets à jour la doc (cases de la roadmap, ✅/🔍, nouvelles décisions → ADR).
7. Commite l'unité de travail (code + doc) en un seul commit Conventional Commits.

## Compilation et tests

- Le projet s'ouvre et se compile dans l'**éditeur S&Box** (hotload). Les erreurs de compilation apparaissent dans la console de l'éditeur.
- **`sbox-cli`** (livré avec le moteur : `<engine>/bin/managed/sbox-cli.exe`, `<engine>` = variable d'environnement utilisateur `FACEPUNCH_ENGINE`) pilote l'éditeur ouvert. Instructions complètes : `sbox-cli --skill sbox-cli`. À lancer depuis la racine du projet :
  - `sbox-cli --call editor_status` : compilation en cours, succès, nombre d'erreurs ; `compile_status` pour le détail.
  - Scènes, prefabs, assets : passer par les outils de l'éditeur (`search_tools`), pas par l'édition à la main des `.scene`.
  - `play_start` / `run_csharp` / `read_console` / `play_stop` pour vérifier un comportement en jeu.
- Ne jamais écrire le chemin du moteur en dur dans les fichiers du projet (il dépend de la machine).
- 🔍 À compléter en M0 : lancement d'un serveur dédié local, test multi-instances.
- Pour ce que l'éditeur seul ne peut pas valider (plusieurs clients, serveur dédié), donne à l'utilisateur une checklist précise.

## À ne pas faire

- Ne pas faire confiance à une valeur envoyée par le client (ID, montant, position) sans la recouper avec l'état serveur.
- Ne pas ajouter de dépendance HL2 dans `Framework/`.
- Ne pas renommer un ID de contenu publié (les sauvegardes y font référence).
- Ne pas mettre d'informations privées dans le scoreboard, le nametag ou un `[Sync]`.
- Ne pas monétiser de contenu Half-Life (voir `docs/10-risques-questions.md` R1).
