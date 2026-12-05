# 01 — Vision du projet

> Nom de code : **Nexus** (provisoire, à remplacer). Gamemode roleplay sérieux dans l'univers de Half-Life 2, développé sur S&Box (Source 2, C#).

## 1. Pitch

Le joueur incarne un habitant d'une Cité industrielle sous l'occupation du Cartel (le Combine). Il fait la queue pour sa ration, travaille pour l'Union, évite les contrôles de la Protection Civile… ou porte lui-même le masque. Le gamemode fournit **les outils du roleplay** (identité, communication, économie, autorité, contrebande). Les joueurs et le staff écrivent les histoires.

## 2. Références et ce qu'on en garde

| Référence | Ce qu'on reprend | Ce qu'on évite |
|---|---|---|
| **Clockwork HL2RP** (Cloud Sixteen) | L'ambiance « Combine oppressif », les terminaux, le datafile, les points de loyauté, la radio | Le code monolithique, les menus vieillissants |
| **Helix / NutScript** | La séparation **Framework / Schema / Plugins**, l'inventaire en grille, les items définis en données, la reconnaissance des personnages, les classes de chat | Les variables réseau ad hoc, la dépendance à la structure GMod |
| **DarkRP adapté HL2RP** | La simplicité d'accès, les métiers clairs, l'économie lisible | Le « RP de façade » (props, raids, money farming) |

## 3. Piliers de design

1. **Le RP passe avant la mécanique.** Une mécanique doit créer de l'interaction entre joueurs (contrôle d'identité, échange, négociation), jamais la remplacer.
2. **L'oppression doit se sentir sans être injouable.** Les citoyens subissent des contraintes (rations, couvre-feu, contrôles), mais ont toujours des leviers : travail, loyauté, contrebande, résistance.
3. **L'information est une ressource.** On ne voit pas le nom des inconnus, les dossiers sont réservés au Combine et les fréquences radio se découvrent en jeu. Le métagaming doit être structurellement difficile.
4. **Un framework générique, un schema HL2.** Le cœur (personnages, inventaire, chat, permissions, persistance) ne connaît pas Half-Life. Tout le contenu HL2 vit dans le schema, pour réutiliser le framework sur d'autres univers.
5. **Le serveur fait autorité.** Toute donnée qui a de la valeur (argent, items, dossiers, rangs) est validée et possédée par l'hôte. Aucun client n'est cru sur parole.
6. **Le staff a des outils d'événement de premier ordre.** Les meilleurs moments d'un serveur HL2RP sont des events. Les outils staff ne sont pas un ajout tardif.

## 4. Public cible

- Joueurs de HL2RP sur Garry's Mod qui cherchent une version moderne (Source 2, meilleure physique, meilleur rendu, UI moderne).
- Communautés RP francophones en priorité (UI en français dès le départ), avec localisation prévue (anglais en second).
- Taille de serveur visée : **32 à 64 joueurs** (à valider selon les limites S&Box, voir `10-risques-questions.md`).

## 5. Non-objectifs (pour la v1)

- Pas de PvE scénarisé ni de campagne : les PNJ servent de décor ou d'événement.
- Pas de « money farming » DarkRP (imprimantes, props payants, raids de base).
- Pas de multi-serveur partagé (une seule Cité par instance de base de données au départ).
- Pas de monétisation de l'univers Half-Life (voir les risques de propriété intellectuelle).

## 6. Définition du succès du MVP

Une session de 2 heures à 20 joueurs ou plus, sans intervention technique, où :

- des citoyens créent un personnage, récupèrent leur ration avec leur CID, travaillent et échangent ;
- la Protection Civile contrôle les identités, consulte et annote les dossiers, menotte et fouille ;
- un admin lance un événement (broadcast, alerte urbaine, spawn d'items) ;
- tout est encore là après un redémarrage du serveur.
