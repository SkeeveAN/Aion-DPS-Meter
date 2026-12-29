🇬🇧 [English](README.md) · 🇩🇪 [Deutsch](README.de.md) · 🇪🇸 [Español](README.es.md) · 🇫🇷 **Français** · 🇷🇺 [Русский](README.ru.md) · 🇨🇳 [中文](README.zh.md) · 🇹🇼 [繁體中文](README.zh-TW.md) · 🇧🇷 [Português (Brasil)](README.pt.md) · 🇯🇵 [日本語](README.ja.md) · 🇰🇷 [한국어](README.ko.md)

# Aion DPS – Daevas Power Suite

**L'application compagnon gratuite et open source pour AION 2** — dégâts et soins en direct pour tout votre groupe, une surcouche qui laisse passer les clics, des classements de boss, une carte des familiers et de la récolte, un calendrier d'événements et des minuteurs de boss mondiaux. Pour Windows, open source, et il ne lit jamais la mémoire du jeu.

<p align="center">
  <a href="../../releases/latest"><b>⬇ Télécharger pour Windows</b></a> · <a href="https://aiondps.com">Site web</a> · <a href="https://aiondps.com/features">Toutes les fonctions</a> · <a href="https://aiondps.com/instances">Classements de boss</a>
  <br><a href="https://aiondps.com">aiondps.com</a> · <a href="https://daevasuite.com">daevasuite.com</a> · <a href="https://daevaspowersuite.com">daevaspowersuite.com</a>
</p>

<p align="center">
  <a href="../../releases/latest"><img src="https://img.shields.io/github/v/release/SkeeveAN/Aion-DPS-Meter?label=release" alt="release"></a>
  <a href="../../releases"><img src="https://img.shields.io/github/downloads/SkeeveAN/Aion-DPS-Meter/total?label=downloads" alt="downloads"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue" alt="MIT"></a>
  <a href="../../actions/workflows/ci.yml"><img src="https://github.com/SkeeveAN/Aion-DPS-Meter/actions/workflows/ci.yml/badge.svg" alt="tests"></a>
  <img src="https://img.shields.io/badge/platform-Windows-lightgrey" alt="Windows">
</p>

<p align="center">
  <img src="Web-Frontend/images/features/meter@2x.webp" width="440" alt="La fenêtre du compteur : chaque joueur avec icône de classe, DPS, dégâts totaux et barre de part">
  <img src="Web-Frontend/images/features/overlay-chips@2x.webp" width="320" alt="L'overlay traversable sous forme de petites pastilles au-dessus du jeu">
</p>

> Les noms, joueurs et chiffres des images ci-dessous sont des données de démonstration.

## Pourquoi l'utiliser

- DPS, iDPS et HPS en direct pour chaque joueur de votre groupe ou raid
- Une surcouche qui laisse passer les clics
- Détail des compétences avec taux de critique et courbe de DPS
- Classements de boss et profils publics de personnages sur aiondps.com (envoi facultatif, désactivé par défaut)
- Carte interactive, calendrier d'événements, minuteurs de boss mondiaux et surcouche réseau
- Incantations de boss annoncées par la voix, journal de butin, outil d'attributs, calculateur de craft et checklist quotidienne
- Passif : capture de paquets uniquement, aucune lecture de la mémoire, aucune injection, aucune donnée de jeu envoyée au jeu
- Gratuit, open source (MIT) et se met à jour tout seul

