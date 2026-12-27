<p align="center">
  <a href="../../README.md">English</a> |
  <a href="README.de.md">Deutsch</a> |
  <a href="README.es.md">Español</a> |
  <a href="README.fr.md">Français</a> |
  <a href="README.it.md">Italiano</a> |
  <a href="README.nl.md">Nederlands</a> |
  <a href="README.pl.md">Polski</a> |
  <a href="README.pt.md">Português (Brasil)</a> |
  <a href="README.sv.md">Svenska</a> |
  <strong>Čeština</strong> |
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

<p align="center"><sub>Tato stránka je překladem <a href="../../README.md">anglického README</a>. <a href="https://github.com/zitahdev/SpaceTide/issues">Dejte nám vědět o chybě</a>.</sub></p>

<div align="center">

<img src="../../src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### Disk je plný. Za pár sekund uvidíte proč.

Rychlá a krásná aplikace pro disky ve vašem počítači s Windows. Ukáže, co je zaplňuje, najde jakýkoli soubor asi za milisekundu, uklidí nepořádek a soubory také kopíruje, přejmenovává a obnovuje.

<a href="https://www.spacetide.app/cs/get"><img src="images/cs/button-free.svg" width="250" alt="Stáhnout zdarma" /></a>
<a href="https://www.spacetide.app/cs/get"><img src="images/cs/button-full.svg" width="250" alt="Získat plnou verzi, $10 jednorázově" /></a>

