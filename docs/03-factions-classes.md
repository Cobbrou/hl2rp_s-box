# 03 — Factions, classes, rangs et groupes

## 1. Vocabulaire du système

Quatre notions distinctes, à ne pas mélanger dans le code :

| Notion | Définition | Exemple | Cardinalité |
|---|---|---|---|
| **Faction** | Appartenance principale d'un personnage, qui définit ses droits de base, son modèle, son HUD et son chat radio | Protection Civile | 1 par personnage |
| **Classe** | Spécialisation à l'intérieur d'une faction | PC → Médecin (HELIX) | 0 ou 1 par personnage |
| **Rang** | Niveau hiérarchique ordonné dans une faction | PC → i3 | 0 ou 1 par personnage |
| **Groupe** | Organisation créée par les joueurs, non officielle, souvent secrète | Cellule de résistance « Lambda-7 » | 0 à n par personnage |

**Règle clé :** la Résistance **n'est pas une faction**. Un résistant est un **citoyen** (faction Citoyens) membre d'un **groupe** secret. Rien dans son HUD, son nom ou le scoreboard ne doit le trahir. C'est la décision anti-métagaming la plus importante du projet.

## 2. Factions de base

### 2.1 Citoyens — *ouverte*
- Faction par défaut, sans whitelist.
- Reçoit un CID à la création (numéro unique à 5 chiffres, généré côté serveur). **Implémenté en M1** par `CidSystem` (schema) :
  - Numéro aléatoire de 10000 à 99999 dans `Data["hl2.cid"]`, jamais réutilisé, même après suppression.
  - Attribué aux factions marquées du tag `hl2.cid` (`FactionDefinition.Tags`) : à la création, après un `/setfaction` vers une telle faction, ou au premier chargement d'un personnage plus ancien.
  - Le joueur reçoit son numéro par notification. Log `hl2.cid.issued`.
  - L'item CID (carte) viendra en M4.
- Classes possibles (optionnelles, attribuées en RP) : aucune au départ. Les métiers passent par l'UTC ou par des **licences**.
- Boucle de jeu : ration → travail → échanges → logement → (contrebande / résistance).

### 2.2 UTC (Union des Travailleurs Civils) — *whitelist légère*
- Citoyens loyaux employés par l'Union. Ils gardent leur CID.
- Classes : **Commerce** (gère une boutique et commande du stock), **Médical** (soins, accès à du matériel médical), **Maintenance** (réparations, accès techniques), **Administration** (bureaux, délivrance de licences).
- Rangs : Employé → Superviseur → Directeur.
- Peut être rejointe en RP : un Directeur UTC peut promouvoir un citoyen sans intervention du staff (permission déléguée).

### 2.3 Protection Civile (PC) — *whitelist*
- Police humaine du Combine. Modèle masqué, voix filtrée, HUD de visière (voir `07-ui-ux.md`).
- **Nom d'unité généré** selon un format configurable, par exemple `C45.i4.UNION-312`. Le personnage garde en interne son identité civile, que les autres joueurs ne voient pas.
- Rangs (ordre croissant, configurable dans le schema) :

| Code | Nom | Pouvoirs typiques |
|---|---|---|
| RCT | Recrue | Patrouille accompagnée, pas d'arme létale |
| i5 → i1 | Unités 05 à 01 | Patrouille, contrôles, menottes, datafile en lecture et ajout de notes |
| OfC | Officier | Commande d'escouade, modifie les PL |
| EpU | Unité d'élite | Accès armurerie avancée, interrogatoires |
| DvL | Chef de division | Promotions jusqu'à i1, gestion de division |
| SeC | Commandant de secteur | Change le niveau d'alerte urbaine, promotions jusqu'à DvL |

