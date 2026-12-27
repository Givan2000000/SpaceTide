<p align="center">
  <a href="../../README.md">English</a> |
  <a href="README.de.md">Deutsch</a> |
  <a href="README.es.md">Español</a> |
  <a href="README.fr.md">Français</a> |
  <a href="README.it.md">Italiano</a> |
  <a href="README.nl.md">Nederlands</a> |
  <strong>Polski</strong> |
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

<p align="center"><sub>Ta strona jest tłumaczeniem <a href="../../README.md">angielskiego README</a>. <a href="https://github.com/zitahdev/SpaceTide/issues">Zgłoś nam błąd</a>.</sub></p>

<div align="center">

<img src="../../src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### Twój dysk jest pełny. W kilka sekund zobaczysz dlaczego.

Szybka i piękna aplikacja do dysków w twoim komputerze z Windows. Pokazuje, co je zapełnia, znajduje dowolny plik w około milisekundę, sprząta śmieci, a do tego kopiuje i odzyskuje pliki oraz zmienia ich nazwy.

<a href="https://www.spacetide.app/pl/get"><img src="images/pl/button-free.svg" width="250" alt="Pobierz za darmo" /></a>
<a href="https://www.spacetide.app/pl/get"><img src="images/pl/button-full.svg" width="250" alt="Kup pełną wersję, $10 jednorazowo" /></a>

