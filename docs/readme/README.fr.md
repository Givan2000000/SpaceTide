<p align="center">
  <a href="../../README.md">English</a> |
  <a href="README.de.md">Deutsch</a> |
  <a href="README.es.md">Español</a> |
  <strong>Français</strong> |
  <a href="README.it.md">Italiano</a> |
  <a href="README.nl.md">Nederlands</a> |
  <a href="README.pl.md">Polski</a> |
  <a href="README.pt.md">Português (Brasil)</a> |
  <a href="README.ro.md">Română</a> |
  <a href="README.sv.md">Svenska</a> |
  <a href="README.da.md">Dansk</a> |
  <a href="README.nb.md">Norsk bokmål</a> |
  <a href="README.fi.md">Suomi</a> |
  <a href="README.cs.md">Čeština</a> |
  <a href="README.sk.md">Slovenčina</a> |
  <a href="README.hu.md">Magyar</a> |
  <a href="README.hr.md">Hrvatski</a> |
  <a href="README.sr.md">Srpski</a> |
  <a href="README.bg.md">Български</a> |
  <a href="README.el.md">Ελληνικά</a> |
  <a href="README.tr.md">Türkçe</a> |
  <a href="README.ru.md">Русский</a> |
  <a href="README.uk.md">Українська</a> |
  <a href="README.zh.md">简体中文</a> |
  <a href="README.zh-Hant.md">繁體中文</a> |
  <a href="README.ja.md">日本語</a> |
  <a href="README.ko.md">한국어</a> |
  <a href="README.vi.md">Tiếng Việt</a> |
  <a href="README.id.md">Bahasa Indonesia</a> |
  <a href="README.ms.md">Bahasa Melayu</a> |
  <a href="README.th.md">ไทย</a> |
  <a href="README.hi.md">हिन्दी</a> |
  <a href="README.bn.md">বাংলা</a> |
  <a href="README.ar.md">العربية</a> |
  <a href="README.he.md">עברית</a> |
  <a href="README.fa.md">فارسی</a> |
  <a href="README.ur.md">اردو</a>
</p>

<p align="center"><sub>Cette page est une traduction du <a href="../../README.md">README anglais</a>. <a href="https://github.com/zitahdev/SpaceTide/issues">Signalez-nous une erreur</a>.</sub></p>

<div align="center">

<img src="../../src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### Votre disque est plein. Voyez pourquoi en quelques secondes.

Une application belle et rapide pour votre PC Windows. Elle montre ce qui remplit vos disques, ouvre vos dossiers côte à côte, trouve n’importe quel fichier en une milliseconde environ, fait le ménage, et sait aussi copier, renommer et récupérer des fichiers.

<a href="https://github.com/zitahdev/SpaceTide/releases/latest"><img src="https://img.shields.io/github/v/release/zitahdev/SpaceTide?style=flat&amp;label=latest%20release&amp;color=2468a6" alt="Latest release" /></a>
<a href="https://github.com/zitahdev/SpaceTide/stargazers"><img src="https://img.shields.io/github/stars/zitahdev/SpaceTide?style=flat&amp;label=stars&amp;color=2468a6" alt="Stars on GitHub" /></a>
<img src="https://img.shields.io/badge/Windows-7%20SP1%20to%2011-2468a6" alt="Windows 7 SP1 to 11, 64-bit" />
<a href="../RELEASING.md#verify-a-download"><img src="https://img.shields.io/badge/signed%20by-Zitah%20LLC-2468a6" alt="Signed by Zitah LLC" /></a>
<a href="../../LICENSE.md"><img src="https://img.shields.io/badge/open%20source-GPL--3.0-2468a6" alt="Open source, GPL-3.0" /></a>

