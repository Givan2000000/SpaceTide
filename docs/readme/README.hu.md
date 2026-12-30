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
  <a href="README.nb.md">Norsk bokmål</a> |
  <a href="README.fi.md">Suomi</a> |
  <a href="README.cs.md">Čeština</a> |
  <a href="README.sk.md">Slovenčina</a> |
  <strong>Magyar</strong> |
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

<p align="center"><sub>Ez az oldal az <a href="../../README.md">angol README</a> fordítása. <a href="https://github.com/zitahdev/SpaceTide/issues">Hibát talált? Szóljon nekünk</a>.</sub></p>

<div align="center">

<img src="../../src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### Megtelt a meghajtója. Másodpercek alatt megtudja, miért.

Gyors, szép alkalmazás a windowsos PC-jére. Megmutatja, mi tölti meg a meghajtóit, egymás mellett nyitja meg a mappáit, nagyjából egy ezredmásodperc alatt megtalál bármilyen fájlt, eltakarítja a szemetet, és fájlokat is másol, átnevez és helyreállít.

<a href="https://github.com/zitahdev/SpaceTide/releases/latest"><img src="https://img.shields.io/github/v/release/zitahdev/SpaceTide?style=flat&amp;label=latest%20release&amp;color=2468a6" alt="Latest release" /></a>
<a href="https://github.com/zitahdev/SpaceTide/stargazers"><img src="https://img.shields.io/github/stars/zitahdev/SpaceTide?style=flat&amp;label=stars&amp;color=2468a6" alt="Stars on GitHub" /></a>
<img src="https://img.shields.io/badge/Windows-7%20SP1%20to%2011-2468a6" alt="Windows 7 SP1 to 11, 64-bit" />
<a href="../RELEASING.md#verify-a-download"><img src="https://img.shields.io/badge/signed%20by-Zitah%20LLC-2468a6" alt="Signed by Zitah LLC" /></a>
<a href="../../LICENSE.md"><img src="https://img.shields.io/badge/open%20source-GPL--3.0-2468a6" alt="Open source, GPL-3.0" /></a>

