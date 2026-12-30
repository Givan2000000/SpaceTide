<p align="center">
  <a href="../../README.md">English</a> |
  <a href="README.de.md">Deutsch</a> |
  <a href="README.es.md">Español</a> |
  <a href="README.fr.md">Français</a> |
  <a href="README.it.md">Italiano</a> |
  <a href="README.nl.md">Nederlands</a> |
  <a href="README.pl.md">Polski</a> |
  <a href="README.pt.md">Português (Brasil)</a> |
  <a href="README.ro.md">Română</a> |
  <a href="README.sv.md">Svenska</a> |
  <a href="README.da.md">Dansk</a> |
  <strong>Norsk bokmål</strong> |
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

<p align="center"><sub>Denne siden er en oversettelse av den <a href="../../README.md">engelske README-filen</a>. <a href="https://github.com/zitahdev/SpaceTide/issues">Si fra om en feil</a>.</sub></p>

<div align="center">

<img src="../../src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### Stasjonen din er full. Se hvorfor på få sekunder.

En rask og flott app for Windows-PC-en din. Den viser hva som fyller stasjonene, åpner mappene dine side om side, finner en hvilken som helst fil på omtrent et millisekund, rydder bort skrotet, og kopierer, gir nytt navn til og gjenoppretter filer også.

<a href="https://github.com/zitahdev/SpaceTide/releases/latest"><img src="https://img.shields.io/github/v/release/zitahdev/SpaceTide?style=flat&amp;label=latest%20release&amp;color=2468a6" alt="Latest release" /></a>
<a href="https://github.com/zitahdev/SpaceTide/stargazers"><img src="https://img.shields.io/github/stars/zitahdev/SpaceTide?style=flat&amp;label=stars&amp;color=2468a6" alt="Stars on GitHub" /></a>
<img src="https://img.shields.io/badge/Windows-7%20SP1%20to%2011-2468a6" alt="Windows 7 SP1 to 11, 64-bit" />
<a href="../RELEASING.md#verify-a-download"><img src="https://img.shields.io/badge/signed%20by-Zitah%20LLC-2468a6" alt="Signed by Zitah LLC" /></a>
<a href="../../LICENSE.md"><img src="https://img.shields.io/badge/open%20source-GPL--3.0-2468a6" alt="Open source, GPL-3.0" /></a>

