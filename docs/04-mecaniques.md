# 04 — Mécaniques de jeu

Chaque système a une **priorité** :
- **P0** : MVP, indispensable pour une session jouable.
- **P1** : version 1.0 publique.
- **P2** : plus tard, ou si la communauté le demande.

Chaque section précise si le système appartient au **Framework** (générique) ou au **Schema** (spécifique HL2). Voir `05-architecture.md`.

---

## 1. Personnages — Framework — P0

### 1.1 Création
- Champs : **nom** (validé : longueur, caractères, unicité), **description physique** (texte de 20 à 512 caractères, visible quand on regarde quelqu'un), **modèle** (liste fournie par la faction), **âge apparent**, **taille** (cosmétique), **historique** (texte libre optionnel, lisible par le staff).
- La faction est choisie parmi celles autorisées pour le compte (whitelists).
- Le schema peut ajouter des étapes. Exemple HL2 : génération du CID, choix de la Cité d'origine (cosmétique).

### 1.2 Sélection et chargement
- Menu principal : liste des personnages du compte, avec bouton créer, jouer et supprimer (suppression avec confirmation et délai de grâce, par exemple restauration possible pendant 7 jours).
- Charger un personnage = instancier le pawn du joueur, appliquer le modèle et la faction, charger l'inventaire et téléporter au dernier emplacement connu (ou au spawn de la faction : `SpawnPoint` tagué, ex. gare pour les citoyens, Nexus pour la PC).
- **Équipement de départ** (M5.5) : au premier chargement, le personnage reçoit le kit de sa faction (ex. PC : matraque électrique, menottes, radio) et celui de sa classe (ex. `helix` : kits médicaux). Chaque kit n'est remis qu'une fois, y compris après un changement de faction ou de classe par le staff.

### 1.3 Mort et blessures (voir aussi §9)
- La mort n'est **pas** un permakill par défaut. Le personnage réapparaît après un délai, perd éventuellement une partie de son inventaire (configurable) et oublie les circonstances de sa mort (règle RP affichée).
- **PK (permakill)** : action staff uniquement. Le personnage est archivé (non jouable) et son historique conservé.
- **Implémenté en M5.5** (`DeathService`, section `death` de `config.json`) :
  - À `0 PV`, le personnage meurt : `NexusPawn.IsDead` (`[Sync( FromHost )]`, public : tout le monde voit le corps), arme rangée, menottes / inconscience / escorte levées, interactions et fenêtres fermées. Chaque machine affiche un **ragdoll local** du corps. Un mort est incapacité (`IsIncapacitated`) : il ne peut ni agir, ni parler en IC (OOC, LOOC, MP et staff restent ouverts), ni utiliser la voix de proximité.
  - **Perte d'items (Q5)** : par défaut, les **armes** et les items marqués `illegal` tombent au sol autour du corps (`death.dropWeapons`, `death.dropFlags`, `death.dropAll`). Un item marqué `keep_on_death` ne tombe jamais, un item `drop_on_death` tombe toujours, et le schema peut trancher item par item (`ICombatHooks.ShouldDropOnDeath`). Un sac qui tombe garde son contenu. Chaque item tombé est journalisé (`item.death_drop`).
  - **Écran de mort** (`DeathScreen`) : rappel de la règle **NLR**, compte à rebours (`death.respawnSeconds`, 30 s), puis « Appuyez sur [Saut] pour réapparaître » ; réapparition automatique après `death.autoRespawnSeconds` (180 s, 0 = jamais). Le délai est revérifié par l'hôte.
  - **Réapparition** à un point de spawn avec `death.respawnHealth` PV (100). Pendant la mort, le retour au menu et le changement de personnage sont refusés (sinon on contournerait le délai). Une déconnexion pendant la mort fait revenir le personnage vivant, au spawn, à la connexion suivante.
  - Corps fouillable sans consentement (« Fouiller le corps », schema) jusqu'à la réapparition. Logs `combat.death` (cause, tueur, position, nombre d'items tombés) et `combat.respawn`.
  - Staff : `/slay`, `/revive` (sur place) et `/pk <joueur> <raison>` (`status: archived`, `archivedAt`, `archiveReason`, log `admin.character.pk`). Le nom d'un personnage archivé reste réservé.

