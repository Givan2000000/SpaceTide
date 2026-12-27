<p align="center">
  <a href="../../README.md">English</a> |
  <a href="README.de.md">Deutsch</a> |
  <a href="README.es.md">Español</a> |
  <a href="README.fr.md">Français</a> |
  <a href="README.it.md">Italiano</a> |
  <a href="README.nl.md">Nederlands</a> |
  <a href="README.pl.md">Polski</a> |
  <a href="README.pt.md">Português (Brasil)</a> |
  <strong>Svenska</strong> |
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

<p align="center"><sub>Den här sidan är en översättning av den <a href="../../README.md">engelska README-filen</a>. <a href="https://github.com/zitahdev/SpaceTide/issues">Berätta om du hittar ett fel</a>.</sub></p>

<div align="center">

<img src="../../src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### Din disk är full. Se varför på några sekunder.

En snabb och snygg app för diskarna i din Windows-dator. Den visar vad som fyller dem, hittar vilken fil som helst på ungefär en millisekund, rensar bort skräpet och kan dessutom kopiera, byta namn på och återställa filer.

<a href="https://www.spacetide.app/sv/get"><img src="images/sv/button-free.svg" width="250" alt="Ladda ner gratis" /></a>
<a href="https://www.spacetide.app/sv/get"><img src="images/sv/button-full.svg" width="250" alt="Skaffa hela appen, engångspris $10" /></a>