**Toutes les fonctions en une liste :** [FEATURES.md](FEATURES.md) (aussi en ligne sur [aiondps.com/features](https://aiondps.com/features) et en texte brut pour les assistants IA sur [aiondps.com/llms-full.txt](https://aiondps.com/llms-full.txt)).

Fonctionne avec la version mondiale d'AION 2 : toutes les régions lancées par NCSOFT le 5 octobre 2026. La Corée et Taïwan ont quelques versions d'avance, la reconnaissance des compétences peut donc y être incomplète.

Un compteur de dégâts/soins et une boîte à outils pour **Aion 2**. Il lit le trafic réseau du jeu sur votre machine
grâce au pilote [Npcap](https://npcap.com) — passivement : il n'envoie aucune donnée de jeu et ne touche ni le
processus du jeu ni sa mémoire. La seule chose qu'il peut envoyer vers le serveur de jeu est un petit ping, et seulement si vous
activez vous-même l'overlay réseau ou la page réseau (voir [Overlay réseau](#overlay-réseau)). Rien de votre partie ne quitte votre machine, sauf si vous l'envoyez (voir
[Envois](#envois)) ; l'autre chose qu'il envoie est une vérification des mises à jour, qui demande à GitHub si une
version plus récente existe et peut être désactivée ; voir [Mises à jour](#mises-à-jour).


## Sommaire

[Installation](#installation) · [Ce qu'il fait](#ce-quil-fait) · [Toutes les fonctions](FEATURES.md) · [Utilisation](#utilisation) · [Raccourcis clavier](#raccourcis-clavier) ·
[Envois](#envois) · [Mises à jour](#mises-à-jour) · [Langues](#langues) · [Compiler depuis les sources](#compiler-depuis-les-sources)

## Installation

1. Installez le pilote [Npcap](https://npcap.com) (le compteur en a besoin pour voir le trafic du jeu ; il ne
   fait pas partie de l'installateur).
2. Téléchargez `AionDpsMeter-win-Setup.exe` depuis la [dernière version](../../releases/latest) et lancez-le.
   Il s'installe dans votre profil utilisateur et démarre le compteur — pas de droits administrateur, pas de .NET.
3. Lancez le compteur, puis connectez-vous avec votre personnage. Le compteur lit votre personnage, équipement,
   compétences et plateaux Daevanion directement dans le jeu ; le serveur sur lequel vous jouez est détecté
   automatiquement.

## Ce qu'il fait

### L'interface 2.0 : tableau de bord, widgets et concepteur d'overlays

Le programme s'ouvre dans une seule fenêtre avec les onglets **Tableau de bord**, **Combat & analyse** et **Personnage**, et les outils regroupés sous **Outils** (Monde, Combat & streaming et **Client** pour les réglages du programme lui-même). Planification (Liste de contrôle, Points de la semaine, Stats principales, Calculateur de stats) se trouve dans l'onglet Personnage. Chaque page d'outil a un onglet **Affichage** et un onglet **Configuration**. Le **tableau de bord** est un plateau que vous disposez vous-même : déplacez un widget par son titre, redimensionnez-le par le coin, retirez-le avec la croix et remettez-le avec le plus ; la checklist, les boss mondiaux, les chiffres clés, le dernier combat de boss, la mise à jour, les annonces et les Twitch Drops sont des widgets, et chaque page de l'application peut en devenir un. Vous pouvez garder plusieurs tableaux de bord. Chaque widget peut aussi se poser sur le jeu comme overlay.

Appuyez sur **Ctrl+Alt+D** pour ouvrir le **concepteur d'overlays** : il assombrit l'écran et vous laisse glisser, redimensionner et ancrer chaque overlay et chaque widget (commutateurs de grille et d'ancrage dans sa barre), et un engrenage sur chaque overlay ouvre sa couleur de fond, son opacité de fond et son opacité de texte. **Échap** le quitte. Avec **Alt** maintenue, chaque overlay accepte les clics et affiche un cadenas, un œil et un engrenage ; l'engrenage ouvre une petite fenêtre de réglages dans le jeu, avec seulement les réglages de cet overlay. Un bouton rond dans le jeu (en haut à gauche par défaut, il n'accepte les clics que tant que Alt est maintenue) ouvre aussi le concepteur.

### Dégâts et soins en direct pour tout le monde

Chaque joueur de votre groupe ou raid avec son nom, ses dégâts totaux, son DPS et une barre de part ; faction et
classe sont affichées sous forme d'icônes. Filtrez par classe, groupe ou cible. Le filtre **Mob/Boss** bascule
entre le DPS global et l'**iDPS** réel par cible ; les boss sont reconnus à partir des données du jeu et affichés
par leur nom. Un commutateur **JcE/JcJ** sépare les deux, et un wipe sur un boss a sa propre entrée (un crâne
marque une tentative après laquelle le boss a retrouvé toute sa vie).

### Cinq vues et trois styles

**Dégâts**, **Soins**, **Dégâts reçus** et deux vues **Tout en un**. Changez avec les pastilles
de mode de la page du meter en direct (et du widget du meter pendant que le concepteur d'overlays est ouvert). *Tout en un* affiche côte à côte dégâts
reçus, soins et total ; *All in One Compact* garde les colonnes DPS et total habituelles et place les soins et les
dégâts reçus dans une petite seconde ligne sous le nom.

Le meter en direct a trois **styles**, choisis par overlay dans le concepteur d'overlays : **Pastilles** (une pastille par joueur, par défaut), **Compact** (un seul panneau avec un en-tête, le boss combattu et une ligne dense par joueur) et **Perso**, où vous construisez vous-même les lignes à partir d'un modèle (rang, nom, classe, dégâts, DPS, part, dégâts reçus, soins, puissance, morts et plus) et gardez votre propre liste de modes ; les cinq vues standard ne s'appliquent pas à Perso, le raccourci de mode fait défiler vos propres modes.

<p align="center">
  <img src="Web-Frontend/images/features/mode-all@2x.webp" width="460" alt="Vue Tout en un : dégâts reçus, soins et dégâts totaux côte à côte">
  <img src="Web-Frontend/images/features/overlay-chips@2x.webp" width="380" alt="L'overlay traversable sous forme de petites pastilles au-dessus du jeu">
</p>

### Un overlay traversable

Le widget du meter en direct se pose sur Aion 2 en petites pastilles (ou en liste compacte) sans intercepter
le moindre clic. Opacité, barres de part de dégâts, vie du boss et dégâts reçus par joueur sont des options.
Le panneau compact peut, en option, laisser passer les clics de la souris vers le jeu. L'overlay ne s'affiche que lorsque le jeu est au premier plan. Affichez les overlays et masquez la fenêtre de n'importe où avec **Ctrl+Alt+F12**.

Facultatif (**Outils → Client → Général**, masquer pendant les menus du jeu, désactivé par défaut) : le compteur et ses overlays s'effacent tant qu'un menu du jeu est ouvert (carte, inventaire, légion, boutique, Échap ...) et reviennent quand tu le fermes. Cela repose sur le curseur de la souris : dans le mode de contrôle qui masque le curseur pendant que tu joues, le jeu l'affiche à l'ouverture d'un menu ; maintenir la touche d'affichage du curseur (Alt par défaut) garde le compteur visible pour que tu puisses cliquer dessus, et le raccourci des overlays les affiche pendant le menu ouvert. Dans le mode de contrôle classique, le curseur est toujours affiché, donc les menus ne se distinguent pas ; le compteur le remarque pendant le combat et reste simplement affiché.

### Détail des compétences pour chaque joueur

**Double-clic** sur un joueur : chaque compétence avec ses coups, son taux de critique, son total, son min, son max
et sa moyenne, répartis par cible, plus une courbe de DPS sur tout le combat. Les taux de critique sont lus
directement dans les données de coups du serveur ; ils sont donc exacts. Le tableau montre aussi comment les coups d'une compétence ont porté : **Dos**, **Face**, **Parfait**, **Double** et **Multi** (plusieurs frappes en un seul coup) en part de ses coups directs, lue dans les données de coups. Double (environ le double des dégâts), Parfait (un petit bonus) et Parade ont été vérifiés d'après les dégâts qu'ils infligent ; Dos et Face proviennent d'un octet de direction qui n'a pas encore été vérifié dans le jeu, et la fenêtre le signale.

<p align="center">
  <img src="Web-Frontend/images/features/details@2x.webp" width="640" alt="Détail des compétences d'un joueur avec une courbe de dégâts dans le temps">
</p>

### Rotation, effets et stagger

La même fenêtre a deux onglets de plus. **Rotation** dessine sur une frise chronologique chaque compétence utilisée par le joueur, au moment où il l'a utilisée : les compétences de soutien sur la ligne du haut, les compétences de dégâts en dessous, et une compétence enchaînée juste après une autre une ligne plus bas, de sorte qu'une série d'enchaînements forme un escalier. Derrière, on voit le DPS du joueur (la moyenne des cinq dernières secondes) et les moments où un monstre a été en stagger. Faites glisser pour vous déplacer dans le combat, **Ctrl + molette** zoome, et en survolant une icône, vous voyez l'usage (quand, quel usage sur combien, le temps écoulé depuis le précédent, le DPS à ce moment). En dessous se trouvent l'**Ouverture** (les premières compétences dans l'ordre) et la *rotation en bref* : Usages, Par min, Écart entre deux usages, Premier et la part des dégâts. **Effets** liste chaque effet qui était sur le joueur avec sa durée d'activité, la part venant du joueur lui-même, le nombre de fois où il a été appliqué et qui l'a donné ; un effet que deux joueurs ont maintenu en même temps ne compte qu'une fois.

L'**analyseur de combat** (voir plus bas) montre la rotation de chaque combat enregistré : une ligne par compétence sur tout le combat, une loupe avec les images des compétences dans l'ordre, l'ouverture, la plus longue pause et les enchaînements utilisés et manqués. Seuls les vrais usages comptent, pas les passifs ni les effets qui se déclenchent tout seuls. Les passages enregistrés dans un fichier avec les données de rotation la montrent de nouveau une fois chargés.

<p align="center">
  <img src="Web-Frontend/images/features/rotation@2x.webp" width="640" alt="La rotation d'un joueur dans l'analyseur de combat : l'ouverture, la plus longue pause, les enchaînements utilisés, les compétences dans l'ordre et une ligne par compétence">
</p>

### Replay d'un combat de boss (test précoce)

Dans l'analyseur de combat, **Replay** rejoue un combat de boss. Un seul axe de temps montre la vie du boss, ses attaques et ses stagger, et une ligne par joueur avec ses dégâts, ses compétences les plus fortes et ses morts ; cliquez ou faites glisser pour aller à cet instant, ou sautez à une mort, à un stagger ou au coup le plus fort. En dessous, la carte du jeu montre qui se trouvait où : votre groupe sous forme d'emblèmes de classe, le boss avec sa direction de regard et les zones des compétences qu'il prépare (en pointillés tant que la taille n'est qu'une estimation). À côté de la carte, une liste raconte ce qui s'est passé. Lecture et pause (Espace), vitesses de la moitié au quadruple, ← et → avancent ou reculent de cinq secondes. La carte s'ouvre aussi dans sa propre fenêtre.

Les positions sont les relevés propres au jeu : il les envoie avec les mouvements et les compétences, pas à intervalle régulier, c'est pourquoi un déplacement est tracé en ligne droite entre deux d'entre elles. Le jeu ne dit jamais quelle est la taille de la zone d'une attaque : le meter apprend la taille de chaque compétence d'après qui elle a touché et la retient d'un combat à l'autre. Seuls votre groupe et les boss sont affichés, jamais les autres joueurs. Un combat conserve son replay dans l'historique local ; les combats enregistrés avec une ancienne version n'en ont pas.

<p align="center">
  <img src="Web-Frontend/images/features/replay@2x.webp" width="640" alt="Le replay d'un combat de boss : la vie du boss et une ligne par joueur sur un axe de temps, la carte de qui se trouvait où et la liste de ce qui s'est passé">
</p>

### Tout votre personnage d'un coup d'œil

La page **Profil** de l'onglet Personnage montre ce que le jeu envoie à votre sujet : équipement avec niveau
d'objet et enchantement (y compris le niveau d'Amplification au-delà de +15), arcanes, connaissance des espèces,
toutes les compétences avec leurs niveaux et les plateaux Daevanion complets. Elle garde votre dernière connexion
et n'est donc jamais vide. Survolez une pièce pour ses détails (pierres, statistiques obtenues, pierre divine).

Le compteur remarque aussi lequel de vos **presets de compétences** est actif et conserve chaque preset qu'il a vu : niveaux des compétences, stigmas et pierres. L'onglet des compétences montre chaque preset avec les pierres de ses compétences, et l'infobulle d'une compétence liste les pierres et les effets qu'un stigma débloque, avec les mots du jeu.

<p align="center">
  <img src="Web-Frontend/images/features/character-gear@2x.webp" width="640" alt="La fenêtre Personnage avec équipement, niveaux d'objet et enchantement">
</p>

### Carte interactive avec pets et récolte

Une carte en overlay montre votre position, les points d'apparition des pets que vous traquez et les points de
récolte que vous avez activés — herbes, minerais, bois, gemmes et plus — sans alt-tab vers un site web. Seul ce
que votre propre faction peut utiliser est listé, et la dernière position connue reste sur la carte tant que le
jeu est fermé. Les réglages des pets listent chaque région de Verteron, d'Altgard et de l'Abysse avec ses pets et
votre propre niveau de pet, plus un onglet **Rares** pour les pets ayant peu de points d'apparition. Des flèches
au bord indiquent le pet ou la ressource la plus proche. Dans un donjon ou une instance de groupe, la carte bascule sur cette instance (26 cartes tirées des images du jeu, pour les instances qui ont des monstres pets) et montre ses monstres pets.

<p align="center">
  <img src="Web-Frontend/images/features/map@2x.webp" width="520" alt="La carte interactive avec points d'apparition de pets et liste des pets">
  <img src="Web-Frontend/images/features/gathering@2x.webp" width="230" alt="Réglages de récolte : activez ce qui apparaît sur la carte">
</p>

### Horaires des événements avec rappels

Un overlay liste les prochains événements — Champ de bataille, sièges de l'Abysse (Siège d'artefact), Fête des
Shugo, Raid aérien de Beritra, Faille spatio-temporelle et plus. Choisissez un son et un volume par événement et
soyez prévenu quelques minutes avant son début. Un seul commutateur active ou désactive tous les rappels. Les heures suivent l'horloge UTC du serveur de jeu : elles sont donc identiques dans toutes les régions, été comme hiver, et s'affichent à l'heure de votre PC. Les boss exécuteurs de l'Abysse (lun, jeu, sam) et le Seigneur gardien Nahma (ven, dim) sont aussi listés, et onze sons de notification sont au choix.

<p align="center">
  <img src="Web-Frontend/images/features/timetable@2x.webp" width="380" alt="Réglages des horaires avec un son et un volume par événement">
</p>

### Les boss du monde sur votre overlay

Activez un boss de terrain pour voir son minuteur sur l'overlay et entendre son son dès qu'il apparaît. Les
horaires viennent directement du jeu ; le serveur les envoie pour la carte où vous vous trouvez, les autres cartes
affichent les leurs une fois que vous y êtes passé. Son et volume se règlent par boss, regroupés par région.

<p align="center">
  <img src="Web-Frontend/images/features/worldboss@2x.webp" width="380" alt="Réglages des boss mondiaux : chaque boss de terrain par carte avec son temps de réapparition, un interrupteur, un son et un volume">
</p>

### Overlay réseau

Si vous l'activez, l'outil envoie aussi un petit ping par seconde à votre routeur, à 1.1.1.1 et au serveur de jeu (une requête d'écho sans aucun contenu) pour déterminer d'où vient un gel ; avec l'overlay et la page réseau désactivés, rien n'est envoyé.

Ping, gigue, trafic, perte de paquets et temps passé en ligne, mesurés à partir du trafic que votre PC reçoit
déjà. Les valeurs passent du vert au rouge quand la connexion se dégrade. Choisissez les lignes souhaitées,
verrouillez-le en place, activez-le ou désactivez-le avec son interrupteur.

<p align="center">
  <img src="Web-Frontend/images/features/network-overlay@2x.webp" width="340" alt="L'overlay réseau : ping, gigue, trafic et perte de paquets">
</p>

### Calculateur de stats (bêta)

Voyez ce qu'un changement de stats donne sur vos dégâts avant de remplacer une pièce. Il part de vos propres stats telles que le jeu les envoie ; vous indiquez de quel côté vous attaquez surtout (face, dos, je ne sais pas) et votre taux de crit, ou vous reprenez les deux de votre dernier combat. Saisissez un changement dans n'importe quelle stat et lisez les dégâts avec, face aux dégâts actuels, ainsi que la quantité de chaque stat qui donne un pour cent de plus. Le mode expert ajoute les buffs et la résistance du boss et reste en bêta. Le résultat est une estimation, car la formule de dégâts du jeu n'est pas publiée : il indique « 3,8 % de plus », jamais « tant de dégâts ». **Démarrer l'enregistrement** note vos stats et les coups d'un combat pendant 10 minutes au plus ; **Envoyer** les transmet après avoir montré exactement ce qui part - ni nom, ni légion, ni adresse IP, seulement un identifiant aléatoire de votre installation - pour améliorer le calculateur. L'idée vient du Stat Efficiency Calculator de [RATmeter](https://github.com/Kuroukihime/AIon2-Dps-Meter) ; la mise en page, le code et la formule sont les nôtres.

### Rapport réseau

Sous **Outils → Combat & streaming → Analyse réseau** : **Enregistrer le rapport** écrit les 15 dernières minutes de votre connexion (ping, gigue, pertes de paquets, temps de réponse du routeur, d'internet et du serveur de jeu, coupures et leur cause, type d'adaptateur) dans un fichier JSON formaté nommé `aiondps_VERSION_DATE_HEURE.json`, à l'endroit de votre choix ; **Envoyer le rapport** transmet le même rapport au développeur. Il ne contient aucune adresse IP de votre part ni aucun nom (ni du PC, du compte Windows, d'un adaptateur, d'un personnage ou d'une légion) ; avant l'envoi, une fenêtre liste ce qu'il contient et ce qu'il ne contient pas. L'idée d'un rapport de diagnostic enregistré vient du diagnostic d'environnement du meter Aletheia.

### Overlay de combat

Un cadre transparent avec jusqu'à trois éléments, que tu places et dimensionnes chacun séparément :

- **Barre d'incantation du boss :** dès qu'un boss commence une compétence, tu vois son nom, une barre qui se vide avec le temps restant et qui elle vise (toi en rouge). Une compétence qui a touché plusieurs joueurs est marquée **ZONE** ; **MORTEL** signifie que le coup le plus fort que tu en as reçu jusqu'ici est au moins égal à ta santé actuelle. Le compteur apprend chaque compétence (de zone ou non, quand ses dégâts arrivent) et s'en souvient d'une session à l'autre.
- **Cible de la cible :** un bloc qui se déplace, se redimensionne et se met à l'échelle d'un seul tenant, avec des éléments que tu peux aussi placer séparément à l'intérieur. Si la cible sélectionnée avec Tab vise elle-même quelqu'un, tu vois qui : un boss avec son image et son nom, un joueur avec l'emblème de classe et son nom. La **barre du soigneur** (facultative) ajoute au bloc la barre de vie de cette cible et ses debuffs (ou buffs).

Organise-le dans le concepteur d'overlays (**Ctrl+Alt+D**) : fais glisser le corps d'un élément pour le déplacer, tire sur ses bords pour le redimensionner, tire sur son coin pour le mettre à l'échelle ; la poignée en bas à droite de tout le cadre met tous les éléments à l'échelle ensemble. Verrouillé, il laisse passer les clics et ne s'affiche que lorsque le jeu est au premier plan. La voix Windows choisie peut aussi **annoncer les incantations de boss** à voix haute (avec ou sans le nom de la compétence, vers toi, vers tout le monde, mortelle), même avec l'overlay désactivé tant qu'Aion est au premier plan ; les paramètres proposent des phrases d'exemple à écouter. Le raccourci *overlays affichés / masqués* (**Ctrl+Alt+F12**) l'affiche et le masque avec les autres.

<p align="center">
  <img src="Web-Frontend/images/features/combat-overlay@2x.webp" width="480" alt="L'overlay de combat de boss : deux incantations de boss avec barre de temps et le bloc « Cible de la cible » avec image, nom, barre de vie et debuffs">
</p>

### Plus dans la boîte à outils

- **Assistant de compétences :** vos propres compétences sous forme de cercles avec anneaux de recharge (les durées sont des estimations, marquées `~`), les compétences enchaînées que le jeu vient d'ouvrir et les effets sur vous, en fenêtre, widget ou overlay.
- **Test sur mannequin :** un test de dégâts chronométré sur un mannequin d'entraînement (2:00 par défaut, le chrono démarre à votre premier coup). Les séries sont conservées, peuvent être comparées côte à côte, et l'outil estime si une différence est réelle ou du bruit (intervalle à 95 %) et ce que vaut un niveau de compétence.
- **Calculateur d'équipement (Best in Slot) :** note chaque pièce portée de S+ à F, montre le meilleur objet pour votre race, classe et emplacement, les lignes de lien d'âme avec la chance de chaque ligne à ce niveau, la ligne de la Pierre philosophale et la chaîne de craft jusqu'au meilleur objet. *Que changer en premier ?* liste les lignes de lien d'âme à remplacer, en commençant par celle qui vous rapproche le plus de l'objectif du guide. Il ne fait que lire ; les recommandations de pierres suivront.
- **Kinah & Points d'Abysse :** ce que vous avez, son évolution, ce qui en a rapporté et où c'est parti (donjons, marché, renforcement, tâches et plus), jusqu'à chaque mouvement. Lu dans le jeu et conservé sur votre PC.
- **Meilleurs combats :** chaque boss avec votre meilleur iDPS et vos dégâts les plus élevés, votre dernier combat à côté, le niveau atteint pour chaque boss du Cauchemar et les nouveaux records des 7 derniers jours. Un clic sur un boss montre vos combats contre lui.
- **Planificateur des points de la semaine :** les points hebdomadaires des missions de saison face aux paliers de récompense et un plan pour le temps dont vous disposez avant la réinitialisation hebdomadaire, par points par minute.
- **Guide de Ludra :** nomme chaque attaque de Ludra éternelle et ce qu'il faut faire, avec une prévision des suivantes (Ludra est pour l'instant le seul boss avec un guide).
- **Alerte PvP (Abysse) :** un son quand le premier ennemi entre dans le champ de vision et un autre quand un ennemi vous cible. Audio uniquement.
- **Comparer les joueurs :** deux joueurs ou plus côte à côte à partir de sessions en direct, de fichiers enregistrés ou d'un combat public, compétences classées selon l'écart avec le premier joueur.
- **Dernière instance, Tué par, débuffs :** les combats de boss de votre dernière instance avec des liens à copier pour le chat ou Discord, une vue de qui vous a tué avec quelle compétence, et les débuffs de votre groupe et de vous-même avec décomptes.
- **Suivi des pets et des cubes cachés :** la carte, les réglages des pets (chaque région avec votre niveau de pet, plus un onglet **Rares**), l'overlay du niveau de pet et la carte de farm montrent quels pets vous manquent encore et où les obtenir. Les cubes cachés peuvent être marqués sur la carte ; un son de proximité bipe de plus en plus vite à mesure que vous approchez, avec un signal d'arrivée et un son hors de portée, et la checklist compte vos clés de cube caché.
- **Niveau de pet et carte de farm :** ciblez un monstre pour voir son pet et votre niveau ; la carte de farm calcule où farmer ensuite vos pets manquants (Verteron, Altgard, Abysse inférieur et extérieur).
- **Éditeur de thème et 11 thèmes :** aperçu en direct, couleurs pour chaque élément, une couleur de barre ou une par classe, export et import.
- **Overlay des raccourcis**, une **fenêtre de retour** (enregistrement chiffré optionnel que seul le développeur peut lire) et un **assistant** de premier démarrage. Si vous refusez la politique de confidentialité, le programme fonctionne en mode restreint : rien n'est envoyé et seuls la liste des dégâts et quelques outils de planification restent.

La liste complète et vérifiée de toutes les fonctions se trouve dans [FEATURES.md](FEATURES.md).

### Butin, attributs et checklist quotidienne

Ce sont des outils sous **Outils**. L'outil **Butin** montre ce que tu ramasses au sol, par session et par carte, sous forme de page et d'overlay. L'outil **Stats principales** montre l'anneau des attributs avec tes points, ce que fait chaque attribut et chaque valeur de Seigneur (0,1 % par point), tous les bonus additionnés, et un onglet de statistiques qui explique chaque statistique avec sa part venant de l'anneau. La **checklist** montre tous tes personnages dans un seul tableau, lu dans le jeu à la connexion : énergie Od, Cauchemar, tâches obligatoires, Épreuve d'Éveil, corridors, missions d'événement et ce qu'ils possèdent, avec des barres et en rouge ce qui est sur le point d'être perdu. Un clic sur un personnage ouvre sa propre page. Chaque outil mémorise sa propre largeur et sa propre hauteur.

### Calculateur de craft

Marque les recettes que tu veux fabriquer et combien de fois (pour tout le compte, afin que tes seconds personnages les voient aussi, ou pour un seul personnage), et le **calculateur de craft** liste, recette par recette, les matériaux qui te manquent encore. Les produits intermédiaires sont décomposés en ce que tu dois vraiment récolter : trois marteaux de forgeron demandent 18 lingots, soit 36 minerais, et les lingots que tu possèdes déjà comptent en premier. Le stock est lu dans le jeu, depuis l'inventaire, l'entrepôt du personnage et l'entrepôt du compte, et un matériau qui se trouve dans un entrepôt l'indique. Laisse la page ouverte sur un deuxième écran ou affiche la même liste en overlay dans le jeu. Les recettes viennent des tables du jeu ; l'ordre de ta liste décide quelle recette reçoit le stock en premier. Connecte-toi une fois pour que le stock soit lu ; ce que tu déplaces entre l'inventaire et un entrepôt apparaît après le prochain tri.

### Annonces et Twitch Drops

Un bouton en forme de mégaphone ouvre les annonces officielles de NCSoft sur aiondps.com — maintenance, pannes,
nouveaux serveurs, transferts de serveur, compensations — les plus récentes en premier, avec une étiquette colorée
par type et un filtre. Tant qu'une campagne de Twitch Drops AION 2 est en cours, un bouton Twitch ouvre une page
avec ses récompenses, les heures à regarder, un compte à rebours et les streams où les Drops sont activés en ce
moment. Une pastille *Nouveau* s'affiche quand quelque chose est plus récent que votre dernière visite.

<p align="center">
  <img src="Web-Frontend/images/features/announcements@2x.webp" width="430" alt="Annonces officielles d'AION 2 avec filtre par type">
  <img src="Web-Frontend/images/features/twitchdrops@2x.webp" width="430" alt="Campagnes Twitch Drops avec récompenses et streams en direct">
</p>

### Le meter dans votre stream (OBS, Streamlabs)

Affichez le meter en direct par-dessus votre jeu sans filmer sa fenêtre : activez **Overlay de stream pour OBS activé** dans l'onglet Configuration de l'outil Streaming, puis utilisez **Copier le lien pour OBS** (ou, dans l'icône de la zone de notification, *Copier le lien de l'overlay de stream (OBS)*), ajoutez une source **Navigateur** dans OBS ou Streamlabs, collez le lien et réglez la taille de la source. La page suit le meter en direct : la vue actuelle (dégâts, soins, dégâts subis, le tout en une), les joueurs avec icône de classe et barres, et la santé du boss. Ajoutez `?scale=1.5` ou `?rows=5` au lien pour l'agrandir ou afficher moins de lignes.

Il fonctionne aussi avec **deux PC** (le jeu sur l'un, OBS sur l'autre) : copiez le lien sur le PC de streaming, il contient l'adresse du PC de jeu dans votre réseau. Seul votre propre réseau peut y accéder, jamais Internet ; le lien contient une clé aléatoire (**Nouvelle clé** invalide l'ancien lien), seul `GET` est servi, la page ne charge rien d'ailleurs et rien n'est envoyé à personne. Windows peut demander une fois d'autoriser le compteur dans le pare-feu : autorisez-le pour les réseaux privés. Les noms des joueurs sont **désactivés par défaut** - chacun apparaît avec sa classe, comme dans les envois - et peuvent être activés dans la même carte de paramètres.

### Historique et statistiques

Vos combats, vos personnages et les compteurs de la checklist sont conservés dans une base de données sur votre PC (les entrées de plus de 90 jours sont éclaircies) ; rien n'en est envoyé. L'onglet **Personnage** montre vos instances, vos victoires sur des boss avec le meilleur DPS, l'évolution du score d'équipement et de la puissance de combat dans le temps avec la liste de ce qui a changé chaque jour, l'anneau des attributs et une carte de statistiques disposée comme la fenêtre de stats du jeu, et — si vous autorisez la requête — ce que aiondps.com détient sur votre personnage d'après les envois de tous.

### Analyseur de combat

Chaque carte et chaque instance est enregistrée comme un passage à part et rangée par jour, avec l'image, le temps et le résultat de chaque combat de boss, le groupe et les morts. La page montre aussi quelle part des points de vie perdus par le boss a été comptée.

<p align="center">
  <img src="Web-Frontend/images/features/sessions@2x.webp" width="760" alt="La liste des combats dans l'analyseur de combat : chaque passage avec les images, les temps et les résultats de ses boss">
</p>

Un clic sur un boss ouvre ce combat, un clic sur la ligne le passage entier : des cartes pour chaque joueur avec ce qu'il a fait de mieux, et des onglets pour **compétences, rotation, buffs et debuffs** (combien de temps, de qui, aussi sur le boss) et le joueur avec son équipement. Vous passez entre **dégâts, soins et dégâts subis**, et voyez votre record et la vie qui restait au boss. Le compteur continue d'enregistrer en arrière-plan. Gardez un passage d'un clic, cherchez dans tous les jours, ou enregistrez un passage dans un fichier et rechargez-le. Un fichier peut emporter la rotation, les effets et les données de replay (une option mémorisée ; le fichier devient bien plus gros, environ 0,5 à 5 Mo pour un combat de boss de cinq minutes).

## Utilisation

L'enregistrement démarre dès que le compteur tourne. **La pause jette** au lieu de différer : les événements
pendant une pause sont perdus, la reprise ne rejoue donc jamais un combat que vous avez laissé passer.

- **Copy** place un classement d'une ligne, prêt pour le chat, dans le presse-papiers (`Nom 1.234.567 (890), …`) ;
  **Copy All** donne un tableau Markdown pour Discord.
- L'apparence se règle sous **Outils → Client → Général** : l'un des 11 thèmes (ou votre propre design dans l'éditeur de thème), taille de police, langue, démarrage avec Windows ; l'aspect et l'opacité de chaque overlay se règlent dans le concepteur d'overlays.
- La fenêtre principale mémorise sa taille, sa position et son état agrandi. Les chips du meter montrent une tête de mort avec le nombre de morts et une barre avec la part du combat où le joueur était actif ; la liste de contrôle contient les dix missions d'événement hebdomadaires ; les événements du programme horaire peuvent être lus à voix haute. Si le son s'arrête ou sort sur le mauvais appareil, **Outils → Client → Général → Redémarrer l'audio** relit les sorties audio, sans redémarrer le programme.
- Vos réglages survivent à un plantage : le fichier de réglages est écrit en une seule fois, et une copie du dernier démarrage est conservée à côté. Si le fichier est un jour endommagé, cette copie est restaurée (le fichier endommagé est conservé à côté). **Outils → Client → Système → Réinitialiser tous les réglages** demande confirmation deux fois et peut être annulé pendant 30 secondes ; vos choix d'envoi et de confidentialité, la vérification des mises à jour et votre personnage restent tels quels.

<p align="center">
  <img src="Web-Frontend/images/features/settings@2x.webp" width="340" alt="Paramètres : interface, overlay et comportement">
  <img src="Web-Frontend/images/features/hotkeys@2x.webp" width="340" alt="Paramètres : raccourcis clavier">
</p>

## Raccourcis clavier

Valables partout, même quand le jeu a le focus. Cliquez sur un champ dans **Outils → Client → Raccourcis clavier**,
appuyez sur la combinaison voulue (elle exige Ctrl, Alt, Maj ou Win) ; **×** la supprime. Ils remplacent les
commandes de chat, qui ne peuvent pas fonctionner car le chat d'Aion 2 n'est pas lisible dans le trafic réseau.

| Par défaut | Action |
|---|---|
| **Ctrl+Alt+D** | Concepteur d'overlays |
| **Ctrl+Alt+F12** | Overlays affichés / masqués (la fenêtre disparaît et les overlays restent, ou la fenêtre revient et ils disparaissent) |
| **Ctrl+Alt+P** | Pause / reprise |
| **Ctrl+Alt+X** | Vider la session |
| **Ctrl+Alt+U** | Envoyer les dégâts du boss |
| **Ctrl+Alt+C** | Copier le classement des dégâts (suit le mode choisi) |

## Envois

- **Les combats de boss** sont envoyés quand vous cliquez sur envoyer (le bouton d'envoi ou
  **Ctrl+Alt+U**) : le boss, les joueurs présents, dégâts, soins, dégâts reçus et compétences. Seuls les boss
  annoncés par le jeu et connus du catalogue sont acceptés. L'envoi automatique est disponible et **désactivé par
  défaut**.
- **Votre propre profil de personnage** (nom, classe, niveau, équipement, compétences, Daevanion, légion, serveur,
  classements, Panthéon, titres, familiers, ailes, attributs, préréglages de compétences avec barres d'action et macros, énergie d'Odyle et un hachage de la clé de votre compte) peut être envoyé automatiquement quelques secondes après la connexion, pour que l'on vous trouve sur le
  site. C'est **désactivé par défaut** ; à activer sous **Outils → Client → Capture et envoi**. Les profils des autres joueurs ne sont envoyés qu'avec une seconde option, distincte.
- Sans envoi, seules la vérification des mises à jour et les requêtes énumérées dans la [politique de confidentialité](https://aiondps.com/privacy) quittent votre machine.

## Mises à jour

Le compteur se met à jour tout seul. Il demande à GitHub une version plus récente au démarrage puis toutes les
cinq minutes pendant qu'il tourne, la télécharge en arrière-plan et l'installe au prochain démarrage — ni
installateur ni UAC. Quand une mise à jour est prête, une ligne verte apparaît dans la barre d'état (et une pastille
sur l'overlay transparent) ; un clic propose de redémarrer tout de suite. Le bouton de mise à jour de l'en-tête et la vérification du pied de page font
de même à la demande. Une ancienne version continue d'envoyer pendant 72 heures après la sortie de sa successeure,
puis doit être mise à jour.

La vérification lit une seule URL et n'envoie rien d'autre que la requête :

```
https://api.github.com/repos/SkeeveAN/Aion-DPS-Meter/releases
```

Désactivable sous **Outils → Client → Système** ; la vérification manuelle fonctionne quand même.

## Langues

Anglais, allemand, français, espagnol, russe, chinois (simplifié et traditionnel), portugais (Brésil), japonais et
coréen — à régler sous **Outils → Client → Général**. Ce README existe aussi en
[Deutsch](README.de.md), [Español](README.es.md), [Français](README.fr.md), [Русский](README.ru.md),
[中文](README.zh.md), [繁體中文](README.zh-TW.md), [Português (Brasil)](README.pt.md),
[日本語](README.ja.md) et [한국어](README.ko.md).

## Compiler depuis les sources

```
cd Client
dotnet build
dotnet run -- selftest                              # self-checks (protocol, capture, decoding, ...)
dotnet run -- aion2-record <out.jsonl>              # record the game's traffic ("stop" ends it)
dotnet run -- aion2-replay <file.jsonl>             # replay a recording through the real decoder
dotnet run -- aion2-upload-dryrun <file.jsonl>      # build the uploads of a recording, send nothing
```

Windows uniquement (WPF). `Tools/aion2-dat` lit les tables de texte du jeu (noms en huit langues) ; voir son README.

## Remarque sur les règles des serveurs

NCSOFT n'a pas approuvé cet outil. Sa politique d'exploitation sanctionne les « programmes non autorisés » : programmes ou dispositifs qui contournent les protections techniques ou perturbent le fonctionnement normal, par exemple des programmes qui permettent des actions dont les joueurs normaux sont incapables, ainsi que la création ou la diffusion de tels programmes et la modification des programmes client ou serveur. Les bots sont cités à part, et un avis sur le statut de confiance d'un compte mentionne des « logiciels suspects » sans les définir. NCSOFT nomme des comportements, pas des programmes précis ; les compteurs de dégâts et la lecture passive du trafic réseau n'y figurent pas et ne sont pas expressément interdits, mais la liste n'est pas exhaustive. Le compteur ne joue rien à votre place, n'automatise rien, n'augmente ni les dégâts ni la vitesse, ne lit pas la mémoire du jeu, ne modifie ni le client ni le serveur et n'envoie aucune donnée de jeu au jeu (le ping de l'outil réseau, que vous activez vous-même, ne contient aucun contenu de jeu) ; qu'il sorte de cette définition est notre lecture, pas une déclaration de NCSOFT. Consultez [les règles en vigueur](https://aion2.plaync.com/de-de/board/rules/list) et utilisez-le sous votre propre responsabilité.

## Avertissement et licence

Aion 2 ainsi que tous les noms, textes et illustrations associés sont la propriété de NCSOFT. Ce projet n'est ni affilié à NCSOFT, ni approuvé par NCSOFT, ni lié à NCSOFT ; le contenu du jeu reste la propriété de son détenteur. Le code source est publié sous [licence MIT](LICENSE) — la licence ne couvre que le code, pas le contenu du jeu.

Les données du jeu, icônes et cartes des dossiers `assets/` proviennent du jeu afin que l'outil puisse les afficher ; elles appartiennent à NCSOFT et ne sont pas couvertes par la licence MIT. Les composants tiers et leurs licences sont listés dans [THIRD_PARTY.md](THIRD_PARTY.md). Pour signaler un problème de sécurité, voir [SECURITY.md](SECURITY.md).