- Divisions (classes) : **UNION** (patrouille), **HELIX** (médical), **GRID** (technique : verrous, caméras, champs de force), **JURY** (judiciaire et interrogatoires).
- Chaque permission est liée à un rang minimum dans la configuration, jamais codée en dur.
- **Promotions en RP** *(M5.5)* : `/promote [joueur]` et `/demote [joueur]` (sans argument : la personne regardée à 3 m), d'un rang à la fois, au sein de sa faction. L'autorité vient uniquement de `RankDefinition.CanPromoteUpToOrder` du rang de l'émetteur (ici DvL → jusqu'à i1, SeC → jusqu'à DvL) : la cible doit être strictement subalterne, une promotion ne dépasse pas cette limite, une rétrogradation ne vise qu'un rang compris dans cette limite. Règles pures dans `RankPromotion` (testées), application par `CharacterService.ChangeRankInCharacter`, logs `character.rank.promoted` / `character.rank.demoted`. Une faction sans rang à `CanPromoteUpToOrder ≥ 0` ne peut promouvoir qu'à travers le staff (`/setrank`).

### 2.4 Unité transhumaine (OTA) — *whitelist stricte, slots limités*
- Soldats Overwatch. Activée surtout pendant les niveaux d'alerte élevés ou les events.
- Slots limités par configuration (ex. 0 en Stabilité civile, 4 en Jugement autonome).
- Classes : Soldat, Garde de prison (Nova Prospekt), Élite.
- Pas de dialogue RP élaboré : voix radio Overwatch et comportement militaire.

### 2.5 Administration civile — *whitelist, 1 à 3 slots*
- L'Administrateur de la Cité et son cabinet. Humains collaborateurs.
- Pouvoirs : broadcasts sur les écrans de la Cité, décisions politiques (rations doublées, couvre-feu), budget de l'UTC.
- Rôle très RP, pas de combat.

### 2.6 Vortigaunts — *whitelist*
- Deux états, gérés comme une **donnée du personnage** et non comme deux factions : `Asservi` (bio-entraves, travaux forcés, langage limité) et `Libre` (outlands, résistance).
- Capacités « vortales » (soin, décharge) limitées par cooldown et désactivées par les entraves.
- Langue : messages IC transformés en vortigese pour les non-Vortigaunts, sauf pour les personnages qui ont appris à les comprendre (à décider).

### 2.7 Staff — *hors RP*
- Pas une faction RP. Mode **Observateur** activable par permission : invisible, noclip, pas de collisions, hors du scoreboard RP.
- Le staff peut aussi jouer un personnage normal. Le mode observateur est une surcouche temporaire.

## 3. Whitelists

- Une whitelist est stockée **par compte** (SteamID) et par faction. Exemple : `{ steamId, faction: "cp", grantedBy, grantedAt, note }`.
- Une whitelist peut être retirée. Les personnages existants de cette faction sont alors verrouillés (non jouables), pas supprimés.
- Nombre de personnages par compte : configurable (ex. 3 slots, dont 1 maximum par faction whitelistée).

## 4. Groupes (organisations joueurs)

- Créés par un joueur via un objet ou une commande (coût, conditions configurables).
- Données : nom, description, membres, rôles internes (Chef, Membre, Recrue), coffre partagé optionnel, fréquence radio privée optionnelle.
- Visibilité : **la liste des membres n'est connue que des membres**. Jamais diffusée à tous les clients.
- Usages : cellules de résistance, gangs, commerces UTC à plusieurs, sectes.

## 5. Changement de faction en cours de partie

Exemples : un citoyen recruté dans la PC, une unité PC démasquée et rétrogradée.

- Option A (recommandée) : **nouveau personnage**. La recrue PC est un nouveau personnage lié narrativement à l'ancien. C'est simple et sans fuite d'information.
- Option B : **transfert** du même personnage (même inventaire, nouvelle faction). C'est plus immersif, mais il faut gérer le CID, le nom d'unité, les items de faction et les accès.
- À décider (voir `10-risques-questions.md`). L'architecture doit permettre B même si on livre A d'abord.
