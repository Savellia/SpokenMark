# Passerelle distante SpokenMark

## Reconstruction et tests

Utilise les commandes du [guide de contribution](../CONTRIBUTING.md) depuis la racine des sources. Les commandes de test ci-dessous s’exécutent ensuite dans le dossier de compilation, qui contient work et outputs. L’alternative [auto-hébergée](hosting.md) fonctionne sans compte Cloudflare.

## Validation


La commande de compilation avec --tests prépare déjà le serveur, les données fictives et le client de test. Utiliser uniquement la copie de test pour les simulations.

1. Lancer `python work/mcp/tests.py` pour constituer les données fictives.
2. Lancer `outputs/MCP/Remote/node.exe work/remote/tests.cjs`. Les échanges OAuth et MCP ont lieu sur l’interface de boucle locale. Les domaines de redirection sont vérifiés sans navigation.
3. Avec le SDK du test mcp/sdk-test.py, lancer `python work/remote/sdk-http.py` pour valider la communication au moyen du client MCP officiel.
4. Le client de test work/mcp/testbin/SpokenMark-Search.exe avec l’argument `--share-test` vérifie la fenêtre et l’arrêt en local. L’argument distinct `--share-online-test` ouvre temporairement un tunnel public de démonstration, vérifie les métadonnées et le parcours OAuth sur une réunion fictive, puis ferme le tunnel. Aucune redirection vers le fournisseur n’est suivie. Ces modes ne sont pas compilés dans les exécutables distribués.

Les clients ChatGPT et Claude doivent être connectés par l’utilisateur depuis leurs interfaces respectives. Les essais ne présument ni du forfait ni des autorisations de l’utilisateur. Voir MCP.md pour l’utilisation et les limites.

## Adresse fixe

Le partage à adresse fixe utilise le même serveur HTTP que le tunnel temporaire. Le module relay.cjs initie une connexion WebSocket vers le Worker de ce profil. worker.mjs relaie uniquement les routes OAuth et MCP. Le Durable Object ne persiste rien. L’appairage est vérifié avec une empreinte SHA-256 de la clé aléatoire du profil. Le déploiement n’a besoin que de cette empreinte. Pour les sessions fixes, les droits des clients approuvés sont liés à l’émetteur HTTPS et enregistrés par la fenêtre via DPAPI CurrentUser. Les secrets clients et jetons sont représentés par leurs empreintes. La préférence autoAll est désactivée sur les profils précédents. Seul un profil à URL fixe peut la conserver. En mode manuel, la sélection est revérifiée à chaque appel.

L’assistant setup.cjs prépare Wrangler 4.176.0 avec npm ci et le fichier de verrouillage setup-lock.json. Tous les sous-processus s’exécutent sans console et sans shell. La fenêtre affiche les étapes reçues sur un canal privé. SpokenMark vérifie les adresses de connexion et de réservation Cloudflare avant de les ouvrir dans le navigateur par défaut. Un seul compte est sélectionné automatiquement. Si plusieurs comptes sont proposés, l’utilisateur choisit dans la fenêtre. L’ouverture de session Cloudflare et le déploiement sont réservés au bouton de configuration. Le chemin temporaire propre à l’installation est supprimé après déconnexion. Les anciens clients restent dissociés si l’URL change.