[![Listed on Are We Clean Yet?](https://arewecleanyet.org/badges/listed.svg)](https://arewecleanyet.org/apps/spacetide/)

<a href="https://www.spacetide.app/hu/get"><img src="images/hu/button-free.svg" width="250" alt="Ingyenes letöltés" /></a>
<a href="https://www.spacetide.app/hu/get"><img src="images/hu/button-full.svg" width="250" alt="SpaceTide vásárlása, Egyszeri $10" /></a><br>
<a href="https://www.spacetide.app/hu/support"><img src="images/hu/button-tip.svg" alt="A SpaceTide támogatása" /></a>

[Ellenőrizze a letöltött fájlt](../RELEASING.md#verify-a-download) &nbsp;·&nbsp; [Kiadási ellenőrzések és ellenőrző összegek](https://github.com/zitahdev/SpaceTide/releases/latest) &nbsp;·&nbsp; [Biztonsági hiba bizalmas bejelentése](../../SECURITY.md)

[Webhely](https://www.spacetide.app/hu/) &nbsp;·&nbsp; [Mit tud?](#tour) &nbsp;·&nbsp; [Milyen gyors?](#speed) &nbsp;·&nbsp; [A fizetős és az ingyenes verzió összehasonlítása](#free) &nbsp;·&nbsp; [Készítse el maga](#build) &nbsp;·&nbsp; [Felhasználói útmutató](https://www.spacetide.app/hu/guide)

</div>

![A SpaceTide térképként mutat egy teli meghajtót, megnyitja a legnagyobb mappát, majd más diagramokká alakítja a térképet](images/hu/tour.webp)

<p align="center"><strong>Nyílt forráskód. Nincs hirdetés. Nincs fiók. A beolvasásai a saját PC-jén maradnak.</strong></p>

## Vigyáz a fájljaira

- **Ellenőrizze a kiadót.** A SpaceTide-ot csak a [spacetide.app](https://www.spacetide.app/hu/get) vagy a [SourceForge](https://sourceforge.net/projects/spacetide/) oldaláról töltse le. Kattintson a jobb gombbal a telepítőre, és nyissa meg a **Tulajdonságok → Digitális aláírások** lapot. Jelölje ki a **Zitah LLC** sort, és nézze meg a **Részletek** ablakot. A [212 KB-os letöltőprogram](../RELEASING.md#verify-a-download) minden kiadásnál ugyanaz marad. A legújabb telepítőnek előbb ellenőrzi az SHA-256-kivonatát, az aláírását, a kiadóját és a változatát, és csak utána nyitja meg.
- **Induljon rendszergazdai jogok nélkül.** A normál beolvasás azt olvassa, amihez a Windows-fiókja hozzáfér. A [gyors beolvasás](../how-it-works.md#two-scanners) engedélyt kér, hogy elolvashassa a meghajtó fájlrendszerének rekordjait.
- **Lássa, mi hagyja el a PC-jét.** Az automatikus frissítéskeresést kikapcsolhatja. [Mit küld az alkalmazás a frissítésekhez és a megvásárolt telepítésekhez](../how-it-works.md#checking-for-a-newer-version) · [Adatvédelmi szabályzat](https://www.spacetide.app/hu/privacy)
- **Előbb nézze át, mi változik.** A Törlés, az Átnevezés és a Tisztítás megmutatja, mit fog módosítani. A Törlés alapértelmezés szerint a [Lomtárat](../how-it-works.md#moving-items-to-the-recycle-bin) használja. A Tisztítás véglegesen eltávolítja azt, amit Ön jóváhagy. A támogatott NTFS-meghajtókon a [Lomtár ürítését](../how-it-works.md#emptying-the-recycle-bin) élőben követheti, szüneteltetheti és leállíthatja.
- **Ha egy másolás nem sikerül, az eredeti megmarad.** Ha másik meghajtóra helyez át valamit, a SpaceTide alapértelmezés szerint [visszaolvassa a másolatot](../how-it-works.md#move-checks-before-removing-originals), mielőtt eltávolítja az eredetit. Az áthelyezéseket és az átnevezéseket a műveletnaplóból vonhatja vissza.

[Nézze meg a fájlbiztonsági teszteket](../../src/Spacetide/Cli/Tests/DataSafetyFixtures.cs) · [Futtassa le őket maga is](../../CONTRIBUTING.md#testing-a-change)

<a id="speed"></a>

## Gyors, és ezt meg is mértük

<img src="images/hu/speed-small-files.svg" alt="10 000 kis fájl másolása: SpaceTide 0,94 s, Robocopy 1,56 s, FastCopy 1,65 s, TeraCopy 2,69 s, Windows 12,36 s" width="100%" />

<img src="images/hu/speed-large-file.svg" alt="Egy 5 GB-os fájl másolása: SpaceTide 1,30 s, FastCopy 1,48 s, Robocopy 1,52 s, Windows 2,22 s, TeraCopy 3,57 s" width="100%" />

<img src="images/hu/speed-scan.svg" alt="Egy 3,3 TB-os meghajtó feltérképezése: SpaceTide 1,41 s, WizTree 6,56 s, WinDirStat 7,29 s, TreeSize Free 23,72 s" width="100%" />

**Bármilyen fájl nagyjából egy ezredmásodperc alatt.** A SpaceTide minden beírt betűnél 3 millió fájl nevén fut végig, 1,7 ms alatt.

**12 másolási tesztből 10-ben a leggyorsabb** a Windows, a Robocopy, a TeraCopy és a FastCopy ellen. Ráadásul 20 000 fájlt 0,43 s alatt nevez át. Egy 10 000 kis fájlt tartalmazó Lomtárat a SpaceTide 0,14 s alatt ürít ki. A Windowsnak 1,30 s kell hozzá.

Mediánidők egyetlen PC-n: Windows 11, Ryzen 9 9950X3D, Samsung 990 PRO és Crucial T705 SSD. A beolvasást a SpaceTide Free 1.4.0 verziójával mértük. A másolás ideje addig ketyeg, amíg minden fájl a meghajtóra nem kerül. A Windows itt a Fájlkezelő saját másolása az ablaka nélkül, a Robocopy pedig négy beállítás közül a leggyorsabbal futott. Az Ön meghajtóin és fájljaival más idők jönnek ki.

[Minden másolási eredmény, az is, ahol nem mi nyertünk](../copy-benchmarks.md) &nbsp;·&nbsp; [Minden beolvasási eredmény](../benchmarks.md) &nbsp;·&nbsp; [Diagramok a webhelyen](https://www.spacetide.app/hu/benchmarks)

<a id="uses"></a>

## Mire fogja használni?

- **Az új játéknak még ma este kell 80 GB.** Nyissa meg a **Legnagyobb fájlok** oldalt, és máris sorban állnak az elfelejtett felvételek és a régi telepítők, elöl a legnagyobbak. Az **Appok és játékok** megmutatja, mennyi helyet foglal valójában egy-egy játék, és eltávolíthatja azokat, amelyeket már végigjátszott.
- **„Ez a meghajtó múlt hónapban még félig üres volt.”** A **Lemezváltozások** összehasonlít két beolvasást, és megnevez minden fájlt és mappát, amely nagyobb lett, azt is, hogy mennyivel.
- **A fotók a kártyán, a gépen és a biztonsági mentés meghajtóján vannak.** A **Fájlmenedzser** mindhármat egymás mellett nyitja meg. Nézze végig őket képfalként, lássa, mi hiányzik a mentésből, és másolja át.
- **400 GB költözik az új SSD-re.** Illessze be a Fájlkezelőben, és a SpaceTide átveszi a munkát: teljes sebesség, szünet és folytatás, és minden fájlt visszaolvas, mielőtt egy eredetit eltávolítana.
- **Egyetlen fájl kell kétmillióból.** Írja be, hogy `*.mp4 size:>1gb`, és már ott is van, mielőtt a sor végére érne.
- **4000 nyaralási fotó, mind IMG_0001 és társai.** Az **Átnevezés** dátumot, helyszínt és sorszámot ad nekik. Minden új nevet előre lát, és az egészet vissza is vonhatja.
- **Három biztonsági mentés ugyanazokról a fotókról.** A **Duplikátumok** azt hasonlítja össze, ami a fájlokban van, nem csak a nevüket, és megmutatja, mennyi helyet kap vissza. A Google Drive-on ehhez semmit sem kell letöltenie.
- **Rossz mappát törölt.** A **Helyreállítás** megkeresi, és megmondja, mely fájlok épek még.
- **A végét járja az az SSD?** A **Meghajtó állapota** érthetően válaszol, és fél percen belül a sebességét is leteszteli.

<a id="tour"></a>

## Nézzen körül

### Tizenöt nézet a meghajtójáról

Minél nagyobb a blokk, annál több helyet foglal. Nagyítson bele egy mappába egy diagramon vagy egyszerre négyen. A mappa megnyílik a listában, és felül az útvonal nem mozdul. Kattintson a jobb gombbal, és válassza a **Csak ezt a mappát mutassa** parancsot, ha a Lemezhasználat, a Legnagyobb fájlok, a Fájltípusok és a Lemezváltozások oldalon másik helyre szeretne váltani.

![Ugyanaz a meghajtó egymás után fatérképként, napsugárként, buborékokként, folyamként, térbeli kördiagramként és jégcsapként](images/hu/charts.webp)

### Bármilyen fájl nagyjából egy ezredmásodperc alatt

Ha egy meghajtót egyszer beolvasott, írja be a név néhány betűjét, és a lista ott van, mielőtt az ujja elengedné a billentyűt. Tegyen hozzá méretet, dátumot vagy fajtát, majd küldje a találatokat az Átnevezés, a Másolás / Áthelyezés vagy a Törlés oldalra.

![A keresési találatok minden beírt betűvel fogynak, és a térkép felragyog ott, ahol vannak](images/hu/search-typing.webp)

### Takarítsa el a szemetet, és nézze, ahogy visszatér a hely

A **Tisztítás** megtalálja a gyorsítótárakat, a régi frissítési fájlokat és a maradványokat, mindegyikről megmondja, mi az, és csak azt törli, amit Ön megjelöl. Kapcsolja be a [winapp2.ini](https://github.com/MoscaDotTo/Winapp2) listát, és több mint 2000 további program maradványait is megkeresi.

![A Tisztítás egyenként eltávolítja a gyorsítótárakat, közben nő a szabad hely a meghajtón](images/hu/cleaning.webp)

### Nevezzen át több ezer fájlt egyszerre

Adjon hozzá fájlokat, mappákat vagy egy egész meghajtót, és rakjon egymásra szabályokat dátumokkal, sorszámokkal, a fotók adataival és a zeneszámok címkéivel. Minden új név ott van a képernyőn, mielőtt bármi történne, és később az egészet visszacsinálhatja.

![A fényképezőgép fájlnevei dátumozott, számozott nevekké alakulnak, miközben egy szabályt beírnak](images/hu/renaming.webp)

### Másoljon és helyezzen át teljes sebességgel

Másoljon az alkalmazásban, vagy kapcsolja be a **Másolás és áthelyezés a Fájlkezelőben** beállítást, és ott csak nyomjon Ctrl+V-t. A fizetős verzió telepítője megkérdezi, kéri-e ezt, és a **Beállítások** oldalon bármikor módosíthatja. Állítson sorba, amennyit csak akar, szüneteltesse bármelyiket, és ellenőriztessen minden másolatot.

![A Másolás / Áthelyezés oldal: mi megy, mennyi helyet foglal, és mennyi marad a másik meghajtón](images/hu/copying.webp)

### Tartsa egymás mellett az összes mappáját

A **Fájlmenedzser** oldalon egyszerre annyi mappát nyithat meg, amennyi kell, bármelyik meghajtón, mindegyiket saját lapokkal. Húzza át a fájlokat, vagy nyomjon meg egy billentyűt, és ugyanazzal a teljes sebességgel mennek. Keressen egy mappában, egy meghajtón vagy az egész PC-n közvetlenül a panelben, és rendezze úgy a paneleket, ahogyan dolgozni szeret. Kétpaneles fájlkezelő, amely nem áll meg kettőnél.

A SpaceTide saját motorral másol, helyez át és illeszt be. Mind a 12 másolási tesztünkben gyorsabb volt, mint a Fájlkezelő, és 10-ben gyorsabb, mint a Robocopy. Jobb gombbal elküldheti a fájlokat ide: **Átnevezés**, **Duplikátumok** és a többi eszköz, vagy azonnal törölheti őket.

Nézze a fényképeit miniatűrökként, játsszon le egy filmet az előnézetben, és rendezzen a jobb egérgombbal bármilyen nézetet név, méret, dátum vagy típus szerint. Jelölje meg a fájlokat színekkel és jegyzetekkel, nyissa meg a ZIP-, 7z- és RAR-fájlokat mappaként, csatlakozzon egy SFTP- vagy FTP-kiszolgálóhoz, vagy hasonlítson össze két mappát, és csak azt másolja át, ami hiányzik. Nyomja meg a szóközt a nagy előnézethez, és mentse el az elrendezést a mappáival együtt egy néven.

![Négy kiválasztott fotó másolása a fájlkezelőben található mappák között. Az előnézet a képek relatív méretét mutatja.](images/hu/files-side-by-side.webp)

### És eszközök minden máshoz

<table>
<tr>
  <td width="50%" valign="top">
<img src="../screenshots/largest-files.png" alt="Egy meghajtó legnagyobb fájljai régi videókra szűrve, és hogy hol vannak" width="100%"><br>
<strong>Legnagyobb fájlok.</strong> A meghajtó legnagyobb fájljai fajta, kor vagy név szerint. Egy pillantás, és tudja, mi mehet.
  </td>
  <td width="50%" valign="top">
<img src="../screenshots/changes.png" alt="A foglalt hely nyolc hét alatt, és a fájlok és mappák, amelyek megváltoztak" width="100%"><br>
<strong>Lemezváltozások.</strong> Kövesse a tárhelyét az időben: mi került fel és mi szabadult fel óránként, naponta vagy hetente, a mappái színeivel, és minden fájl, amely új, megnőtt vagy eltűnt. Hagyja, hogy a beolvasások maguktól fussanak, akár óránként, és vezessék a naplót. Azt is megmondja, nagyjából mikor telik meg a meghajtó.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
<img src="../screenshots/duplicates.png" alt="Fájlok, amelyekből két meghajtón is van másolat, és hogy hol vannak a másolatok" width="100%"><br>
<strong>Duplikátumok.</strong> Fájlok, amelyek kétszer is megvannak, és egész mappák, amelyek egyformák. Mindegyikből mindig marad egy példány.
  </td>
  <td width="50%" valign="top">
<img src="../screenshots/apps-and-games.png" alt="Appok és játékok a foglalt helyük szerint, mindegyik mellett egy Eltávolítás gombbal" width="100%"><br>
<strong>Appok és játékok.</strong> A Steam-, Epic- és Battle.net-játékai és minden app valódi mérete, és egy gomb az eltávolításukhoz.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
<img src="../screenshots/recover.png" alt="Egy meghajtón talált törölt fájlok, mindegyik az állapotával, és egy sérült fénykép, amely megmutatja, mi maradt belőle" width="100%"><br>
<strong>Helyreállítás.</strong> Törölt fájlok a Lomtárból, magáról a meghajtóról és a Windows visszaállítási pontjaiból, előbb mindegyiket ellenőrizve.
  </td>
  <td width="50%" valign="top">
<img src="../screenshots/drive-health.png" alt="Három meghajtó hőmérséklete, kopása és sebessége, mindegyik értékeléssel" width="100%"><br>
<strong>Meghajtó állapota.</strong> Hőmérséklet, kopás és sebesség: mit jelentenek, és mit tegyen. Minden sebességteszt megmarad, így látja, ha egy meghajtó lassul.
  </td>
</tr>
</table>

### 28 téma, vagy készítsen sajátot

Sötét, világos, harsány vagy nyugodt. Válasszon színeket a diagramokhoz, betűtípusokat, ikonokat és folyamatjelző sávokat, rendezze el az oldalakat, és használja 37 nyelven.

![Ugyanaz az ablak tizenegy témában, egymás után](images/hu/themes.webp)

<details>
<summary><strong>Minden más, ami az alkalmazásban van</strong></summary>

- A **Törlés** a Lomtárba helyezi a fájlokat, végleg törli, vagy előbb felülírja őket. Magához a Windowshoz nem nyúl.
- **Húzzon vagy illesszen be** fájlokat, mappákat és másolt útvonalakat bármelyik oldalra, és az elvégzi velük, ami oda illik.
- A **rögzített mappák** és meghajtók egy kattintással vagy a Ctrl+1-től Ctrl+9-ig terjedő billentyűkkel nyílnak meg, a Lemezhasználat és a Fájlmenedzser oldalon is.
- A **Feladatok** mutat mindent, ami fut vagy vár. Szüneteltesse, állítsa le, vagy módosítsa a sorrendet.
- A **Műveletnapló** megőriz minden másolást, áthelyezést, átnevezést és törlést, és visszavonja, ami visszavonható, akkor is, ha ugyanazokat a fájlokat azóta újra átnevezte vagy áthelyezte. A **Hibanapló** megmondja, mi nem sikerült és miért, a **Beolvasási előzmények** pedig a beolvasásait őrzi meg.
- A **Figyelmeztetés a lemezterületre** az óra mellett jelenik meg, még mielőtt egy meghajtó megtelne, és egy kattintás megmutatja, mi tölti meg.
- A **Tömörítés** helyet szerez vissza a játékokból és mappákból, anélkül hogy bármit törölne.
- Egy fájl vagy egy egész mappa **engedélyei**, CSV-, Excel-, HTML- vagy szövegfájlba exportálva.
- **Billentyűzet mindenhez**: funkcióbillentyűk, nyilak a diagramok bejárásához és három gyorsbillentyű-készlet. Az F1 mindet felsorolja.
- A **Linux (WSL)** helyei csak olvashatók. Átvizsgálhatja őket, fájlokat másolhat ki belőlük, és ismétlődő fájlokat kereshet.
- **exFAT** és **FAT** meghajtók, valamint hálózati mappák.
- Beolvasások, keresési találatok és diagramok **exportálása** CSV- és PNG-fájlba.
- **Színek színtévesztőknek**, nagy kontrasztú téma, nagyobb szöveg, valamint arab, héber, perzsa és urdu jobbról balra.
- **Parancssor** szkriptekhez:

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

A [felhasználói útmutató](https://www.spacetide.app/hu/guide) példákkal mutatja be az összes oldalt. Rosszul hangzik egy fordítás? [Szóljon nekünk](https://github.com/zitahdev/SpaceTide/issues).

</details>

<a id="suite"></a>

## Az egyetlen alkalmazás, amelyre a meghajtóinak valaha szüksége lesz

| Ehhez | Sokan ezt telepítik | A SpaceTide-ban ez van |
| --- | --- | --- |
| Megnézni, mi tölti meg a meghajtót | WinDirStat, WizTree vagy TreeSize | **Lemezhasználat**, tizenöt diagram egyetlen beolvasásból |
| Teljes sebességgel másolni és áthelyezni | TeraCopy vagy FastCopy | **Másolás / Áthelyezés**, a Fájlkezelőben Ctrl+V-vel is |
| Sok mappában dolgozni egymás mellett | OneCommander vagy Total Commander | **Fájlmenedzser** |
| Bármilyen fájlt megtalálni gépelés közben | Everything | A keresőmező a **Lemezhasználat** és a **Fájlmenedzser** oldalon |
| Több ezer fájlt átnevezni | Bulk Rename Utility | **Átnevezés**, előnézettel és visszavonással |
| Törölt fájlokat visszaszerezni | Recuva | **Helyreállítás** |
| Megnézni, egészséges-e egy meghajtó | CrystalDiskInfo | **Meghajtó állapota** |

Mindez egyetlen 7,3 MB méretű letöltésben.

<a id="free"></a>

## A fizetős és az ingyenes verzió összehasonlítása

A SpaceTide Free-ben nincs időkorlát, és sem a fájlok számának, sem a GB-oknak nincs felső határa. Olvasson be, keressen, másoljon, helyezzen át és tisztítson, amennyit csak szeretne.

| | Fizetős | Ingyenes |
| --- | :---: | :---: |
| Minden meghajtó beolvasása, mind a tizenöt diagram, mind a 28 téma | ✅ | ✅ |
| Keresés, Legnagyobb fájlok, Duplikátumok, Lemezváltozások, Meghajtó állapota | ✅ | ✅ |
| **Fájlmenedzser**, akárhány mappával egymás mellett, archívumokkal és kiszolgálókkal | ✅ | ✅ |
| Másolás és áthelyezés a SpaceTide-ban | ✅ Korlátok nélkül | ✅ Korlátok nélkül |
| Tisztítás és tömörítés | ✅ Korlátok nélkül | ✅ Korlátok nélkül |
| Törlés, eltávolítás, egy fájl vagy mappa átnevezése és visszavonás | ✅ | ✅ |
| [Fájlok és mappák megnyitása a helyi menüből](https://www.spacetide.app/hu/guide#scan-from-file-explorer) | ✅ | ✅ |
| A Lomtár ürítése vagy fájlok visszaállítása belőle | ✅ | ✅ |
| Ütemezett beolvasások, akár óránként, amelyek feljegyzik a változásokat | ✅ | ✅ |
| Fájlok csoportos átnevezése, a helyreállított fájlok mentése másik meghajtóra, a megjelölt másolatok törlése vagy cseréje hard linkekre | ✅ | Előnézet |
| Másolás, áthelyezés és beillesztés a Fájlkezelőben | ✅ | |
| [„Ürítés a SpaceTide-dal…” a Windows Lomtárának menüjében](../how-it-works.md#emptying-the-recycle-bin) | ✅ | |
| [Figyelmeztetés a lemezterületre](https://www.spacetide.app/hu/guide#disk-space-alerts), a meghajtókat és a határt Ön választja meg | ✅ | |
| Exportálás, parancssor | ✅ | |
| Ár | Egyszeri $10, ingyenes frissítésekkel | $0 |

<div align="center">

<a href="https://www.spacetide.app/hu/get"><img src="images/hu/button-free.svg" width="250" alt="Ingyenes letöltés" /></a>
<a href="https://www.spacetide.app/hu/get"><img src="images/hu/button-full.svg" width="250" alt="SpaceTide vásárlása, Egyszeri $10" /></a>

</div>

Annyi saját PC-jén használhatja, amennyin csak szeretné. Ha nem vált be, 30 napja van arra, hogy visszakérje a pénzét. A forráskód nyilvános, így a teljes verziót [maga is elkészítheti](#build), ingyen.

## Másik eszközről vált?

<details>
<summary>Mit tesz hozzá a SpaceTide a WizTree, a WinDirStat, a TreeSize, az Everything és mások tudásához</summary>

| Ha ezt használja | A SpaceTide ezt adja hozzá |
| --- | --- |
| [WizTree](https://www.spacetide.app/hu/wiztree-alternative) | Összehasonlít két beolvasást, tartalom alapján talál duplikátumokat, és tizenöt diagramon mutatja a meghajtót. |
| [WinDirStat](https://www.spacetide.app/hu/windirstat-alternative) | Látja, mely mappák nőttek meg két beolvasás között, és amit talált, egy lépésben áthelyezheti vagy átnevezheti. |
| [TreeSize](https://www.spacetide.app/hu/treesize-alternative) | Beolvasási előzmények, duplikátumok, engedélyek, ütemezés és parancssor egyetlen, $10 árú alkalmazásban, otthon és a munkahelyen. |
| [SpaceSniffer](https://www.spacetide.app/hu/spacesniffer-alternative) | Tizennégy további diagram a fatérkép mellé, mellette rendezett lista, és beolvasások, amelyeket később összehasonlíthat. |
| [Everything](https://www.spacetide.app/hu/everything-search-alternative) | Méret minden találat mellett, a helye a meghajtón, és az összes találat átnevezése vagy áthelyezése egyszerre, visszavonással. |
| [Bulk Rename Utility](https://www.spacetide.app/hu/bulk-rename-utility-alternative) | Szabályok abban a sorrendben, ahogy szeretné, minden lépés előnézetével, fájlok egyenesen az egész meghajtón végzett keresésből, és visszavonás később is. |
| [Recuva](https://www.spacetide.app/hu/recuva-alternative) | Minden fájlt ellenőriz, mielőtt épnek nevezné, és a Windows visszaállítási pontjaiban is keres. |
| [CrystalDiskInfo](https://www.spacetide.app/hu/crystaldiskinfo-alternative) | Értékelés indoklással, tanács, hogy mit tegyen, és sebességteszt, rendszergazdai jogok nélkül. |
| [CCleaner](https://www.spacetide.app/hu/ccleaner-alternative) | Minden tételt elmagyaráz, mielőtt eltűnik, a beállításjegyzékhez csak akkor nyúl, ha Ön kéri, nincs háttérszolgáltatás, nincs előfizetés. |

Amit más eszközökről írunk, az a saját webhelyükről származik. Az [összehasonlító oldalak](https://www.spacetide.app/hu/compare) megnevezik a forrásokat, és azt is leírják, mikor jobb választás a másik eszköz. Hibát talált? [Szóljon nekünk](https://github.com/zitahdev/SpaceTide/issues).

</details>

## Rendszerkövetelmények

Windows 7 SP1-től Windows 11-ig, x64, [.NET Framework 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements) keretrendszerrel. A Fájlkezelőben végzett másoláshoz a SpaceTide-nak Windows 10 (19041-es vagy újabb build) vagy Windows 11 kell. A SpaceTide rendszergazdai jogok nélkül indul, és egy teljes meghajtó leggyorsabb beolvasásához felajánlja, hogy ilyen jogokkal induljon újra.

<a id="build"></a>

## Készítse el maga

**Így ingyen elkészítheti a teljes verziót.** Csak Windows és a Microsoft fejlesztőeszközei kellenek hozzá.

1. Telepítse a [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/) programot, és közben jelölje be a **.NET desktop development** összetevőt.
2. Ennek az oldalnak a tetején válassza a **Code → Download ZIP** parancsot. Csomagolja ki a fájlt, és nyissa meg a **Spacetide.sln** nevűt.
3. Az eszköztáron válassza a **Release** beállítást. Kattintson a **Build → Build Solution** parancsra (Ctrl+Shift+B).
4. A kicsomagolt mappában nyissa meg ezt: `src\Spacetide\bin\Release\SpaceTide.exe`.

A fordítás további módjait, a projekt felépítését és a csomagolást az [angol README](../../README.md#build) írja le.

## Tudjon meg többet

- [Felhasználói útmutató](https://www.spacetide.app/hu/guide): az alkalmazás összes oldala, példákkal
- [Így működik a SpaceTide](../how-it-works.md): a gyors beolvasás, a változásnapló, a másolatok ellenőrzése, a helyreállítás és a meghajtók állapota
- [Sebességtesztek](../benchmarks.md) és [másolási tesztek](../copy-benchmarks.md): az eredmények, és hogy mit használtunk hozzájuk
- [Újdonságok · 1.6.0](../changelog/CHANGELOG.hu.md#160) · [English](../../CHANGELOG.md#160)
- [Közreműködés](../../CONTRIBUTING.md): a forráskód térképe, fordítás, tesztelés és képernyőképek
- [Biztonsági és adatvédelmi bejelentések](../../SECURITY.md): hogyan jelenthet be bizalmasan egy problémát

## Támogassa a SpaceTide-ot

Ha a SpaceTide időt takarít meg Önnek, [adjon annyi borravalót, amennyit Önnek megér](https://www.spacetide.app/hu/support). Az összeget Ön választja meg. A [visszajelzések és a hibajelentések](https://github.com/zitahdev/SpaceTide/issues) is sokat segítenek.

## Kódaláírási irányelv

A Zitah LLC aláírja a SpaceTide windowsos letöltéseit, a SpaceTide Free-t is. A [kiadási irányelv](../RELEASING.md) elmondja, ki nézi át a forráskódot, hogyan készülnek a letöltések, és hogyan ellenőrizheti az aláírást.

## Licenc

A SpaceTide nyílt forráskódú, a [GNU General Public License (GPL-3.0)](../../LICENSE.md) licenc alatt. Használhatja, olvashatja, lefordíthatja, módosíthatja és megoszthatja. Aki továbbadja, akár módosítva, akár nem, annak a forráskódját is kínálnia kell ugyanezzel a licenccel. A korábbi verziókra az a licenc érvényes, amellyel megjelentek. Az ikon, az xxHash és a ChainHash licence a [harmadik felek közleményei](../../THIRD-PARTY-NOTICES.txt) között található.

A Tisztításban bekapcsolható listák, a winapp2.ini és a winapp3.ini, a [Winapp2 projekt](https://github.com/MoscaDotTo/Winapp2) munkái, a [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/) licenc alatt. Nem a SpaceTide-dal együtt érkeznek: akkor tölti le őket a projekttől, amikor Ön kéri.
