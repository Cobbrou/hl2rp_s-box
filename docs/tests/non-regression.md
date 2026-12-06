# Checklist de non-régression multijoueur

À dérouler en fin de jalon et avant toute session publique, **à au moins 2 clients** (3 pour les points marqués 👥3). Notation : **A** = admin (owner dans `config.json`), **B** = joueur citoyen, **C** = joueur PC whitelisté.

Préparation :
- Serveur : dédié local (`serveur-dedie.md`) ou éditeur + « Join via new instance » (`README.md` §2) quand le point ne dépend pas du dédié.
- Vider ou sauvegarder `data/local/half_life_2_roleplay/` pour un test « premier démarrage ».
- Garder la console du serveur ouverte : chaque action importante doit y laisser une ligne `[type]`.

Reporter le résultat (date, version, ✅ / ❌ + remarque) dans le tableau en bas de page.

## M0 — Fondations
- [ ] Le serveur démarre : `[server.start] … Dedicated mode (persistent: True)` puis `Server started!`
- [ ] A et B rejoignent et se voient bouger ; caméra 1ʳᵉ / 3ᵉ personne avec `C`
- [ ] A fait `/goto B` puis `/bring B` ; B ne peut pas utiliser ces commandes (`err.` affiché)
- [ ] Arrêt propre puis relance : le compte de B est retrouvé (`account.login`, pas `account.created`)
- [ ] Aucun `anticheat.movement` pendant 10 min de jeu normal (course, sauts, échelles, chute, `/goto`, réapparition, escorte) ; un `/observer` vole sans alerte

## M1 — Personnages
- [ ] B crée deux personnages, joue l'un, se déconnecte, revient : position retrouvée
- [ ] B (non whitelisté) ne peut pas choisir la PC (faction grisée avec le motif)
- [ ] A fait `/whitelist add B hl2.cp` ; B peut alors créer un PC
- [ ] B et C se voient par la description ; après `/introduce`, chacun voit le nom de l'autre au bon pawn
- [ ] D, à portée de voix de B et C, fait `/introall` : B et C voient le nom de D ; un joueur plus loin que 400 u ou en observateur ne l'apprend pas
- [ ] Un citoyen reçoit un CID à la création (visible via « Montrer son CID »)
- [ ] Suppression d'un personnage puis restauration dans le délai de grâce

## M2 — Communication
- [ ] IC, `/y`, `/w`, `/me`, `/it`, OOC (`//`), LOOC, PM : chaque classe a sa portée et sa couleur
- [ ] `/w` à plus de 3 m n'est **pas reçu** (vérifier avec `net_debug 1` chez le joueur éloigné)
- [ ] `/roll` donne le même résultat chez tous
- [ ] Voix de proximité (`V`) : entendue de près, pas de loin
- [ ] Les noms en chat respectent la reconnaissance (inconnu = description courte)

## M3 — Items et inventaire
- [ ] `/giveitem B hl2.water` ; B voit l'item dans `I`, A ne reçoit jamais l'inventaire de B
- [ ] B donne un item à C (menu `E` → Donner) ; logs `item.*`
- [ ] Un sac contenant un item est jeté par B, ramassé par C : le contenu suit
- [ ] Le casier du monde garde ses items après redémarrage
- [ ] Arme levée / baissée visible par les autres
- [ ] Arme équipée : A voit le pistolet dans la main de B (3ᵉ personne), B voit son viewmodel avec les bras, sans le modèle du monde
- [ ] B tire à l'USP : A entend le tir et voit l'impact ; munitions décomptées dans le HUD de B ; un tir sur A retire des PV (log `combat.damage`)
- [ ] B appuie sur `R` : un chargeur disparaît de l'inventaire (log `item.consume`), le HUD repasse à 18, le tir est bloqué pendant le rechargement ; sans chargeur, message « aucun chargeur compatible »
- [ ] Déplacements : marche lente par défaut, `Maj` sprinte et vide la jauge d'endurance (bas gauche) ; vidé, B ne sprinte plus et ne saute plus jusqu'à la recharge ; `Alt` en marchant ralentit sans afficher les jetons, `Alt` immobile les affiche ; sauter en boucle ne fait pas prendre de vitesse
- [ ] Chute : B saute d'environ 4 m sans dégât, d'environ 10 m perd des PV (log `combat.damage`, cause `fall`) ; `/goto` ou réapparition en hauteur ne blesse pas ; A voit B tomber et la perte de PV est identique côté hôte
- [ ] Options → Balancement de la vue : désactivé, la caméra ne balance plus en marchant
- [ ] C (PC) frappe B à la matraque : B tombe inconscient après le nombre de coups configuré, sans mourir ; clic droit : B est repoussé (log `combat.shove`)
- [ ] Barre de progression annulée par `Échap` ou en s'éloignant

## M4 — Ville et économie
- [ ] B récupère sa ration au distributeur avec son CID ; second essai refusé avant la fin du cooldown
- [ ] B achète de l'eau chez le vendeur ; solde et stock mis à jour ; logs `money.*`
- [ ] Salaire de faction versé à l'intervalle configuré
- [ ] Appartement attribué (`/doorassign`) : s'ouvre pour l'occupant et la PC, pas pour un autre citoyen
- [ ] L'appartement attribué apparaît dans l'en-tête du dossier au terminal Combine, avec une entrée « Logement attribué » ; `/doorunassign` l'efface (entrée « Logement retiré »)

## M5 — Combine
- [ ] C (PC) reçoit un nom d'unité, voix filtrée et HUD visière avec séquence de boot
- [ ] C menotte B, le fouille, confisque une arme ; B ne peut plus utiliser son inventaire menotté
- [ ] C ajoute une note au datafile de B ; une autre unité la voit au terminal ; B (citoyen) ne la voit pas 👥3
- [ ] `/alert` change l'atmosphère et la bannière chez tous
- [ ] `/r` (radio) n'est reçu que par les porteurs de radio sur la fréquence ; `/dispatch`, `/request`, `/v`
- [ ] Verrou Combine et champ de force : passent pour la PC, bloquent un citoyen
- [ ] C verbalise B (`/fine 20 Détritus`) : 20 jetons retirés, entrée `infraction` signée de son nom d'unité au dossier, log `money.fine` ; refus si B n'a pas assez de jetons ou au-delà de `economy.maxFine`

## M5.5 — Finalisation MVP
- [ ] B tué : écran de mort avec rappel NLR, réapparition après le délai au spawn de sa faction, log `combat.death`
- [ ] Items perdus à la mort selon la config ; corps fouillable
- [ ] `/pk` archive le personnage
- [ ] A fait `/kick B`, puis `/ban B 10m test` : B ne peut plus revenir ; `/unban B` le rétablit
- [ ] `/charname`, `/chardesc`, `/event`, `/logs`, `/config get|set` ; panneau `F4`
- [ ] Un DvL fait `/promote` sur une recrue (rct → i5) puis `/demote` ; il ne peut ni promouvoir au-delà de i1 ni toucher un OfC ; un i5 n'a aucune autorité
- [ ] Une recrue PC spawne au point `spawn_cp` avec matraque, menottes et radio (une seule fois : pas de nouveau kit au rechargement)

## Suivi

| Date | Version (commit) | Serveur | Clients | Résultat | Remarques |
|---|---|---|---|---|---|
| 2026-12-06 | `33270e7` | dédié local 26.12.01 | 1 (éditeur) | M0 partiel ✅ | Démarrage dédié, connexion et `account.login` OK ; compte écrit dans `data/local/…/accounts/`. Clients autonomes impossibles sur un paquet local (voir `serveur-dedie.md` §3) |
