# SpokenMark • Windows x64

**Rejoins la réunion. SpokenMark s’occupe de l’enregistrement.**

**[Télécharger SpokenMark pour Windows 11 x64 (.exe)](https://github.com/Savellia/SpokenMark/releases/latest/download/SpokenMark-Setup-x64.exe)** · [Notes de version et empreinte SHA-256](https://github.com/Savellia/SpokenMark/releases/latest)

Active l’enregistrement automatique une seule fois, puis rejoins tes appels Teams ou Google Meet comme d’habitude. SpokenMark reste dans la barre système de Windows. Il lance l’enregistrement dès qu’il détecte l’appel et l’arrête à la fin. **Tu n’as plus à cliquer sur « Enregistrer » à chaque réunion.**

*« On avait dit jeudi ou vendredi ? »* Appuie sur **Ctrl + K**, choisis **Sens FR / EN**, cherche *date de lancement* et réécoute le moment où l’équipe a tranché. La transcription et la recherche fonctionnent sur ton PC, en français et en anglais, même si tu passes d’une langue à l’autre.

## Installer SpokenMark

1. Prévois 2,1 Go d’espace libre et une connexion Internet. Cette préversion est non signée. Windows peut afficher un avertissement SmartScreen. Compare l’empreinte SHA-256 du fichier à celle de la version téléchargée. En cas de doute, ne l’ouvre pas.
2. Ouvre **SpokenMark-Setup-x64.exe** et clique sur **Installer**. Si nécessaire, installe d’abord le [composant Microsoft Visual C++ x64](https://aka.ms/vc14/vc_redist.x64.exe).
3. L’installation télécharge environ 1,9 Go de modèles et d’outils auprès de leurs fournisseurs, vérifie les fichiers, ajoute les raccourcis au menu Démarrer et au démarrage de Windows, puis ouvre SpokenMark. La capture, la transcription et la recherche fonctionnent ensuite hors connexion.
4. Choisis l’enregistrement automatique avec ton micro ou le mode manuel. Obtiens l’accord des participants avant d’enregistrer.

## Premiers pas

Ouvre **SpokenMark.exe** ou clique sur l’icône dans la barre système. La croix masque la fenêtre et laisse la détection active. Pour arrêter le moniteur, choisis **Quitter SpokenMark** dans le menu de l’icône. Une transcription déjà lancée peut continuer.

| Vue | Pour quoi faire | Raccourci |
|---|---|---|
| Capture | Vérifier les trois pistes, le micro et le démarrage automatique, lancer ou arrêter une capture | Ctrl + 1 |
| Transcriptions | Suivre les calculs, lire, copier ou écouter une réunion | Ctrl + 2 |
| Recherche | Rechercher dans plusieurs réunions et retrouver le contexte d’un extrait | Ctrl + 3 ou Ctrl + K |
| Réglages | Choisir le moteur et la sortie manuelle, gérer le stockage et les accès MCP | Ctrl + 4 |

L’état de la capture reste visible en haut à droite. Clique dessus pour revenir aux pistes. La sortie choisie dans **Réglages** concerne le mode manuel. Au premier lancement sur ce profil, choisis **Activer avec mon micro** ou **Mode manuel**. Aucun enregistrement ne commence avant ton choix. Fermer cette première fenêtre garde le mode manuel. Les trois interrupteurs de **Capture** sont ensuite mémorisés, même après un redémarrage de Windows. La question ne revient pas à chaque réunion.

![Les trois pistes au repos](images/Apercu-simulation.png)

## Avant la réunion

Prévenir les participants et recueillir leur accord. Aucune invitation, notification aux autres ou synchronisation réseau n’est intégrée. Pour exclure ta voix, désactive **Mon microphone** dans **Capture**. Le mode muet de SpokenMark ne modifie pas celui de l’appel. En mode automatique la détection utilise les sessions de micro et, sur le Web, les titres des fenêtres. Afficher l’onglet au début de la réunion. Une salle d’attente peut déclencher une capture et un appel en écoute seule peut être manqué. Les autres onglets d’un même navigateur peuvent être audibles. En mode manuel, toute la sortie sélectionnée est capturée.

## Supprimer une transcription

Dans **Transcriptions**, sélectionne la réunion, clique sur **Supprimer** et vérifie la date avant de confirmer. Le texte, les sous-titres, les repères des mots, les brouillons et les fragments de transcription rejoignent la Corbeille Windows dans un seul dossier. SpokenMark retire aussi l’index sémantique de cette réunion.

La réunion reste dans la liste avec son audio et ses notes. Clique sur **Transcrire** pour recréer le texte. Le bouton de suppression est indisponible pendant un enregistrement ou un traitement, même en pause. Les copies exportées et les extraits déjà envoyés à un service externe restent chez leurs destinataires. Tes choix de partage MCP continuent de s’appliquer si tu retranscris la réunion.

## Suivre le mode muet

**Rejoins simplement Teams ou Google Meet comme d’habitude.** Après le choix initial de l’enregistrement automatique avec ton micro, la détection et le suivi se lancent sans intervention dans Teams pour Windows, Teams web ou Google Meet, y compris en application web installée. Aucun profil spécial ni extension à configurer.

**Capture → Suivre le mode muet** est actif par défaut. Une mise à jour conserve tes choix explicites, notamment le mode manuel ou le micro indépendant. SpokenMark lit les commandes d’appel en français et en anglais via l’accessibilité Windows.

- SpokenMark associe les titres de fenêtres au processus qui utilise l’audio. Si tu rejoins sans session micro, le son des participants et la confirmation des commandes de l’appel peuvent déclencher l’enregistrement. La piste micro reste silencieuse jusqu’à la détection de l’entrée et la confirmation de son activation. Un appel silencieux ou des commandes masquées peuvent retarder le démarrage.
- **Muet en réunion** indique que ta voix est exclue de la piste micro et du mixage. La piste des participants continue. Dès que le micro est confirmé ouvert, la prise de son reprend au bon endroit.
- **État inconnu** suspend aussi la piste micro. Affiche la fenêtre ou l’onglet de la réunion et ses commandes. Plusieurs appels ouverts, une fenêtre réduite ou un changement d’interface peuvent empêcher la lecture. Une alerte orange reste visible dans la barre supérieure de SpokenMark et sur son icône près de l’horloge si le suivi est perdu pendant environ deux secondes. Elle disparaît au retour d’un état stable et peut réapparaître pendant le même appel.
- **Google Meet dans Chrome sous Windows.** Affiche Meet quand tu rejoins l’appel. SpokenMark relit les boutons du micro et de fin d’appel de l’onglet initial, même en arrière-plan, tant que Chrome les expose à Windows. L’ouverture automatique de la mini-fenêtre peut interrompre ce suivi.
- Si tu choisis l’enregistrement automatique avec suivi du micro au premier lancement, SpokenMark ouvre Chrome une fois pour bloquer la mini-fenêtre automatique de **meet.google.com** dans le profil que Chrome ouvre. Pour une installation existante ou pour réessayer, utilise **Réglages → Mini-fenêtre Meet → Configurer Chrome pour Meet**. Laisse la fenêtre au premier plan le temps de la vérification.
- Le réglage reste actif après la fermeture de SpokenMark. Pour l’annuler ou vérifier un autre profil, ouvre les paramètres du site Meet dans Chrome et modifie **Picture-in-picture automatique**. SpokenMark reconnaît les commandes en français et en anglais. Si leur lecture devient impossible, la piste micro reste suspendue jusqu’à confirmation.
- L’écriture des pistes se poursuit indépendamment des graphiques. Après huit secondes sans progression vérifiée de toutes les pistes, SpokenMark demande de vérifier le disque et la capture. Une piste silencieuse continue à progresser. L’alerte se réarme après la reprise des écritures.
- Si tu démarres une capture manuelle sans réunion identifiée, la piste micro reste silencieuse. Pour enregistrer ta voix hors réunion, désactive **Suivre le mode muet** avant de démarrer. Dans ce mode, le micro peut enregistrer même si tu es en sourdine dans l’appel.

Teste une courte réunion sur ton PC. Le micro Windows peut rester indiqué comme utilisé pendant le filtrage. Des bascules très brèves ou signalées tardivement par l’application peuvent échapper à la détection. Si tu parles au moment même où tu réactives le micro, le début du premier mot peut être coupé. Pour un échange privé, coupe **Mon microphone** dans SpokenMark ou arrête l’enregistrement. La piste des participants peut contenir un retour de ta voix.

### Réglages avancés

**Réglages → Avancé → Chrome dédié** est facultatif. Pour essayer le suivi en arrière-plan, choisis Google Meet, Google Meet en fenêtre ou Teams web puis **Ouvrir Chrome dédié** avant de rejoindre l’appel. Chrome doit être installé dans Program Files. Chaque service conserve sa propre session et peut nécessiter une nouvelle connexion. La liaison locale DevTools peut accéder au profil dédié entier, sans ouvrir de port de débogage. Réserve ce profil aux réunions. Le suivi en arrière-plan dépend de Chrome et du site.

## Pendant et après

- Le moniteur contrôle les crêtes des pistes reçues et du mixage. Si l’isolation Teams échoue pendant qu’une sortie Teams émet un signal, SpokenMark peut basculer sur la sortie entière, notifications et autres sons compris. Il surveille les changements de micro pour la session détectée. Un périphérique de sortie changé après le repli est recherché lorsque la piste devient silencieuse. Les notifications de silence sont indicatives. Vérifier les sources après un changement de casque.
- L’onglet Transcriptions montre les réunions et permet de suspendre et reprendre le traitement après le passage courant. Les premiers extraits apparaissent après au moins 27 secondes de capture plus le calcul. La vitesse dépend du PC. Le brouillon évolue quand les pistes sont réunies. Le pourcentage et le temps approximatif concernent la piste courante. L’estimation devient disponible après un premier passage calculé et peut varier avec les silences.
- Après la capture, double-clique sur une phrase pour écouter le mixage à partir de ce passage. À l’arrêt, tu peux aussi sélectionner du texte puis cliquer sur **Écouter**. La lecture continue après la phrase. Les nouveaux textes conservent les millisecondes. Pour une ancienne transcription, SpokenMark récupère le repère précis du fichier SRT si le texte correspond. Si Whisper regroupe plusieurs phrases, le lecteur utilise les pauses nettes de la piste concernée pour les distinguer. En cas de doute, la lecture reprend au début du passage. Les repères de Whisper restent approximatifs. Dans cette vue, le champ de recherche parcourt uniquement la transcription ouverte. Entrée passe à l’occurrence suivante. Les commandes de copie utilisent le presse-papiers Windows. « Retranscrire » recalcule les passages. Le précédent fichier final reste présent jusqu’à la fin du recalcul.
- « Mes fichiers » ouvre %LOCALAPPDATA%\SpokenMark\Audio. Les fichiers transcript.txt et transcript.srt reprennent les deux sources, sans traduction. Les voix des participants restent regroupées. La détection automatique de la langue travaille sur des passages de 27 secondes au plus. Les phrases très courtes, les langues superposées, les noms propres, les chiffres et les changements de langue rapides peuvent produire des erreurs.

## Recherche dans toutes les réunions

Ouvre **Recherche** dans la fenêtre ou le menu de l’icône de la barre système. Choisis **Mots**, **Expression** ou **Sens FR / EN**, puis saisis ta recherche. Double-clique sur un résultat pour voir son contexte. Les boutons **Lecteur**, **Annoter** et **Notes** fonctionnent sur la sélection. **Accès MCP** permet d’exclure des réunions. Voir le [guide du connecteur local](MCP.md) pour le fonctionnement et la configuration en lecture seule.

## Partage distant facultatif

Pour garder la même adresse, ouvre **Réglages → Partage distant → Configurer l’URL fixe**. Autorise Wrangler dans ton navigateur avec un compte Cloudflare Workers Free. SpokenMark prépare l’adresse sans commande PowerShell. Le navigateur peut demander de réserver un sous-domaine gratuit la première fois. Vérifie les réunions cochées, clique sur **Partager** et attends **Partage actif**. Copie l’URL complète dans Claude ou ChatGPT avec OAuth et inscription dynamique (DCR). Colle le code unique uniquement sur la page SpokenMark correspondant à cette adresse. Sans configuration, tu obtiens une adresse temporaire différente à chaque session.

Avec une URL fixe, active **Partage automatique** pour rendre accessibles toutes les transcriptions terminées, y compris les futures. Pour une exclusion durable, coche la réunion dans **Accès MCP** puis clique sur **Appliquer**. Le partage démarre en arrière-plan avec SpokenMark et reprend après une coupure réseau. Il reste actif tant que le PC est éveillé, connecté et que l’application fonctionne. Une nouvelle validation OAuth peut être demandée par le service.

En mode manuel, les réunions terminées et accessibles sont cochées par défaut. Décoche celles à garder privées pour cette session et clique sur **Partager**. La sélection reste fixe pendant une heure au maximum.

**La croix et le bouton Masquer laissent le partage actif**. Clique sur l’icône de partage près de l’horloge ou choisis **Partage distant** pour retrouver la même session. Pour couper l’accès, clique sur **Arrêter le partage** dans la fenêtre ou par clic droit sur cette icône. Cette commande désactive aussi la reprise automatique. Quitter SpokenMark ferme la connexion et conserve le réglage pour la prochaine ouverture. **Révoquer les accès** oublie les connexions autorisées sans changer l’URL fixe. Le [guide de partage](MCP.md) détaille les étapes et les limites.

Le client distant peut lire l’intégralité des textes sélectionnés. Les passages consultés transitent par Cloudflare et le service connecté. Les notes et les fichiers audio restent sur le PC. Sans session distante, la recherche fonctionne toujours localement.

## Préférences et récupération

La version standard utilise le moteur de référence. Sur une installation avec le moteur optimisé, le mode automatique privilégie l’encodeur OpenVINO sur GPU Intel. Le calcul utilise trois threads CPU en direct et cinq après la réunion. En cas d’erreur, SpokenMark essaie le CPU optimisé puis le moteur initial. Le chargement initial inclut la compilation du cache sur le GPU. Les réglages permettent de choisir le processeur ou le moteur d’origine, de différer le calcul jusqu’à la fin de la capture et de désactiver FLAC pour les prochaines réunions.

### Mémoire et activité en arrière-plan

Quand SpokenMark est masqué, les jauges et la lecture automatique de l’historique s’arrêtent. La détection des appels continue toutes les deux secondes. L’animation reprend sur le moniteur pendant la capture.

Le calcul des transcriptions se fait dans un processus distinct. Dans le Gestionnaire des tâches, le moniteur, la file de transcription et le moteur Whisper peuvent donc apparaître séparément. Après un calcul, le moteur se ferme avant la compression FLAC. En direct, il se décharge après environ 35 à 39 secondes sans nouveau passage à calculer. Le premier passage suivant peut prendre plus de temps. La file relit les passages validés après un redémarrage.

Si l’état « Mémoire faible • reprise automatique » apparaît, la file conserve les passages terminés et libère la piste en attente. Elle revérifie les ressources environ toutes les cinq secondes au repos. Le mode normal demande au démarrage 2 200 Mio de RAM disponible et 3 072 Mio de marge d’engagement Windows. Après les appels, sur un PC doté d’au moins 8 Gio de RAM utilisable, le mode « CPU éco » peut démarrer avec 1 024 Mio disponibles et 5 120 Mio de marge d’engagement. Il garde le même modèle avec deux threads CPU. Windows peut alors utiliser davantage le fichier d’échange. Si les marges passent sous 512 ou 768 Mio respectivement, le moteur est libéré entre les passages. Cette attente peut durer tant que la mémoire reste occupée.

Pour réserver davantage de ressources à Teams ou Meet, décocher « Transcrire pendant la réunion » dans Réglages. Ce choix s’applique aux réunions suivantes et le traitement se lance automatiquement à la fin de la capture.

Pour les nouvelles réunions, les WAV temporaires sont vidés régulièrement. En cas d’interruption le programme tente de réparer les longueurs des en-têtes lors de la reprise du traitement. Les dernières secondes non écrites peuvent manquer. Après transcription complète, les pistes et le mixage sont convertis en FLAC et leur contenu PCM est vérifié après décodage avant retrait du WAV temporaire. Cette conversion ne concerne pas les WAV des anciennes versions. En cas de manque d’espace ou d’échec, vérifier les WAV conservés. Une ancienne piste secours.wav est alignée avec offset.txt.

Ouvre **Réglages → Confidentialité locale**. Ces deux réglages sont indépendants.

- **Ne jamais supprimer** est la valeur initiale. La conservation illimitée ne déplace aucune réunion. Si tu choisis 30, 90, 180 ou 365 jours, tu dois confirmer. Seules les réunions créées pendant cette période de conservation limitée sont concernées. Le délai se compte depuis la dernière modification. L’application vérifie les échéances au démarrage puis toutes les six heures. Un changement de délai s’applique aux réunions déjà inscrites, un retour à « Ne jamais supprimer » annule leurs échéances. Une réactivation ne les réinscrit pas.
- Les dossiers arrivés à échéance sont envoyés à la Corbeille Windows avec leurs notes. Un traitement en cours, une erreur, un verrou, un lien ou un contenu non reconnu empêchent le nettoyage. Une restauration reste possible tant que Windows conserve le dossier. Désactive la conservation limitée avant de restaurer un dossier.
- **Chiffrer les prochaines réunions** est désactivé à l’installation. Si tu l’actives, les pistes, extraits de transcription, brouillons, textes et notes des nouvelles réunions sont protégés par [Windows DPAPI](https://learn.microsoft.com/fr-fr/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata) pour ton compte. Les fichiers gardent leur nom mais se lisent dans SpokenMark. Ne renomme pas les dossiers ou fichiers chiffrés. Garde une sauvegarde adaptée du profil Windows. Perdre le profil peut rendre la lecture impossible.
- Le chiffrement des pistes intervient à la fin du traitement. Pendant la capture, la transcription, une pause ou après une interruption, des fichiers peuvent rester en clair. La réécoute lit les pistes en mémoire. La retranscription peut créer des fichiers temporaires. Vérifie le statut « Chiffrée » dans Transcriptions. Les horodatages, noms et informations de diagnostic restent visibles. Le chiffrement ne retire pas les accès MCP autorisés.
- Activer ou désactiver le chiffrement ne convertit aucune réunion antérieure. Évite de réinstaller une ancienne version pour ouvrir une archive protégée.

 La recherche **Sens FR / EN** conserve séparément un index chiffré pour le compte Windows. Cet index se met à jour lors des recherches. Pour le supprimer, ouvrir **Recherche → Accès MCP → Vider l’index**. Voir le [guide du connecteur](MCP.md).

Ne pas déplacer les fichiers de travail pendant la capture ou la transcription. La première installation du moteur nécessite ses dépendances et modèles. Le mode local ne requiert aucun compte en ligne et ne fait aucun appel réseau. Seul le partage distant facultatif ouvre une connexion. Les outils de compilation et Python ne sont pas nécessaires pour exécuter l’application.


## Installation et mise à jour

Extrais tout le dossier dans un emplacement durable et lance **SpokenMark-Install.exe**. Il crée les raccourcis du menu Démarrer et du démarrage Windows pour ton compte. Pour un lancement ponctuel, ouvre **SpokenMark.exe**. Garde les exécutables et les sous-dossiers ensemble.

Le profil se trouve sous %LOCALAPPDATA% dans le dossier SpokenMark. Lors d’une migration, le dossier EchoLocal existant reste utilisé en l’absence de nouveau profil. Ne crée pas de deuxième profil. Quitte l’application via l’icône près de l’horloge avant de remplacer les binaires. Les mises à jour de la version portable sont manuelles.

## Langue et mises à jour

Dans **Réglages → Langue et mises à jour**, sélectionne Windows, Français ou English. Quitte SpokenMark par son icône puis relance-le. Le choix reste indépendant de la langue des réunions. Les textes enregistrés et les noms de pistes historiques sont conservés.

Le canal de mise à jour est inactif dans la préversion locale. Une édition avec canal signé propose une vérification manuelle et une vérification au lancement au plus une fois par jour. Le téléchargement demande confirmation. Windows présente ensuite l’installation. Une réunion ou un traitement en cours reporte cette opération. La version portable reste dans son dossier si tu choisis de passer au MSIX.

## Réécouter un mot

Sur les nouvelles transcriptions, sélectionne un mot puis clique sur **Écouter** à l’arrêt. Un double-clic choisit la phrase. Les horaires estimés par Whisper sont conservés dans le fichier local transcript.words avec la protection choisie pour la réunion. Si le texte change ou si le fichier manque, le lecteur utilise les sous-titres ou la ligne. Les archives antérieures restent intactes. **Retranscrire** permet de recalculer une réunion en remplaçant son texte une fois le traitement terminé.

Une pause nette d’environ une seconde après un passage parlé permet de relancer la détection de langue. Le calcul peut prendre plus de temps. Une alternance sans pause, des voix simultanées et des noms propres peuvent toujours produire des omissions.

## Sponsor du projet

[Manifst.net](https://manifst.net/) est sponsor et partenaire de SpokenMark. Son équipe apporte son expertise en gestion de projet.

Ouvre **Réglages → À propos** ou choisis **À propos de SpokenMark** dans le menu de la barre système. La fenêtre indique la version installée et donne accès au site du sponsor. Le lien ne s’ouvre que sur demande.
