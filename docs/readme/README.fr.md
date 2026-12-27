<p align="center">
  <a href="../../README.md">English</a> |
  <a href="README.de.md">Deutsch</a> |
  <a href="README.es.md">Español</a> |
  <strong>Français</strong> |
  <a href="README.it.md">Italiano</a> |
  <a href="README.nl.md">Nederlands</a> |
  <a href="README.pl.md">Polski</a> |
  <a href="README.pt.md">Português (Brasil)</a> |
  <a href="README.sv.md">Svenska</a> |
  <a href="README.cs.md">Čeština</a> |
  <a href="README.tr.md">Türkçe</a> |
  <a href="README.ru.md">Русский</a> |
  <a href="README.uk.md">Українська</a> |
  <a href="README.zh.md">简体中文</a> |
  <a href="README.ja.md">日本語</a> |
  <a href="README.ko.md">한국어</a> |
  <a href="README.vi.md">Tiếng Việt</a> |
  <a href="README.id.md">Bahasa Indonesia</a> |
  <a href="README.ms.md">Bahasa Melayu</a> |
  <a href="README.th.md">ไทย</a> |
  <a href="README.hi.md">हिन्दी</a> |
  <a href="README.bn.md">বাংলা</a> |
  <a href="README.ar.md">العربية</a> |
  <a href="README.fa.md">فارسی</a> |
  <a href="README.ur.md">اردو</a>
</p>

<p align="center"><sub>Cette page est une traduction du <a href="../../README.md">README anglais</a>. <a href="https://github.com/zitahdev/SpaceTide/issues">Signalez-nous une erreur</a>.</sub></p>

<div align="center">

<img src="../../src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### Votre disque est plein. Voyez pourquoi en quelques secondes.

Une application belle et rapide pour les disques de votre PC Windows. Elle montre ce qui les remplit, trouve n’importe quel fichier en une milliseconde environ, fait le ménage, et sait aussi copier, renommer et récupérer des fichiers.

<a href="https://www.spacetide.app/fr/get"><img src="images/fr/button-free.svg" width="250" alt="Téléchargement gratuit" /></a>
<a href="https://www.spacetide.app/fr/get"><img src="images/fr/button-full.svg" width="250" alt="Obtenir l’application complète, $10 une seule fois" /></a>