### 1.4 Reconnaissance — P0
- On ne voit **pas** le nom d'un personnage qu'on ne connaît pas. À la place, on voit un extrait de sa description (« Un homme maigre aux cheveux gris… »).
- Commande ou interaction « Se présenter » : la cible apprend le nom que l'on donne. Un faux nom est autorisé, et c'est voulu.
- La reconnaissance est stockée **par personnage** (liste des personnages connus, avec le nom sous lequel ils sont connus).
- Exceptions configurables : les membres d'une même faction se connaissent (ex. la PC voit les noms d'unités entre collègues).
- **Implémenté en M1** :
  - `/introduce [nom]` vise la personne regardée à 3 m au plus. La cible est choisie par l'hôte. Sans argument, on donne son vrai nom.
  - L'étiquette sous le réticule affiche le nom connu, sinon un extrait de la description.
  - Option de faction `MembersRecognizeEachOther` (activée pour `hl2.cp`).
  - Les noms d'unités viendront en M5. En attendant, les collègues voient le nom du personnage.
  - **M5.5** : `/introduceall [nom]` (`/introall`) présente le personnage à tous ceux à portée de voix (`Characters.IntroduceAllRange`, 400 u comme le chat IC, positions lues sur l'hôte ; les observateurs staff sont ignorés). Ceux qui connaissent déjà ce nom ne reçoivent rien.

---

## 2. Communication — Framework (+ extensions Schema) — P0

### 2.1 Classes de chat
| Commande | Portée | Description |
|---|---|---|
| (défaut) | 10 m | Parler en IC |
| `/y` | 25 m | Crier |
| `/w` | 3 m | Chuchoter |
| `/me` | 10 m | Action à la troisième personne |
| `/it` | 10 m | Description d'environnement |
| `/roll [n]` | 10 m | Jet de dé (résultat calculé côté serveur) |
| `//` ou `/ooc` | Global | Hors RP global (désactivable, avec cooldown) |
| `.//` ou `/looc` | 10 m | Hors RP local |
| `/pm <joueur>` | Privé | Message privé OOC |
| `/a` | Staff | Canal staff |
| `/event <texte>` | Global | Narration d'événement du staff, non signée (M5.5, `nexus.admin.event`) |

- Les portées sont des **valeurs de config**. Chaque classe de chat est un objet enregistré dans un registre, et le schema peut en ajouter.
- Le nom affiché dans le chat dépend de la reconnaissance (§1.4).
- Le serveur calcule les destinataires. Un client ne reçoit **jamais** un message qu'il n'est pas censé entendre.
- **Implémenté en M2** :
  - Portées par défaut en unités monde (≈ 40 par mètre) : IC, `/me`, `/it`, `/roll` et LOOC 400 ; `/y` 1000 ; `/w` 120. Modifiables par classe dans `config.json` (`chat.ranges`), comme les cooldowns (`chat.cooldowns`, OOC : 10 s) et les classes fermées (`chat.disabled`).
  - `/roll [faces]` : 100 faces par défaut, de 2 à 1000.
  - `/a` (ou `/staff`) demande `nexus.chat.staff` pour écrire et pour lire.
  - IC, `/y`, `/w`, `/me`, `/it`, `/roll` et LOOC demandent un personnage joué ; OOC, MP et staff fonctionnent aussi depuis le menu des personnages.
  - Le nom affiché est celui que le lecteur connaît, sinon un extrait de la description (48 caractères). L'OOC, le LOOC, les MP et le staff affichent le nom Steam.

### 2.2 Extensions Schema HL2
| Commande | Qui | Description |
|---|---|---|
| `/r <msg>` | Porteurs d'une radio | Radio sur la fréquence réglée sur l'item radio |
| `/dispatch <msg>` | PC rang élevé, staff | Annonce Overwatch à toute la Cité, avec voix synthétique |
| `/broadcast <msg>` | Administration | Breencast sur les écrans |
| `/request <msg>` | Citoyens près d'un terminal | Requête envoyée à la PC (apparaît dans leur HUD) |
| `/v <phrase>` | PC / OTA | Joue une réplique vocale filtrée à partir d'une liste de phrases prédéfinies |

### 2.3 Voix
- Voix de proximité native. Le filtre radio et le masque PC s'appliquent comme effets audio.
- **Implémenté en M2** : `ProximityVoice` sur le prefab du joueur. Push-to-talk sur `V` (action `Voice` ; le joueur peut passer en micro ouvert dans ses préférences S&Box), son en 3D à la position du pawn, atténué jusqu'au silence à 1,2 × la portée (`chat.voiceRange`, 600 unités ≈ 15 m par défaut), synchronisation labiale du modèle. Personne n'entend un joueur au menu des personnages ni un staff en observateur.
- Indicateur « en train d'écrire / de parler » au-dessus de la tête (P1).

---

## 3. Inventaire et items — Framework — P0

### 3.1 Inventaire
- **Grille** à la Helix : l'inventaire a une largeur et une hauteur, et chaque item occupe `w × h` cases.
- Inventaire principal du personnage (taille de base configurable, par ex. 6×4) et inventaires secondaires : sacs (items qui contiennent un inventaire), conteneurs du monde (casiers, caisses), coffres de groupe.
- Glisser-déposer entre inventaires, rotation optionnelle (P2).
- Toutes les opérations (déplacer, jeter, utiliser, donner) passent par une **requête au serveur**, qui valide puis réplique.

### 3.2 Définition des items (données, pas code)
- Une **définition d'item** = ressource éditable (ID unique, nom, description, modèle, taille, catégorie, empilable ou non, poids optionnel, prix de base, **classe de comportement**).
- Une **instance d'item** = ID d'instance, ID de définition et un **dictionnaire de données** propre à l'instance (munitions restantes, numéro de CID, texte d'une note, fréquence radio, durabilité).