[Webbplats](https://www.spacetide.app/sv/) &nbsp;·&nbsp; [Vad den gör](#tour) &nbsp;·&nbsp; [Hur snabb den är](#speed) &nbsp;·&nbsp; [Gratis eller hela appen](#free) &nbsp;·&nbsp; [Bygg den själv](#build) &nbsp;·&nbsp; [Användarhandbok](../user-guide.md)

<sub>Windows 7 SP1 till 11, 64-bitars &nbsp;·&nbsp; [Licens FSL-1.1-MIT](../../LICENSE.md) &nbsp;·&nbsp; [Donera med PayPal](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD)</sub>

</div>

![SpaceTide visar en full disk som en karta, öppnar den största mappen och gör om kartan till andra diagram](../screenshots/tour.webp)

<p align="center"><strong>Ingen reklam. Inget konto. Dina skanningar stannar på din dator.</strong></p>

<a id="speed"></a>

## Snabb, och vi har mätt det

<img src="images/sv/speed-small-files.svg" alt="Kopiera 10 000 små filer: SpaceTide 0,57 s, Robocopy 1,07 s, FastCopy 1,85 s, TeraCopy 2,79 s, Windows 11,17 s" width="100%" />

<img src="images/sv/speed-large-file.svg" alt="Kopiera en fil på 5 GB: SpaceTide 1,31 s, FastCopy 1,46 s, Robocopy 1,51 s, Windows 2,21 s, TeraCopy 3,43 s" width="100%" />

<img src="images/sv/speed-scan.svg" alt="Skanna en disk på 3,3 TB: SpaceTide 1,41 s, WizTree 6,56 s, WinDirStat 7,29 s, TreeSize Free 23,72 s" width="100%" />

**Vilken fil som helst på ungefär en millisekund.** SpaceTide går igenom namnen på 3 miljoner filer på 1,7 ms, för varje bokstav du skriver.

**Snabbast i 10 av 12 kopieringstester** mot Windows, Robocopy, TeraCopy och FastCopy. Den byter också namn på 20 000 filer på 0,43 s.

Mediantider på en dator: Windows 11, Ryzen 9 9950X3D och SSD-diskarna Samsung 990 PRO och Crucial T705. Skanningen mättes med SpaceTide Free 1.4.0. Vid kopiering går klockan tills varje fil finns på disken. Windows är Utforskarens egen kopiering, fast utan dess fönster, och Robocopy kördes med den snabbaste av fyra inställningar. Dina diskar och filer ger andra tider.

[Alla kopieringsresultat, även där vi inte vann](../copy-benchmarks.md) &nbsp;·&nbsp; [Alla skanningsresultat](../benchmarks.md) &nbsp;·&nbsp; [Diagram på webbplatsen](https://www.spacetide.app/sv/benchmarks)

<a id="uses"></a>

## Vad ska du använda den till?

- **Det nya spelet behöver 80 GB i kväll.** Öppna **De största filerna** så radar bortglömda inspelningar och gamla installationsfiler upp sig, störst först. **Appar och spel** visar hur mycket plats varje spel egentligen tar och avinstallerar dem du har spelat klart.
- **”Den här disken var halvtom förra månaden.”** **Ändringar** jämför två skanningar och visar vilka mappar som har vuxit, och hur mycket.
- **400 GB ska över till den nya SSD:n.** Klistra in i Utforskaren så tar SpaceTide över: full fart, pausa och fortsätt, och varje fil läses tillbaka innan ett original tas bort.
- **Du behöver en fil av två miljoner.** Skriv `*.mp4 size:>1gb` så finns den där innan du har skrivit klart raden.
- **4 000 semesterbilder som heter IMG_0001.** **Byt namn** ger dem datum, platser och nummer. Du ser varje nytt namn först, och du kan ångra alltihop.
- **Tre säkerhetskopior av samma bilder.** **Dubbletter** jämför vad som finns i filerna, inte bara vad de heter, och visar hur mycket utrymme du får tillbaka.
- **Du tog bort fel mapp.** **Återställ** letar efter den och talar om vilka filer som fortfarande är hela.
- **Håller den här SSD:n på att slitas ut?** **Diskhälsa** svarar i klartext och testar farten på under en halv minut.

<a id="tour"></a>

## Ta en rundtur

### Femton sätt att se din disk

Ju större ett block är, desto mer plats tar det. Peka på det, scrolla in i det, öppna det med ett klick. Visa ett diagram eller fyra på en gång; alla följer med till den mapp du är i.

![Samma disk som trädkarta, sunburst, bubblor, flödesdiagram, 3D-cirkeldiagram och istapp, efter varandra](../screenshots/charts.webp)

### Hitta vilken fil som helst på ungefär en millisekund

När en disk väl är skannad skriver du några bokstäver i ett namn, och listan är där innan fingret har lämnat tangenten. Lägg till en storlek, ett datum eller en typ och skicka sedan det du hittade till Byt namn, Kopiera / Flytta eller Ta bort.

![Sökresultaten blir färre för varje bokstav som skrivs, och kartan lyser upp där de finns](../screenshots/search-typing.webp)

### Rensa bort skräpet och se utrymmet komma tillbaka

**Rensning** hittar cachar, gamla uppdateringsfiler och rester, talar om vad var och en är och tar bara bort det du markerar.

![Rensning tar bort cache efter cache medan det lediga utrymmet på disken växer](../screenshots/cleaning.webp)

### Byt namn på tusentals filer på en gång

Stapla regler för datum, nummer, fotouppgifter och låttaggar. Varje nytt namn syns på skärmen innan något händer, och du kan ta tillbaka alltihop senare.

![Kamerans filnamn blir namn med datum och nummer medan en regel skrivs](../screenshots/renaming.webp)

### Kopiera och flytta i full fart

I appen eller med Ctrl+V i Utforskaren. Köa så mycket du vill, pausa vad du vill och låt varje kopia kontrolleras.

![Sidan Kopiera / Flytta: vad som ska med, hur mycket plats det tar och vad som blir över på den andra disken](../screenshots/copying.webp)

### Och verktygen för allt annat

<table>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/largest-files.png" alt="De största filerna på en disk, filtrerade på gamla videor, och var de ligger" width="100%"><br>
    <strong>De största filerna.</strong> De tyngsta bitarna på disken, efter typ, ålder eller namn. En blick och du vet vad som kan ryka.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/changes.png" alt="Använt utrymme under åtta veckor, och mapparna som har vuxit" width="100%"><br>
    <strong>Ändringar.</strong> Se vilka mappar som har vuxit och när. Schemalagda skanningar varnar dig innan disken är full.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/duplicates.png" alt="Filer med kopior på två diskar, och var kopiorna ligger" width="100%"><br>
    <strong>Dubbletter.</strong> Filer du har två av, och hela mappar som liknar varandra. Ett exemplar av varje blir alltid kvar.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/apps-and-games.png" alt="Appar och spel efter hur mycket plats de tar, alla med en Avinstallera-knapp" width="100%"><br>
    <strong>Appar och spel.</strong> Den verkliga storleken på dina spel från Steam, Epic och Battle.net och på alla appar, plus en knapp för att avinstallera dem.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/recover.png" alt="Borttagna filer som hittats på en disk, och vilket skick var och en är i" width="100%"><br>
    <strong>Återställ.</strong> Borttagna filer från Papperskorgen, från själva disken och från återställningspunkter i Windows, var och en kontrollerad först.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/drive-health.png" alt="Temperatur, slitage och hastighet för tre diskar, med ett omdöme för varje" width="100%"><br>
    <strong>Diskhälsa.</strong> Temperatur, slitage och hastighet, vad det betyder och vad du kan göra åt det.
  </td>
</tr>
</table>

### 28 teman, eller gör ditt eget

Mörkt, ljust, färgstarkt eller lugnt. Välj diagramfärger, typsnitt, ikoner och förloppsindikatorer, ordna sidorna som du vill ha dem och använd appen på 25 språk.

![Samma fönster i elva teman, efter varandra](../screenshots/themes.webp)

<details>
<summary><strong>Allt annat i appen</strong></summary>

- **Ta bort** flyttar filer till Papperskorgen, raderar dem för gott eller skriver över dem först. Windows självt lämnar den i fred.
- **Fästa mappar** ett klick bort, på Ctrl+1 till Ctrl+9.
- **Uppgifter** visar allt som körs eller väntar. Pausa, stoppa eller ändra ordningen.
- **Åtgärdslogg** sparar varje kopiering, flytt, namnbyte och borttagning, och ångrar det som går att ångra. **Skanningshistorik** sparar dina skanningar.
- **Komprimera** spel och mappar och få tillbaka utrymme utan att ta bort något.
- **Behörigheter** för en fil eller en hel mapp, exporterade till CSV, Excel, HTML eller text.
- **Allt från tangentbordet**: funktionstangenter, piltangenter genom diagrammen och tre uppsättningar kortkommandon. F1 visar alla.
- Diskar med **Linux (WSL)**, **exFAT** och **FAT**, och nätverksmappar.
- **Exporter** av skanningar, sökresultat och diagram till CSV och PNG.
- **Färger för färgblinda**, ett tema med hög kontrast, större text, och arabiska, persiska och urdu från höger till vänster.
- **En kommandorad** för skript:

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

[Användarhandboken](../user-guide.md) visar varje sida med exempel. Låter en översättning fel? [Säg till](https://github.com/zitahdev/SpaceTide/issues).

</details>

<a id="suite"></a>

## Den enda appen dina enheter någonsin behöver

| För att | Många installerar | SpaceTide har |
| --- | --- | --- |
| Se vad som fyller en disk | WinDirStat, WizTree eller TreeSize | **Utforska**, femton diagram från en enda skanning |
| Kopiera och flytta i full fart | TeraCopy eller FastCopy | **Kopiera / Flytta**, även med Ctrl+V i Utforskaren |
| Hitta vilken fil som helst medan du skriver | Everything | Sökrutan i **Utforska** |
| Byta namn på tusentals filer | Bulk Rename Utility | **Byt namn**, med förhandsgranskning och ångra |
| Få tillbaka raderade filer | Recuva | **Återställ** |
| Kontrollera en disks hälsa | CrystalDiskInfo | **Diskhälsa** |

Allt i en enda nedladdning på 6,4 MB.

<a id="free"></a>

## Börja gratis. Betala en gång om du vill ha allt.

| | SpaceTide Free | SpaceTide |
| --- | :---: | :---: |
| Skanna alla diskar, alla femton diagram, alla 28 teman | ✅ | ✅ |
| Sök, De största filerna, Dubbletter, Ändringar, Diskhälsa | ✅ | ✅ |
| Byta namn och återställa | 100 filer åt gången | ✅ Inga gränser |
| Kopiera och flytta | 100 filer, 10 GB åt gången | ✅ Inga gränser |
| Rensa, komprimera och ta bort dubbletter | 10 GB åt gången | ✅ Inga gränser |
| Ta bort, avinstallera och ångra | ✅ | ✅ |
| Kopiera, flytta och klistra in i Utforskaren | | ✅ |
| Schemalagda skanningar, exporter, kommandorad | | ✅ |
| Pris | $0 | Engångspris $10, med gratis uppdateringar |

<div align="center">

<a href="https://www.spacetide.app/sv/get"><img src="images/sv/button-free.svg" width="250" alt="Ladda ner gratis" /></a>
<a href="https://www.spacetide.app/sv/get"><img src="images/sv/button-full.svg" width="250" alt="Skaffa hela appen, engångspris $10" /></a>

</div>

Använd SpaceTide på så många egna datorer du vill, och få pengarna tillbaka inom 30 dagar om den inte passar dig. Källkoden är offentlig, så du kan också [bygga hela appen själv](#build) gratis.

## Rädd om dina filer

- **Dina skanningar stannar på din dator.** Inget konto och ingen reklam. Appen frågar spacetide.app om det finns en nyare version, och det kan du stänga av. [Vad den skickar då](https://www.spacetide.app/sv/privacy)
- **Du ser det innan det händer.** Varje borttagning, namnbyte och rensning visar vad som berörs, och borttagna filer hamnar i Papperskorgen om du inte vill något annat. Rensning tar permanent bort de objekt du godkänner.
- **Originalet ryker sist.** Vid flytt till en annan disk läses varje ny fil tillbaka innan den gamla tas bort.
- **Ändrat dig?** Namnbyten och flyttar kan ångras från åtgärdsloggen.
- **Signerade nedladdningar.** Zitah LLC signerar varje version, och varje nedladdning visar sin SHA-256.

## Kommer du från ett annat verktyg?

<details>
<summary>Vad SpaceTide tillför jämfört med WizTree, WinDirStat, TreeSize, Everything och andra</summary>

| Om du använder | SpaceTide tillför |
| --- | --- |
| [WizTree](https://www.spacetide.app/sv/wiztree-alternative) | Jämför två skanningar, hitta dubbletter på innehållet och se disken i femton diagram. |
| [WinDirStat](https://www.spacetide.app/sv/windirstat-alternative) | Se vilka mappar som har vuxit mellan två skanningar, och flytta eller byt namn på det du hittat i ett svep. |
| [TreeSize](https://www.spacetide.app/sv/treesize-alternative) | Skanningshistorik, dubbletter, behörigheter, schemalagda skanningar och en kommandorad i en app för $10, hemma och på jobbet. |
| [SpaceSniffer](https://www.spacetide.app/sv/spacesniffer-alternative) | Fjorton diagram till utöver trädkartan, en sorterad lista bredvid och skanningar du kan jämföra senare. |
| [Everything](https://www.spacetide.app/sv/everything-search-alternative) | Storleken vid varje träff, var den ligger på disken, och namnbyte eller flytt av alla träffar på en gång, med ångra. |
| [Bulk Rename Utility](https://www.spacetide.app/sv/bulk-rename-utility-alternative) | Regler i den ordning du vill med förhandsgranskning av varje steg, filer från en sökning på hela disken, och ångra i efterhand. |
| [Recuva](https://www.spacetide.app/sv/recuva-alternative) | Varje fil kontrolleras innan den kallas komplett, och Windows återställningspunkter är ännu ett ställe att leta på. |
| [CrystalDiskInfo](https://www.spacetide.app/sv/crystaldiskinfo-alternative) | Ett omdöme med motivering, råd om vad du ska göra och ett hastighetstest, utan administratörsrättigheter. |
| [CCleaner](https://www.spacetide.app/sv/ccleaner-alternative) | Varje post förklaras innan den försvinner, ingen registerrensare, ingen bakgrundstjänst, ingen prenumeration. |

Det vi säger om andra verktyg kommer från deras egna webbplatser. [Jämförelsesidorna](https://www.spacetide.app/sv/compare) anger källorna och säger när varje verktyg är det bättre valet. Hittat ett fel? [Säg till](https://github.com/zitahdev/SpaceTide/issues).

</details>

## Systemkrav

Windows 7 SP1 till och med Windows 11, x64, med [.NET Framework 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements). För att kopiera med SpaceTide i Utforskaren behövs Windows 10 (från build 19041) eller Windows 11. SpaceTide startar utan administratörsrättigheter och erbjuder sig att starta om med dem för den snabbaste skanningen av en hel disk.

<a id="build"></a>

## Bygg den själv

**Så bygger du hela appen gratis.** Du behöver bara Windows och Microsofts byggverktyg.

1. Installera [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/) med **.NET desktop development** valt.
2. Välj **Code → Download ZIP** ovan. Packa upp filen och öppna **Spacetide.sln**.
3. Välj **Release** i verktygsfältet. Välj **Build → Build Solution** (Ctrl+Shift+B).
4. Öppna `src\Spacetide\bin\Release\SpaceTide.exe` i den uppackade mappen.

Fler sätt att bygga, projektets uppbyggnad och paketering finns i den [engelska README-filen](../../README.md#build).

## Läs mer

- [Användarhandbok](../user-guide.md): varje sida i appen, med exempel
- [Så fungerar SpaceTide](../how-it-works.md): snabb skanning, ändringsjournalen, kopieverifiering, återställning och diskhälsa
- [Prestandatester](../benchmarks.md) och [kopieringstester](../copy-benchmarks.md): resultat och vad som användes
- [Ändringslogg](../../CHANGELOG.md): vad som ändrades i varje version
- [Bidra](../../CONTRIBUTING.md): kartan över källkoden, bygge, testning och skärmbilder
- [Säkerhets- och integritetsrapporter](../../SECURITY.md): så rapporterar du ett problem privat

## Stöd SpaceTide

Om SpaceTide sparar tid åt dig, [donera vad det är värt för dig med PayPal](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD). Du väljer beloppet. [Feedback och felrapporter](https://github.com/zitahdev/SpaceTide/issues) hjälper också.

## Policy för kodsignering

Zitah LLC signerar nedladdningarna av SpaceTide för Windows, även SpaceTide Free. [Utgivningspolicyn](../RELEASING.md) förklarar vem som granskar källkoden, hur nedladdningar byggs och hur du kontrollerar en signatur.

## Licens

Källkoden till SpaceTide är offentlig under [Functional Source License (FSL-1.1-MIT)](../../LICENSE.md). Du får läsa, bygga, ändra och använda den hemma eller på jobbet, men inte sälja den eller erbjuda den i en konkurrerande kommersiell produkt. Varje version blir dessutom MIT-licensierad två år efter att den har släppts. Licenserna för ikonen, xxHash och ChainHash finns i [meddelandena om tredje part](../../THIRD-PARTY-NOTICES.txt).
