# 07 — UI / UX

Toute l'UI est en **Razor** (`PanelComponent`). Principes :
- **Diégétique quand c'est possible** : le HUD PC est une visière, les terminaux sont des écrans dans le monde ou des fenêtres stylisées « Combine ».
- **Minimaliste pour les citoyens** : pas de barre de vie permanente géante ; des informations contextuelles.
- **Clavier d'abord** : raccourcis pour tout ce qui sert souvent (inventaire, chat, lever l'arme, interaction).
- **Toutes les chaînes passent par la localisation** (clés `#ui.…`), avec le français par défaut.
- L'UI **n'applique jamais** de changement d'état elle-même. Elle envoie une requête et affiche le résultat répliqué.

## 1. Écrans et priorités

| Écran | Prio | Description |
|---|---|---|
| Menu principal | P0 | Fond animé (vue de la Cité, Citadelle). Liste des personnages, Créer, Jouer, Supprimer, Options, Règles du serveur. **Implémenté en M1 + refonte Helix Moderne** (`CharacterMenu`, `MenuCameraController`, `CharacterPreviewPanel`) : panneau latéral asymétrique en verre fumé laissant la droite ouverte sur la caméra de scène animée et l'aperçu 3D rotatif (`ScenePanel.RenderScene`), liste des personnages, Créer, Jouer, Supprimer avec confirmation, Restaurer, onglets **Options** (`UiPreferences` persistées via `Game.Cookies`) et **Règles & Raccourcis** |
| Création de personnage | P0 | Étapes : faction → modèle (aperçu 3D rotatif) → nom + description → (schema) récapitulatif CID. **Implémenté en M1 + refonte** : factions (refusées grisées avec le motif), sélection de modèle avec **aperçu 3D rotatif interactif** (`CharacterPreviewPanel`, glisser à la souris), nom, description, âge, taille, historique ; vérifications immédiates côté client (mêmes règles que l'hôte, qui revérifie). Reste à faire : récapitulatif CID avant validation |
| HUD citoyen | P0 | Coin bas : santé (seulement si blessé), jetons (sur demande), arme levée ou baissée, notifications. **Implémenté** (`CitizenHud` + `WeaponStatusHud`) : réticule central minimaliste réactif (objet interactif / arme levée), jauge de santé affichée **uniquement si blessé** avec libellé textuel d'état (Contusions / Blessé / Critique, jamais la couleur seule) + vignette critique, solde en jetons affiché brièvement à chaque variation ou en maintenant `Alt`, indicateur de voix de proximité (émission locale / masque + interlocuteurs audibles respectant la reconnaissance), et carte d'arme en bas à droite |
| Chatbox | P0 | Onglets IC / OOC / Radio / Staff, couleurs par classe de chat, historique, autocomplétion des commandes. **Implémenté en M2 + M5 + refonte** (`Chatbox`) : en bas à gauche, verre fumé, les 8 dernières lignes s'effacent après 12 s ; ouverte avec `Entrée` (IC) ou `U` (préfixe `// ` déjà tapé) ; onglets Tout / RP / HRP / Radio / Staff ; 100 lignes par onglet ; flèches haut/bas pour l'historique ; autocomplétion (`Tab`) ; taille de texte réglable (`13 / 15 / 18 px`) et mode contraste élevé via `UiPreferences` |
| Inventaire | P0 | Grille, glisser-déposer, infobulle (nom, description, données d'instance utiles), menu contextuel (utiliser, jeter, donner, examiner) ; double panneau pour conteneur ou fouille. **Implémenté en M3 + thème Helix Moderne** (`InventoryPanel`) : ouvert avec `I` ou automatiquement à l'ouverture d'un conteneur secondaire ; grille principale + grille secondaire côte à côte, glisser-déposer avec aperçu d'empreinte vert/rouge, empilement, infobulle au survol, menu contextuel au clic droit |
| Menu d'interaction | P0 | Viser une entité ou un joueur + touche E : roue ou liste d'actions contextuelles (se présenter, donner, menotter, fouiller, montrer son CID…). **Implémenté en M3 + thème Helix Moderne** (`InteractionMenu`) : touche `E`, sélection au clic ou `1–9`, `Échap` ferme ; exécute immédiatement s'il n'y a qu'une seule option ; affiche aussi la fenêtre d'examen de description complète |
| Barre de progression | P0 | Action longue (menotter, crocheter, travailler), annulable. **Implémenté en M3 + thème Helix Moderne** (`ActionProgressBar`) : pilotée par `InteractionService` côté hôte, annulée par `Échap` ou en bougeant trop loin |
| Écran « regarder quelqu'un » | P0 | Nom (si reconnu) ou extrait de description, sous le réticule ; touche pour la description complète. **Implémenté en M1/M3 + thème Helix Moderne** (`LookAtLabel`) : nom en gras si connu, sinon les 64 premiers caractères de la description en italique jusqu'à 6 m, plus nom et invite `[E]` pour les objets au sol, conteneurs et joueurs à portée |
| Scoreboard | P0 | Liste des joueurs **par nom OOC Steam** et ping. **Implémenté** (`Scoreboard`, touche `Tab` maintenue) : nom OOC Steam, ping en ms + libellé de qualité (`STABLE` / `MOYEN` / `ÉLEVÉ`), **aucune faction ni nom RP** pour empêcher le métagaming |
| Notifications | P0 | Toasts (succès, erreur, info). **Implémenté en M1 + thème Helix Moderne** : `NotificationToasts` (en haut à droite, 6 s, 5 au plus) ; style erreur si la clé commence par `err.` ; un argument qui est lui-même une clé (`#faction.…`) est traduit chez le client |
| Panneau vendeur | P0 | Liste achat / vente, prix, stock. **Implémenté en M4 + thème Helix Moderne** (`VendorPanel`) : onglets Acheter / Vendre, solde en jetons, stock temps réel, bouton désactivé si fonds insuffisants ou rupture ; fermé automatiquement si le joueur s'éloigne |
| HUD PC (visière) | P1 | Teinte, overlay de lignes, nom d'unité, niveau d'alerte, liste des unités actives avec état du biosignal, flux de `/request` et alertes, points de navigation. **Implémenté en M5 + refonte** (`CombineVisorHud`) : cadre cyan diégétique avec scanlines et vignette optique, séquence de boot Overwatch au spawn, désignation d'unité, horloge UTC, barre de biosignal local, niveau d'alerte, fréquence radio, compteur BOL, roster des unités actives (`ACTIF`/`FAIBLE`/`PERDU`), flux tactique et **waypoints 3D projetés à l'écran** (`PointToScreenNormal`) pour `/request`, perte de biosignal et effraction |
| Bannière d'alerte urbaine | P1 | **Implémenté** (`CityAlertBanner`) : annonce Overwatch temporaire visible par tous (citoyens et Combine) lors des transitions de statut socio-stable, plus bandeau discret persistant pour les citoyens dès que l'alerte dépasse *Stabilité civile* |
| Terminal Combine | P1 | Recherche par CID ; affichage du datafile, ajout d'entrée, modification des PL (selon le rang), gestion des BOL, niveau d'alerte. **Implémenté en M5 + finition CRT** (`CombineTerminalPanel`) : onglets Dossiers (recherche CID/nom, entrées numérotées `ENTRÉE 0001`, notes/infractions, PL, BOL/Anticitoyen, suppression staff), Avis BOL et Alerte & Unités |
| Terminal citoyen | P1 | Consultation de son propre statut, `/request`. **Implémenté en M5** (`CitizenTerminal`) : inspection de son propre CID, statut civique, PL et niveau d'alerte ; point relais pour `/request` |
| Écran Breencast | P1 | Rendu sur des écrans de la map (panneau 3D dans le monde) |
| Menu personnage (F1) | P1 | Infos sur son personnage, description modifiable, groupes, reconnaissances |
| Panneau admin | P0 minimal, P1 complet | Joueurs connectés, actions rapides, whitelists, logs filtrables, éditeur de vendeurs, outils d'event. **P0 implémenté en M5.5** (`AdminPanel`, touche `F4` = action `AdminPanel`) : onglet Joueurs (nom Steam, personnage réel et nom affiché, faction, rôle, ping, mort / observateur ; aller à, amener, ranimer, tuer, expulser et bannir avec motif obligatoire, durée et double clic de confirmation), onglet Logs (150 dernières entrées correspondant au filtre, `type:` pour filtrer par type), bouton Observateur. Ne s'ouvre qu'après réponse de l'hôte (`nexus.admin.panel`). Reste P1 : whitelists, inventaires, tickets, éditeurs |
| Panneau de groupe | P1 | Membres, rôles, invitations |
| Éditeur de notes / papiers | P2 | Écrire et lire des notes |
| Craft | P1 | Liste des recettes disponibles à l'établi, ingrédients manquants surlignés |

## 2. Identité visuelle (Helix Moderne)

- **Interface citoyenne & framework** : verre sombre translucide (`backdrop-filter: blur`), bordures fines sable/gris désaturés (`#c8b98a`), typographie sobre (`Poppins`) associée à des étiquettes techniques monospace (`Consolas`), rappel des dossiers bureaucratiques de l'Union.
- **Interface Combine** : bleu cyan (`#5fd0e8`) sur fond noir-bleu translucide, police monospace, scanlines subtiles (`linear-gradient` répété), numérotation systématique (« ENTRÉE 0042 »), séquence de boot de visière et waypoints 3D projetés.
- **Atmosphère visuelle & sonore (Schema)** (`Code/Schema/Atmosphere/`) : étalonnage froid et désaturé (`ColorAdjustments`), vignette, grain filmique, `DepthOfField` léger au menu et brouillard urbain (`Fog`) réagissant dynamiquement au niveau d'alerte urbaine et aux blessures ; ambiance industrielle procédurale via `SoundStream` réglable dans les Options client.
- **Interface staff** : neutre et fonctionnelle, clairement distincte (pour éviter de la confondre avec du contenu RP sur les captures).

## 3. Raccourcis par défaut (proposition)

| Touche | Action |
|---|---|
| `Entrée` | Chat IC (`Y` reste libre : une action n'a qu'une touche) |
| `U` | Chat OOC |
| `Tab` (maintenu) | Scoreboard |
| `I` | Inventaire |
| `E` | Interagir |
| `B` (maintenu) | Lever ou baisser l'arme |
| `F1` | Menu personnage |
| `F3` | Animations RP |
| `F4` | Panneau admin (si permission) |

## 4. Accessibilité

- Taille du texte de chat réglable, option de contraste.
- Messages importants doublés d'un son (alerte, mention de son nom en chat).
- Aucune information transmise **uniquement** par la couleur (ex. statut civique : couleur **et** libellé).