[Web](https://www.spacetide.app/cs/) &nbsp;·&nbsp; [Co umí](#tour) &nbsp;·&nbsp; [Jak je rychlý](#speed) &nbsp;·&nbsp; [Zdarma, nebo plná verze](#free) &nbsp;·&nbsp; [Sestavte si ho sami](#build) &nbsp;·&nbsp; [Uživatelská příručka](../user-guide.md)

<sub>Windows 7 SP1 až 11, 64bitové &nbsp;·&nbsp; [Licence FSL-1.1-MIT](../../LICENSE.md) &nbsp;·&nbsp; [Přispět přes PayPal](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD)</sub>

</div>

![SpaceTide ukáže plný disk jako mapu, otevře největší složku a mapu promění v další grafy](../screenshots/tour.webp)

<p align="center"><strong>Žádné reklamy. Žádný účet. Vaše skeny zůstávají ve vašem počítači.</strong></p>

<a id="speed"></a>

## Rychlý, a máme to změřené

<img src="images/cs/speed-small-files.svg" alt="Kopírování 10 000 malých souborů: SpaceTide 0,57 s, Robocopy 1,07 s, FastCopy 1,85 s, TeraCopy 2,79 s, Windows 11,17 s" width="100%" />

<img src="images/cs/speed-large-file.svg" alt="Kopírování jednoho 5GB souboru: SpaceTide 1,31 s, FastCopy 1,46 s, Robocopy 1,51 s, Windows 2,21 s, TeraCopy 3,43 s" width="100%" />

<img src="images/cs/speed-scan.svg" alt="Mapa 3,3TB disku: SpaceTide 1,41 s, WizTree 6,56 s, WinDirStat 7,29 s, TreeSize Free 23,72 s" width="100%" />

**Jakýkoli soubor asi za milisekundu.** SpaceTide projde názvy 3 milionů souborů za 1,7 ms, a to s každým písmenem, které napíšete.

**Nejrychlejší v 10 z 12 testů kopírování** proti Windows, Robocopy, TeraCopy a FastCopy. A 20 000 souborů přejmenuje za 0,43 s.

Mediány časů na jednom počítači: Windows 11, Ryzen 9 9950X3D, SSD Samsung 990 PRO a Crucial T705. Skenování bylo změřeno se SpaceTide Free 1.4.0. Čas kopírování běží, dokud není každý soubor na disku. Windows znamená vlastní kopírování Průzkumníka souborů bez jeho okna a Robocopy běžel s nejrychlejším ze čtyř nastavení. S vašimi disky a soubory budou časy jiné.

[Všechny výsledky kopírování, i ty, kde jsme nevyhráli](../copy-benchmarks.md) &nbsp;·&nbsp; [Všechny výsledky skenování](../benchmarks.md) &nbsp;·&nbsp; [Grafy na webu](https://www.spacetide.app/cs/benchmarks)

<a id="uses"></a>

## Na co ho použijete vy?

- **Nová hra chce ještě dnes večer 80 GB.** Otevřete **Největší soubory** a zapomenuté nahrávky a staré instalátory se seřadí od největšího. **Aplikace a hry** ukážou, kolik která hra doopravdy zabírá, a ty dohrané rovnou odinstalujete.
- **„Minulý měsíc byl ten disk z půlky prázdný.“** **Změny** porovnají dva skeny a ukážou, které složky narostly a o kolik.
- **Na nový SSD se musí přestěhovat 400 GB.** Vložte je v Průzkumníku souborů a SpaceTide převezme řízení: plná rychlost, pozastavení a pokračování a každý soubor se znovu přečte, než se odstraní originál.
- **Potřebujete jeden soubor ze dvou milionů.** Napište `*.mp4 size:>1gb` a máte ho dřív, než řádek dopíšete.
- **4 000 fotek z dovolené pojmenovaných IMG_0001.** Stránka **Přejmenovat** jim dá datum, místo a číslo. Každý nový název nejdřív uvidíte a všechno se dá vrátit zpět.
- **Tři zálohy stejných fotek.** **Duplicity** porovnají obsah souborů, nejen jejich názvy, a ukážou, kolik místa získáte zpět.
- **Smazali jste špatnou složku.** Stránka **Obnovit** se po ní podívá a řekne vám, které soubory jsou ještě celé.
- **Dosluhuje tenhle SSD?** **Stav disku** odpoví lidskou řečí a za méně než půl minuty otestuje jeho rychlost.

<a id="tour"></a>

## Pojďte na prohlídku

### Patnáct pohledů na váš disk

Čím větší blok, tím víc místa zabírá. Ukažte na něj, přibližte si ho kolečkem, otevřete ho kliknutím. Zobrazte si jeden graf, nebo čtyři najednou: všechny ukazují složku, ve které právě jste.

![Stejný disk postupně jako treemap, sunburst, bubliny, proudění, 3D výsečový graf a rampouchy](../screenshots/charts.webp)

### Najít jakýkoli soubor asi za milisekundu

Jakmile je disk naskenovaný, napište pár písmen z názvu a seznam je tu dřív, než pustíte klávesu. Přidejte velikost, datum nebo typ a nalezené soubory pošlete na stránku Přejmenovat, Kopírovat / Přesunout nebo Odstranit.

![S každým napsaným písmenem výsledků hledání ubývá a mapa rozsvítí místa, kde leží](../screenshots/search-typing.webp)

### Uklidit nepořádek a dívat se, jak se místo vrací

**Čištění** najde mezipaměti, staré soubory aktualizací a další zbytky, u každé položky řekne, co je zač, a odstraní jen to, co označíte.

![Čištění odstraňuje jednu mezipaměť za druhou a volného místa na disku přibývá](../screenshots/cleaning.webp)

### Přejmenovat tisíce souborů najednou

Skládejte na sebe pravidla pro data, čísla, údaje z fotek a značky skladeb. Každý nový název vidíte na obrazovce dřív, než se cokoli stane, a všechno můžete později vrátit zpět.

![Názvy z fotoaparátu se při psaní pravidla mění na názvy s datem a číslem](../screenshots/renaming.webp)

### Kopírovat a přesouvat plnou rychlostí

V aplikaci nebo přes Ctrl+V v Průzkumníku souborů. Zařaďte do fronty, kolik chcete, cokoli z ní pozastavte a každou kopii si nechte ověřit.

![Stránka „Kopírovat / Přesunout“: co se přenáší, kolik místa to zabere a kolik zbude na druhém disku](../screenshots/copying.webp)

### A nástroje na všechno ostatní

<table>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/largest-files.png" alt="Největší soubory na disku, vyfiltrované na stará videa, a kde leží" width="100%"><br>
    <strong>Největší soubory.</strong> Všechno, co na disku zabírá nejvíc, podle typu, stáří nebo názvu. Jeden pohled a víte, co může pryč.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/changes.png" alt="Využité místo za osm týdnů a složky, které narostly" width="100%"><br>
    <strong>Změny.</strong> Podívejte se, které složky narostly a kdy. Plánované skenování vás varuje dřív, než se disk zaplní.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/duplicates.png" alt="Soubory, které mají kopie na dvou discích, a kde ty kopie leží" width="100%"><br>
    <strong>Duplicity.</strong> Soubory, které máte dvakrát, a celé složky jako přes kopírák. Jedna kopie vždycky zůstane.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/apps-and-games.png" alt="Aplikace a hry podle zabraného místa, každá s tlačítkem „Odinstalovat“" width="100%"><br>
    <strong>Aplikace a hry.</strong> Skutečná velikost vašich her ze Steam, Epic a Battle.net i každé aplikace a tlačítko, kterým je odinstalujete.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/recover.png" alt="Smazané soubory nalezené na disku, u každého je uveden jeho stav" width="100%"><br>
    <strong>Obnovit.</strong> Smazané soubory z Koše, ze samotného disku i z bodů obnovení Windows. Každý se nejdřív zkontroluje.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/drive-health.png" alt="Teplota, opotřebení a rychlost tří disků, s verdiktem pro každý z nich" width="100%"><br>
    <strong>Stav disku.</strong> Teplota, opotřebení a rychlost: co znamenají a co s tím dělat.
  </td>
</tr>
</table>

### 28 motivů, nebo si vytvořte vlastní

Tmavé, světlé, křiklavé i klidné. Vyberte si barvy grafů, písma, ikony a ukazatele průběhu, uspořádejte si stránky a používejte aplikaci v kterémkoli z 25 jazyků.

![Stejné okno v jedenácti motivech, jeden po druhém](../screenshots/themes.webp)

<details>
<summary><strong>Všechno ostatní, co aplikace umí</strong></summary>

- **Odstranit** přesune soubory do Koše, smaže je nadobro, nebo je předtím ještě přepíše. Samotných Windows se nedotkne.
- **Připnuté složky** otevřete jedním kliknutím nebo klávesami Ctrl+1 až Ctrl+9.
- **Úlohy** ukazují všechno, co běží nebo čeká. Pozastavte je, zastavte nebo změňte jejich pořadí.
- **Protokol akcí** uchovává každé kopírování, přesun, přejmenování i smazání a vrátí zpět, co vrátit jde. **Historie skenování** uchovává vaše skeny.
- **Komprimovat** můžete hry i složky: místo získáte zpět a nic přitom nesmažete.
- **Oprávnění** souboru nebo celé složky, s exportem do CSV, Excelu, HTML nebo textu.
- **Všechno z klávesnice**: funkční klávesy, šipky pro pohyb v grafech a tři sady zkratek. F1 je vypíše všechny.
- **Linux (WSL)**, disky **exFAT** a **FAT** a síťové složky.
- **Exporty** skenů, výsledků hledání a grafů do CSV a PNG.
- **Barvy pro barvoslepé**, motiv s vysokým kontrastem, větší text a arabština, perština a urdština zprava doleva.
- **Příkazový řádek** pro skripty:

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

[Uživatelská příručka](../user-guide.md) ukazuje každou stránku na příkladech. Zní něco v překladu divně? [Dejte nám vědět](https://github.com/zitahdev/SpaceTide/issues).

</details>

<a id="suite"></a>

## Jediná aplikace, kterou vaše disky kdy budou potřebovat

| Úkol | Co si mnozí instalují | Co má SpaceTide |
| --- | --- | --- |
| Zjistit, co zaplňuje disk | WinDirStat, WizTree nebo TreeSize | **Procházet**, patnáct grafů z jednoho skenu |
| Kopírovat a přesouvat plnou rychlostí | TeraCopy nebo FastCopy | **Kopírovat / Přesunout**, i přes Ctrl+V v Průzkumníku souborů |
| Najít jakýkoli soubor už při psaní | Everything | Vyhledávací pole na stránce **Procházet** |
| Přejmenovat tisíce souborů | Bulk Rename Utility | **Přejmenovat**, s náhledem a možností vrátit zpět |
| Získat zpět smazané soubory | Recuva | **Obnovit** |
| Zkontrolovat stav disku | CrystalDiskInfo | **Stav disku** |

To všechno v jediném souboru ke stažení o velikosti 6,4 MB.

<a id="free"></a>

## Začněte zdarma. Chcete všechno? Zaplatíte jednou.

| | SpaceTide Free | SpaceTide |
| --- | :---: | :---: |
| Skenování všech disků, všech patnáct grafů, všech 28 motivů | ✅ | ✅ |
| Hledat, Největší soubory, Duplicity, Změny, Stav disku | ✅ | ✅ |
| Přejmenování a obnovení | 100 souborů najednou | ✅ Bez omezení |
| Kopírování a přesun | 100 souborů, 10 GB najednou | ✅ Bez omezení |
| Čištění, komprese a odstranění duplicit | 10 GB najednou | ✅ Bez omezení |
| Mazání, odinstalace a vracení změn | ✅ | ✅ |
| Kopírování, přesun a vkládání v Průzkumníku souborů | | ✅ |
| Plánované skenování, exporty, příkazový řádek | | ✅ |
| Cena | $0 | $10 jednorázově, aktualizace zdarma |

<div align="center">

<a href="https://www.spacetide.app/cs/get"><img src="images/cs/button-free.svg" width="250" alt="Stáhnout zdarma" /></a>
<a href="https://www.spacetide.app/cs/get"><img src="images/cs/button-full.svg" width="250" alt="Získat plnou verzi, $10 jednorázově" /></a>

</div>

Používejte ho na tolika vlastních počítačích, na kolika chcete, a když vám nesedne, můžete do 30 dnů dostat peníze zpět. Zdrojový kód je veřejný, takže si plnou verzi můžete zdarma [sestavit i sami](#build).

## Opatrně s vašimi soubory

- **Vaše skeny zůstávají ve vašem počítači.** Žádný účet a žádné reklamy. Aplikace se ptá spacetide.app, jestli nevyšla novější verze, a můžete to vypnout. [Co při tom odesílá](https://www.spacetide.app/cs/privacy)
- **Vidíte to dřív, než se to stane.** Každé odstranění, přejmenování i čištění ukáže, čeho se dotkne, a smazané soubory jdou do Koše, pokud neurčíte jinak. „Čištění“ trvale odstraní položky, které schválíte.
- **Originál jde pryč až jako poslední.** Při přesunu na jiný disk se každý nový soubor znovu přečte a teprve pak se odstraní ten starý.
- **Rozmysleli jste si to?** Přejmenování a přesuny můžete vrátit zpět v protokolu akcí.
- **Podepsané soubory ke stažení.** Zitah LLC podepisuje každé vydání a u každého souboru ke stažení je uveden jeho SHA-256.

## Přecházíte z jiného nástroje?

<details>
<summary>Co SpaceTide přidává k nástrojům WizTree, WinDirStat, TreeSize, Everything a dalším</summary>

| Pokud používáte | SpaceTide přidává |
| --- | --- |
| [WizTree](https://www.spacetide.app/cs/wiztree-alternative) | Porovnání dvou skenů, hledání duplicit podle obsahu a patnáct grafů jednoho disku. |
| [WinDirStat](https://www.spacetide.app/cs/windirstat-alternative) | Seznam složek, které mezi dvěma skeny narostly, a přesun nebo přejmenování všeho, co najdete, najednou. |
| [TreeSize](https://www.spacetide.app/cs/treesize-alternative) | Historii skenování, duplicity, oprávnění, plánování a příkazový řádek v jedné aplikaci za $10, doma i v práci. |
| [SpaceSniffer](https://www.spacetide.app/cs/spacesniffer-alternative) | Dalších čtrnáct grafů kromě treemapu, seřazený seznam hned vedle něj a skeny, které můžete později porovnat. |
| [Everything](https://www.spacetide.app/cs/everything-search-alternative) | Velikost u každého výsledku, jeho umístění na disku a přejmenování nebo přesun všech výsledků najednou, s možností vrátit to zpět. |
| [Bulk Rename Utility](https://www.spacetide.app/cs/bulk-rename-utility-alternative) | Pravidla v pořadí, jaké chcete, s náhledem každého kroku, přejmenování výsledků hledání z celého disku a možnost vrátit to později zpět. |
| [Recuva](https://www.spacetide.app/cs/recuva-alternative) | Kontrolu každého souboru, než ho označí za úplný, a body obnovení Windows jako další místo, kde hledat. |
| [CrystalDiskInfo](https://www.spacetide.app/cs/crystaldiskinfo-alternative) | Verdikt i s důvodem, radu, co dělat, a test rychlosti, bez oprávnění správce. |
| [CCleaner](https://www.spacetide.app/cs/ccleaner-alternative) | Vysvětlení každé položky, než zmizí, žádný čistič registru, žádnou službu na pozadí, žádné předplatné. |

Co píšeme o jiných nástrojích, pochází z jejich vlastních webů. [Srovnávací stránky](https://www.spacetide.app/cs/compare) uvádějí zdroje a říkají, kde je který nástroj lepší volbou. Našli jste chybu? [Dejte nám vědět](https://github.com/zitahdev/SpaceTide/issues).

</details>

## Požadavky

Windows 7 SP1 až Windows 11, x64, s [.NET Framework 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements). Kopírování pomocí SpaceTide v Průzkumníku souborů vyžaduje Windows 10 (sestavení 19041 nebo novější) nebo Windows 11. SpaceTide se spouští bez oprávnění správce a pro nejrychlejší sken celého disku nabídne, že se spustí znovu jako správce.

<a id="build"></a>

## Sestavte si ho sami

**Takhle získáte plnou aplikaci zdarma.** Potřebujete jen Windows a nástroje pro sestavení od Microsoftu.

1. Nainstalujte [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/) a zaškrtněte **.NET desktop development**.
2. Nahoře zvolte **Code → Download ZIP**. Archiv rozbalte a otevřete **Spacetide.sln**.
3. Na panelu nástrojů vyberte **Release**. Zvolte **Build → Build Solution** (Ctrl+Shift+B).
4. V rozbalené složce otevřete `src\Spacetide\bin\Release\SpaceTide.exe`.

Další způsoby sestavení, strukturu projektu a balení popisuje [anglické README](../../README.md#build).

## Další informace

- [Uživatelská příručka](../user-guide.md): každá stránka aplikace, s příklady
- [Jak SpaceTide funguje](../how-it-works.md): Rychlé skenování, deník změn, ověřování kopií, obnova a stav disku
- [Benchmarky](../benchmarks.md) a [benchmarky kopírování](../copy-benchmarks.md): výsledky a co bylo použito
- [Seznam změn](../../CHANGELOG.md): co se změnilo v každém vydání
- [Jak přispět](../../CONTRIBUTING.md): mapa zdrojového kódu, sestavení, testování a snímky obrazovky
- [Hlášení o zabezpečení a soukromí](../../SECURITY.md): jak problém nahlásit soukromě

## Podpořte SpaceTide

Pokud vám SpaceTide šetří čas, [přispějte přes PayPal tolik, kolik pro vás má cenu](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD). Částku určujete vy. Pomůže i [zpětná vazba a hlášení chyb](https://github.com/zitahdev/SpaceTide/issues).

## Zásady podepisování kódu

Zitah LLC podepisuje soubory SpaceTide ke stažení pro Windows, včetně SpaceTide Free. [Zásady vydávání](../RELEASING.md) vysvětlují, kdo kontroluje zdrojový kód, jak se soubory ke stažení sestavují a jak ověřit podpis.

## Licence

Zdrojový kód SpaceTide je veřejný pod licencí [Functional Source License (FSL-1.1-MIT)](../../LICENSE.md). Můžete ho číst, sestavovat, upravovat a používat doma i v práci, ale nesmíte ho prodávat ani nabízet v konkurenčním komerčním produktu. Každé vydání navíc dva roky po uvedení přechází pod licenci MIT. Licence ikony, xxHash a ChainHash najdete v [oznámeních třetích stran](../../THIRD-PARTY-NOTICES.txt).
