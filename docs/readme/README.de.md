<p align="center">
  <a href="../../README.md">English</a> |
  <strong>Deutsch</strong> |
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

<p align="center"><sub>Diese Seite ist eine Übersetzung der <a href="../../README.md">englischen README</a>. <a href="https://github.com/zitahdev/SpaceTide/issues">Melde uns einen Fehler</a>.</sub></p>

<div align="center">

<img src="../../src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### Dein Laufwerk ist voll. Sieh in Sekunden, warum.

Eine schnelle, schöne App für deinen Windows-PC. Sie zeigt dir, was deine Laufwerke füllt, öffnet deine Ordner nebeneinander, findet jede Datei in etwa einer Millisekunde, räumt den Datenmüll weg und kann Dateien auch kopieren, umbenennen und wiederherstellen.

<a href="https://github.com/zitahdev/SpaceTide/releases/latest"><img src="https://img.shields.io/github/v/release/zitahdev/SpaceTide?style=flat&amp;label=latest%20release&amp;color=2468a6" alt="Latest release" /></a>
<a href="https://github.com/zitahdev/SpaceTide/stargazers"><img src="https://img.shields.io/github/stars/zitahdev/SpaceTide?style=flat&amp;label=stars&amp;color=2468a6" alt="Stars on GitHub" /></a>
<img src="https://img.shields.io/badge/Windows-7%20SP1%20to%2011-2468a6" alt="Windows 7 SP1 to 11, 64-bit" />
<a href="../RELEASING.md#verify-a-download"><img src="https://img.shields.io/badge/signed%20by-Zitah%20LLC-2468a6" alt="Signed by Zitah LLC" /></a>
<a href="../../LICENSE.md"><img src="https://img.shields.io/badge/open%20source-GPL--3.0-2468a6" alt="Open source, GPL-3.0" /></a>