[![Listed on Are We Clean Yet?](https://arewecleanyet.org/badges/listed.svg)](https://arewecleanyet.org/apps/spacetide/)

<a href="https://www.spacetide.app/fr/get"><img src="images/fr/button-free.svg" width="250" alt="Téléchargement gratuit" /></a>
<a href="https://www.spacetide.app/fr/get"><img src="images/fr/button-full.svg" width="250" alt="Acheter SpaceTide, $10 une seule fois" /></a><br>
<a href="https://www.spacetide.app/fr/support"><img src="images/fr/button-tip.svg" alt="Soutenir SpaceTide" /></a>

[Vérifier votre téléchargement](../RELEASING.md#verify-a-download) &nbsp;·&nbsp; [Vérifications de la version et sommes de contrôle](https://github.com/zitahdev/SpaceTide/releases/latest) &nbsp;·&nbsp; [Signaler un problème de sécurité en privé](../../SECURITY.md)

[Site web](https://www.spacetide.app/fr/) &nbsp;·&nbsp; [Ce qu’il fait](#tour) &nbsp;·&nbsp; [Sa vitesse](#speed) &nbsp;·&nbsp; [Comparaison des versions payante et gratuite](#free) &nbsp;·&nbsp; [Compilez-le vous-même](#build) &nbsp;·&nbsp; [Guide d’utilisation](https://www.spacetide.app/fr/guide)

</div>

![SpaceTide montre un disque plein sous forme de carte, ouvre le plus gros dossier et transforme la carte en d’autres graphiques](images/fr/tour.webp)

<p align="center"><strong>Open source. Pas de pub. Pas de compte. Vos analyses restent sur votre PC.</strong></p>

## Prudent avec vos fichiers

- **Vérifiez l’éditeur.** Téléchargez SpaceTide uniquement depuis [spacetide.app](https://www.spacetide.app/fr/get) ou depuis [SourceForge](https://sourceforge.net/projects/spacetide/). Faites un clic droit sur l’installeur et choisissez **Propriétés → Signatures numériques**. Sélectionnez **Zitah LLC** et regardez les **Détails**. Le [téléchargeur de 212 KB](../RELEASING.md#verify-a-download) reste le même d’une version à l’autre. Il contrôle l’empreinte SHA-256, la signature, l’éditeur et l’édition du dernier installeur avant de l’ouvrir.
- **Commencez sans droits d’administrateur.** L’analyse standard lit ce à quoi votre compte Windows a accès. L’[analyse rapide](../how-it-works.md#two-scanners) demande l’autorisation de lire les enregistrements du système de fichiers du disque.
- **Voyez ce qui quitte votre PC.** Vous pouvez désactiver la recherche automatique de mises à jour. [Ce que l’application envoie pour les mises à jour et les installations payantes](../how-it-works.md#checking-for-a-newer-version) · [Politique de confidentialité](https://www.spacetide.app/fr/privacy)
- **Regardez avant de modifier.** « Supprimer », « Renommer » et « Nettoyage » montrent ce qu’ils vont changer. « Supprimer » utilise par défaut la [Corbeille](../how-it-works.md#moving-items-to-the-recycle-bin). « Nettoyage » supprime définitivement les éléments que vous approuvez. Sur les lecteurs NTFS pris en charge, vous pouvez [vider la Corbeille](../how-it-works.md#emptying-the-recycle-bin) en suivant la progression en direct, mettre en pause et arrêter.
- **Si une copie échoue, l’original reste.** Quand vous déplacez des fichiers vers un autre disque, SpaceTide [relit la copie](../how-it-works.md#move-checks-before-removing-originals) par défaut avant de supprimer l’original. Vous pouvez annuler les déplacements et les renommages depuis le journal des actions.

[Lire les tests de sécurité des fichiers](../../src/Spacetide/Cli/Tests/DataSafetyFixtures.cs) · [Lancer les tests vous-même](../../CONTRIBUTING.md#testing-a-change)

<a id="speed"></a>

## Rapide, mesures à l’appui

<img src="images/fr/speed-small-files.svg" alt="Copier 10 000 petits fichiers : SpaceTide 0,94 s, Robocopy 1,56 s, FastCopy 1,65 s, TeraCopy 2,69 s, Windows 12,36 s" width="100%" />

<img src="images/fr/speed-large-file.svg" alt="Copier un fichier de 5 GB : SpaceTide 1,30 s, FastCopy 1,48 s, Robocopy 1,52 s, Windows 2,22 s, TeraCopy 3,57 s" width="100%" />

<img src="images/fr/speed-scan.svg" alt="Analyser un disque de 3,3 TB : SpaceTide 1,41 s, WizTree 6,56 s, WinDirStat 7,29 s, TreeSize Free 23,72 s" width="100%" />

**N’importe quel fichier en une milliseconde environ.** SpaceTide parcourt les noms de 3 millions de fichiers en 1,7 ms, à chaque lettre que vous tapez.

**Le plus rapide dans 10 tests de copie sur 12** face à Windows, Robocopy, TeraCopy et FastCopy. Il renomme aussi 20 000 fichiers en 0,43 s. SpaceTide vide une Corbeille de 10 000 petits fichiers en 0,14 s. Windows met 1,30 s.

Temps médians sur un seul PC : Windows 11, Ryzen 9 9950X3D, SSD Samsung 990 PRO et Crucial T705. L’analyse a été chronométrée avec SpaceTide Free 1.4.0. Pour les copies, le chrono tourne jusqu’à ce que chaque fichier soit sur le disque. Windows désigne la copie de l’Explorateur de fichiers lui-même, sans sa fenêtre, et Robocopy a tourné avec le plus rapide de quatre réglages. Vos disques et vos fichiers donneront d’autres temps.

[Tous les résultats de copie, même ceux où nous n’avons pas gagné](../copy-benchmarks.md) &nbsp;·&nbsp; [Tous les résultats d’analyse](../benchmarks.md) &nbsp;·&nbsp; [Les graphiques sur le site web](https://www.spacetide.app/fr/benchmarks)

<a id="uses"></a>

## Qu’allez-vous en faire ?

- **Le nouveau jeu réclame 80 GB ce soir.** Ouvrez **Gros fichiers**, et les enregistrements oubliés et les vieux installeurs s’alignent, du plus gros au plus petit. **Applis et jeux** montre la place que chaque jeu prend vraiment et désinstalle ceux que vous avez terminés.
- **« Ce disque était à moitié vide le mois dernier. »** **Modifications du disque** compare deux analyses et nomme chaque fichier et chaque dossier qui a grossi, et de combien.
- **Les photos sont sur la carte, sur le PC et sur le disque de sauvegarde.** La page **Gestionnaire de fichiers** ouvre les trois côte à côte. Parcourez-les comme un mur d’images, voyez ce qui manque dans la sauvegarde et copiez-le.
- **400 GB doivent passer sur le nouveau SSD.** Collez dans l’Explorateur de fichiers et SpaceTide prend le relais : pleine vitesse, pause et reprise, et chaque fichier relu avant qu’un original soit supprimé.
- **Il vous faut un fichier parmi deux millions.** Tapez `*.mp4 size:>1gb` et il est là avant que vous ayez fini la ligne.
- **4 000 photos de vacances nommées IMG_0001.** **Renommer** leur donne des dates, des lieux et des numéros. Vous voyez d’abord chaque nouveau nom, et vous pouvez tout annuler.
- **Trois sauvegardes des mêmes photos.** **Doublons** compare ce qu’il y a dans les fichiers, pas seulement leurs noms, et montre combien de place vous récupérez. Dans Google Drive, cela se fait sans rien télécharger.
- **Vous avez supprimé le mauvais dossier.** **Récupérer** part à sa recherche et vous dit quels fichiers sont encore intacts.
- **Ce SSD commence à fatiguer ?** **État du disque** répond en termes simples et teste sa vitesse en moins d’une demi-minute.

<a id="tour"></a>

## Suivez le guide

### Quinze façons de voir votre disque

Plus le bloc est grand, plus il prend de place. Zoomez sur un dossier, dans un graphique ou dans quatre à la fois. Le dossier s’ouvre dans la liste et le chemin en haut ne bouge pas. Faites un clic droit et choisissez **Afficher uniquement ce dossier** pour changer l’emplacement dans Utilisation du disque, Gros fichiers, Types de fichiers et Modifications du disque.

![Le même disque en treemap, sunburst, bulles, flux, camembert 3D et stalactites, l’un après l’autre](images/fr/charts.webp)

### Trouver n’importe quel fichier en une milliseconde environ

Une fois un disque analysé, tapez quelques lettres d’un nom, et la liste est là avant que votre doigt ait quitté la touche. Ajoutez une taille, une date ou un type, puis envoyez ce que vous avez trouvé vers Renommer, Copier / Déplacer ou Supprimer.

![Il reste moins de résultats à chaque lettre tapée, et la carte s’illumine là où ils se trouvent](images/fr/search-typing.webp)

### Faire le ménage et voir la place revenir

**Nettoyage** trouve les caches, les vieux fichiers de mise à jour et les restes, vous dit à chaque fois de quoi il s’agit, et ne supprime que ce que vous cochez. Activez [winapp2.ini](https://github.com/MoscaDotTo/Winapp2) pour chercher aussi les restes de plus de 2 000 autres programmes.

![Nettoyage supprime les caches un par un pendant que l’espace libre du disque augmente](images/fr/cleaning.webp)

### Renommer des milliers de fichiers d’un coup

Ajoutez des fichiers, des dossiers ou un disque entier, et empilez des règles pour les dates, les numéros, les infos des photos et les tags des morceaux. Chaque nouveau nom est à l’écran avant qu’il se passe quoi que ce soit, et vous pouvez tout annuler plus tard.

![Les noms de l’appareil photo deviennent des noms datés et numérotés pendant la saisie d’une règle](images/fr/renaming.webp)

### Copier et déplacer à pleine vitesse

Dans l’application ou avec Ctrl+V dans l’Explorateur de fichiers. Lors de l’installation de la version payante, on vous demande si vous le voulez dans l’Explorateur de fichiers, et vous pouvez changer d’avis à tout moment dans les Paramètres. Remplissez la file d’attente autant que vous voulez, mettez ce que vous voulez en pause, et faites vérifier chaque copie.

![La page « Copier / Déplacer » : ce qui part, la place que ça prend et ce qu’il reste sur l’autre disque](images/fr/copying.webp)

### Tous vos dossiers côte à côte

La page **Gestionnaire de fichiers** ouvre en même temps autant de dossiers qu’il vous en faut, sur n’importe quel lecteur, chacun avec ses propres onglets. Faites glisser les fichiers ou appuyez sur une touche, et ils partent à la même pleine vitesse. Faites une recherche dans un dossier, sur un lecteur ou sur tout le PC, directement dans un panneau, et disposez les panneaux selon votre façon de travailler. C’est un gestionnaire de fichiers à double panneau qui ne s’arrête pas à deux.

SpaceTide copie, déplace et colle avec son propre moteur. Il a battu l’Explorateur de fichiers dans nos 12 tests de copie, et Robocopy dans 10. Un clic droit envoie les fichiers vers **Renommer**, **Doublons** et les autres outils, ou les supprime sur place.

Voyez vos photos en miniatures, lancez un film dans l’aperçu et triez n’importe quel affichage par nom, taille, date ou type d’un clic droit. Marquez vos fichiers avec des couleurs et des notes, ouvrez les fichiers ZIP, 7z et RAR comme des dossiers, connectez-vous à un serveur SFTP ou FTP, ou comparez deux dossiers et copiez seulement ce qui manque. Appuyez sur Espace pour un grand aperçu, et enregistrez votre disposition avec ses dossiers sous un nom.

![Copie de quatre photos sélectionnées entre différents dossiers dans le gestionnaire de fichiers. L’aperçu affiche leurs tailles relatives.](images/fr/files-side-by-side.webp)

### Et les outils pour tout le reste

<table>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/largest-files.png" alt="Les plus gros fichiers d’un disque, filtrés sur les vieilles vidéos, et l’endroit où ils se trouvent" width="100%"><br>
    <strong>Gros fichiers.</strong> Les poids lourds du disque, par type, ancienneté ou nom. Un coup d’œil et vous savez ce qui peut partir.
  </td>
  <td width="50%" valign="top">
<img src="../screenshots/changes.png" alt="L’espace utilisé sur huit semaines, et les fichiers et dossiers qui ont changé" width="100%"><br>
<strong>Modifications du disque.</strong> Voyez votre espace au fil du temps : ce qui a été ajouté et libéré chaque heure, jour ou semaine, aux couleurs de vos dossiers, et chaque fichier nouveau, plus gros ou disparu. Laissez les analyses se faire toutes seules, jusqu’à une par heure, pour en garder la trace. La page indique aussi vers quelle date le lecteur sera plein.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/duplicates.png" alt="Des fichiers qui ont des copies sur deux disques, et l’endroit où sont ces copies" width="100%"><br>
    <strong>Doublons.</strong> Les fichiers que vous avez en double, et les dossiers entiers qui se ressemblent. Il reste toujours un exemplaire de chacun.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/apps-and-games.png" alt="Les applis et les jeux selon la place qu’ils prennent, avec un bouton Désinstaller pour chacun" width="100%"><br>
    <strong>Applis et jeux.</strong> La taille réelle de vos jeux Steam, Epic et Battle.net et de toutes vos applis, avec un bouton pour les désinstaller.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/recover.png" alt="Des fichiers supprimés retrouvés sur un disque, chacun avec son état" width="100%"><br>
    <strong>Récupérer.</strong> Les fichiers supprimés, retrouvés dans la Corbeille, sur le disque lui-même et dans les points de restauration de Windows, chacun vérifié d’abord.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/drive-health.png" alt="Température, usure et vitesse de trois disques, avec un verdict pour chacun" width="100%"><br>
<strong>État du disque.</strong> Température, usure et vitesse, ce que ça veut dire et ce qu’il faut faire. Chaque test de vitesse est conservé, et vous voyez si un lecteur ralentit.
  </td>
</tr>
</table>

### 28 thèmes, ou créez le vôtre

Sombre, clair, éclatant ou discret. Choisissez les couleurs des graphiques, les polices, les icônes et les barres de progression, disposez les pages à votre goût, et profitez du tout en 37 langues.

![La même fenêtre dans onze thèmes, l’un après l’autre](images/fr/themes.webp)

<details>
<summary><strong>Tout le reste de l’application</strong></summary>

- **Supprimer** envoie les fichiers à la Corbeille, les efface pour de bon ou les écrase d’abord. Il ne touchera pas à Windows lui-même.
- **Déposez ou collez** des fichiers, des dossiers et des chemins copiés sur n’importe quelle page, et elle en fait ce qui convient.
- **Les dossiers épinglés** et les disques s’ouvrent d’un clic ou avec Ctrl+1 à Ctrl+9, dans Utilisation du disque et dans Gestionnaire de fichiers.
- **Tâches** montre tout ce qui est en cours ou en attente. Mettez en pause, arrêtez ou changez l’ordre.
- **Journal des actions** garde chaque copie, déplacement, renommage et suppression, et annule ce qui peut l’être, même si vous avez encore renommé ou déplacé les mêmes fichiers depuis. **Journal des erreurs** dit ce qui n’a pas marché et pourquoi, et **Historique des analyses** garde vos analyses.
- **Alertes d’espace disque** près de l’horloge de la barre des tâches, avant qu’un disque soit plein. Un clic montre ce qui le remplit.
- **Compresser** des jeux et des dossiers pour récupérer de la place sans rien supprimer.
- **Autorisations** d’un fichier ou d’un dossier entier, exportées en CSV, Excel, HTML ou texte.
- **Tout au clavier** : les touches de fonction, les flèches pour parcourir les graphiques et trois jeux de raccourcis. F1 les affiche tous.
- Les emplacements **Linux (WSL)** sont en lecture seule. Vous pouvez les analyser, en copier des fichiers vers un autre emplacement et y rechercher des doublons.
- Les disques **exFAT** et **FAT**, et les dossiers réseau.
- **Exports** des analyses, des résultats de recherche et des graphiques en CSV et PNG.
- **Des couleurs pour les daltoniens**, un thème à contraste élevé, du texte plus grand, et l’arabe, l’hébreu, le persan et l’ourdou de droite à gauche.
- **Une ligne de commande** pour les scripts :

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

Le [guide d’utilisation](https://www.spacetide.app/fr/guide) montre chaque page avec des exemples. Une traduction sonne faux ? [Dites-le-nous](https://github.com/zitahdev/SpaceTide/issues).

</details>

<a id="suite"></a>

## La seule application dont vos disques auront besoin

| Pour | Beaucoup installent | SpaceTide propose |
| --- | --- | --- |
| Voir ce qui remplit un disque | WinDirStat, WizTree ou TreeSize | **Utilisation du disque**, quinze graphiques tirés d’une seule analyse |
| Copier et déplacer à pleine vitesse | TeraCopy ou FastCopy | **Copier / Déplacer**, aussi avec Ctrl+V dans l’Explorateur de fichiers |
| Travailler dans plusieurs dossiers côte à côte | OneCommander ou Total Commander | **Gestionnaire de fichiers** |
| Trouver n’importe quel fichier au fil de la frappe | Everything | La zone de recherche des pages **Utilisation du disque** et **Gestionnaire de fichiers** |
| Renommer des milliers de fichiers | Bulk Rename Utility | **Renommer**, avec aperçu et annulation |
| Retrouver des fichiers supprimés | Recuva | **Récupérer** |
| Vérifier l’état d’un disque | CrystalDiskInfo | **État du disque** |

Le tout dans un seul téléchargement de 7,3 MB.

<a id="free"></a>

## Comparaison des versions payante et gratuite

SpaceTide Free n’a aucune limite, ni de temps, ni de fichiers, ni de GB. Analysez, cherchez, copiez, déplacez et nettoyez autant que vous voulez.

| | Payante | Gratuite |
| --- | :---: | :---: |
| Analyser tous les disques, les quinze graphiques, les 28 thèmes | ✅ | ✅ |
| Rechercher, Gros fichiers, Doublons, Modifications du disque, État du disque | ✅ | ✅ |
| **Gestionnaire de fichiers**, avec autant de dossiers côte à côte que vous voulez, archives et serveurs | ✅ | ✅ |
| Copier et déplacer dans SpaceTide | ✅ Sans limite | ✅ Sans limite |
| Nettoyer et compresser | ✅ Sans limite | ✅ Sans limite |
| Supprimer, désinstaller, renommer un fichier ou un dossier, et annuler | ✅ | ✅ |
| [Ouvrir des fichiers et des dossiers depuis le menu contextuel](https://www.spacetide.app/fr/guide#scan-from-file-explorer) | ✅ | ✅ |
| Vider la Corbeille ou restaurer des fichiers qui s’y trouvent | ✅ | ✅ |
| Analyses planifiées, jusqu’à une par heure, qui gardent une trace de vos modifications | ✅ | ✅ |
| Renommer des fichiers par lots, enregistrer les fichiers récupérés sur un autre lecteur, supprimer les doublons cochés ou les remplacer par des liens physiques | ✅ | Aperçu |
| Copier, déplacer et coller dans l’Explorateur de fichiers | ✅ | |
| [« Vider la Corbeille avec SpaceTide… » dans le menu de la Corbeille de Windows](../how-it-works.md#emptying-the-recycle-bin) | ✅ | |
| [Alertes d’espace disque](https://www.spacetide.app/fr/guide#disk-space-alerts), pour les disques et le seuil que vous choisissez | ✅ | |
| Exports, ligne de commande | ✅ | |
| Prix | $10 une seule fois, mises à jour gratuites | $0 |

<div align="center">

<a href="https://www.spacetide.app/fr/get"><img src="images/fr/button-free.svg" width="250" alt="Téléchargement gratuit" /></a>
<a href="https://www.spacetide.app/fr/get"><img src="images/fr/button-full.svg" width="250" alt="Acheter SpaceTide, $10 une seule fois" /></a>

</div>

Utilisez SpaceTide sur autant de vos propres PC que vous voulez, et faites-vous rembourser dans les 30 jours s’il ne vous convient pas. Le code source est public, vous pouvez donc aussi [compiler vous-même l’application complète](#build) gratuitement.

## Vous venez d’un autre outil ?

<details>
<summary>Ce que SpaceTide ajoute à WizTree, WinDirStat, TreeSize, Everything et d’autres</summary>

| Si vous utilisez | SpaceTide ajoute |
| --- | --- |
| [WizTree](https://www.spacetide.app/fr/wiztree-alternative) | La comparaison de deux analyses, les doublons trouvés par leur contenu et le disque vu en quinze graphiques. |
| [WinDirStat](https://www.spacetide.app/fr/windirstat-alternative) | Les dossiers qui ont grossi entre deux analyses, et de quoi déplacer ou renommer d’un coup ce que vous avez trouvé. |
| [TreeSize](https://www.spacetide.app/fr/treesize-alternative) | Historique des analyses, doublons, autorisations, analyses planifiées et ligne de commande dans une seule application à $10, à la maison comme au travail. |
| [SpaceSniffer](https://www.spacetide.app/fr/spacesniffer-alternative) | Quatorze graphiques en plus du treemap, une liste triée juste à côté, et des analyses à comparer plus tard. |
| [Everything](https://www.spacetide.app/fr/everything-search-alternative) | La taille de chaque résultat, l’endroit où il se trouve sur le disque, et de quoi renommer ou déplacer tous les résultats d’un coup, avec annulation. |
| [Bulk Rename Utility](https://www.spacetide.app/fr/bulk-rename-utility-alternative) | Des règles dans l’ordre que vous voulez avec un aperçu de chaque étape, des fichiers tirés d’une recherche sur tout le disque, et l’annulation, même plus tard. |
| [Recuva](https://www.spacetide.app/fr/recuva-alternative) | Chaque fichier vérifié avant d’être déclaré complet, et les points de restauration de Windows comme autre endroit où chercher. |
| [CrystalDiskInfo](https://www.spacetide.app/fr/crystaldiskinfo-alternative) | Un verdict expliqué, des conseils sur ce qu’il faut faire et un test de vitesse, sans droits d’administrateur. |
| [CCleaner](https://www.spacetide.app/fr/ccleaner-alternative) | Chaque élément expliqué avant de disparaître, pas de modification du registre sans votre accord, pas de service en arrière-plan, pas d’abonnement. |

Ce que nous disons des autres outils vient de leurs propres sites web. Les [pages de comparaison](https://www.spacetide.app/fr/compare) citent les sources et indiquent dans quels cas chaque outil est le meilleur choix. Vous avez trouvé une erreur ? [Dites-le-nous](https://github.com/zitahdev/SpaceTide/issues).

</details>

## Configuration requise

De Windows 7 SP1 à Windows 11, x64, avec [.NET Framework 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements). Pour copier avec SpaceTide dans l’Explorateur de fichiers, il faut Windows 10 (à partir du build 19041) ou Windows 11. SpaceTide démarre sans droits d’administrateur et propose de redémarrer avec ces droits pour l’analyse la plus rapide d’un disque entier.

<a id="build"></a>

## Compilez-le vous-même

**Vous obtenez ainsi l’application complète gratuitement.** Il vous faut seulement Windows et les outils de compilation de Microsoft.

1. Installez [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/) en sélectionnant **.NET desktop development**.
2. Choisissez **Code → Download ZIP** ci-dessus. Extrayez l’archive et ouvrez **Spacetide.sln**.
3. Sélectionnez **Release** dans la barre d’outils. Choisissez **Build → Build Solution** (Ctrl+Shift+B).
4. Ouvrez `src\Spacetide\bin\Release\SpaceTide.exe` dans le dossier extrait.

D’autres façons de compiler, l’organisation du projet et l’empaquetage sont décrits dans le [README anglais](../../README.md#build).

## En savoir plus

- [Guide d’utilisation](https://www.spacetide.app/fr/guide) : chaque page de l’application, avec des exemples
- [Comment fonctionne SpaceTide](../how-it-works.md) : l’analyse rapide, le journal des modifications, la vérification des copies, la récupération et l’état du disque
- [Benchmarks](../benchmarks.md) et [benchmarks de copie](../copy-benchmarks.md) : les résultats et ce qui a été utilisé
- [Nouveautés · 1.6.0](../changelog/CHANGELOG.fr.md#160) · [English](../../CHANGELOG.md#160)
- [Contribuer](../../CONTRIBUTING.md) : la carte des sources, la compilation, les tests et les captures d’écran
- [Signalements de sécurité et de confidentialité](../../SECURITY.md) : comment signaler un problème en privé

## Soutenir SpaceTide

Si SpaceTide vous fait gagner du temps, [laissez un pourboire à la hauteur de ce qu’il vaut pour vous](https://www.spacetide.app/fr/support). C’est vous qui choisissez le montant. Les [retours et les rapports de bugs](https://github.com/zitahdev/SpaceTide/issues) aident aussi.

## Politique de signature de code

Zitah LLC signe les téléchargements Windows de SpaceTide, y compris SpaceTide Free. La [politique de publication](../RELEASING.md) explique qui relit le code source, comment les téléchargements sont compilés et comment vérifier une signature.

## Licence

SpaceTide est open source sous la [GNU General Public License (GPL-3.0)](../../LICENSE.md). Vous pouvez l’utiliser, le lire, le compiler, le modifier et le partager. Toute personne qui le transmet, modifié ou non, doit aussi proposer son code source sous la même licence. Les versions précédentes gardent la licence avec laquelle elles sont sorties. Les licences de l’icône, de xxHash et de ChainHash se trouvent dans les [mentions relatives aux tiers](../../THIRD-PARTY-NOTICES.txt).

Les listes de nettoyage que vous pouvez activer dans Nettoyage, winapp2.ini et winapp3.ini, sont l’œuvre du [projet Winapp2](https://github.com/MoscaDotTo/Winapp2) et sont partagées sous licence [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/). Elles ne sont pas fournies avec SpaceTide. Il les télécharge auprès du projet quand vous les demandez.
