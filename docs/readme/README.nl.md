<p align="center">
  <a href="../../README.md">English</a> |
  <a href="README.de.md">Deutsch</a> |
  <a href="README.es.md">Español</a> |
  <a href="README.fr.md">Français</a> |
  <a href="README.it.md">Italiano</a> |
  <strong>Nederlands</strong> |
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

<p align="center"><sub>Deze pagina is een vertaling van de <a href="../../README.md">Engelse README</a>. <a href="https://github.com/zitahdev/SpaceTide/issues">Meld ons een fout</a>.</sub></p>

<div align="center">

<img src="../../src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### Je schijf zit vol. Zie binnen een paar seconden waarom.

Een snelle, mooie app voor de schijven in je Windows-pc. Hij laat zien wat al die ruimte opslokt, vindt elk bestand in ongeveer een milliseconde, ruimt de rommel op en kan bestanden ook kopiëren, hernoemen en herstellen.

<a href="https://www.spacetide.app/nl/get"><img src="images/nl/button-free.svg" width="250" alt="Gratis downloaden" /></a>
<a href="https://www.spacetide.app/nl/get"><img src="images/nl/button-full.svg" width="250" alt="Haal de volledige app, eenmalig $10" /></a>

[Website](https://www.spacetide.app/nl/) &nbsp;·&nbsp; [Wat het doet](#tour) &nbsp;·&nbsp; [Hoe snel het is](#speed) &nbsp;·&nbsp; [Gratis of volledig](#free) &nbsp;·&nbsp; [Zelf bouwen](#build) &nbsp;·&nbsp; [Gebruikershandleiding](../user-guide.md)

<sub>Windows 7 SP1 tot en met 11, 64-bits &nbsp;·&nbsp; [FSL-1.1-MIT-licentie](../../LICENSE.md) &nbsp;·&nbsp; [Doneren via PayPal](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD)</sub>

</div>

![SpaceTide toont een volle schijf als kaart, opent de grootste map en maakt van de kaart andere grafieken](../screenshots/tour.webp)

<p align="center"><strong>Geen advertenties. Geen account. Je scans blijven op je pc.</strong></p>

<a id="speed"></a>

## Snel, en dat hebben we gemeten

<img src="images/nl/speed-small-files.svg" alt="10.000 kleine bestanden kopiëren: SpaceTide 0,57 s, Robocopy 1,07 s, FastCopy 1,85 s, TeraCopy 2,79 s, Windows 11,17 s" width="100%" />

<img src="images/nl/speed-large-file.svg" alt="Eén bestand van 5 GB kopiëren: SpaceTide 1,31 s, FastCopy 1,46 s, Robocopy 1,51 s, Windows 2,21 s, TeraCopy 3,43 s" width="100%" />

<img src="images/nl/speed-scan.svg" alt="Een schijf van 3,3 TB scannen: SpaceTide 1,41 s, WizTree 6,56 s, WinDirStat 7,29 s, TreeSize Free 23,72 s" width="100%" />

**Elk bestand in ongeveer een milliseconde.** Bij elke letter die je typt, loopt SpaceTide de namen van 3 miljoen bestanden door, in 1,7 ms.

**De snelste in 10 van de 12 kopieertests** tegen Windows, Robocopy, TeraCopy en FastCopy. En 20.000 bestanden hernoemen doet het in 0,43 s.

Mediane tijden op één pc: Windows 11, Ryzen 9 9950X3D en de SSD's Samsung 990 PRO en Crucial T705. De scan is gemeten met SpaceTide Free 1.4.0. Bij het kopiëren loopt de klok tot elk bestand op de schijf staat. Windows is hoe Verkenner zelf kopieert, maar dan zonder het venster, en Robocopy draaide met de snelste van vier instellingen. Met jouw schijven en bestanden krijg je andere tijden.

[Alle kopieerresultaten, ook waar we niet wonnen](../copy-benchmarks.md) &nbsp;·&nbsp; [Alle scanresultaten](../benchmarks.md) &nbsp;·&nbsp; [Grafieken op de website](https://www.spacetide.app/nl/benchmarks)

<a id="uses"></a>

## Wat ga jij ermee doen?

- **De nieuwe game heeft vanavond 80 GB nodig.** Open **De grootste bestanden** en de vergeten opnames en oude installers staan op een rij, de grootste voorop. **Apps en games** laat zien hoeveel ruimte elke game echt inneemt en verwijdert de games die je hebt uitgespeeld.
- **“Vorige maand was deze schijf nog half leeg.”** **Veranderingen** vergelijkt twee scans en laat zien welke mappen zijn gegroeid, en hoeveel.
- **Er moet 400 GB naar de nieuwe SSD.** Plak in Verkenner en SpaceTide neemt het over: volle snelheid, pauzeren en hervatten, en elk bestand wordt teruggelezen voordat een origineel wordt verwijderd.
- **Je zoekt één bestand tussen twee miljoen.** Typ `*.mp4 size:>1gb` en het staat er al voordat je de regel af hebt.
- **4.000 vakantiefoto's die IMG_0001 heten.** **Naam wijzigen** geeft ze een datum, een plaats en een nummer. Je ziet elke nieuwe naam vooraf en kunt alles weer ongedaan maken.
- **Drie back-ups van dezelfde foto's.** **Duplicaten** vergelijkt wat er in de bestanden zit, niet alleen hoe ze heten, en laat zien hoeveel ruimte je terugkrijgt.
- **Je hebt de verkeerde map verwijderd.** **Herstellen** gaat ernaar op zoek en vertelt je welke bestanden nog heel zijn.
- **Raakt deze SSD versleten?** **Schijfstatus** antwoordt in gewone taal en test de snelheid in minder dan een halve minuut.

<a id="tour"></a>

## Loop even mee

### Vijftien manieren om je schijf te zien

Hoe groter het blok, hoe meer ruimte het inneemt. Wijs het aan, scrol erin, klik het open. Zet één grafiek in beeld of vier tegelijk; ze volgen allemaal de map waar je in zit.

![Dezelfde schijf achter elkaar als treemap, zonnestraal, bellen, stroomdiagram, 3D-cirkeldiagram en ijspegel](../screenshots/charts.webp)

### Elk bestand vinden in ongeveer een milliseconde

Is een schijf eenmaal gescand, typ dan een paar letters van een naam en de lijst staat er al voordat je vinger van de toets is. Voeg een grootte, een datum of een soort toe en stuur wat je hebt gevonden naar Naam wijzigen, Kopiëren / Verplaatsen of Verwijderen.

![Met elke getypte letter blijven er minder zoekresultaten over, en de kaart licht op waar ze staan](../screenshots/search-typing.webp)

### De rommel opruimen en de ruimte zien terugkomen

**Opschonen** vindt caches, oude updatebestanden en restjes, vertelt bij elk wat het is en verwijdert alleen wat jij markeert.

![Opschonen verwijdert de caches één voor één terwijl de vrije ruimte op de schijf groeit](../screenshots/cleaning.webp)

### Duizenden bestanden in één keer hernoemen

Stapel regels voor datums, nummers, fotogegevens en muziektags. Elke nieuwe naam staat op het scherm voordat er iets gebeurt, en later kun je alles nog terugdraaien.

![Cameranamen worden namen met datum en nummer terwijl een regel wordt getypt](../screenshots/renaming.webp)

### Op volle snelheid kopiëren en verplaatsen

In de app of met Ctrl+V in Verkenner. Zet zoveel in de wachtrij als je wilt, pauzeer wat je wilt en laat elke kopie controleren.

![De pagina Kopiëren / Verplaatsen: wat er meegaat, hoeveel ruimte het inneemt en wat er op de andere schijf overblijft](../screenshots/copying.webp)

### En de tools voor al het andere

<table>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/largest-files.png" alt="De grootste bestanden op een schijf, gefilterd op oude video's, en waar ze staan" width="100%"><br>
    <strong>De grootste bestanden.</strong> De joekels op je schijf, op soort, leeftijd of naam. Eén blik en je weet wat weg kan.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/changes.png" alt="De gebruikte ruimte over acht weken, en de mappen die zijn gegroeid" width="100%"><br>
    <strong>Veranderingen.</strong> Zie welke mappen zijn gegroeid en wanneer. Geplande scans waarschuwen je voordat de schijf vol zit.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/duplicates.png" alt="Bestanden met kopieën op twee schijven, en waar die kopieën staan" width="100%"><br>
    <strong>Duplicaten.</strong> Bestanden die je dubbel hebt, en hele mappen die op elkaar lijken. Van elk blijft er altijd één over.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/apps-and-games.png" alt="Apps en games, gesorteerd op de ruimte die ze innemen, elk met een knop Verwijderen" width="100%"><br>
    <strong>Apps en games.</strong> De echte grootte van je Steam-, Epic- en Battle.net-games en van elke app, met een knop om ze te verwijderen.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/recover.png" alt="Verwijderde bestanden die op een schijf zijn gevonden, en hoe elk bestand eraan toe is" width="100%"><br>
    <strong>Herstellen.</strong> Verwijderde bestanden uit de Prullenbak, van de schijf zelf en uit de herstelpunten van Windows, stuk voor stuk eerst gecontroleerd.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/drive-health.png" alt="Temperatuur, slijtage en snelheid van drie schijven, elk met een oordeel" width="100%"><br>
    <strong>Schijfstatus.</strong> Temperatuur, slijtage en snelheid, wat ze betekenen en wat je eraan kunt doen.
  </td>
</tr>
</table>

### 28 thema's, of maak er zelf een

Donker, licht, knallend of rustig. Kies de kleuren van de grafieken, lettertypen, pictogrammen en voortgangsbalken, zet de pagina's waar jij ze wilt en gebruik het in 25 talen.

![Hetzelfde venster in elf thema's, na elkaar](../screenshots/themes.webp)

<details>
<summary><strong>Alles wat er nog meer in de app zit</strong></summary>

- **Verwijderen** zet bestanden in de Prullenbak, verwijdert ze voorgoed of overschrijft ze eerst. Van Windows zelf blijft het af.
- **Vastgemaakte mappen** op één klik afstand, onder Ctrl+1 tot en met Ctrl+9.
- **Taken** laat alles zien wat loopt of wacht. Pauzeer, stop of verander de volgorde.
- **Actielogboek** bewaart elke kopie, verplaatsing, naamswijziging en verwijdering, en maakt ongedaan wat ongedaan te maken is. **Scangeschiedenis** bewaart je scans.
- **Comprimeren** van games en mappen geeft je ruimte terug zonder iets te verwijderen.
- **Machtigingen** van een bestand of een hele map, geëxporteerd naar CSV, Excel, HTML of tekst.
- **Alles met het toetsenbord**: functietoetsen, met de pijltjes door de grafieken en drie sets sneltoetsen. Met F1 zie je ze allemaal.
- Schijven met **Linux (WSL)**, **exFAT** en **FAT**, en netwerkmappen.
- **Exports** van scans, zoekresultaten en grafieken naar CSV en PNG.
- **Kleuren voor kleurenblinden**, een thema met hoog contrast, grotere tekst, en Arabisch, Perzisch en Urdu van rechts naar links.
- **Een opdrachtregel** voor scripts:

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

De [gebruikershandleiding](../user-guide.md) laat elke pagina zien, met voorbeelden. Klinkt een vertaling verkeerd? [Laat het ons weten](https://github.com/zitahdev/SpaceTide/issues).

</details>

<a id="suite"></a>

## De enige app die uw schijven ooit nodig hebben

| Wat je wilt | Wat veel mensen installeren | Wat SpaceTide heeft |
| --- | --- | --- |
| Zien wat een schijf vult | WinDirStat, WizTree of TreeSize | **Verkennen**, vijftien grafieken van één scan |
| Op volle snelheid kopiëren en verplaatsen | TeraCopy of FastCopy | **Kopiëren / Verplaatsen**, ook met Ctrl+V in Verkenner |
| Elk bestand vinden terwijl je typt | Everything | Het zoekvak van **Verkennen** |
| Duizenden bestanden hernoemen | Bulk Rename Utility | **Naam wijzigen**, met voorvertoning en ongedaan maken |
| Verwijderde bestanden terughalen | Recuva | **Herstellen** |
| De gezondheid van een schijf controleren | CrystalDiskInfo | **Schijfstatus** |

Alles bij elkaar is één download van 6,4 MB.

<a id="free"></a>

## Begin gratis. Betaal één keer als je alles wilt.

| | SpaceTide Free | SpaceTide |
| --- | :---: | :---: |
| Elke schijf scannen, alle vijftien grafieken, alle 28 thema's | ✅ | ✅ |
| Zoeken, De grootste bestanden, Duplicaten, Veranderingen, Schijfstatus | ✅ | ✅ |
| Hernoemen en herstellen | 100 bestanden per keer | ✅ Geen limieten |
| Kopiëren en verplaatsen | 100 bestanden, 10 GB per keer | ✅ Geen limieten |
| Opschonen, comprimeren en duplicaten verwijderen | 10 GB per keer | ✅ Geen limieten |
| Verwijderen, apps verwijderen en ongedaan maken | ✅ | ✅ |
| Kopiëren, verplaatsen en plakken in Verkenner | | ✅ |
| Geplande scans, exports, opdrachtregel | | ✅ |
| Prijs | $0 | Eenmalig $10, met gratis updates |

<div align="center">

<a href="https://www.spacetide.app/nl/get"><img src="images/nl/button-free.svg" width="250" alt="Gratis downloaden" /></a>
<a href="https://www.spacetide.app/nl/get"><img src="images/nl/button-full.svg" width="250" alt="Haal de volledige app, eenmalig $10" /></a>

</div>

Gebruik SpaceTide op zoveel eigen pc's als je wilt, en krijg binnen 30 dagen je geld terug als het niets voor je is. De broncode is openbaar, dus je kunt [de volledige app ook zelf bouwen](#build), gratis.

## Zuinig op je bestanden

- **Je scans blijven op je pc.** Geen account en geen advertenties. De app vraagt aan spacetide.app of er een nieuwere versie is, en dat kun je uitzetten. [Wat hij dan verstuurt](https://www.spacetide.app/nl/privacy)
- **Je ziet het voordat het gebeurt.** Bij alles wat je verwijdert, hernoemt of opschoont, zie je eerst wat er geraakt wordt, en verwijderde bestanden gaan naar de Prullenbak, tenzij jij het anders wilt. Opschonen verwijdert de items die je goedkeurt definitief.
- **Het origineel gaat als laatste.** Bij verplaatsen naar een andere schijf wordt elk nieuw bestand teruggelezen voordat het oude wordt verwijderd.
- **Toch van gedachten veranderd?** Hernoemen en verplaatsen kun je ongedaan maken vanuit het actielogboek.
- **Ondertekende downloads.** Zitah LLC ondertekent elke release, en bij elke download staat de SHA-256.

## Kom je van een andere tool?

<details>
<summary>Wat SpaceTide toevoegt aan WizTree, WinDirStat, TreeSize, Everything en andere tools</summary>

| Als je dit gebruikt | Voegt SpaceTide dit toe |
| --- | --- |
| [WizTree](https://www.spacetide.app/nl/wiztree-alternative) | Twee scans vergelijken, duplicaten vinden op inhoud en de schijf in vijftien grafieken zien. |
| [WinDirStat](https://www.spacetide.app/nl/windirstat-alternative) | Zien welke mappen tussen twee scans zijn gegroeid, en wat je vindt in één keer verplaatsen of hernoemen. |
| [TreeSize](https://www.spacetide.app/nl/treesize-alternative) | Scangeschiedenis, duplicaten, machtigingen, geplande scans en een opdrachtregel in één app van $10, thuis en op het werk. |
| [SpaceSniffer](https://www.spacetide.app/nl/spacesniffer-alternative) | Nog veertien grafieken naast de treemap, een gesorteerde lijst erbij en scans die je later kunt vergelijken. |
| [Everything](https://www.spacetide.app/nl/everything-search-alternative) | De grootte bij elk resultaat, waar het op de schijf staat, en alle resultaten in één keer hernoemen of verplaatsen, met ongedaan maken. |
| [Bulk Rename Utility](https://www.spacetide.app/nl/bulk-rename-utility-alternative) | Regels in de volgorde die jij wilt met een voorvertoning van elke stap, bestanden uit een zoekopdracht over de hele schijf, en later nog ongedaan maken. |
| [Recuva](https://www.spacetide.app/nl/recuva-alternative) | Elk bestand gecontroleerd voordat het compleet wordt genoemd, en de herstelpunten van Windows als extra plek om te zoeken. |
| [CrystalDiskInfo](https://www.spacetide.app/nl/crystaldiskinfo-alternative) | Een oordeel met de reden erbij, advies over wat je kunt doen en een snelheidstest, zonder beheerdersrechten. |
| [CCleaner](https://www.spacetide.app/nl/ccleaner-alternative) | Elk onderdeel uitgelegd voordat het verdwijnt, geen registeropschoner, geen achtergrondservice, geen abonnement. |

Wat we over andere tools zeggen, komt van hun eigen websites. De [vergelijkingspagina's](https://www.spacetide.app/nl/compare) noemen de bronnen en zeggen waar welke tool de betere keuze is. Foutje gevonden? [Laat het ons weten](https://github.com/zitahdev/SpaceTide/issues).

</details>

## Systeemvereisten

Windows 7 SP1 tot en met Windows 11, x64, met [.NET Framework 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements). Om met SpaceTide te kopiëren in Verkenner heb je Windows 10 (vanaf build 19041) of Windows 11 nodig. SpaceTide start zonder beheerdersrechten en biedt aan om ermee opnieuw te starten voor de snelste scan van een hele schijf.

<a id="build"></a>

## Bouw het zelf

**Zo bouw je de volledige app gratis.** Je hebt alleen Windows en de buildtools van Microsoft nodig.

1. Installeer [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/) met **.NET desktop development** geselecteerd.
2. Kies hierboven **Code → Download ZIP**. Pak het uit en open **Spacetide.sln**.
3. Selecteer **Release** in de werkbalk. Kies **Build → Build Solution** (Ctrl+Shift+B).
4. Open `src\Spacetide\bin\Release\SpaceTide.exe` in de uitgepakte map.

Meer manieren om te bouwen, de projectindeling en het verpakken staan in de [Engelse README](../../README.md#build).

## Meer weten

- [Gebruikershandleiding](../user-guide.md): elke pagina van de app, met voorbeelden
- [Hoe SpaceTide werkt](../how-it-works.md): de snelle scan, het wijzigingslogboek, kopieverificatie, herstel en schijfstatus
- [Benchmarks](../benchmarks.md) en [kopieerbenchmarks](../copy-benchmarks.md): de resultaten en wat er is gebruikt
- [Changelog](../../CHANGELOG.md): wat er in elke release is veranderd
- [Bijdragen](../../CONTRIBUTING.md): de kaart van de broncode, bouwen, testen en schermafbeeldingen
- [Meldingen over beveiliging en privacy](../../SECURITY.md): hoe je een probleem vertrouwelijk meldt

## Steun SpaceTide

Als SpaceTide je tijd bespaart, [doneer dan via PayPal wat het je waard is](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD). Jij kiest het bedrag. [Feedback en bugmeldingen](https://github.com/zitahdev/SpaceTide/issues) helpen ook.

## Beleid voor codeondertekening

Zitah LLC ondertekent de Windows-downloads van SpaceTide, ook SpaceTide Free. Het [releasebeleid](../RELEASING.md) legt uit wie de broncode beoordeelt, hoe downloads worden gebouwd en hoe je een handtekening controleert.

## Licentie

De broncode van SpaceTide is openbaar onder de [Functional Source License (FSL-1.1-MIT)](../../LICENSE.md). Je mag hem lezen, bouwen, aanpassen en thuis of op het werk gebruiken, maar niet verkopen of aanbieden in een concurrerend commercieel product. Elke release krijgt bovendien twee jaar na verschijnen een MIT-licentie. De licenties van het pictogram, xxHash en ChainHash staan in de [kennisgevingen over derden](../../THIRD-PARTY-NOTICES.txt).
