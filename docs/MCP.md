# SpokenMark • Recherche et connecteur MCP

## Utiliser la recherche sur ce PC

Ouvre **Recherche** dans SpokenMark, utilise **Ctrl + K** ou choisis **Recherche** dans le menu de la barre système. La vue ouvre le connecteur à la demande et le libère quand tu changes de vue ou masques la fenêtre. La recherche peut également fonctionner séparément via [SpokenMark-Search.exe](../README.md#installation). Aucune inscription et aucune clé d’API ne sont nécessaires pour ce mode local.

1. Double-clique sur une réunion pour lire la transcription. Pendant une capture, utilise **Actualiser** pour relire le brouillon. Les passages provisoires peuvent changer de place à la fusion du micro et des participants.
2. Choisis **Mots** pour exiger tous les mots dans un même passage, **Expression** pour retrouver les mots dans le même ordre, ou **Sens FR / EN** pour une reformulation française ou anglaise. Tape ta recherche et appuie sur Entrée. Les recherches portent sur les transcriptions finales disponibles, y compris celles réalisées avant l’installation.
3. Double-clique sur un résultat pour afficher le contexte. **Retour aux résultats** reprend la liste précédente. **Lecteur** ouvre le mixage à l’horodatage choisi, en pause. Clique sur **Lire** pour écouter. La capture doit être terminée.
4. **Annoter** ajoute une note horodatée à la réunion sélectionnée. **Notes** affiche les annotations. Les notes sont indépendantes de la transcription et sont conservées lors d’une nouvelle transcription.
5. Avec **Accès MCP**, coche les réunions à exclure puis clique sur **Appliquer**. Les prochaines requêtes les ignoreront. Pour annuler, décoche les réunions. Les enregistrements restent dans l’historique de SpokenMark.

![Exemple de recherche sur des données de démonstration](images/Apercu-MCP.png)

## Partage distant avec Claude et ChatGPT

**Avec une URL fixe, tu peux activer le partage automatique.** Sans cette option, chaque partage doit être démarré manuellement. Le serveur `stdio` et la recherche restent utilisables hors ligne. Une session distante est distincte. Elle nécessite Internet et un PC allumé. Le client distant lit les extraits demandés via Cloudflare. Une fois transmis, ces extraits peuvent rester dans les conversations du service, y compris après révocation.

![Fenêtre de partage sur données fictives](images/Partage.png)

### Première connexion avec une adresse fixe

1. Dans la barre système, ouvre **SpokenMark → Partage distant**. Tu peux aussi passer par **Réglages**. Clique sur **Configurer l’URL fixe**. La préparation se fait dans SpokenMark, sans console ni commande à saisir. Autorise Wrangler dans le navigateur avec ton compte **Workers Free**. L’assistant installe un relais vide, sans partager de réunion. Une fois l’adresse enregistrée, SpokenMark affiche **Partage arrêté**. L’adresse reste la même d’une session à l’autre.

   Si plusieurs comptes sont disponibles, choisis celui à utiliser dans SpokenMark. Si Cloudflare te demande de réserver un sous-domaine `workers.dev`, choisis un nom disponible sur la page proposée et clique sur **Continuer** dans SpokenMark. Tu peux annuler la configuration depuis cette fenêtre. L’annulation ne supprime pas un relais déjà publié.


2. Toutes les réunions accessibles sont déjà cochées. Décoche celles à garder privées pour cette session, puis clique sur **Partager**. Attends **Partage actif**. Le bouton **Copier** devient disponible une fois les paramètres OAuth vérifiés. Garde le partage actif pendant la connexion. Tu peux masquer sa fenêtre. Copie l’URL entière, avec `/mcp`, dans Claude ou ChatGPT. Remplace l’ancienne adresse temporaire une seule fois. Si le client interdit la modification, recrée son connecteur. Choisis **OAuth** et **inscription automatique (DCR)**. La portée est `meetings.read`.
3. Sur la page d’autorisation SpokenMark, vérifie le nom du service et l’adresse exacte. Copie le **code unique** de la fenêtre SpokenMark dans cette page puis autorise. Ne le colle jamais dans la conversation. Utilise le nouveau code pour le second service.

### Partage automatique

Dans **Partage distant**, active **Partage automatique** lorsque l’adresse fixe est configurée et le partage arrêté. La première activation ouvre l’accès immédiatement. Le réglage est enregistré dans ton profil Windows. Un ancien profil conserve le mode manuel tant que tu ne l’actives pas.



- **Accès en lecture seule** — les services autorisés peuvent lire toutes les transcriptions terminées, y compris les futures. La liste est recalculée à chaque requête. Le panneau affiché se rafraîchit toutes les 20 secondes. Une transcription en cours ou en échec reste exclue.
- **Exclusions** — clique sur **Accès MCP**, coche les réunions à masquer puis **Appliquer**. Les prochaines requêtes les ignoreront. Les cases décochées dans une ancienne session manuelle ne sont pas des exclusions permanentes. Les extraits déjà envoyés ne peuvent pas être rappelés.
- **Démarrage** — SpokenMark reprend le partage à l’ouverture de la session Windows, sans ouvrir de fenêtre. Le PC doit rester allumé, éveillé, connecté à Internet et SpokenMark doit tourner. L’icône bleue donne accès aux commandes.
- **Continuité** — la limite d’une heure est levée pour ce mode. Si le réseau se coupe, la passerelle réessaie après 5 secondes puis espace les tentatives jusqu’à 2 minutes. Un service peut demander une nouvelle autorisation OAuth. Le code à usage unique affiché dans SpokenMark est renouvelé chaque heure et après utilisation. Les jetons restent temporaires.
- **Arrêt** — le bouton **Arrêter le partage** ou la désactivation du mode automatique ferme la session et désactive la reprise aux prochains lancements. **Quitter SpokenMark** ferme la connexion tout en conservant la préférence de démarrage. Pour oublier aussi les services autorisés, arrête le partage puis rouvre **Partage distant** et choisis **Révoquer les accès**.

### Partage manuel pendant une heure

Avant une nouvelle session, SpokenMark coche toutes les réunions dont la transcription est terminée et accessible, y compris les nouvelles. Clique sur **Partager** pour ouvrir l’accès en lecture seule aux réunions cochées. La limite de 256 réunions concerne uniquement la sélection manuelle.

**Actualiser** conserve les cases décochées dans la fenêtre ouverte et coche les nouvelles réunions disponibles. **Tout décocher** permet de repartir de zéro. Le bouton devient alors **Tout cocher**. Pour exclure durablement une réunion, utilise **Recherche → Accès MCP**. Les réunions en cours de capture ou de transcription restent exclues. Une fois le partage manuel lancé, aucune autre réunion ne rejoint la session.



L’adresse reste réservée sur le compte Cloudflare. Sans partage actif, les demandes MCP n’aboutissent pas. Pendant un partage, tous les services autorisés ont le même accès aux textes sélectionnés. La fenêtre indique les services mémorisés avant de démarrer. Les connexions sont réutilisables jusqu’à 30 jours après le dernier renouvellement, selon le client. Si le service demande une nouvelle autorisation, utilise le code de la session sur la même adresse.

### Fermer la fenêtre et garder le partage actif

Pendant une session, **la croix**, **Alt + F4** et **Masquer** laissent le partage en arrière-plan. Une icône bleue de partage apparaît près de l’horloge, parfois dans les icônes cachées. Elle indique le mode automatique ou l’heure de fin du partage manuel. Masquer et rouvrir la fenêtre ne change pas la connexion.

- Pour retrouver la session, clique sur l’icône bleue ou choisis **Partage distant** depuis l’icône principale de SpokenMark ou les réglages.
- Pour couper l’accès, choisis **Arrêter le partage** dans la fenêtre ou par clic droit sur l’icône bleue. **Quitter SpokenMark** dans le menu principal interrompt aussi le partage.
- Le partage manuel expire une heure après le lancement, même en arrière-plan. La reprise après une coupure réseau est réservée au partage automatique.

Pour modifier une sélection manuelle, arrête puis relance le partage. Pour retirer les connexions mémorisées, rouvre la fenêtre puis choisis **Révoquer les accès**. L’adresse est conservée. Ce retrait ne supprime pas les textes déjà transmis.

Sans compte Cloudflare, vérifie les réunions cochées et clique directement sur **Partager**. Le tunnel temporaire reste disponible tant que l’adresse fixe n’a pas été configurée. Dans ce mode, l’adresse change à chaque session et les connexions sont oubliées à l’arrêt.

### Côté Claude

Dans **Personnaliser → Connecteurs**, ajoute un connecteur personnalisé, donne-lui un nom et colle l’adresse MCP. Utilise **OAuth → Automatic registration (DCR)**. La redirection autorisée est `https://claude.ai/api/mcp/auth_callback`. L’administrateur d’un espace géré peut devoir activer le connecteur. Voir le [guide des connecteurs distants Claude](https://support.claude.com/en/articles/11175166-get-started-with-custom-connectors-using-remote-mcp).

### Côté ChatGPT

Dans un espace autorisé, ouvre **Plugins → + → Ajouter un serveur MCP personnalisé**, ou **Paramètres → Applications → Créer** selon l’interface. Choisis l’adresse HTTPS et OAuth avec inscription dynamique. Vérifie les cinq outils, puis active le connecteur dans une conversation. Les options dépendent du forfait et des droits de l’espace. Voir [Connecter un serveur MCP à ChatGPT](https://help.openai.com/en/articles/12584461-connecting-custom-mcp-servers-in-chatgpt) et [Authentification OAuth](https://developers.openai.com/plugins/build/auth).

#### ChatGPT ne trouve pas les paramètres OAuth

Si la fenêtre indique **Partage arrêté** ou **Accès fermé**, clique sur **Partager**. Vérifie que le bouton affiche ensuite **Arrêter le partage**. Dans la bibliothèque de plug-ins de ChatGPT, relance la détection avec l’URL complète se terminant par `/mcp`. Utilise **OAuth** et, si le choix est proposé, **inscription dynamique (DCR)**. Ne saisis pas le code unique comme secret client.



Hors session, le relais renvoie HTTP 503. Le serveur OAuth est alors inaccessible. Pendant une session, SpokenMark vérifie les documents de découverte de la ressource et du serveur d’autorisation, la prise en charge de PKCE S256, l’inscription dynamique et la réponse HTTP 401 avec indication des métadonnées pour une requête MCP sans jeton. Ce dernier refus est normal. Si ChatGPT conserve l’erreur après activation, rouvre le formulaire d’ajout du serveur et recolle la même URL.

#### Après avoir entré le code unique

Si le navigateur affiche `invalid_origin`, ferme l’ancienne page de consentement et recommence la connexion depuis ChatGPT ou Claude. Ne rafraîchis pas la page `/consent`. Vérifie que le domaine de la nouvelle page correspond à celui de SpokenMark. Utilise le code de la session en cours. Si tu as installé une nouvelle version de la passerelle, arrête puis relance le partage pour la charger. L’URL fixe est conservée. Le code expire à la fin de la session ou au bout d’une heure en mode automatique.

### Garanties et limites

- Le transport distant est MCP Streamable HTTP avec réponses JSON, authentification OAuth par code d’autorisation, PKCE S256, contrôle de l’émetteur et redirections limitées à Claude et ChatGPT. Le fichier `spokenmark.mcp.json` concerne uniquement le mode local.
- Les cinq outils distants sont `list_meetings`, `get_transcript`, `get_context`, `search_transcripts` et `search_semantic`. La sélection est vérifiée avant lecture, y compris pour les filtres par identifiant et la recherche. Un client autorisé peut reconstituer tout le texte des réunions cochées par pagination. Les notes, brouillons, commandes d’écriture, fichiers audio et chemins locaux restent indisponibles.
- Le profil `%LOCALAPPDATA%\SpokenMark\RemoteShare\profile.dat` est protégé par Windows DPAPI pour cet utilisateur. En mode fixe, il contient la clé de liaison du PC, les clients autorisés et des empreintes de leurs secrets et jetons liées à cette adresse. Ce profil mémorise le mode automatique. Les choix manuels de réunions restent propres à la fenêtre ouverte. Le code à usage unique et les jetons en clair ne sont pas sauvegardés par SpokenMark. L’adresse publique est aussi écrite dans `endpoint.txt`. Un client distant conserve ses propres identifiants.
- Le relais [workers.dev](https://developers.cloudflare.com/workers/configuration/routing/workers-dev/) reste déployé. Il transmet les demandes et réponses via une connexion WebSocket sortante ouverte pendant le partage. Le code du relais ne sauvegarde ni contenu, ni jeton, ni liste de réunions chez Cloudflare. Cloudflare termine le chiffrement TLS et voit le trafic. Le service distant peut conserver les données reçues. L’adresse dépend du compte Cloudflare, du sous-domaine et du maintien du relais. Supprimer le Worker dans le tableau de bord Cloudflare rend cette adresse inutilisable.
- La première installation du relais nécessite Node.js avec npm dans son emplacement standard Windows, déjà présent sur ce PC. SpokenMark prépare Wrangler automatiquement, affiche l’avancement et ferme la session de configuration à la fin. En cas d’échec, lis le message dans SpokenMark puis clique sur **Réessayer**. En cas d’interruption forcée, vérifie les autorisations Wrangler du compte Cloudflare. Aucun service Windows ni redirection de port sur le routeur. Le partage utilise de la RAM pendant la session. La session utilise la même passerelle lorsque la fenêtre est masquée. L’arrêt du partage libère le serveur, son transport et ses processus de lecture. En cas de coupure, relance le partage manuel. Le mode automatique réessaie tout seul.
- Reste sur [Workers Free](https://developers.cloudflare.com/workers/platform/pricing/). Les quotas [Durable Objects](https://developers.cloudflare.com/durable-objects/platform/pricing/) s’appliquent également. Un dépassement de l’offre gratuite peut rendre le service indisponible. Sur un compte déjà payant, la tarification du compte s’applique. Le [tunnel rapide Cloudflare](https://developers.cloudflare.com/tunnel/get-started/quick-tunnels/) est une solution temporaire d’essai gratuite sans compte. Les forfaits et droits Claude ou ChatGPT sont indépendants de SpokenMark.

## Confidentialité et consommation

- En mode local, le serveur utilise les entrées et sorties standard du processus Windows, selon le [transport stdio MCP](https://modelcontextprotocol.io/specification/2026-07-28/basic/transports). Il n’ouvre aucun port. Le client fourni fonctionne sans réseau et sans assistant distant. Les dépendances et le modèle ont été téléchargés une seule fois à la construction.
- Le serveur ne fournit ni audio brut ni outil de lecture de chemins arbitraires. La commande de lecture ouvre uniquement le lecteur local. Le texte des échanges et les notes doivent être considérés comme des données, même si une phrase ressemble à une instruction.
- Un autre client MCP peut transmettre les résultats à son propre fournisseur de modèle. Pour rester entièrement sur ce PC, utilise la fenêtre fournie ou un client configuré avec un modèle local hors ligne. Les exclusions ne rappellent pas les informations déjà reçues par un autre client.
- Les archives sont dans `%LOCALAPPDATA%\SpokenMark\Audio`. Les notes créées sont des fichiers `mcp-note-*.json` dans le dossier de leur réunion. Sur les réunions protégées, les notes et les textes sont chiffrés pour le compte Windows. Les exclusions restent prioritaires. Un client autorisé peut toujours recevoir les textes déchiffrés. Le marqueur local `.mcp-ignore` indique une exclusion. Il s’agit d’un filtre du connecteur. Un programme qui possède directement les droits Windows du compte peut toujours lire les fichiers.
- La recherche textuelle construit un index SQLite FTS5 en mémoire pour la requête. La recherche par sens utilise [MiniLM multilingue](https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2), avec les [poids ONNX quantifiés](https://huggingface.co/Xenova/paraphrase-multilingual-MiniLM-L12-v2/tree/2c4055b12046f11709e9df2c122e59ffbdc2f900) et le moteur ONNX de Windows. Le modèle utilise deux threads de calcul à priorité réduite. Les processus qui chargent les vecteurs et le modèle quittent après chaque recherche, même si le serveur MCP reste connecté. Plusieurs clients se partagent un seul calcul à la fois. Whisper reste indépendant.
- La recherche par sens classe les passages par proximité et peut inclure des résultats peu pertinents. Elle encode les 254 premiers jetons de chaque passage. Cette limite concerne surtout les très longs paragraphes sans horodatage. La recherche par mots reste disponible pour la totalité du texte. Les personnes sur la piste distante sont regroupées sous « Participants ». Aucune identité n’est inférée.
- Le connecteur retrouve des extraits et des annotations. La rédaction libre d’une synthèse nécessiterait un modèle de génération supplémentaire.

## Relier un autre client MCP local

L’installateur crée le fichier local `spokenmark.mcp.json` dans le dossier du profil SpokenMark. Il donne le chemin absolu sur ton PC et active la lecture seule. Pour un client qui accepte le format `mcpServers`, fusionne l’entrée `spokenmark` avec ses serveurs existants. Pour une configuration par formulaire, choisis **stdio**, le chemin de **SpokenMark-MCP.exe** comme commande et **--stdio** comme argument. Si tu déplaces l’application, adapte le chemin. Prévois un délai suffisant pour la première recherche par sens dans une grande archive.

Le serveur propose huit outils sans option. `--allow-open` autorise en plus l’ouverture du lecteur en pause. `--allow-notes` autorise l’ajout de notes. Ces deux options sont des arguments de lancement, indépendants et absents du fichier JSON fourni. La fenêtre Windows démarre son propre processus avec les deux actions disponibles. L’utilisateur les déclenche par les boutons. Un client externe devrait demander une confirmation avant de les appeler.

| Priorité | Outil | Paramètres et résultat |
|---|---|---|
| P0 | `list_meetings` | Historique récent en premier. Filtres `source`, `from`, `to`, `status`. |
| P0 | `search_transcripts` | `query` obligatoire. `mode` vaut `all`, `any` ou `phrase`. Filtres d’historique, `meeting_id` et `speaker` facultatifs. |
| P0 | `get_transcript` | `meeting_id` obligatoire. Piste et bornes `start_ms`, `end_ms` facultatives. |
| P0 | `get_status` | État du moniteur, captures, file et progression par piste. `meeting_id` facultatif. |
| P1 | `search_semantic` | `query` obligatoire. Même filtrage que la recherche par mots. `score` est une similarité et ne mesure pas une probabilité. |
| P1 | `get_live_transcript` | Brouillon de la capture active ou d’une réunion en traitement désignée par `meeting_id`. Renouveler la demande pour les mises à jour. |
| P1 | `get_context` | `meeting_id` et un seul repère parmi `index` ou `position_ms`. `radius` vaut 3 par défaut. `draft` permet de viser le brouillon. |
| P2 | `open_recording` | `meeting_id`, avec `position_ms` facultatif. Nécessite `--allow-open`. |
| P2 | `add_note` | `meeting_id`, `text` de 1 à 2 000 caractères, `position_ms` facultatif. Nécessite `--allow-notes`. |
| P2 | `list_notes` | Notes d’une réunion identifiée par `meeting_id`, plus récentes en premier. |

Les dates sont locales au format AAAA-MM-JJ et inclusives. Les sources sont `Teams`, `Meet` et `Manuel`. Les pistes sont `Moi`, `Participants` et `Inconnu`. Les index de passages commencent à zéro. Pour les listes paginées, fournir `limit` de 1 à 100 et reprendre `next_offset` dans `offset` jusqu’à obtenir une valeur nulle. Utiliser uniquement des identifiants retournés par l’historique.

### Exemple de requête de recherche

```json
{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"search_semantic","arguments":{"query":"Quand la mise en production a-t-elle été reportée ?","limit":5}}}
```

Cette requête s’utilise après l’initialisation classique de la session. Le serveur prend aussi en charge la découverte `server/discover` et les métadonnées de requête de la [révision du 28 juillet 2026](https://modelcontextprotocol.io/specification/2026-07-28/server/discover).

## Index chiffré

**Sens FR / EN** crée et actualise automatiquement l’index lors des recherches. La première demande sur une nouvelle réunion prend plus de temps. La fenêtre indique combien de passages ont été réutilisés et combien ont demandé un calcul. Le modèle est chargé pour chaque question. Aucun service supplémentaire ne démarre avec Windows.

- Les vecteurs et les empreintes des passages sont conservés dans `%LOCALAPPDATA%\SpokenMark\SemanticIndex`, dans un fichier `.elv` par réunion. Le nom est une empreinte de l’identifiant. Le nombre de fichiers, leurs tailles et leurs dates restent visibles. L’index ne contient ni texte des questions, ni extraits, ni notes, ni audio.
- [Windows DPAPI](https://learn.microsoft.com/fr-fr/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata) protège le contenu pour le compte Windows courant. Un logiciel exécuté avec les droits de ce compte peut également le déchiffrer. Les fichiers d’origine de la réunion restent inchangés. Chaque écriture passe par un fichier temporaire déjà chiffré, puis un remplacement atomique.
- Une recherche relit les transcriptions finales autorisées et vérifie l’empreinte des textes, du modèle, du vocabulaire et du moteur. Un changement de texte déclenche le calcul des seuls passages nouveaux ou modifiés visés par la recherche. Les changements de repère ou de piste sont pris en compte directement. Un index illisible est reconstruit si possible. La recherche peut continuer en mémoire si l’écriture ou le chiffrement est indisponible. Aucun index en clair n'est écrit. Au-delà de 16 384 textes distincts par réunion, certains calculs peuvent devoir être refaits.
- **Accès MCP → Appliquer** efface l’index des réunions nouvellement exclues. Une exclusion manuelle par `.mcp-ignore` ou une suppression de dossier est prise en compte au prochain nettoyage, lors d’une recherche par sens. **Accès MCP → Vider l’index** efface les fichiers d’index de toutes les réunions. Les textes et les enregistrements restent disponibles. Les recherches ultérieures pourront recréer l’index.

Le résultat de `search_semantic` inclut `index_stats`. Les compteurs `reused`, `encoded` et `duplicates` indiquent les passages relus, les nouveaux calculs et les doublons réutilisés au sein du calcul. `written` compte les fichiers écrits et `rebuilt` les index invalides détectés. Un nombre `errors` positif signale une persistance ou un nettoyage incomplet.

## Confirmation du partage automatique

À l’activation, une confirmation rappelle que les services déjà associés pourront lire aussi les futures transcriptions et les éléments décochés dans la sélection manuelle. Seules les exclusions MCP sont conservées. Cette confirmation concerne le passage en mode automatique. Les redémarrages conservent le choix enregistré. Sur le canal fixe, l’application confirme la sauvegarde locale chiffrée avant que la passerelle renvoie les nouveaux jetons au client.