### 3.3 Classes de comportement (bases d'items)
| Base | Exemples | Actions |
|---|---|---|
| `Consumable` | Eau, barre nutritive, médicament | Utiliser (effet + destruction) |
| `Weapon` | Pistolet USP, matraque | Équiper / ranger, munitions dans les données de l'instance |
| `Ammo` | Chargeur 9 mm | Recharger l'arme équipée |
| `Outfit` | Uniforme UTC, tenue de résistant | Équiper (change le modèle ou les bodygroups) |
| `Container` | Sac, valise | Ouvrir (inventaire imbriqué) |
| `Readable` | Note, livre, journal | Lire / écrire |
| `Card` | CID, badge UTC | Montrer, utilisé par les terminaux et les verrous |
| `Tool` | Pied-de-biche, crochet, radio | Action contextuelle sur une entité visée |
| `Junk` | Débris, matériaux | Craft, revente |

- Le schema ajoute ses propres bases si besoin (ex. `RationPackage` : à l'ouverture, génère son contenu).

### 3.4 Items au sol
- Jeter un item crée un objet physique dans le monde qui porte l'instance (les données sont conservées).
- Nettoyage automatique des items au sol après un délai configurable, sauf pour les items marqués persistants par le staff.

---

## 4. Identité et Combine (Schema HL2) — P0 / P1

### 4.1 CID — P0
- Item `Card` généré à la création d'un citoyen. Données : numéro, nom déclaré, date d'émission.
- Peut être **perdu, volé, falsifié** (P1 : un faux CID porte un numéro qui ne correspond pas au datafile).
- Utilisé par : distributeurs de rations, verrous Combine, terminaux, contrôles PC (« Montrer son CID » ouvre une fenêtre chez la cible).

### 4.2 Datafile (dossier Combine) — P0 en version simple, P1 en version complète
- Un dossier par CID, consultable via un terminal Combine ou le HUD PC (portée et rang minimum configurables).
- Contenu : identité, statut civique, **points de loyauté**, historique d'entrées horodatées (notes, infractions, récompenses, auteur = nom d'unité), BOL actif, logement attribué.
- Le serveur seul détient le datafile. Les clients autorisés reçoivent une **copie à la demande**, jamais une diffusion globale.