Pour reproduire les essais locaux, installer Wrangler 4.176.0 dans work/fixed/tools avec le verrou livré comme package-lock.json et la dépendance wrangler fixée à 4.176.0 dans package.json. Utiliser npm ci avec les scripts d’installation désactivés. Définir NODE_PATH sur le chemin absolu de work/fixed/tools/node_modules. Préparer les données et le client de test comme indiqué plus haut.
- `outputs/MCP/Remote/node.exe work/remote/fixed-tests.cjs` utilise le moteur Workers de Miniflare. L’adresse de démonstration est interceptée en local. Les deux services, le changement de sélection, la coupure de la liaison, la rotation, l’expiration et la révocation des droits sont vérifiés.
- `outputs/MCP/Remote/node.exe work/remote/setup-tests.cjs` vérifie les scénarios d’échec, d’annulation, de compte unique ou multiple et de sous-domaine à réserver. Avec `--offline`, il utilise aussi le cache npm local pour tester la préparation et la compilation à blanc réelle de Wrangler. La connexion et le reçu d’installation sont simulés. Ce test n’autorise aucun compte et ne publie rien.
- `--share-test` contrôle également le profil DPAPI isolé, le redémarrage avec la même URL, la remise à zéro et la révocation. La fenêtre active n’utilise aucun des doubles de test.


## Diagnostic de connexion

La passerelle vérifie les deux chemins de découverte de la ressource, la découverte OAuth de l’émetteur et la réponse MCP sans jeton avant de confirmer l’état actif à la fenêtre. Le test fixed-tests.cjs vérifie aussi le refus quand une de ces quatre réponses manque ou est incorrecte. Un code 503 est attendu en dehors des sessions.

## Consentement dans le navigateur

La réponse GET /authorize utilise Referrer-Policy strict-origin. Le navigateur conserve l’origine lors de la soumission du formulaire et ne communique ni le chemin ni les paramètres d’autorisation dans le référent. Les autres réponses, dont la redirection de /consent, utilisent no-referrer. POST /consent exige toujours une origine identique à celle du serveur.

Lancer `outputs/MCP/Remote/node.exe work/remote/consent-browser.cjs` avec Playwright accessible par Node et Chrome installé. Ajouter `--edge` pour Edge. Le test ouvre un navigateur sans interface avec un profil jetable, reproduit une soumission de formulaire native, vérifie la redirection et l’échange PKCE sur la boucle locale et simule un refus. Le retour vers les comptes réels est remplacé par une destination locale. Les tests de la passerelle vérifient séparément le rejet des origines absentes, masquées ou étrangères.

## Partage en arrière-plan

Pendant le partage, la croix masque la fenêtre existante. Le même processus héberge toujours la fenêtre, l’icône de notification et l’objet Job du transport. Aucun service supplémentaire ne démarre. L’entrée --share demande à l’instance existante de se réafficher par un événement Windows limité à la session locale. Elle ne modifie ni la sélection ni la date d’expiration.

Le test --share-test vérifie que la croix, le bouton Masquer, le menu de notification et une demande de restauration depuis un autre processus gardent la même passerelle, la même adresse, le même code et la même échéance. Il vérifie également les arrêts explicites, la fin de la connexion et l’expiration en arrière-plan. L’icône et ses notifications sont masquées pour ces tests.

## Partage automatique

Au lancement, le moniteur appelle le client avec `--auto-share` si un profil existe. Le client lit le profil chiffré et quitte immédiatement si la préférence n’est pas active. En mode automatique, il conserve une seule instance masquée, sans notification à chaque reconnexion. L’arrêt manuel désactive la préférence. La fermeture du moniteur conserve cette préférence. Les pannes de la passerelle déclenchent des essais espacés de 5 à 120 secondes.

Le canal privé transmet la règle de sélection au serveur restreint. Seule la première ligne reçue du processus parent peut demander toutes les réunions terminées. Une nouvelle instance restreinte calcule les identifiants accessibles à chaque appel. Les requêtes MCP ne peuvent pas élargir une sélection manuelle. L’authentification OAuth et les durées des jetons restent indépendantes de la durée du transport.

Pour tester, copier `remote/test-entry.cjs` et les scripts de transport actuels dans `work/mcp/testbin/MCP/Remote`. Après avoir préparé les réunions fictives, lancer `outputs/MCP/Remote/node.exe work/remote/continuous-tests.cjs`. Le test utilise une horloge simulée. Le scénario Windows `--share-test` couvre aussi les redémarrages sans fenêtre, les coupures réseau et l’annulation de la reprise.