[![Listed on Are We Clean Yet?](https://arewecleanyet.org/badges/listed.svg)](https://arewecleanyet.org/apps/spacetide/)

<a href="https://www.spacetide.app/de/get"><img src="images/de/button-free.svg" width="250" alt="Kostenlos laden" /></a>
<a href="https://www.spacetide.app/de/get"><img src="images/de/button-full.svg" width="250" alt="SpaceTide kaufen, Einmalig $10" /></a><br>
<a href="https://www.spacetide.app/de/support"><img src="images/de/button-tip.svg" alt="SpaceTide unterstützen" /></a>

[Download prüfen](../RELEASING.md#verify-a-download) &nbsp;·&nbsp; [Release-Prüfungen und Prüfsummen](https://github.com/zitahdev/SpaceTide/releases/latest) &nbsp;·&nbsp; [Sicherheitsproblem vertraulich melden](../../SECURITY.md)

[Website](https://www.spacetide.app/de/) &nbsp;·&nbsp; [Was es kann](#tour) &nbsp;·&nbsp; [Wie schnell es ist](#speed) &nbsp;·&nbsp; [Kostenpflichtige und kostenlose Version im Vergleich](#free) &nbsp;·&nbsp; [Selbst bauen](#build) &nbsp;·&nbsp; [Benutzerhandbuch](https://www.spacetide.app/de/guide)

</div>

![SpaceTide zeigt ein volles Laufwerk als Karte, öffnet den größten Ordner und macht aus der Karte andere Diagramme](images/de/tour.webp)

<p align="center"><strong>Open Source. Keine Werbung. Kein Konto. Deine Scans bleiben auf deinem PC.</strong></p>

## Vorsichtig mit deinen Dateien

- **Prüf den Herausgeber.** Lade SpaceTide nur von [spacetide.app](https://www.spacetide.app/de/get) oder von [SourceForge](https://sourceforge.net/projects/spacetide/) herunter. Klick mit der rechten Maustaste auf den Installer und wähle **Eigenschaften → Digitale Signaturen**. Markiere **Zitah LLC** und sieh dir die **Details** an. Der [212 KB kleine Downloader](../RELEASING.md#verify-a-download) bleibt bei jeder neuen Version derselbe. Er prüft SHA-256, Signatur, Herausgeber und Edition des neuesten Installers, bevor er ihn öffnet.
- **Starte ohne Administratorrechte.** Der Standardscan liest, worauf dein Windows-Konto Zugriff hat. Der [Schnelle Scan](../how-it-works.md#two-scanners) bittet um Erlaubnis, die Dateisystem-Einträge des Laufwerks zu lesen.
- **Sieh, was deinen PC verlässt.** Die automatische Suche nach Updates kannst du ausschalten. [Was die App für Updates und gekaufte Installationen sendet](../how-it-works.md#checking-for-a-newer-version) · [Datenschutzerklärung](https://www.spacetide.app/de/privacy)
- **Erst ansehen, dann ändern.** „Löschen“, „Umbenennen“ und „Bereinigen“ zeigen dir, was sie ändern werden. „Löschen“ nutzt standardmäßig den [Papierkorb](../how-it-works.md#moving-items-to-the-recycle-bin). „Bereinigen“ entfernt die Elemente, denen du zustimmst, endgültig. Auf unterstützten NTFS-Laufwerken kannst du den [Papierkorb leeren](../how-it-works.md#emptying-the-recycle-bin) und dabei den Fortschritt live verfolgen, pausieren und stoppen.
- **Das Original bleibt, wenn eine Kopie fehlschlägt.** Beim Verschieben auf ein anderes Laufwerk [liest SpaceTide die Kopie standardmäßig zurück](../how-it-works.md#move-checks-before-removing-originals), bevor es das Original entfernt. Verschieben und Umbenennen kannst du im Aktionsprotokoll rückgängig machen.

[Lies die Tests zur Dateisicherheit](../../src/Spacetide/Cli/Tests/DataSafetyFixtures.cs) · [Führ die Tests selbst aus](../../CONTRIBUTING.md#testing-a-change)

<a id="speed"></a>

## Schnell. Und nachgemessen.

<img src="images/de/speed-small-files.svg" alt="10.000 kleine Dateien kopieren: SpaceTide 0,94 s, Robocopy 1,56 s, FastCopy 1,65 s, TeraCopy 2,69 s, Windows 12,36 s" width="100%" />

<img src="images/de/speed-large-file.svg" alt="Eine 5-GB-Datei kopieren: SpaceTide 1,30 s, FastCopy 1,48 s, Robocopy 1,52 s, Windows 2,22 s, TeraCopy 3,57 s" width="100%" />

<img src="images/de/speed-scan.svg" alt="Ein 3,3-TB-Laufwerk scannen: SpaceTide 1,41 s, WizTree 6,56 s, WinDirStat 7,29 s, TreeSize Free 23,72 s" width="100%" />

**Jede Datei in etwa einer Millisekunde.** Mit jedem Buchstaben, den du tippst, geht SpaceTide die Namen von 3 Millionen Dateien durch, in 1,7 ms.

**Am schnellsten in 10 von 12 Kopiertests** gegen Windows, Robocopy, TeraCopy und FastCopy. Und 20.000 Dateien benennt es in 0,43 s um. SpaceTide leert einen Papierkorb mit 10.000 kleinen Dateien in 0,14 s. Windows braucht 1,30 s.

Medianzeiten auf einem PC: Windows 11, Ryzen 9 9950X3D und die SSDs Samsung 990 PRO und Crucial T705. Der Scan wurde mit SpaceTide Free 1.4.0 gemessen. Beim Kopieren läuft die Uhr, bis jede Datei auf dem Laufwerk ist. Windows heißt hier: so, wie der Datei-Explorer selbst kopiert, nur ohne sein Fenster. Robocopy lief mit der schnellsten von vier Einstellungen. Mit deinen Laufwerken und Dateien kommen andere Zeiten heraus.

[Alle Kopierergebnisse, auch die, bei denen wir nicht gewonnen haben](../copy-benchmarks.md) &nbsp;·&nbsp; [Alle Scanergebnisse](../benchmarks.md) &nbsp;·&nbsp; [Diagramme auf der Website](https://www.spacetide.app/de/benchmarks)

<a id="uses"></a>

## Was hast du damit vor?

- **Das neue Spiel braucht heute Abend 80 GB.** Öffne **Größte Dateien**, und vergessene Aufnahmen und alte Installer reihen sich auf, die größten zuerst. **Apps und Spiele** zeigt, wie viel Platz jedes Spiel wirklich belegt, und deinstalliert die, die du durchgespielt hast.
- **„Letzten Monat war dieses Laufwerk noch halb leer.“** **Speicheränderungen** vergleicht zwei Scans und nennt dir jede Datei und jeden Ordner, der gewachsen ist, und um wie viel.
- **Die Fotos liegen auf der Karte, dem PC und der Backup-Platte.** Die Seite **Dateimanager** öffnet alle drei nebeneinander. Sieh sie dir als Bilderwand an, finde heraus, was im Backup fehlt, und kopiere es hinüber.
- **400 GB müssen auf die neue SSD.** Füge sie im Datei-Explorer ein, und SpaceTide übernimmt: volles Tempo, Pausieren und Fortsetzen, und jede Datei wird zurückgelesen, bevor ein Original entfernt wird.
- **Du brauchst eine von zwei Millionen Dateien.** Tippe `*.mp4 size:>1gb`, und sie ist da, noch bevor du die Zeile fertig hast.
- **4.000 Urlaubsfotos namens IMG_0001.** **Umbenennen** gibt ihnen Datum, Ort und Nummer. Du siehst jeden neuen Namen vorher und kannst alles wieder rückgängig machen.
- **Drei Backups derselben Fotos.** **Duplikate** vergleicht, was in den Dateien steckt, nicht nur ihre Namen, und zeigt, wie viel Platz du zurückbekommst. In Google Drive geht das, ohne etwas herunterzuladen.
- **Du hast den falschen Ordner gelöscht.** **Wiederherstellen** sucht danach und sagt dir, welche Dateien noch heil sind.
- **Hält diese SSD noch lange durch?** **Laufwerkszustand** antwortet in klaren Worten und testet ihr Tempo in weniger als einer halben Minute.

<a id="tour"></a>

## Komm mit auf einen Rundgang

### Fünfzehn Ansichten für dein Laufwerk

Je größer der Block, desto mehr Platz belegt er. Zoom in einen Ordner hinein, in einem Diagramm oder in vier gleichzeitig. Der Ordner öffnet sich in der Liste, und der Pfad oben bleibt, wie er ist. Klick mit der rechten Maustaste und wähle **Nur diesen Ordner anzeigen**, um den Ort für Speicherbelegung, Größte Dateien, Dateitypen und Speicheränderungen zu wechseln.

![Dasselbe Laufwerk nacheinander als Treemap, Sunburst, Blasen, Flussdiagramm, 3D-Kreisdiagramm und Eiszapfen](images/de/charts.webp)

### Jede Datei in etwa einer Millisekunde finden

Ist ein Laufwerk einmal gescannt, tippst du ein paar Buchstaben eines Namens, und die Liste ist da, bevor dein Finger die Taste loslässt. Grenze die Liste nach Größe, Datum oder Art ein und schick deine Funde dann an Umbenennen, Kopieren / Verschieben oder Löschen.

![Mit jedem getippten Buchstaben werden die Suchergebnisse weniger, und die Karte leuchtet dort auf, wo sie liegen](images/de/search-typing.webp)

### Datenmüll wegräumen und zusehen, wie der Platz zurückkommt

**Bereinigen** findet Caches, alte Update-Dateien und Überreste, sagt dir, was es jeweils ist, und löscht nur, was du markierst. Schalte [winapp2.ini](https://github.com/MoscaDotTo/Winapp2) ein, um auch die Überreste von mehr als 2.000 weiteren Programmen zu finden.

![Bereinigen entfernt einen Cache nach dem anderen, während der freie Speicher auf dem Laufwerk wächst](images/de/cleaning.webp)

### Tausende Dateien auf einmal umbenennen

Füge Dateien, Ordner oder ein ganzes Laufwerk hinzu und staple Regeln für Datum, Nummern, Fotodetails und Song-Tags. Jeder neue Name steht auf dem Bildschirm, bevor irgendetwas passiert, und auch später kannst du alles noch zurücknehmen.

![Aus Kameranamen werden Namen mit Datum und Nummer, während eine Regel getippt wird](images/de/renaming.webp)

### Mit vollem Tempo kopieren und verschieben

In der App oder mit Strg+V im Datei-Explorer. Ob du das im Datei-Explorer möchtest, wirst du bei der Installation der kostenpflichtigen Version gefragt, und in den Einstellungen kannst du es jederzeit ändern. Reihe ein, so viel du willst, pausiere, was du willst, und lass jede Kopie prüfen.

![Die Seite „Kopieren / Verschieben“: was übertragen wird, wie viel Platz es braucht und was auf dem anderen Laufwerk übrig bleibt](images/de/copying.webp)

### Alle Ordner nebeneinander

Die Seite **Dateimanager** öffnet so viele Ordner auf einmal, wie du brauchst, auf jedem Laufwerk und jeden mit eigenen Tabs. Zieh Dateien hinüber oder drück eine Taste, und sie gehen mit demselben vollen Tempo auf die Reise. Durchsuche einen Ordner, ein Laufwerk oder den ganzen PC direkt in einem Panel, und ordne die Panels so an, wie du arbeitest. So wird aus einem Zwei-Fenster-Dateimanager einer mit so vielen Fenstern, wie du brauchst.

Kopieren, Verschieben und Einfügen erledigt SpaceTide selbst. In unseren 12 Kopiertests war es jedes Mal schneller als der Datei-Explorer und in 10 davon schneller als Robocopy. Mit einem Rechtsklick gehen Dateien weiter an **Umbenennen**, **Duplikate** und die anderen Werkzeuge, oder du löschst sie gleich hier.

Sieh dir deine Fotos als Miniaturansichten an, spiel einen Film in der Vorschau ab und sortiere jede Ansicht per Rechtsklick nach Name, Größe, Datum oder Typ. Markiere Dateien mit Farben und Notizen, öffne ZIP-, 7z- und RAR-Dateien wie Ordner, verbinde dich mit einem SFTP- oder FTP-Server, oder vergleiche zwei Ordner und kopiere nur, was fehlt. Drück die Leertaste für eine große Vorschau, und speichere deine Anordnung samt Ordnern unter einem Namen.

![Vier ausgewählte Fotos werden zwischen Ordnern im Dateimanager kopiert. Die Vorschau zeigt ihre jeweiligen Größenverhältnisse.](images/de/files-side-by-side.webp)

### Und die Tools für alles andere

<table>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/largest-files.png" alt="Die größten Dateien eines Laufwerks, nach alten Videos gefiltert, und wo sie liegen" width="100%"><br>
    <strong>Größte Dateien.</strong> Die dicksten Brocken auf dem Laufwerk, nach Art, Alter oder Name. Ein Blick, und du weißt, was weg kann.
  </td>
  <td width="50%" valign="top">
<img src="../screenshots/changes.png" alt="Der belegte Platz über acht Wochen und die Dateien und Ordner, die sich geändert haben" width="100%"><br>
<strong>Speicheränderungen.</strong> Sieh deinen Speicher im Lauf der Zeit: was jede Stunde, jeden Tag oder jede Woche dazukam und frei wurde, in den Farben deiner Ordner, und jede Datei, die neu, gewachsen oder weg ist. Scans laufen von selbst, auf Wunsch jede Stunde, und halten alles fest. Dazu erfährst du, wann das Laufwerk ungefähr voll ist.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/duplicates.png" alt="Dateien mit Kopien auf zwei Laufwerken und wo die Kopien liegen" width="100%"><br>
    <strong>Duplikate.</strong> Dateien, die du doppelt hast, und ganze Ordner, die sich ähneln. Ein Exemplar bleibt immer erhalten.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/apps-and-games.png" alt="Apps und Spiele nach dem Platz, den sie belegen, jeweils mit einer Schaltfläche „Deinstallieren“" width="100%"><br>
    <strong>Apps und Spiele.</strong> Die echte Größe deiner Steam-, Epic- und Battle.net-Spiele und aller Apps, dazu eine Schaltfläche zum Deinstallieren.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/recover.png" alt="Gelöschte Dateien, auf einem Laufwerk gefunden, jede mit ihrem Zustand" width="100%"><br>
    <strong>Wiederherstellen.</strong> Gelöschte Dateien aus dem Papierkorb, vom Laufwerk selbst und aus den Wiederherstellungspunkten von Windows, jede vorher geprüft.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/drive-health.png" alt="Temperatur, Verschleiß und Tempo von drei Laufwerken, jeweils mit einem Urteil" width="100%"><br>
<strong>Laufwerkszustand.</strong> Temperatur, Verschleiß und Tempo, was die Werte bedeuten und was du tun kannst. Jeder Geschwindigkeitstest bleibt gespeichert, so siehst du, ob ein Laufwerk langsamer wird.
  </td>
</tr>
</table>

### 28 Designs, oder du baust dir dein eigenes

Dunkel, hell, knallig oder ruhig. Such dir Diagrammfarben, Schriften, Symbole und Fortschrittsbalken aus, ordne die Seiten, wie es dir passt, und nutze das Ganze in 37 Sprachen.

![Dasselbe Fenster in elf Designs, eins nach dem anderen](images/de/themes.webp)

<details>
<summary><strong>Was sonst noch in der App steckt</strong></summary>

- **Löschen** verschiebt Dateien in den Papierkorb, löscht sie endgültig oder überschreibt sie vorher. Windows selbst rührt es nicht an.
- **Zieh oder füge** Dateien, Ordner und kopierte Pfade auf jeder Seite ein, und sie macht daraus das Passende.
- **Angeheftete Ordner** und Laufwerke öffnest du mit einem Klick oder mit Strg+1 bis Strg+9, auf den Seiten Speicherbelegung und Dateimanager.
- **Aufgaben** zeigt alles, was läuft oder wartet. Du kannst pausieren, stoppen oder die Reihenfolge ändern.
- **Aktionsprotokoll** merkt sich jedes Kopieren, Verschieben, Umbenennen und Löschen und macht rückgängig, was sich rückgängig machen lässt, selbst wenn du dieselben Dateien danach noch einmal umbenannt oder verschoben hast. **Fehlerprotokoll** sagt dir, was nicht geklappt hat und warum, und **Scanverlauf** bewahrt deine Scans auf.
- **Speicherplatzwarnungen** erscheinen neben der Uhr in der Taskleiste, bevor ein Laufwerk voll ist, und ein Klick zeigt dir, was den Platz belegt.
- **Komprimieren** holt bei Spielen und Ordnern Platz zurück, ohne etwas zu löschen.
- **Berechtigungen** einer Datei oder eines ganzen Ordners, exportiert als CSV, Excel, HTML oder Text.
- **Alles per Tastatur**: Funktionstasten, Pfeiltasten für die Diagramme und drei Sätze Tastenkürzel. F1 zeigt sie alle.
- Auf **Linux (WSL)** hat SpaceTide nur Lesezugriff. Du kannst dort scannen, Dateien herauskopieren und Duplikate finden.
- Laufwerke mit **exFAT** und **FAT** sowie Netzwerkordner.
- **Exporte** von Scans, Suchergebnissen und Diagrammen als CSV und PNG.
- **Farben für Farbenblinde**, ein Design mit hohem Kontrast, größere Schrift sowie Arabisch, Hebräisch, Persisch und Urdu von rechts nach links.
- **Eine Befehlszeile** für Skripte:

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

Das [Benutzerhandbuch](https://www.spacetide.app/de/guide) zeigt jede Seite mit Beispielen. Eine Übersetzung klingt falsch? [Sag uns Bescheid](https://github.com/zitahdev/SpaceTide/issues).

</details>

<a id="suite"></a>

## Die einzige App, die deine Laufwerke je brauchen

| Du willst | Viele installieren dafür | SpaceTide hat |
| --- | --- | --- |
| Sehen, was ein Laufwerk füllt | WinDirStat, WizTree oder TreeSize | **Speicherbelegung**, fünfzehn Diagramme aus einem Scan |
| Mit vollem Tempo kopieren und verschieben | TeraCopy oder FastCopy | **Kopieren / Verschieben**, auch per Strg+V im Datei-Explorer |
| In vielen Ordnern nebeneinander arbeiten | OneCommander oder Total Commander | **Dateimanager** |
| Jede Datei finden, schon beim Tippen | Everything | Das Suchfeld in **Speicherbelegung** und **Dateimanager** |
| Tausende Dateien umbenennen | Bulk Rename Utility | **Umbenennen**, mit Vorschau und Rückgängig-Funktion |
| Gelöschte Dateien zurückholen | Recuva | **Wiederherstellen** |
| Den Zustand eines Laufwerks prüfen | CrystalDiskInfo | **Laufwerkszustand** |

Das alles steckt in einem Download von 7,3 MB.

<a id="free"></a>

## Kostenpflichtige und kostenlose Version im Vergleich

SpaceTide Free hat kein Zeitlimit und auch keine Grenze bei Dateien oder GB. Scanne, suche, kopiere, verschiebe und räum auf, so viel du willst.

| | Kostenpflichtig | Kostenlos |
| --- | :---: | :---: |
| Jedes Laufwerk scannen, alle fünfzehn Diagramme, alle 28 Designs | ✅ | ✅ |
| Suchen, Größte Dateien, Duplikate, Speicheränderungen, Laufwerkszustand | ✅ | ✅ |
| **Dateimanager** mit beliebig vielen Ordnern nebeneinander, Archiven und Servern | ✅ | ✅ |
| Kopieren und Verschieben in SpaceTide | ✅ Ohne Limits | ✅ Ohne Limits |
| Bereinigen und komprimieren | ✅ Ohne Limits | ✅ Ohne Limits |
| Löschen, deinstallieren, eine Datei oder einen Ordner umbenennen, rückgängig machen | ✅ | ✅ |
| [Dateien und Ordner aus dem Rechtsklickmenü öffnen](https://www.spacetide.app/de/guide#scan-from-file-explorer) | ✅ | ✅ |
| Papierkorb leeren oder Dateien daraus zurückholen | ✅ | ✅ |
| Geplante Scans, auf Wunsch jede Stunde, die deine Änderungen festhalten | ✅ | ✅ |
| Mehrere Dateien auf einmal umbenennen, wiederhergestellte Dateien auf einem anderen Laufwerk speichern, markierte Duplikate löschen oder durch Hardlinks ersetzen | ✅ | Vorschau |
| Im Datei-Explorer kopieren, verschieben und einfügen | ✅ | |
| [„Papierkorb mit SpaceTide leeren…“ im Menü des Windows-Papierkorbs](../how-it-works.md#emptying-the-recycle-bin) | ✅ | |
| [Speicherplatzwarnungen](https://www.spacetide.app/de/guide#disk-space-alerts), für die Laufwerke und ab der Grenze, die du wählst | ✅ | |
| Exporte, Befehlszeile | ✅ | |
| Preis | Einmalig $10, Updates kostenlos | $0 |

<div align="center">

<a href="https://www.spacetide.app/de/get"><img src="images/de/button-free.svg" width="250" alt="Kostenlos laden" /></a>
<a href="https://www.spacetide.app/de/get"><img src="images/de/button-full.svg" width="250" alt="SpaceTide kaufen, Einmalig $10" /></a>

</div>

Nutze SpaceTide auf so vielen eigenen PCs, wie du willst, und hol dir innerhalb von 30 Tagen dein Geld zurück, wenn es nichts für dich ist. Der Quellcode ist öffentlich, du kannst [die Vollversion also auch selbst bauen](#build), kostenlos.

## Du kommst von einem anderen Tool?

<details>
<summary>Was SpaceTide gegenüber WizTree, WinDirStat, TreeSize, Everything und anderen zusätzlich bringt</summary>

| Wenn du das nutzt | Das bringt SpaceTide zusätzlich |
| --- | --- |
| [WizTree](https://www.spacetide.app/de/wiztree-alternative) | Zwei Scans vergleichen, Duplikate am Inhalt erkennen und das Laufwerk in fünfzehn Diagrammen sehen. |
| [WinDirStat](https://www.spacetide.app/de/windirstat-alternative) | Sehen, welche Ordner zwischen zwei Scans gewachsen sind, und die Funde dann in einem Rutsch verschieben oder umbenennen. |
| [TreeSize](https://www.spacetide.app/de/treesize-alternative) | Scanverlauf, Duplikate, Berechtigungen, Zeitpläne und eine Befehlszeile in einer App für $10, zu Hause und bei der Arbeit. |
| [SpaceSniffer](https://www.spacetide.app/de/spacesniffer-alternative) | Außer der Treemap noch vierzehn Diagramme, daneben eine sortierte Liste und Scans, die du später vergleichen kannst. |
| [Everything](https://www.spacetide.app/de/everything-search-alternative) | Bei jedem Treffer die Größe und wo er auf dem Laufwerk liegt, und alle Treffer auf einmal umbenennen oder verschieben, mit Rückgängig-Funktion. |
| [Bulk Rename Utility](https://www.spacetide.app/de/bulk-rename-utility-alternative) | Regeln in der Reihenfolge, die du willst, mit Vorschau für jeden Schritt, Dateien direkt aus einer Suche über das ganze Laufwerk und Rückgängig auch später noch. |
| [Recuva](https://www.spacetide.app/de/recuva-alternative) | Jede Datei wird geprüft, bevor sie als vollständig gilt, und die Wiederherstellungspunkte von Windows sind ein weiterer Ort zum Suchen. |
| [CrystalDiskInfo](https://www.spacetide.app/de/crystaldiskinfo-alternative) | Ein Urteil mit Begründung, ein Rat, was zu tun ist, und ein Geschwindigkeitstest, ohne Administratorrechte. |
| [CCleaner](https://www.spacetide.app/de/ccleaner-alternative) | Jeder Eintrag wird erklärt, bevor er verschwindet, kein Eingriff in die Registry ohne dein Okay, kein Hintergrunddienst, kein Abo. |

Was wir über andere Tools sagen, stammt von deren eigenen Websites. Die [Vergleichsseiten](https://www.spacetide.app/de/compare) nennen die Quellen und sagen, wo welches Tool die bessere Wahl ist. Fehler gefunden? [Sag uns Bescheid](https://github.com/zitahdev/SpaceTide/issues).

</details>

## Voraussetzungen

Windows 7 SP1 bis Windows 11, x64, mit [.NET Framework 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements). Zum Kopieren mit SpaceTide im Datei-Explorer brauchst du Windows 10 (ab Build 19041) oder Windows 11. SpaceTide startet ohne Administratorrechte und bietet dir an, für den schnellsten Scan eines ganzen Laufwerks damit neu zu starten.

<a id="build"></a>

## Bau es selbst

**So baust du die Vollversion kostenlos.** Du brauchst nur Windows und die Build-Tools von Microsoft.

1. Installiere [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/) und wähle dabei **.NET desktop development** aus.
2. Wähle oben **Code → Download ZIP**. Entpacke die Datei und öffne **Spacetide.sln**.
3. Wähle in der Symbolleiste **Release**. Wähle **Build → Build Solution** (Strg+Umschalt+B).
4. Öffne `src\Spacetide\bin\Release\SpaceTide.exe` im entpackten Ordner.

Weitere Wege zum Bauen, der Projektaufbau und das Paketieren stehen in der [englischen README](../../README.md#build).

## Mehr erfahren

- [Benutzerhandbuch](https://www.spacetide.app/de/guide): jede Seite der App, mit Beispielen
- [So funktioniert SpaceTide](../how-it-works.md): Schneller Scan, das Änderungsjournal, Kopierprüfung, Wiederherstellung und Laufwerkszustand
- [Benchmarks](../benchmarks.md) und [Kopier-Benchmarks](../copy-benchmarks.md): Ergebnisse und was verwendet wurde
- [Neuerungen · 1.6.0](../changelog/CHANGELOG.de.md#160) · [English](../../CHANGELOG.md#160)
- [Mitwirken](../../CONTRIBUTING.md): die Quellcode-Übersicht, Bauen, Testen und Screenshots
- [Sicherheits- und Datenschutzmeldungen](../../SECURITY.md): wie du ein Problem vertraulich meldest

## SpaceTide unterstützen

Wenn SpaceTide dir Zeit spart, [gib so viel Trinkgeld, wie es dir wert ist](https://www.spacetide.app/de/support). Den Betrag bestimmst du. [Feedback und Fehlerberichte](https://github.com/zitahdev/SpaceTide/issues) helfen ebenfalls.

## Richtlinie zur Codesignatur

Zitah LLC signiert die Windows-Downloads von SpaceTide, einschließlich SpaceTide Free. Die [Veröffentlichungsrichtlinie](../RELEASING.md) erklärt, wer den Quellcode prüft, wie Downloads gebaut werden und wie du eine Signatur prüfst.

## Lizenz

SpaceTide ist Open Source unter der [GNU General Public License (GPL-3.0)](../../LICENSE.md). Du darfst es nutzen, lesen, bauen, ändern und weitergeben. Wer es weitergibt, geändert oder nicht, muss auch den Quellcode unter derselben Lizenz anbieten. Frühere Versionen behalten die Lizenz, mit der sie erschienen sind. Die Lizenzen für das Symbol, xxHash und ChainHash stehen in den [Hinweisen zu Drittanbietern](../../THIRD-PARTY-NOTICES.txt).

Die Bereinigungslisten, die du unter „Bereinigen“ einschalten kannst, winapp2.ini und winapp3.ini, sind das Werk des [Winapp2-Projekts](https://github.com/MoscaDotTo/Winapp2) und stehen unter [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/). Sie sind nicht Teil von SpaceTide. SpaceTide lädt sie vom Projekt herunter, wenn du sie haben möchtest.