### 4.3 Points de loyauté et statut civique — P1
- Les PL sont modifiés par la PC (selon le rang), par l'UTC (bonus de travail) et par des événements automatiques (absence à la ration, infraction détectée).
- Le statut est **dérivé** des PL et des drapeaux (BOL, anticitoyen) :

| Statut | Condition (exemple) | Effets |
|---|---|---|
| Anticitoyen | Drapeau posé par la PC | Arrestation autorisée à vue, plus de ration |
| Suspect | PL < 0 | Ration réduite, contrôles fréquents |
| Citoyen | 0 ≤ PL < 50 | Standard |
| Loyaliste | 50 ≤ PL < 150 | Ration améliorée, accès à des commerces |
| Collaborateur reconnu | PL ≥ 150 | Accès UTC facilité, logement meilleur |

Les seuils et les effets sont dans la configuration.

### 4.4 Rations — P0
- **Distributeur de rations** (entité de la map) : on insère son CID, le serveur vérifie le cooldown (ex. 1 ration toutes les 2 h de jeu réel, configurable) et le statut, puis délivre un `RationPackage`.
- Le contenu dépend du statut (eau, barre nutritive, jetons ; plus pour les loyalistes).
- Les rations sont la principale source de jetons au début. Elles créent les files d'attente et les contrôles, donc du RP naturel.

### 4.5 Contraintes physiques — P0 / P1
- **Menotter / attacher** (P0) : il faut un item `Tool` de type menottes ou serflex ; action avec une durée (barre de progression) interruptible si la cible bouge. Une personne menottée ne peut ni utiliser d'items, ni courir, ni sauter.
- **Fouiller** (P0) : ouvre l'inventaire de la cible en lecture et confiscation. Uniquement sur une cible menottée ou consentante (demande d'accord).
- **Escorter / traîner** (P1) : la cible menottée suit le joueur qui l'escorte.
- **Assommer** (P1) : la matraque électrique en mode non létal fait tomber la cible inconsciente (ragdoll, puis réveil).

### 4.6 Technologies Combine — P1
| Élément | Fonctionnement |
|---|---|
| Verrou Combine | Porte liée à des règles (faction, rang min., liste de CID). Peut être forcé (outil + durée + alerte) |
| Champ de force | Laisse passer les autorisés, bloque les autres ; désactivable par GRID ou en event |
| Terminal Combine | UI : datafiles, BOL, niveau d'alerte, liste des unités actives |
| Terminal citoyen | `/request`, consultation de son propre statut |
| Caméra / scanner | Détecte les anticitoyens et les armes visibles dans un cône, puis envoie une alerte dans le HUD PC (P2) |
| Biosignal | La mort ou l'inconscience d'une unité PC alerte toutes les unités avec sa position approximative |

### 4.7 Niveau d'alerte urbaine — P1
Voir `02-lore-setting.md` §3. Variable globale du schema, modifiable par rang ou permission, avec effets configurables (sons, message HUD, slots OTA, règles de couvre-feu).

---

## 5. Économie — Framework (monnaie, vendeurs) + Schema (UTC, licences) — P0 / P1