[Strona internetowa](https://www.spacetide.app/pl/) &nbsp;·&nbsp; [Co potrafi](#tour) &nbsp;·&nbsp; [Jak szybko](#speed) &nbsp;·&nbsp; [Za darmo czy pełna](#free) &nbsp;·&nbsp; [Zbuduj samodzielnie](#build) &nbsp;·&nbsp; [Podręcznik użytkownika](../user-guide.md)

<sub>Windows od 7 SP1 do 11, 64-bitowy &nbsp;·&nbsp; [Licencja FSL-1.1-MIT](../../LICENSE.md) &nbsp;·&nbsp; [Wesprzyj przez PayPal](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD)</sub>

</div>

![SpaceTide pokazuje pełny dysk jako mapę, otwiera największy folder i zamienia mapę w inne wykresy](../screenshots/tour.webp)

<p align="center"><strong>Bez reklam. Bez konta. Twoje skany zostają na twoim komputerze.</strong></p>

<a id="speed"></a>

## Szybko, i mamy na to pomiary

<img src="images/pl/speed-small-files.svg" alt="Kopiowanie 10 000 małych plików: SpaceTide 0,57 s, Robocopy 1,07 s, FastCopy 1,85 s, TeraCopy 2,79 s, Windows 11,17 s" width="100%" />

<img src="images/pl/speed-large-file.svg" alt="Kopiowanie jednego pliku 5 GB: SpaceTide 1,31 s, FastCopy 1,46 s, Robocopy 1,51 s, Windows 2,21 s, TeraCopy 3,43 s" width="100%" />

<img src="images/pl/speed-scan.svg" alt="Mapa dysku 3,3 TB: SpaceTide 1,41 s, WizTree 6,56 s, WinDirStat 7,29 s, TreeSize Free 23,72 s" width="100%" />

**Dowolny plik w około milisekundę.** SpaceTide przegląda nazwy 3 milionów plików w 1,7 ms, i to po każdej wpisanej literze.

**Najszybszy w 10 z 12 testów kopiowania** w starciu z Windows, Robocopy, TeraCopy i FastCopy. Do tego zmienia nazwy 20 000 plików w 0,43 s.

Mediany czasów na jednym komputerze: Windows 11, Ryzen 9 9950X3D, dyski SSD Samsung 990 PRO i Crucial T705. Skanowanie zmierzono w SpaceTide Free 1.4.0. Czas kopiowania liczymy do chwili, gdy każdy plik jest już na dysku. Windows oznacza tu własne kopiowanie Eksploratora plików bez jego okna, a Robocopy działał z najszybszym z czterech ustawień. Na twoich dyskach i z twoimi plikami czasy będą inne.

[Wszystkie wyniki kopiowania, także te, w których nie wygraliśmy](../copy-benchmarks.md) &nbsp;·&nbsp; [Wszystkie wyniki skanowania](../benchmarks.md) &nbsp;·&nbsp; [Wykresy na stronie internetowej](https://www.spacetide.app/pl/benchmarks)

<a id="uses"></a>

## Do czego go użyjesz?

- **Nowa gra potrzebuje 80 GB jeszcze dziś wieczorem.** Otwórz **Największe pliki**, a zapomniane nagrania i stare instalatory ustawią się w kolejce, od największych. Strona **Aplikacje i gry** pokazuje, ile naprawdę zajmuje każda gra, i pozwala od razu odinstalować te, które masz już za sobą.
- **„Miesiąc temu ten dysk był w połowie pusty”.** Strona **Zmiany** porównuje dwa skany i pokazuje, które foldery urosły i o ile.
- **400 GB musi trafić na nowy SSD.** Wklej w Eksploratorze plików, a SpaceTide przejmie pracę: pełna prędkość, wstrzymywanie i wznawianie, a każdy plik jest odczytywany ponownie, zanim oryginał zostanie usunięty.
- **Potrzebujesz jednego pliku z dwóch milionów.** Wpisz `*.mp4 size:>1gb`, a znajdzie się, zanim dokończysz wiersz.
- **4000 zdjęć z wakacji o nazwach typu IMG_0001.** Strona **Zmień nazwę** doda im daty, miejsca i numery. Najpierw widzisz każdą nową nazwę, a potem możesz cofnąć wszystko naraz.
- **Trzy kopie zapasowe tych samych zdjęć.** Strona **Duplikaty** porównuje zawartość plików, a nie tylko nazwy, i pokazuje, ile miejsca odzyskasz.
- **Usunięto nie ten folder.** Strona **Odzyskaj** go poszuka i powie ci, które pliki są jeszcze całe.
- **Czy ten SSD się zużywa?** **Stan dysku** odpowiada prostymi słowami i w niecałe pół minuty testuje jego prędkość.

<a id="tour"></a>

## Przejdź się po aplikacji

### Piętnaście spojrzeń na twój dysk

Im większy blok, tym więcej miejsca zajmuje. Wskaż go, przybliż kółkiem myszy, otwórz kliknięciem. Włącz jeden wykres albo cztery naraz, a wszystkie pokażą folder, w którym jesteś.

![Ten sam dysk na kolejnych wykresach: treemap, sunburst, bąbelki, przepływ, wykres kołowy 3D i sopel](../screenshots/charts.webp)

### Znaleźć dowolny plik w około milisekundę

Gdy dysk jest już przeskanowany, wpisz kilka liter nazwy, a lista pojawi się, zanim oderwiesz palec od klawisza. Dodaj rozmiar, datę albo rodzaj, a potem wyślij to, co się znalazło, na stronę Zmień nazwę, Kopiuj / Przenieś lub Usuń.

![Z każdą wpisaną literą wyników wyszukiwania ubywa, a mapa podświetla miejsca, w których leżą](../screenshots/search-typing.webp)

### Posprzątać śmieci i patrzeć, jak wraca miejsce

**Czyszczenie** znajduje pamięci podręczne, stare pliki aktualizacji i inne pozostałości, mówi, co jest czym, i usuwa tylko to, co zaznaczysz.

![Czyszczenie usuwa pamięci podręczne jedną po drugiej, a wolnego miejsca na dysku przybywa](../screenshots/cleaning.webp)

### Zmienić nazwy tysięcy plików naraz

Łącz reguły dla dat, numerów, danych zdjęć i tagów utworów. Każdą nową nazwę widać na ekranie, zanim cokolwiek się stanie, a później wszystko da się cofnąć.

![Nazwy z aparatu zmieniają się w nazwy z datą i numerem w trakcie wpisywania reguły](../screenshots/renaming.webp)

### Kopiować i przenosić z pełną prędkością

W aplikacji albo przez Ctrl+V w Eksploratorze plików. Ustaw w kolejce, ile chcesz, wstrzymaj, co chcesz, i sprawdź każdą kopię.

![Strona „Kopiuj / Przenieś”: co jest przenoszone, ile miejsca zajmie i ile zostanie na drugim dysku](../screenshots/copying.webp)

### I narzędzia do całej reszty

<table>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/largest-files.png" alt="Największe pliki na dysku, zawężone do starych filmów, i miejsca, w których leżą" width="100%"><br>
    <strong>Największe pliki.</strong> To, co na dysku waży najwięcej, według rodzaju, wieku lub nazwy. Jeden rzut oka i wiesz, co można wyrzucić.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/changes.png" alt="Zajęte miejsce na przestrzeni ośmiu tygodni i foldery, które urosły" width="100%"><br>
    <strong>Zmiany.</strong> Zobacz, które foldery urosły i kiedy. Zaplanowane skanowanie ostrzeże cię, zanim dysk się zapełni.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/duplicates.png" alt="Pliki, które mają kopie na dwóch dyskach, i miejsca, w których te kopie leżą" width="100%"><br>
    <strong>Duplikaty.</strong> Pliki, które masz podwójnie, i całe bliźniacze foldery. Jedna kopia zawsze zostaje.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/apps-and-games.png" alt="Aplikacje i gry według zajmowanego miejsca, każda z przyciskiem „Odinstaluj”" width="100%"><br>
    <strong>Aplikacje i gry.</strong> Prawdziwy rozmiar twoich gier ze Steam, Epic i Battle.net oraz każdej aplikacji, a obok przycisk, żeby je odinstalować.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/recover.png" alt="Usunięte pliki znalezione na dysku, każdy z informacją o jego stanie" width="100%"><br>
    <strong>Odzyskaj.</strong> Usunięte pliki z Kosza, z samego dysku i z punktów przywracania Windows. Każdy jest najpierw sprawdzany.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/drive-health.png" alt="Temperatura, zużycie i prędkość trzech dysków, z werdyktem dla każdego" width="100%"><br>
    <strong>Stan dysku.</strong> Temperatura, zużycie i prędkość: co oznaczają i co z tym zrobić.
  </td>
</tr>
</table>

### 28 motywów, a możesz też zrobić własny

Ciemne, jasne, krzykliwe albo spokojne. Wybierz kolory wykresów, czcionki, ikony i paski postępu, ułóż strony po swojemu i używaj aplikacji w jednym z 25 języków.

![To samo okno w jedenastu motywach, jeden po drugim](../screenshots/themes.webp)

<details>
<summary><strong>Co jeszcze jest w aplikacji</strong></summary>

- Strona **Usuń** przenosi pliki do Kosza, usuwa je na dobre albo najpierw nadpisuje. Samego Windows nie tknie.
- **Przypięte foldery** otworzysz jednym kliknięciem albo klawiszami od Ctrl+1 do Ctrl+9.
- **Zadania** pokazują wszystko, co działa lub czeka. Wstrzymuj, zatrzymuj albo zmieniaj kolejność.
- **Dziennik akcji** przechowuje każde kopiowanie, przeniesienie, zmianę nazwy i usunięcie i cofa to, co da się cofnąć. **Historia skanowania** przechowuje twoje skany.
- **Kompresuj** gry i foldery, żeby odzyskać miejsce bez usuwania czegokolwiek.
- **Uprawnienia** pliku lub całego folderu, z eksportem do CSV, Excela, HTML lub tekstu.
- **Wszystko z klawiatury**: klawisze funkcyjne, strzałki do poruszania się po wykresach i trzy zestawy skrótów. F1 pokaże je wszystkie.
- **Linux (WSL)**, dyski **exFAT** i **FAT** oraz foldery sieciowe.
- **Eksport** skanów, wyników wyszukiwania i wykresów do CSV i PNG.
- **Kolory dla daltonistów**, motyw o wysokim kontraście, większy tekst oraz arabski, perski i urdu od prawej do lewej.
- **Wiersz polecenia** dla skryptów:

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

[Podręcznik użytkownika](../user-guide.md) pokazuje każdą stronę na przykładach. Coś w tłumaczeniu zgrzyta? [Napisz do nas](https://github.com/zitahdev/SpaceTide/issues).

</details>

<a id="suite"></a>

## Jedyna aplikacja, jakiej potrzebują Twoje dyski

| Żeby | Wiele osób instaluje | SpaceTide ma |
| --- | --- | --- |
| Zobaczyć, co zapełnia dysk | WinDirStat, WizTree lub TreeSize | **Przeglądaj**, piętnaście wykresów z jednego skanu |
| Kopiować i przenosić z pełną prędkością | TeraCopy lub FastCopy | **Kopiuj / Przenieś**, także przez Ctrl+V w Eksploratorze plików |
| Znaleźć dowolny plik już podczas pisania | Everything | Pole wyszukiwania na stronie **Przeglądaj** |
| Zmienić nazwy tysięcy plików | Bulk Rename Utility | **Zmień nazwę**, z podglądem i cofaniem |
| Odzyskać usunięte pliki | Recuva | **Odzyskaj** |
| Sprawdzić stan dysku | CrystalDiskInfo | **Stan dysku** |

Wszystko to w jednym pliku do pobrania o wadze 6,4 MB.

<a id="free"></a>

## Zacznij za darmo. Chcesz wszystko? Płacisz raz.

| | SpaceTide Free | SpaceTide |
| --- | :---: | :---: |
| Skanowanie każdego dysku, wszystkie piętnaście wykresów, wszystkie 28 motywów | ✅ | ✅ |
| Szukaj, Największe pliki, Duplikaty, Zmiany, Stan dysku | ✅ | ✅ |
| Zmiana nazw i odzyskiwanie | 100 plików naraz | ✅ Bez limitów |
| Kopiowanie i przenoszenie | 100 plików, 10 GB naraz | ✅ Bez limitów |
| Czyszczenie, kompresja i usuwanie duplikatów | 10 GB naraz | ✅ Bez limitów |
| Usuwanie, odinstalowywanie i cofanie | ✅ | ✅ |
| Kopiowanie, przenoszenie i wklejanie w Eksploratorze plików | | ✅ |
| Zaplanowane skanowanie, eksport, wiersz polecenia | | ✅ |
| Cena | $0 | $10 jednorazowo, aktualizacje za darmo |

<div align="center">

<a href="https://www.spacetide.app/pl/get"><img src="images/pl/button-free.svg" width="250" alt="Pobierz za darmo" /></a>
<a href="https://www.spacetide.app/pl/get"><img src="images/pl/button-full.svg" width="250" alt="Kup pełną wersję, $10 jednorazowo" /></a>

</div>

Używaj aplikacji na tylu własnych komputerach, na ilu chcesz, a jeśli ci nie podejdzie, w ciągu 30 dni możesz odzyskać pieniądze. Kod źródłowy jest publiczny, więc możesz też za darmo [samodzielnie zbudować pełną wersję](#build).

## Ostrożnie z twoimi plikami

- **Twoje skany zostają na twoim komputerze.** Bez konta i bez reklam. Aplikacja pyta spacetide.app, czy jest nowsza wersja, i możesz to wyłączyć. [Co wtedy wysyła](https://www.spacetide.app/pl/privacy)
- **Widzisz wszystko, zanim się stanie.** Każde usuwanie, zmiana nazw i czyszczenie pokazuje, czego dotknie, a usunięte pliki trafiają do Kosza, chyba że zdecydujesz inaczej. „Czyszczenie” trwale usuwa to, co zatwierdzisz.
- **Oryginał znika na końcu.** Przy przenoszeniu na inny dysk każdy nowy plik jest odczytywany ponownie, zanim stary zostanie usunięty.
- **Zmieniasz zdanie?** Zmiany nazw i przeniesienia możesz cofnąć w dzienniku akcji.
- **Podpisane pliki do pobrania.** Zitah LLC podpisuje każde wydanie, a każdy plik do pobrania pokazuje swój SHA-256.

## Przesiadasz się z innego narzędzia?

<details>
<summary>Co SpaceTide dodaje do WizTree, WinDirStat, TreeSize, Everything i innych</summary>

| Jeśli używasz | SpaceTide dodaje |
| --- | --- |
| [WizTree](https://www.spacetide.app/pl/wiztree-alternative) | Porównywanie dwóch skanów, szukanie duplikatów po zawartości i piętnaście wykresów jednego dysku. |
| [WinDirStat](https://www.spacetide.app/pl/windirstat-alternative) | Listę folderów, które urosły między dwoma skanami, a potem przenoszenie lub zmianę nazw wszystkiego, co znajdziesz, za jednym razem. |
| [TreeSize](https://www.spacetide.app/pl/treesize-alternative) | Historię skanowania, duplikaty, uprawnienia, harmonogramy i wiersz polecenia w jednej aplikacji za $10, w domu i w pracy. |
| [SpaceSniffer](https://www.spacetide.app/pl/spacesniffer-alternative) | Czternaście kolejnych wykresów oprócz mapy treemap, posortowaną listę obok niej i skany, które możesz później porównać. |
| [Everything](https://www.spacetide.app/pl/everything-search-alternative) | Rozmiar przy każdym wyniku, jego położenie na dysku oraz zmianę nazw lub przenoszenie wszystkich wyników naraz, z cofaniem. |
| [Bulk Rename Utility](https://www.spacetide.app/pl/bulk-rename-utility-alternative) | Reguły w takiej kolejności, jakiej chcesz, z podglądem każdego kroku, zmianę nazw wyników wyszukiwania z całego dysku i cofanie później. |
| [Recuva](https://www.spacetide.app/pl/recuva-alternative) | Sprawdzanie każdego pliku, zanim zostanie uznany za kompletny, i punkty przywracania Windows jako kolejne miejsce do przeszukania. |
| [CrystalDiskInfo](https://www.spacetide.app/pl/crystaldiskinfo-alternative) | Werdykt z uzasadnieniem, poradę, co zrobić, i test prędkości, bez uprawnień administratora. |
| [CCleaner](https://www.spacetide.app/pl/ccleaner-alternative) | Objaśnienie każdej pozycji, zanim zniknie, bez czyszczenia rejestru, bez usługi w tle, bez subskrypcji. |

To, co piszemy o innych narzędziach, pochodzi z ich własnych stron internetowych. [Strony z porównaniami](https://www.spacetide.app/pl/compare) podają źródła i mówią, gdzie które narzędzie jest lepszym wyborem. Widzisz błąd? [Napisz do nas](https://github.com/zitahdev/SpaceTide/issues).

</details>

## Wymagania

Od Windows 7 SP1 do Windows 11, x64, z [.NET Framework 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements). Kopiowanie przez SpaceTide w Eksploratorze plików wymaga Windows 10 (kompilacja 19041 lub nowsza) lub Windows 11. SpaceTide uruchamia się bez uprawnień administratora i proponuje ponowne uruchomienie z nimi, żeby jak najszybciej przeskanować cały dysk.

<a id="build"></a>

## Zbuduj samodzielnie

**W ten sposób zbudujesz pełną aplikację za darmo.** Potrzebujesz tylko Windows i narzędzi kompilacji firmy Microsoft.

1. Zainstaluj [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/) z zaznaczoną opcją **.NET desktop development**.
2. Wybierz powyżej **Code → Download ZIP**. Rozpakuj archiwum i otwórz **Spacetide.sln**.
3. Wybierz **Release** na pasku narzędzi. Wybierz **Build → Build Solution** (Ctrl+Shift+B).
4. Otwórz `src\Spacetide\bin\Release\SpaceTide.exe` w rozpakowanym folderze.

Inne sposoby budowania, układ projektu i tworzenie pakietów opisuje [angielskie README](../../README.md#build).

## Dowiedz się więcej

- [Podręcznik użytkownika](../user-guide.md): każda strona aplikacji, z przykładami
- [Jak działa SpaceTide](../how-it-works.md): szybkie skanowanie, dziennik zmian, weryfikacja kopii, odzyskiwanie i stan dysku
- [Testy wydajności](../benchmarks.md) i [testy kopiowania](../copy-benchmarks.md): wyniki i to, czego użyto
- [Lista zmian](../../CHANGELOG.md): co zmieniło się w każdym wydaniu
- [Współtworzenie](../../CONTRIBUTING.md): mapa kodu źródłowego, budowanie, testowanie i zrzuty ekranu
- [Zgłoszenia dotyczące bezpieczeństwa i prywatności](../../SECURITY.md): jak zgłosić problem poufnie

## Wesprzyj SpaceTide

Jeśli SpaceTide oszczędza ci czas, [przekaż przez PayPal tyle, ile jest dla ciebie wart](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD). Kwotę wybierasz ty. Pomagają też [opinie i zgłoszenia błędów](https://github.com/zitahdev/SpaceTide/issues).

## Zasady podpisywania kodu

Zitah LLC podpisuje pliki SpaceTide do pobrania dla Windows, w tym SpaceTide Free. [Zasady wydawania](../RELEASING.md) wyjaśniają, kto przegląda kod źródłowy, jak powstają pliki do pobrania i jak sprawdzić podpis.

## Licencja

Kod źródłowy SpaceTide jest publiczny na licencji [Functional Source License (FSL-1.1-MIT)](../../LICENSE.md). Możesz go czytać, budować, zmieniać i używać w domu lub w pracy, ale nie możesz go sprzedawać ani oferować w konkurencyjnym produkcie komercyjnym. Każde wydanie przechodzi też na licencję MIT dwa lata po publikacji. Licencje ikony, xxHash i ChainHash znajdziesz w [informacjach o składnikach innych firm](../../THIRD-PARTY-NOTICES.txt).