[![Listed on Are We Clean Yet?](https://arewecleanyet.org/badges/listed.svg)](https://arewecleanyet.org/apps/spacetide/)

<a href="https://www.spacetide.app/nb/get"><img src="images/nb/button-free.svg" width="250" alt="Last ned gratis" /></a>
<a href="https://www.spacetide.app/nb/get"><img src="images/nb/button-full.svg" width="250" alt="Kjøp SpaceTide, $10 én gang" /></a><br>
<a href="https://www.spacetide.app/nb/support"><img src="images/nb/button-tip.svg" alt="Støtt SpaceTide" /></a>

[Kontroller nedlastingen din](../RELEASING.md#verify-a-download) &nbsp;·&nbsp; [Utgivelseskontroll og kontrollsummer](https://github.com/zitahdev/SpaceTide/releases/latest) &nbsp;·&nbsp; [Meld fra om et sikkerhetsproblem privat](../../SECURITY.md)

[Nettsted](https://www.spacetide.app/nb/) &nbsp;·&nbsp; [Hva den gjør](#tour) &nbsp;·&nbsp; [Hvor rask den er](#speed) &nbsp;·&nbsp; [Betalt versjon og gratisversjon](#free) &nbsp;·&nbsp; [Bygg den selv](#build) &nbsp;·&nbsp; [Brukerhåndbok](https://www.spacetide.app/nb/guide)

</div>

![SpaceTide viser en full stasjon som et kart, åpner den største mappen og gjør kartet om til andre diagrammer](images/nb/tour.webp)

<p align="center"><strong>Åpen kildekode. Ingen reklame. Ingen konto. Skanningene dine blir på PC-en din.</strong></p>

## Varsom med filene dine

- **Sjekk utgiveren.** Last bare ned SpaceTide fra [spacetide.app](https://www.spacetide.app/nb/get) eller [SourceForge](https://sourceforge.net/projects/spacetide/). Høyreklikk på installasjonsprogrammet, og velg **Egenskaper → Digitale signaturer**. Velg **Zitah LLC**, og se på **Detaljer**. [Nedlasteren på 212 KB](../RELEASING.md#verify-a-download) er den samme fra versjon til versjon. Den kontrollerer SHA-256, signatur, utgiver og utgave for det nyeste installasjonsprogrammet før den åpner det.
- **Start uten administratorrettigheter.** Standardskanning leser det Windows-kontoen din har tilgang til. [Hurtigskanning](../how-it-works.md#two-scanners) ber om tillatelse til å lese filsystemoppføringene på stasjonen.
- **Se hva som forlater PC-en din.** Du kan slå av den automatiske oppdateringskontrollen. [Hva appen sender for oppdateringer og betalte installasjoner](../how-it-works.md#checking-for-a-newer-version) · [Personvernerklæring](https://www.spacetide.app/nb/privacy)
- **Se over endringene først.** Slett, Gi nytt navn og Opprydding viser hva de kommer til å endre. Slett bruker [papirkurven](../how-it-works.md#moving-items-to-the-recycle-bin) som standard. Opprydding fjerner for godt det du godkjenner. Du kan [tømme papirkurven](../how-it-works.md#emptying-the-recycle-bin) og følge fremdriften mens det skjer, med Pause og Stopp, på NTFS-stasjoner som støttes.
- **Behold originalen hvis en kopi mislykkes.** Når noe flyttes til en annen stasjon, blir kopien som standard [lest tilbake](../how-it-works.md#move-checks-before-removing-originals) før originalen fjernes. Du kan angre flyttinger og navneendringer fra handlingsloggen.

[Les testene av filsikkerheten](../../src/Spacetide/Cli/Tests/DataSafetyFixtures.cs) · [Kjør testene selv](../../CONTRIBUTING.md#testing-a-change)

<a id="speed"></a>

## Rask, og det er målt

<img src="images/nb/speed-small-files.svg" alt="Kopier 10 000 små filer: SpaceTide 0,94 s, Robocopy 1,56 s, FastCopy 1,65 s, TeraCopy 2,69 s, Windows 12,36 s" width="100%" />

<img src="images/nb/speed-large-file.svg" alt="Kopier én fil på 5 GB: SpaceTide 1,30 s, FastCopy 1,48 s, Robocopy 1,52 s, Windows 2,22 s, TeraCopy 3,57 s" width="100%" />

<img src="images/nb/speed-scan.svg" alt="Skann en 3,3 TB-stasjon: SpaceTide 1,41 s, WizTree 6,56 s, WinDirStat 7,29 s, TreeSize Free 23,72 s" width="100%" />

**En hvilken som helst fil på omtrent et millisekund.** SpaceTide går gjennom navnene på 3 millioner filer på 1,7 ms, for hver bokstav du skriver.

**Raskest i 10 av 12 kopieringstester** mot Windows, Robocopy, TeraCopy og FastCopy. Den gir også 20 000 filer nytt navn på 0,43 s. SpaceTide tømmer en papirkurv med 10 000 små filer på 0,14 s. Windows bruker 1,30 s.

Mediantider på én PC: Windows 11, Ryzen 9 9950X3D og SSD-ene Samsung 990 PRO og Crucial T705. Skanningen ble målt med SpaceTide Free 1.4.0. Kopieringstiden løper til hver fil er på stasjonen. Windows er Filutforskers egen kopiering uten vinduet, og Robocopy kjørte med den raskeste av fire innstillinger. Med dine stasjoner og filer blir tidene andre.

[Alle kopieringsresultater, også de vi ikke vant](../copy-benchmarks.md) &nbsp;·&nbsp; [Alle skanneresultater](../benchmarks.md) &nbsp;·&nbsp; [Diagrammer på nettstedet](https://www.spacetide.app/nb/benchmarks)

<a id="uses"></a>

## Hva skal du bruke den til?

- **Det nye spillet trenger 80 GB i kveld.** Åpne **Største filer**, så stiller glemte opptak og gamle installasjonsprogrammer seg på rekke, de største først. **Apper og spill** viser hvor mye plass hvert spill egentlig tar, og lar deg fjerne dem du er ferdig med.
- **«Denne stasjonen var halvtom forrige måned.»** **Diskendringer** sammenligner to skanninger og navngir hver fil og mappe som har vokst, og hvor mye.
- **Bildene ligger på kortet, på PC-en og på backupdisken.** **Filbehandler** åpner alle tre side om side. Se gjennom dem som en vegg av bilder, finn ut hva som mangler i sikkerhetskopien, og kopier det over.
- **400 GB skal over på den nye SSD-en.** Lim inn i Filutforsker, så tar SpaceTide over: full fart, pause og fortsett, og hver fil leses tilbake før en original fjernes.
- **Du trenger én fil blant to millioner.** Skriv `*.mp4 size:>1gb`, så er den der før du er ferdig med linjen.
- **4 000 feriebilder som heter IMG_0001.** **Gi nytt navn** gir dem datoer, steder og numre. Du ser hvert nye navn først, og du kan angre alt sammen.
- **Tre sikkerhetskopier av de samme bildene.** **Duplikater** sammenligner det som er i filene, ikke bare navnene, og viser hvor mye plass du får tilbake. I Google Disk skjer det uten at noe lastes ned.
- **Du slettet feil mappe.** **Gjenopprett** leter etter den og forteller deg hvilke filer som fortsatt er hele.
- **Er denne SSD-en i ferd med å bli utslitt?** **Diskhelse** svarer med vanlige ord og tester hastigheten på under et halvt minutt.

<a id="tour"></a>

## Bli med på en omvisning

### Femten måter å se stasjonen din på

Jo større blokken er, desto mer plass tar den. Zoom inn i en mappe i ett diagram eller i fire på én gang. Mappen åpnes i listen, og banen øverst blir stående. Høyreklikk og velg **Vis bare denne mappen** for å endre plasseringen for Diskbruk, Største filer, Filtyper og Diskendringer.

![Et trekart, en solstråle, bobler, et flytdiagram, et 3D-sektordiagram og en istapp av den samme stasjonen, etter hverandre](images/nb/charts.webp)

### Finn en hvilken som helst fil på omtrent et millisekund

Når en stasjon først er skannet, skriver du noen bokstaver av et navn, og listen er der før fingeren har sluppet tasten. Legg til en størrelse, en dato eller en type, og send det du fant, videre til Gi nytt navn, Kopier / Flytt eller Slett.

![Søkeresultatene blir færre for hver bokstav som skrives, og kartet lyser opp der de ligger](images/nb/search-typing.webp)

### Rydd bort skrotet og se plassen komme tilbake

**Opprydding** finner hurtigbuffere, gamle oppdateringsfiler og rester, sier hva hver av dem er, og sletter bare det du merker. Slå på [winapp2.ini](https://github.com/MoscaDotTo/Winapp2) for å lete etter rester fra mer enn 2 000 andre programmer.

![Opprydding fjerner hurtigbuffere én etter én mens den ledige plassen på stasjonen vokser](images/nb/cleaning.webp)

### Gi tusenvis av filer nytt navn på én gang

Legg til filer, mapper eller en hel stasjon, og kombiner regler for datoer, numre, bildeopplysninger og musikktagger. Hvert nye navn står på skjermen før noe skjer, og du kan ta alt tilbake senere.

![Navn fra kameraet blir til navn med dato og nummer mens en regel skrives](images/nb/renaming.webp)

### Kopier og flytt i full fart

Kopier i appen, eller slå på **Kopier og flytt i Filutforsker** og trykk bare Ctrl+V der. Når du installerer betalingsversjonen, blir du spurt om du vil ha dette, og du kan endre det i **Innstillinger** når som helst. Legg så mye du vil i kø, sett hva som helst av det på pause, og få hver kopi kontrollert.

![Siden Kopier / Flytt: hva som skal over, hvor mye plass det tar, og hva som er igjen på den andre stasjonen](images/nb/copying.webp)

### Ha alle mappene dine side om side

**Filbehandler** åpner så mange mapper du trenger samtidig, på hvilken som helst stasjon og hver med sine egne faner. Dra filer over, eller trykk på en tast, så går det i samme fulle fart. Søk i en mappe, på en stasjon eller på hele PC-en rett i et panel, og flytt rundt på panelene til de passer slik du jobber. Det er en filbehandler med to paneler som ikke stopper ved to.

SpaceTide kopierer, flytter og limer inn med sin egen motor. Den slo Filutforsker i alle våre 12 kopieringstester og Robocopy i 10. Høyreklikk for å sende filer videre til **Gi nytt navn**, **Duplikater** og de andre verktøyene, eller slett dem med en gang.

Se bildene dine som miniatyrbilder, spill av en film i forhåndsvisningen, og høyreklikk for å sortere hvilken som helst visning etter navn, størrelse, dato eller type. Merk filer med farger og notater, åpne ZIP-, 7z- og RAR-filer som mapper, koble til en SFTP- eller FTP-server, eller sammenlign to mapper og kopier over bare det som mangler. Trykk på mellomrom for en stor forhåndsvisning, og lagre oppsettet med mappene under et navn.

![Kopierer fire utvalgte bilder mellom mapper i filbehandleren. Forhåndsvisningen viser de relative størrelsene.](images/nb/files-side-by-side.webp)

### Og verktøyene til alt det andre

<table>
<tr>
  <td width="50%" valign="top">
<img src="../screenshots/largest-files.png" alt="De største filene på en stasjon, filtrert til gamle videoer, og hvor de ligger" width="100%"><br>
<strong>Største filer.</strong> De største filene på stasjonen, etter type, alder eller navn. Ett blikk, og du vet hva som kan ryke.
  </td>
  <td width="50%" valign="top">
<img src="../screenshots/changes.png" alt="Brukt plass over åtte uker, og filene og mappene som har endret seg" width="100%"><br>
<strong>Diskendringer.</strong> Se lagringsplassen din over tid: hva som kom til og ble frigjort hver time, dag eller uke, i fargene til mappene dine, og hver fil som er ny, har vokst eller er borte. La skanninger gå av seg selv, så ofte som hver time, så holdes oversikten ved like. Du får også vite omtrent når stasjonen blir full.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
<img src="../screenshots/duplicates.png" alt="Filer med kopier på to stasjoner, og hvor kopiene ligger" width="100%"><br>
<strong>Duplikater.</strong> Filer du har to av, og hele mapper som ligner på hverandre. Ett eksemplar av hver blir alltid værende.
  </td>
  <td width="50%" valign="top">
<img src="../screenshots/apps-and-games.png" alt="Apper og spill etter plassen de tar, hver med en Avinstaller-knapp" width="100%"><br>
<strong>Apper og spill.</strong> Den virkelige størrelsen på Steam-, Epic- og Battle.net-spillene dine og på hver app, og en knapp for å avinstallere dem.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
<img src="../screenshots/recover.png" alt="Slettede filer funnet på en stasjon, hver med sin tilstand, og et skadet bilde som viser hva som er igjen av det" width="100%"><br>
<strong>Gjenopprett.</strong> Slettede filer fra papirkurven, selve stasjonen og gjenopprettingspunkter i Windows, hver av dem kontrollert først.
  </td>
  <td width="50%" valign="top">
<img src="../screenshots/drive-health.png" alt="Temperatur, slitasje og hastighet for tre stasjoner, med en vurdering av hver" width="100%"><br>
<strong>Diskhelse.</strong> Temperatur, slitasje og hastighet, hva det betyr, og hva du bør gjøre med det. Alle hastighetstester blir lagret, så du ser om en stasjon blir tregere.
  </td>
</tr>
</table>

### 28 temaer, eller lag ditt eget

Mørkt, lyst, sprakende eller rolig. Velg diagramfarger, skrifter, ikoner og fremdriftslinjer, ordne sidene slik du vil, og bruk appen på 37 språk.

![Det samme vinduet i elleve temaer, etter hverandre](images/nb/themes.webp)

<details>
<summary><strong>Alt det andre i appen</strong></summary>

- **Slett** flytter filer til papirkurven, sletter dem for godt eller overskriver dem først. Selve Windows rører den ikke.
- **Dra eller lim inn** filer, mapper og kopierte baner på hvilken som helst side, så gjør den det som passer der.
- **Festede mapper** og stasjoner åpnes med et klikk eller med Ctrl+1 til Ctrl+9, både i Diskbruk og i Filbehandler.
- **Oppgaver** viser alt som kjører eller venter. Sett på pause, stopp eller endre rekkefølgen.
- **Handlingslogg** tar vare på hver kopiering, flytting, navneendring og sletting, og angrer det som kan angres, selv om du har gitt de samme filene nytt navn eller flyttet dem igjen siden. **Feillogg** forteller hva som ikke gikk, og hvorfor, og **Skannelogg** tar vare på skanningene dine.
- **Varsler om diskplass** dukker opp ved klokken på oppgavelinjen før en stasjon er full, og ett klikk viser hva som tar plassen.
- **Komprimer** spill og mapper, og få plass tilbake uten å slette noe.
- **Tillatelser** for en fil eller en hel mappe, eksportert til CSV, Excel, HTML eller tekst.
- **Alt fra tastaturet**: funksjonstaster, piltaster gjennom diagrammene og tre sett med hurtigtaster. F1 viser alle.
- Du har bare lesetilgang til **Linux (WSL)**. Du kan skanne plasseringer, kopiere filer derfra og finne duplikater.
- Stasjoner med **exFAT** og **FAT**, og nettverksmapper.
- **Eksport** av skanninger, søkeresultater og diagrammer til CSV og PNG.
- **Farger for fargeblinde**, et tema med høy kontrast, større tekst, og arabisk, hebraisk, persisk og urdu fra høyre mot venstre.
- **En kommandolinje** for skript:

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

I [brukerhåndboken](https://www.spacetide.app/nb/guide) ser du hver side med eksempler. Er det noe i oversettelsen som skurrer? [Si fra](https://github.com/zitahdev/SpaceTide/issues).

</details>

<a id="suite"></a>

## Den eneste appen stasjonene dine noen gang trenger

| Dette vil du gjøre | Mange installerer | SpaceTide har |
| --- | --- | --- |
| Se hva som fyller en stasjon | WinDirStat, WizTree eller TreeSize | **Diskbruk**, femten diagrammer av én skanning |
| Kopiere og flytte i full fart | TeraCopy eller FastCopy | **Kopier / Flytt**, også med Ctrl+V i Filutforsker |
| Jobbe i mange mapper side om side | OneCommander eller Total Commander | **Filbehandler** |
| Finne en hvilken som helst fil mens du skriver | Everything | Søkefeltet i **Diskbruk** og **Filbehandler** |
| Gi tusenvis av filer nytt navn | Bulk Rename Utility | **Gi nytt navn**, med forhåndsvisning og angring |
| Få tilbake slettede filer | Recuva | **Gjenopprett** |
| Sjekke helsen til en stasjon | CrystalDiskInfo | **Diskhelse** |

Alt sammen er én nedlasting på 7,3 MB.

<a id="free"></a>

## Betalt versjon og gratisversjon

SpaceTide Free har ingen tidsgrense og ingen grense for antall filer eller GB. Skann, søk, kopier, flytt og rydd opp så mye du vil.

| | Betalt | Gratis |
| --- | :---: | :---: |
| Skann alle stasjoner, alle femten diagrammer, alle 28 temaer | ✅ | ✅ |
| Søk, Største filer, Duplikater, Diskendringer, Diskhelse | ✅ | ✅ |
| **Filbehandler** med så mange mapper du vil side om side, arkiver og servere | ✅ | ✅ |
| Kopier og flytt i SpaceTide | ✅ Ingen grenser | ✅ Ingen grenser |
| Rydd opp og komprimer | ✅ Ingen grenser | ✅ Ingen grenser |
| Slett, avinstaller, gi en fil eller mappe nytt navn, og angre | ✅ | ✅ |
| [Åpne filer og mapper fra høyreklikkmenyen](https://www.spacetide.app/nb/guide#scan-from-file-explorer) | ✅ | ✅ |
| Tøm papirkurven, eller hent filer tilbake fra den | ✅ | ✅ |
| Planlagte skanninger, så ofte som hver time, som holder oversikt over endringene dine | ✅ | ✅ |
| Gi flere filer nytt navn samtidig, lagre gjenopprettede filer på en annen stasjon, slette merkede duplikater eller erstatte dem med harde koblinger | ✅ | Forhåndsvisning |
| Kopier, flytt og lim inn i Filutforsker | ✅ | |
| [«Tøm med SpaceTide…» på papirkurven i Windows](../how-it-works.md#emptying-the-recycle-bin) | ✅ | |
| [Varsler om diskplass](https://www.spacetide.app/nb/guide#disk-space-alerts), for stasjonene og grensen du velger | ✅ | |
| Eksport, kommandolinje | ✅ | |
| Pris | $10 én gang, med gratis oppdateringer | $0 |

<div align="center">

<a href="https://www.spacetide.app/nb/get"><img src="images/nb/button-free.svg" width="250" alt="Last ned gratis" /></a>
<a href="https://www.spacetide.app/nb/get"><img src="images/nb/button-full.svg" width="250" alt="Kjøp SpaceTide, $10 én gang" /></a>

</div>

Bruk den på så mange av dine egne PC-er du vil. Er den ikke noe for deg, har du 30 dager på deg til å få pengene tilbake. Kildekoden er åpen for alle, så du kan også [bygge fullversjonen selv](#build), gratis.

## Kommer du fra et annet verktøy?

<details>
<summary>Hva SpaceTide gir deg i tillegg til WizTree, WinDirStat, TreeSize, Everything og andre</summary>

| Hvis du bruker | Gir SpaceTide deg i tillegg |
| --- | --- |
| [WizTree](https://www.spacetide.app/nb/wiztree-alternative) | Sammenlign to skanninger, finn duplikater etter innhold, og se stasjonen i femten diagrammer. |
| [WinDirStat](https://www.spacetide.app/nb/windirstat-alternative) | Se hvilke mapper som vokste mellom to skanninger, og flytt eller gi nytt navn til alt du fant, på én gang. |
| [TreeSize](https://www.spacetide.app/nb/treesize-alternative) | Skannelogg, duplikater, tillatelser, tidsplaner og en kommandolinje i én app til $10, hjemme og på jobb. |
| [SpaceSniffer](https://www.spacetide.app/nb/spacesniffer-alternative) | Fjorten diagrammer til i tillegg til trekartet, en sortert liste ved siden av, og skanninger du kan sammenligne senere. |
| [Everything](https://www.spacetide.app/nb/everything-search-alternative) | Størrelsen ved siden av hvert resultat, hvor det ligger på stasjonen, og nytt navn eller flytting for alle resultatene på én gang, med angring. |
| [Bulk Rename Utility](https://www.spacetide.app/nb/bulk-rename-utility-alternative) | Regler i den rekkefølgen du vil, med forhåndsvisning av hvert trinn, filer rett fra et søk på hele stasjonen, og angring senere. |
| [Recuva](https://www.spacetide.app/nb/recuva-alternative) | Hver fil kontrollert før den kalles fullstendig, og gjenopprettingspunkter i Windows som enda et sted å lete. |
| [CrystalDiskInfo](https://www.spacetide.app/nb/crystaldiskinfo-alternative) | En vurdering med begrunnelse, råd om hva du bør gjøre, og en hastighetstest, uten administratorrettigheter. |
| [CCleaner](https://www.spacetide.app/nb/ccleaner-alternative) | Alt forklart før det forsvinner, registeret i fred med mindre du sier noe annet, ingen tjeneste i bakgrunnen, ikke noe abonnement. |

Det vi sier om andre verktøy, kommer fra deres egne nettsteder. [Sammenligningssidene](https://www.spacetide.app/nb/compare) oppgir kildene og sier når hvert verktøy er det beste valget. Funnet en feil? [Si fra](https://github.com/zitahdev/SpaceTide/issues).

</details>

## Krav

Windows 7 SP1 til og med Windows 11, x64, med [.NET Framework 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements). For å kopiere med SpaceTide i Filutforsker trenger du Windows 10 (build 19041 eller nyere) eller Windows 11. SpaceTide starter uten administratorrettigheter og tilbyr å starte på nytt med dem for den raskeste skanningen av en hel stasjon.

<a id="build"></a>

## Bygg den selv

**Slik bygger du fullversjonen gratis.** Du trenger bare Windows og byggeverktøyene fra Microsoft.

1. Installer [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/) med **.NET desktop development** valgt.
2. Velg **Code → Download ZIP** ovenfor. Pakk ut filen, og åpne **Spacetide.sln**.
3. Velg **Release** på verktøylinjen. Velg **Build → Build Solution** (Ctrl+Shift+B).
4. Åpne `src\Spacetide\bin\Release\SpaceTide.exe` i den utpakkede mappen.

Flere måter å bygge på, oppbygningen av prosjektet og pakking finner du i den [engelske README-filen](../../README.md#build).

## Les mer

- [Brukerhåndbok](https://www.spacetide.app/nb/guide): hver side i appen, med eksempler
- [Slik fungerer SpaceTide](../how-it-works.md): Hurtigskanning, endringsjournalen, kontroll av kopier, gjenoppretting og diskhelse
- [Ytelsestester](../benchmarks.md) og [kopieringstester](../copy-benchmarks.md): resultater og hva som ble brukt
- [Nyheter · 1.6.0](../changelog/CHANGELOG.nb.md#160) · [English](../../CHANGELOG.md#160)
- [Slik bidrar du](../../CONTRIBUTING.md): kart over kildekoden, bygging, testing og skjermbilder
- [Rapporter om sikkerhet og personvern](../../SECURITY.md): slik melder du fra om et problem privat

## Støtt SpaceTide

Hvis SpaceTide sparer deg for tid, kan du [gi tips etter hva den er verdt for deg](https://www.spacetide.app/nb/support). Du velger beløpet. [Tilbakemeldinger og feilrapporter](https://github.com/zitahdev/SpaceTide/issues) hjelper også.

## Retningslinjer for kodesignering

Zitah LLC signerer nedlastingene av SpaceTide for Windows, også SpaceTide Free. [Retningslinjene for utgivelser](../RELEASING.md) forklarer hvem som går gjennom kildekoden, hvordan nedlastingene bygges, og hvordan du kontrollerer en signatur.

## Lisens

SpaceTide har åpen kildekode under [GNU General Public License (GPL-3.0)](../../LICENSE.md). Du kan bruke, lese, bygge, endre og dele den. Den som gir den videre, endret eller ikke, må tilby kildekoden under den samme lisensen. Tidligere versjoner beholder lisensen de kom med. Lisensene for ikonet, xxHash og ChainHash står i [merknadene om tredjeparter](../../THIRD-PARTY-NOTICES.txt).

Rydderlistene du kan slå på i Opprydding, winapp2.ini og winapp3.ini, er laget av [Winapp2-prosjektet](https://github.com/MoscaDotTo/Winapp2) og delt under [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/). De følger ikke med SpaceTide. Appen laster dem ned fra prosjektet når du ber om dem.