### 5.1 Monnaie — P0
- **Jetons** : nombre entier, stocké sur le personnage (porte-monnaie) **et** possiblement sous forme d'item (liasse de jetons) pour permettre le vol et les échanges physiques. Décision recommandée : porte-monnaie numérique plus possibilité de « sortir » des jetons en item.
- Tout transfert passe par le serveur et est **journalisé**.

### 5.2 Sources et puits de jetons
| Sources | Puits |
|---|---|
| Rations | Achats chez les vendeurs |
| Salaire de faction (PC, UTC) toutes les N minutes | Loyer du logement (P1) |
| Cycles de travail (§5.4) | Licences UTC |
| Revente d'items et de matériaux | Amendes de la PC |
| Contrebande | Pots-de-vin (RP) |

- **Amendes de la PC** *(M5.5)* : `/fine <montant> <motif>` (alias `/amende`, permission `hl2.cp.fine`, rangs i5 et au-dessus) vise le citoyen regardé à 3,5 m au plus. Montant de 1 à `economy.maxFine` jetons (200 par défaut, 0 = désactivé), motif de 3 à 200 caractères, cible avec un CID et différente de l'agent. Si le citoyen ne peut pas payer la totalité, rien n'est prélevé (l'agent choisit un autre montant ou procède à l'arrestation). Les jetons sont **détruits** (puits), log `money.fine` (CID, agent, motif) ; une entrée `infraction` signée du nom d'unité est ajoutée au dossier. `FineService` (règles pures testées) + `FineSystem` (commande).

Objectif : l'économie doit rester **pauvre**. Un citoyen moyen ne doit jamais se sentir riche, c'est le ton HL2.

