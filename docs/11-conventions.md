# 11 — Conventions de développement

## 1. Langues
- **Code** (identifiants, noms de fichiers, commits) : **anglais**.
- **Commentaires XML de documentation** (`///`) : anglais (cohérence avec l'API S&Box).
- **Commentaires explicatifs ponctuels** : français ou anglais, au choix, mais cohérents dans un même fichier.
- **Documentation du projet** (`docs/`) : **français**.
- **Texte visible par le joueur** : jamais en dur. Toujours une clé de localisation (`#ui.inventory.title`), avec des valeurs dans des ressources `Assets/localization/*.lang` (voir §8).

## 2. Style C#
- Style S&Box / Facepunch : tabulations, accolades sur une nouvelle ligne, espaces dans les parenthèses d'appel (`Foo( bar )`). Suivre le `.editorconfig` du projet s'il existe.
- `PascalCase` pour les types, méthodes et propriétés ; `camelCase` pour les variables locales ; `_camelCase` interdit (convention S&Box : pas de préfixe).
- Un type public par fichier ; le nom du fichier est le nom du type.
- Composants : `sealed` par défaut, sauf s'ils sont conçus pour être hérités.
- Pas d'état `static` mutable (problèmes de hotload et de multi-scène). Les services vivent sur `NexusServer`.
- `async` / `await` pour la persistance et le HTTP. Jamais de `.Result` ni de `.Wait()`.
- Nullabilité explicite (`?`) sur les références qui peuvent être nulles. Le `.csproj` généré par l'éditeur désactive les annotations (`<Nullable>disable</Nullable>`). Tout fichier qui utilise `?` sur une référence commence donc par `#nullable enable`.

## 3. Modèle obligatoire pour une méthode `[Rpc.Host]`

```csharp
[Rpc.Host]
public void RequestDropItem( Guid itemId )
{
	var ctx = NexusServer.Current.Resolve( Rpc.Caller );      // compte + personnage
	if ( ctx is null || !ctx.HasCharacter ) return;
	if ( !ctx.RateLimit( "inventory", 10, 1f ) ) return;      // 10 par seconde
	if ( ctx.Character.IsRestrained ) { ctx.Notify( "#err.restrained" ); return; }

	var result = InventoryService.TryDrop( ctx.Character, itemId );
	if ( !result.Ok ) { ctx.Notify( result.ErrorKey ); return; }
	// La réplication est faite par le service (RPC ciblé / Sync FromHost).
}
```

Aucune logique métier dans la méthode RPC : elle **résout, filtre, délègue**.

## 4. Git
- Branches : pour l'instant, on travaille directement sur `main` (pas de branche `dev`). Plus tard : `main` (stable), `dev` (intégration), `feat/<sujet>`, `fix/<sujet>`.
- Commits au format **Conventional Commits** : `feat(inventory): add grid placement validation`, `fix(chat): whisper range not applied`, `docs: update roadmap M2`.
- **Une unité de travail = un commit** : une feature, un correctif, un refactor ou une mise à jour de doc indépendante donne chacun son propre commit. Un commit qui ajoute une feature contient aussi la doc mise à jour pour elle. On ne mélange pas deux sujets dans un commit, et on ne découpe pas une feature en commits qui ne compilent pas.
- **Claude Code crée les commits automatiquement**, sans demander, dès qu'une unité de travail est terminée et compile. Le **push** vers GitHub reste soumis à la demande de l'utilisateur.
- Une PR = une fonctionnalité cohérente + la mise à jour de la doc concernée + les critères testés décrits.

## 5. Tests
- **Logique de domaine** (C# pur) : tests unitaires MSTest dans `UnitTests/` ✅ (projet généré par l'éditeur, voir `docs/tests/README.md`). Tout nouveau service pur (parser, validateur, calcul) arrive avec ses tests.
- **Multijoueur** : plusieurs instances locales via « Join via new instance » ✅ (page « Testing Multiplayer ») ; serveur dédié local via `sbox-server.exe` ✅ (`docs/tests/serveur-dedie.md`). Tout changement réseau, JSON ou d'API .NET est vérifié en lançant le dédié (sa compilation est plus stricte que celle de l'éditeur). Chaque jalon a des critères d'acceptation multi-clients (`09-roadmap.md`).
- **Checklist manuelle de non-régression** : `docs/tests/non-regression.md`, un bloc par jalon, avec un tableau de suivi des passages.

## 6. Documentation vivante
- Toute décision structurante = un **ADR** dans `docs/adr/` (numéroté, statut, contexte, décision, conséquences).
- Si une implémentation diverge de la doc, **mettre à jour la doc dans la même PR**.
- Les API S&Box non vérifiées sont marquées 🔍 dans la doc. Une fois vérifiées, remplacer par ✅ ou corriger.

## 7. Contenu
- IDs de contenu : `<espace>.<nom>` en minuscules, avec underscores : `hl2.water`, `hl2.cp_baton`, `nexus.test_box`.
- Un ID publié n'est **jamais renommé** (les sauvegardes y font référence). Pour remplacer un ID, on crée une migration.

## 8. Localisation (vérifié avec le moteur 26.12.01 ✅)
- Les textes sont des ressources **`.lang`** (type d'asset « Language ») dans `Assets/localization/`, un fichier par domaine : `ui.lang`, `err.lang`, puis `chat.lang`, `item.lang`…
- Format : `@prefix` commun, puis une entrée par clé avec **toutes les langues côte à côte**. Toujours remplir `fr` **et** `en` : quand la langue du joueur manque, le moteur retombe sur l'anglais.

```json
{
  "@prefix": "ui",
  "menu.play": { "fr": "Jouer", "en": "Play" }
}
```

- Utilisation : `#ui.menu.play` dans un texte Razor, `Language.GetPhrase( "ui.menu.play", data )` en C# (variables `{Name}` via le dictionnaire `data`).
- **Où traduire** : un texte envoyé à un joueur part en **clé + arguments** et le **client** le traduit (`ctx.Notify`, flux de la visière PC). Un argument qui commence par `#` est lui-même une clé, traduite chez le client. Exceptions, traduites **sur l'hôte** dans sa langue : le texte stocké dans un document en jeu (entrées système des dossiers Combine), le texte IC prononcé (répliques `/v`) et le corps des fiches d'inspection (`ShowInspect`).
- Les `.lang` sont recompilés dès qu'ils changent (`.lang_c`), mais la table des phrases de l'éditeur **n'est pas toujours rechargée à chaud** (constaté en 26.12.01 : les nouvelles clés restent affichées brutes jusqu'au redémarrage de l'éditeur). L'ancien format (`Localization/<langue>/*.json` à la racine) n'est **pas** rechargé à chaud et n'est pas utilisé.