[Site web](https://www.spacetide.app/fr/) &nbsp;·&nbsp; [Ce qu’il fait](#tour) &nbsp;·&nbsp; [Sa vitesse](#speed) &nbsp;·&nbsp; [Gratuit ou complet](#free) &nbsp;·&nbsp; [Compilez-le vous-même](#build) &nbsp;·&nbsp; [Guide d’utilisation](../user-guide.md)

<sub>Windows 7 SP1 à 11, 64 bits &nbsp;·&nbsp; [Licence FSL-1.1-MIT](../../LICENSE.md) &nbsp;·&nbsp; [Faire un don avec PayPal](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD)</sub>

</div>

![SpaceTide montre un disque plein sous forme de carte, ouvre le plus gros dossier et transforme la carte en d’autres graphiques](../screenshots/tour.webp)

<p align="center"><strong>Pas de pub. Pas de compte. Vos analyses restent sur votre PC.</strong></p>

<a id="speed"></a>

## Rapide, mesures à l’appui

<img src="images/fr/speed-small-files.svg" alt="Copier 10 000 petits fichiers : SpaceTide 0,57 s, Robocopy 1,07 s, FastCopy 1,85 s, TeraCopy 2,79 s, Windows 11,17 s" width="100%" />

<img src="images/fr/speed-large-file.svg" alt="Copier un fichier de 5 GB : SpaceTide 1,31 s, FastCopy 1,46 s, Robocopy 1,51 s, Windows 2,21 s, TeraCopy 3,43 s" width="100%" />

<img src="images/fr/speed-scan.svg" alt="Analyser un disque de 3,3 TB : SpaceTide 1,41 s, WizTree 6,56 s, WinDirStat 7,29 s, TreeSize Free 23,72 s" width="100%" />

**N’importe quel fichier en une milliseconde environ.** SpaceTide parcourt les noms de 3 millions de fichiers en 1,7 ms, à chaque lettre que vous tapez.

**Le plus rapide dans 10 tests de copie sur 12** face à Windows, Robocopy, TeraCopy et FastCopy. Il renomme aussi 20 000 fichiers en 0,43 s.

Temps médians sur un seul PC : Windows 11, Ryzen 9 9950X3D, SSD Samsung 990 PRO et Crucial T705. L’analyse a été chronométrée avec SpaceTide Free 1.4.0. Pour les copies, le chrono tourne jusqu’à ce que chaque fichier soit sur le disque. Windows désigne la copie de l’Explorateur de fichiers lui-même, sans sa fenêtre, et Robocopy a tourné avec le plus rapide de quatre réglages. Vos disques et vos fichiers donneront d’autres temps.

[Tous les résultats de copie, même ceux où nous n’avons pas gagné](../copy-benchmarks.md) &nbsp;·&nbsp; [Tous les résultats d’analyse](../benchmarks.md) &nbsp;·&nbsp; [Les graphiques sur le site web](https://www.spacetide.app/fr/benchmarks)

<a id="uses"></a>

## Qu’allez-vous en faire ?

- **Le nouveau jeu réclame 80 GB ce soir.** Ouvrez **Gros fichiers**, et les enregistrements oubliés et les vieux installeurs s’alignent, du plus gros au plus petit. **Applis et jeux** montre la place que chaque jeu prend vraiment et désinstalle ceux que vous avez terminés.
- **« Ce disque était à moitié vide le mois dernier. »** **Modifications** compare deux analyses et montre quels dossiers ont grossi, et de combien.
- **400 GB doivent passer sur le nouveau SSD.** Collez dans l’Explorateur de fichiers et SpaceTide prend le relais : pleine vitesse, pause et reprise, et chaque fichier relu avant qu’un original soit supprimé.
- **Il vous faut un fichier parmi deux millions.** Tapez `*.mp4 size:>1gb` et il est là avant que vous ayez fini la ligne.
- **4 000 photos de vacances nommées IMG_0001.** **Renommer** leur donne des dates, des lieux et des numéros. Vous voyez d’abord chaque nouveau nom, et vous pouvez tout annuler.
- **Trois sauvegardes des mêmes photos.** **Doublons** compare ce qu’il y a dans les fichiers, pas seulement leurs noms, et montre combien de place vous récupérez.
- **Vous avez supprimé le mauvais dossier.** **Récupérer** part à sa recherche et vous dit quels fichiers sont encore intacts.
- **Ce SSD commence à fatiguer ?** **État du disque** répond en termes simples et teste sa vitesse en moins d’une demi-minute.

<a id="tour"></a>

## Suivez le guide

### Quinze façons de voir votre disque

Plus le bloc est grand, plus il prend de place. Survolez-le, zoomez dedans à la molette, ouvrez-le d’un clic. Affichez un graphique ou quatre à la fois ; tous suivent le dossier où vous êtes.

![Le même disque en treemap, sunburst, bulles, flux, camembert 3D et stalactites, l’un après l’autre](../screenshots/charts.webp)

### Trouver n’importe quel fichier en une milliseconde environ

Une fois un disque analysé, tapez quelques lettres d’un nom, et la liste est là avant que votre doigt ait quitté la touche. Ajoutez une taille, une date ou un type, puis envoyez ce que vous avez trouvé vers Renommer, Copier / Déplacer ou Supprimer.

![Il reste moins de résultats à chaque lettre tapée, et la carte s’illumine là où ils se trouvent](../screenshots/search-typing.webp)

### Faire le ménage et voir la place revenir

**Nettoyage** trouve les caches, les vieux fichiers de mise à jour et les restes, vous dit à chaque fois de quoi il s’agit, et ne supprime que ce que vous cochez.

![Nettoyage supprime les caches un par un pendant que l’espace libre du disque augmente](../screenshots/cleaning.webp)

### Renommer des milliers de fichiers d’un coup

Empilez des règles pour les dates, les numéros, les infos des photos et les tags des morceaux. Chaque nouveau nom est à l’écran avant qu’il se passe quoi que ce soit, et vous pouvez tout annuler plus tard.

![Les noms de l’appareil photo deviennent des noms datés et numérotés pendant la saisie d’une règle](../screenshots/renaming.webp)

### Copier et déplacer à pleine vitesse

Dans l’application ou avec Ctrl+V dans l’Explorateur de fichiers. Remplissez la file d’attente autant que vous voulez, mettez ce que vous voulez en pause, et faites vérifier chaque copie.

![La page « Copier / Déplacer » : ce qui part, la place que ça prend et ce qu’il reste sur l’autre disque](../screenshots/copying.webp)

### Et les outils pour tout le reste

<table>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/largest-files.png" alt="Les plus gros fichiers d’un disque, filtrés sur les vieilles vidéos, et l’endroit où ils se trouvent" width="100%"><br>
    <strong>Gros fichiers.</strong> Les poids lourds du disque, par type, ancienneté ou nom. Un coup d’œil et vous savez ce qui peut partir.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/changes.png" alt="L’espace utilisé sur huit semaines, et les dossiers qui ont grossi" width="100%"><br>
    <strong>Modifications.</strong> Voyez quels dossiers ont grossi, et quand. Les analyses planifiées vous préviennent avant que le disque soit plein.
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
    <strong>État du disque.</strong> Température, usure et vitesse, ce que ça veut dire et ce qu’il faut faire.
  </td>
</tr>
</table>

### 28 thèmes, ou créez le vôtre

Sombre, clair, éclatant ou discret. Choisissez les couleurs des graphiques, les polices, les icônes et les barres de progression, disposez les pages à votre goût, et profitez du tout en 25 langues.

![La même fenêtre dans onze thèmes, l’un après l’autre](../screenshots/themes.webp)

<details>
<summary><strong>Tout le reste de l’application</strong></summary>

- **Supprimer** envoie les fichiers à la Corbeille, les efface pour de bon ou les écrase d’abord. Il ne touchera pas à Windows lui-même.
- **Dossiers épinglés** à portée de clic, sur Ctrl+1 à Ctrl+9.
- **Tâches** montre tout ce qui est en cours ou en attente. Mettez en pause, arrêtez ou changez l’ordre.
- **Journal des actions** garde chaque copie, déplacement, renommage et suppression, et annule ce qui peut l’être. **Historique des analyses** garde vos analyses.
- **Compresser** des jeux et des dossiers pour récupérer de la place sans rien supprimer.
- **Autorisations** d’un fichier ou d’un dossier entier, exportées en CSV, Excel, HTML ou texte.
- **Tout au clavier** : les touches de fonction, les flèches pour parcourir les graphiques et trois jeux de raccourcis. F1 les affiche tous.
- Les disques **Linux (WSL)**, **exFAT** et **FAT**, et les dossiers réseau.
- **Exports** des analyses, des résultats de recherche et des graphiques en CSV et PNG.
- **Des couleurs pour les daltoniens**, un thème à contraste élevé, du texte plus grand, et l’arabe, le persan et l’ourdou de droite à gauche.
- **Une ligne de commande** pour les scripts :

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

Le [guide d’utilisation](../user-guide.md) montre chaque page avec des exemples. Une traduction sonne faux ? [Dites-le-nous](https://github.com/zitahdev/SpaceTide/issues).

</details>

<a id="suite"></a>

## La seule application dont vos disques auront besoin

| Pour | Beaucoup installent | SpaceTide propose |
| --- | --- | --- |
| Voir ce qui remplit un disque | WinDirStat, WizTree ou TreeSize | **Explorer**, quinze graphiques tirés d’une seule analyse |
| Copier et déplacer à pleine vitesse | TeraCopy ou FastCopy | **Copier / Déplacer**, aussi avec Ctrl+V dans l’Explorateur de fichiers |
| Trouver n’importe quel fichier au fil de la frappe | Everything | La zone de recherche d’**Explorer** |
| Renommer des milliers de fichiers | Bulk Rename Utility | **Renommer**, avec aperçu et annulation |
| Retrouver des fichiers supprimés | Recuva | **Récupérer** |
| Vérifier l’état d’un disque | CrystalDiskInfo | **État du disque** |

Le tout dans un seul téléchargement de 6,4 MB.

<a id="free"></a>

## Commencez gratuitement. Payez une seule fois si vous voulez tout.

| | SpaceTide Free | SpaceTide |
| --- | :---: | :---: |
| Analyser tous les disques, les quinze graphiques, les 28 thèmes | ✅ | ✅ |
| Rechercher, Gros fichiers, Doublons, Modifications, État du disque | ✅ | ✅ |
| Renommer et récupérer | 100 fichiers à la fois | ✅ Sans limite |
| Copier et déplacer | 100 fichiers, 10 GB à la fois | ✅ Sans limite |
| Nettoyer, compresser et supprimer les doublons | 10 GB à la fois | ✅ Sans limite |
| Supprimer, désinstaller et annuler | ✅ | ✅ |
| Copier, déplacer et coller dans l’Explorateur de fichiers | | ✅ |
| Analyses planifiées, exports, ligne de commande | | ✅ |
| Prix | $0 | $10 une seule fois, mises à jour gratuites |

<div align="center">

<a href="https://www.spacetide.app/fr/get"><img src="images/fr/button-free.svg" width="250" alt="Téléchargement gratuit" /></a>
<a href="https://www.spacetide.app/fr/get"><img src="images/fr/button-full.svg" width="250" alt="Obtenir l’application complète, $10 une seule fois" /></a>

</div>

Utilisez SpaceTide sur autant de vos propres PC que vous voulez, et faites-vous rembourser dans les 30 jours s’il ne vous convient pas. Le code source est public, vous pouvez donc aussi [compiler vous-même l’application complète](#build) gratuitement.

## Prudent avec vos fichiers

- **Vos analyses restent sur votre PC.** Pas de compte et pas de pub. L’application demande à spacetide.app s’il existe une version plus récente, et vous pouvez désactiver cette vérification. [Ce qu’elle envoie à ce moment-là](https://www.spacetide.app/fr/privacy)
- **Vous le voyez avant que ça arrive.** Chaque suppression, renommage ou nettoyage montre ce qui sera touché, et les fichiers supprimés vont à la Corbeille, sauf si vous en décidez autrement. « Nettoyage » supprime définitivement les éléments que vous approuvez.
- **L’original part en dernier.** Lors d’un déplacement vers un autre disque, chaque nouveau fichier est relu avant que l’ancien soit supprimé.
- **Vous avez changé d’avis ?** Les renommages et les déplacements s’annulent depuis le journal des actions.
- **Téléchargements signés.** Zitah LLC signe chaque version, et chaque téléchargement affiche son SHA-256.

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
| [CCleaner](https://www.spacetide.app/fr/ccleaner-alternative) | Chaque élément expliqué avant de disparaître, pas de nettoyeur de registre, pas de service en arrière-plan, pas d’abonnement. |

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

- [Guide d’utilisation](../user-guide.md) : chaque page de l’application, avec des exemples
- [Comment fonctionne SpaceTide](../how-it-works.md) : l’analyse rapide, le journal des modifications, la vérification des copies, la récupération et l’état du disque
- [Benchmarks](../benchmarks.md) et [benchmarks de copie](../copy-benchmarks.md) : les résultats et ce qui a été utilisé
- [Notes de version](../../CHANGELOG.md) : ce qui a changé dans chaque version
- [Contribuer](../../CONTRIBUTING.md) : la carte des sources, la compilation, les tests et les captures d’écran
- [Signalements de sécurité et de confidentialité](../../SECURITY.md) : comment signaler un problème en privé

## Soutenir SpaceTide

Si SpaceTide vous fait gagner du temps, [donnez ce qu’il vaut pour vous avec PayPal](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD). C’est vous qui choisissez le montant. Les [retours et les rapports de bugs](https://github.com/zitahdev/SpaceTide/issues) aident aussi.

## Politique de signature de code

Zitah LLC signe les téléchargements Windows de SpaceTide, y compris SpaceTide Free. La [politique de publication](../RELEASING.md) explique qui relit le code source, comment les téléchargements sont compilés et comment vérifier une signature.

## Licence

Le code source de SpaceTide est public sous la [Functional Source License (FSL-1.1-MIT)](../../LICENSE.md). Vous pouvez le lire, le compiler, le modifier et l’utiliser à la maison ou au travail, mais pas le vendre ni le proposer dans un produit commercial concurrent. Chaque version passe aussi sous licence MIT deux ans après sa sortie. Les licences de l’icône, de xxHash et de ChainHash se trouvent dans les [mentions relatives aux tiers](../../THIRD-PARTY-NOTICES.txt).