### 5.3 Vendeurs — P0
- PNJ ou terminal avec un stock (définitions d'items, prix d'achat et de vente, quantité limitée qui se réapprovisionne).
- Restrictions par faction, statut civique ou licence.
- Le staff configure les vendeurs en jeu (UI d'édition, P1).

### 5.4 Travail — P1
- Points de travail sur la map (usine, nettoyage, tri de colis). Mini-interaction simple (maintenir une touche, petit QTE) qui paie des jetons et éventuellement des PL.
- Cooldown et plafond par heure pour éviter le farm.

### 5.5 Commerce UTC — P1
- Une boutique UTC = un local (porte plus zone) et un vendeur géré par un joueur : il fixe ses prix et réapprovisionne en **commandant** du stock (coûte des jetons, livraison différée).
- **Licences** : items `Card` délivrés par l'UTC Administration (alimentation, médical, réparation…). Ils conditionnent l'accès aux catalogues de commande.

---

## 6. Propriété et logement — Framework (portes) + Schema (logement attribué) — P1

- **Portes** : chaque porte de la map peut être *publique*, *de faction* (règles de verrou), *achetable / louable* ou *attribuée*.
- **Logement attribué (HL2)** : l'Administration ou la PC attribue un appartement à un CID. Le citoyen reçoit une clé (item) ou un accès CID. La PC peut toujours entrer (perquisition).
- **Lien Logement ↔ Datafile** *(M5.5)* : `/doorassign` inscrit la porte (`DoorId`) dans `DatafileRecord.Housing` du citoyen et ajoute une entrée système `housing` ; `/doorunassign` ou la réattribution à un autre personnage efface le logement de l'ancien occupant (même hors ligne : le dossier est retrouvé par l'ID du personnage) avec une entrée de retrait. Le Framework expose `IDoorHooks.OnDoorAssigned` / `OnDoorUnassigned` (appelés après sauvegarde, une erreur de hook n'annule rien, log `door.hook_error`) ; le Schema les implémente dans `HousingDatafileSystem` (log `hl2.datafile.housing`). Un personnage sans CID (PC) n'a pas de dossier : rien n'est inscrit. Le logement s'affiche dans l'en-tête du dossier au terminal Combine.
- **Clés** : item `Tool` lié à un groupe de portes. Elles peuvent être copiées par un serrurier UTC.
- **Stockage** : conteneurs placés dans le logement (casier, armoire) avec inventaire persistant.

---

## 7. Résistance et contrebande — Schema — P1 / P2

- **Contrebande** : items marqués `illegal` (armes, tenues de résistance, littérature interdite). Les détenir est une infraction s'ils sont découverts à la fouille, scannés (P2) ou visibles (arme équipée).
- **Fréquences radio cachées** : les radios peuvent se régler sur n'importe quelle fréquence, et la PC dispose d'un scanner de fréquences (P2) pour écouter.
- **Craft** (P1) : établis (entités) et recettes définies en données (entrées, sorties, outil requis, temps, faction ou groupe requis). Exemples : réparer une arme, fabriquer un crochet, cuisiner.
- **Récupération en outlands** (P2) : points de fouille aléatoires qui donnent des matériaux, avec danger (PNJ headcrabs / zombies gérés par le staff ou par des spawns contrôlés).
- **Planques** : conteneurs cachés placés par les groupes.

---

## 8. Santé, combat et armes — Framework — P0 / P1

- **Armes baissées par défaut** (P0, mécanique clé de Helix) : un joueur doit *lever* son arme (touche dédiée, délai court) pour tirer. Une arme levée est visible et menaçante, ce qui crée du RP plutôt que du deathmatch.
- **Armes** (P0, implémenté en M5.5 pour la matraque et l'USP) : chaque arme est un item dont les paramètres fixent cadence, portée, dispersion, chargeur et sons. `R` recharge en consommant un chargeur compatible de l'inventaire. Le clic droit de la matraque levée **repousse** sans blesser (contrôle de foule, file d'attente). La matraque reste non létale : ses coups mènent à l'inconscience. Tout est vérifié par l'hôte ; le client ne fait qu'anticiper l'animation et le son.
- **Déplacements** (P0, M5.5) : on marche lentement (100) et on court peu longtemps : le sprint (210) et les sauts consomment une endurance qui se recharge au repos, et un joueur vidé reste essoufflé un moment. `Alt` fait marcher plus lentement encore. Pas de bunny hop ni de contrôle en l'air. Une chute de plus de ~5 m blesse, ~18 m tue (calcul sur l'hôte). Le balancement de vue se désactive dans les Options.
- **Points de vie** standards (P0), **blessures localisées** (P2 : une jambe touchée fait boiter, un bras touché fait trembler la visée).
- **Saignement** (P1) : il s'arrête avec un bandage. L'**inconscience** (P1) précède la mort sous un seuil de PV, ce qui permet secours et arrestations.
- **Soins** (P0) : items consommables (kit de soin, fiole) ; l'UTC Médical et la PC HELIX ont des soins plus efficaces.
- **Faim et soif** (P2, **désactivées par défaut**) : modules optionnels. Leur intérêt RP (valoriser les rations) est réel, mais ils sont souvent vécus comme une corvée. À trancher en playtest.

---

## 9. Outils staff — Framework — P0 / P1

Voir `08-administration.md`. Pour le MVP (P0) : téléportation, noclip et observateur, spawn d'items, gestion des whitelists, kick et ban, consultation des logs, modification du personnage (nom, faction, rang, inventaire).

---

## 10. Immersion — Schema — P1 / P2

- **Breencasts** : écrans de la map qui affichent texte et vidéo ou image, pilotés par `/broadcast` ou par un planning automatique.
- **Annonces automatiques** d'Overwatch : messages ambiants aléatoires (« Rappel aux citoyens : … »).
- **Éclairage et sons d'alerte** liés au niveau d'alerte.
- **Notes et papiers** : écrire, signer, afficher sur un mur (P2).
- **Animations RP** : s'asseoir, mains en l'air, mains derrière la tête, s'agenouiller (P1, très demandé en HL2RP : « mains en l'air » lors des contrôles).
