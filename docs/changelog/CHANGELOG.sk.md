# SpaceTide · Čo je nové

<p align="center">
  <a href="../../CHANGELOG.md">English</a> |
  <a href="CHANGELOG.de.md">Deutsch</a> |
  <a href="CHANGELOG.es.md">Español</a> |
  <a href="CHANGELOG.fr.md">Français</a> |
  <a href="CHANGELOG.it.md">Italiano</a> |
  <a href="CHANGELOG.nl.md">Nederlands</a> |
  <a href="CHANGELOG.pl.md">Polski</a> |
  <a href="CHANGELOG.pt.md">Português (Brasil)</a> |
  <a href="CHANGELOG.ro.md">Română</a> |
  <a href="CHANGELOG.sv.md">Svenska</a> |
  <a href="CHANGELOG.da.md">Dansk</a> |
  <a href="CHANGELOG.nb.md">Norsk bokmål</a> |
  <a href="CHANGELOG.fi.md">Suomi</a> |
  <a href="CHANGELOG.cs.md">Čeština</a> |
  <strong>Slovenčina</strong> |
  <a href="CHANGELOG.hu.md">Magyar</a> |
  <a href="CHANGELOG.hr.md">Hrvatski</a> |
  <a href="CHANGELOG.sr.md">Srpski</a> |
  <a href="CHANGELOG.bg.md">Български</a> |
  <a href="CHANGELOG.el.md">Ελληνικά</a> |
  <a href="CHANGELOG.tr.md">Türkçe</a> |
  <a href="CHANGELOG.ru.md">Русский</a> |
  <a href="CHANGELOG.uk.md">Українська</a> |
  <a href="CHANGELOG.zh.md">简体中文</a> |
  <a href="CHANGELOG.zh-Hant.md">繁體中文</a> |
  <a href="CHANGELOG.ja.md">日本語</a> |
  <a href="CHANGELOG.ko.md">한국어</a> |
  <a href="CHANGELOG.vi.md">Tiếng Việt</a> |
  <a href="CHANGELOG.id.md">Bahasa Indonesia</a> |
  <a href="CHANGELOG.ms.md">Bahasa Melayu</a> |
  <a href="CHANGELOG.th.md">ไทย</a> |
  <a href="CHANGELOG.hi.md">हिन्दी</a> |
  <a href="CHANGELOG.bn.md">বাংলা</a> |
  <a href="CHANGELOG.ar.md">العربية</a> |
  <a href="CHANGELOG.he.md">עברית</a> |
  <a href="CHANGELOG.fa.md">فارسی</a> |
  <a href="CHANGELOG.ur.md">اردو</a>
</p>

## 1.6.0

### Nové

- **Denníky → Oznámenia**. Posledných 200 správ sa uchová do zatvorenia aplikácie SpaceTide.
- **Vývoj vášho úložného priestoru v čase.** **Zmeny na disku** vizualizuje, čo bolo pridané a čo odstránené v priebehu každej hodiny, dňa, týždňa alebo mesiaca, pričom používa farby zodpovedajúce priečinkom, v ktorých k týmto zmenám došlo. **Vrstvy** zobrazuje, ako sa každý priečinok rozrastal alebo zmenšoval, a **Čiara** zobrazuje iba využité miesto. Vedľa grafu sú pri priečinkoch, ktoré zaznamenali najväčšie zmeny, vyznačené malé čiary. Používajte koliesko myši na priblíženie, posúvajte ukazovatele a zoznam a mapa zobrazia súbory, ktoré sa nachádzajú za nimi.
- **Pravidelné skenovanie každú hodinu.** V časti **Zmeny na disku** použite možnosť **Skenovať automaticky** na nastavenie plánu a zobrazenie času, kedy bude prebiehať ďalšie skenovanie. Na diskoch, ktoré to podporujú, program SpaceTide číta iba údaje, ktoré sa zmenili od posledného skenovania.
- **Vyberte, čo sa má skenovať podľa plánu**, v časti **Nastavenia → Naplánované skenovania**: označte disky, pridajte priečinky a umiestnite niekoľko z nich do skupín s názvom. Pri každej skupine sa zobrazuje, kedy bude nasledovať ďalšie skenovanie. Skenovania rôznych diskov sa spúšťajú súčasne a iba tie na rovnakom disku čakajú na seba.
- **Ikona zobrazuje, že prebieha skenovanie.** Vedľa hodiniek sa v nej otáča zelený kruh a tlačidlo na paneli úloh má zelenú bodku. **Nastavenia → Všeobecné** túto funkciu vypnú.
- **Upozornenia na miesto na disku** sa teraz zobrazujú ako karta pri hodinách. Objavujú sa, keď je disk takmer plný, a to za predpokladu, že aplikácia SpaceTide je spustená, a nie len po naplánovanom skenovaní. Jedným kliknutím sa zobrazí, čím je disk zaplnený, a možnosť **„Už viac nezobrazovať pre D:“** ukončí zobrazovanie upozornení pre daný disk. Nastavte limit, buď ako podiel alebo v GB, a disky, ktoré chcete sledovať, v časti **Nastavenia → Všeobecné**, prípadne vypnite upozornenia.
- **Malé okno pre Kôš.** Príkaz **Vyprázdniť cez SpaceTide…** v ponuke Koša si vyžiada potvrdenie a zobrazí priebeh v samostatnom okne s tlačidlami **Pozastaviť** a **Zastaviť**. Hlavné okno SpaceTide sa už pritom neotvára.
- **Ikona pri hodinách zostane zobrazená**, pokiaľ je spustený program SpaceTide, a to aj vtedy, keď je jeho okno otvorené. Kliknite na ňu, aby ste sa vrátili do okna. **Nastavenia → Všeobecné → Zobraziť ikonu v systémovej oblasti** ju skryje.
- **Farby pre každý graf.** V časti **Nastavenia → Grafy** teraz nájdete grafy zo všetkých strán na jednom mieste, vrátane grafov zmien disku, kopírovania/presúvania, premenovávania, obnovy, čistenia a stavu disku. Grafy sa prispôsobujú aktuálnemu vzhľadu a každý z nich môže mať vlastné farby. Obrázok presne ukazuje, čo meníte, a vaše prednastavené možnosti fungujú pre všetky grafy.
- **Správca súborov**, nová stránka na prácu s vašimi priečinkami: otvorte si koľko chcete priečinkov vedľa seba, každý s vlastnými záložkami, a kopírujte alebo presúvajte súbory medzi nimi pomocou tlačidla, klávesovej skratky, myši alebo kontextového menu (kliknutie pravým tlačidlom).
- **Nové predvolené nastavenia panelu.** V časti **Nastavenia → Správca súborov** vyberte samostatné zobrazenia a možnosti triedenia pre priečinky a **tento počítač**. Nastavte poradie a šírku stĺpcov, navigáciu v priečinkoch, skryté položky, indikátory veľkosti a ďalšie. Náhľad sa prispôsobí vašim voľbám. Otvorené panely si zachovávajú svoje nastavenia.
- **Vyhľadávanie v správcovi súborov.** Lupa v paneli alebo klávesová skratka **Ctrl+F** nájde názov v priečinku, a to vo všetkých jeho súboroch, na celom disku alebo na celom počítači, a to počas písania. Ponúka všetky funkcie, ktoré má aj vyhľadávanie v časti **Využitie disku**: sprievodca, história vašich posledných vyhľadávaní a filtre podľa typu, veľkosti a času poslednej úpravy. Kopírujte, premenovávajte alebo mažte priamo v zobrazených výsledkoch. Počas tohto procesu sa automaticky prehľadáva aj disk, ktorý ešte nebol predtým skenovaný, takže ďalšie vyhľadávanie bude okamžité.
- **Odporúčania na skenovanie.** Na karte v rohu sa zobrazí ponuka na spustenie skenovania, ak daný disk ešte nebol skenovaný, čím sa zabezpečí rýchle vyhľadávanie už od začiatku. Môžete vykonať skenovanie celého počítača jedným kliknutím, vybrať konkrétne disky alebo pokračovať v práci. Po zatvorení programu sa vás opýta, či ho chcete znova zobraziť.
- **Zaznamenané sú prerušené prehľadávania.** Ak bol program SpaceTide počas prehľadávania zatvorený, pri ďalšom spustení sa táto skutočnosť zobrazí, uvedú sa jednotky, ktoré stále chýbajú, a ponúkne sa možnosť dokončiť prehľadávanie.
- Umiestnite panely tak, ako chcete. Potiahnite jeden vedľa druhého, nad alebo pod neho a ihneď uvidíte, ako budú všetky panely vyzerať. Vytiahnite záložku do samostatného panelu alebo vyberte hotovú šablónu. SpaceTide si pamätá panely, ich záložky a ich veľkosti.
- Preťahujte súbory z jedného panela do druhého a SpaceTide sa vás opýta, či ich chcete skopírovať alebo presunúť. Ak zvolíte možnosť **Zapamätať si moju voľbu**, táto voľba bude trvalo nastavená a nájdete ju aj v ponuke **Nastavenia → Správca súborov**.
- **Dvojité kliknutie alebo jednoduché kliknutie.** V časti **Nastavenia → Správca súborov** vyberte, ako sa majú priečinky otvárať v Správcovi súborov.
- **Zobrazenie** zobrazuje priečinok ako podrobné informácie, jednoduchý zoznam, dlaždice, miniatúry v dvoch veľkostiach alebo koláž fotografií a umiestňuje **strom priečinkov** vedľa neho. Stlačte kláves **Medzerník** pre zobrazenie náhľadu vo väčšom rozlíšení a prehliadajte priečinok pomocou šípkových kláves.
- V správcovi súborov vyberte možnosť **Možnosti** → **Zoradiť podľa** alebo kliknite pravým tlačidlom myši a zoráďte súbory podľa názvu, veľkosti, času poslednej úpravy alebo typu v ľubovoľnom zobrazení. Iba zobrazenie **Podrobnosti** zobrazuje hlavičky stĺpcov.
- **Označte** súbory a priečinky farbami, pridajte k nim poznámku a vyberte ikonu pre priečinok. Tieto označenia zostanú pri danom súbore alebo priečinku aj po jeho premenovaní alebo presunutí.
- **ZIP, 7z, RAR a TAR archívy** sa otvárajú ako priečinky. Môžete si v nich prezerať obsah, skopírovať len to, čo potrebujete, extrahovať všetko do nového priečinka alebo vytvoriť ZIP archív z vybraných súborov. Extrakcia využíva všetky jadrá vášho počítača. **ISO súbor** sa otvára ako virtuálny disk. Na formáty iné ako ZIP potrebujete Windows 11 alebo aktualizovanú verziu Windows 10.
- **Pripevnite** priečinok panela pomocou tlačidla na konci jeho cesty. Vaše pripevnené priečinky a disky sa nachádzajú v jednom riadku nad panelmi a ku každému z nich sa dostanete jediným kliknutím. Poradie pripnutých položiek zmeníte potiahnutím. Klávesové skratky sa prispôsobia novému poradiu.
- Kliknite na **ikonu** disku, ktorý nie je pripojený, alebo ktorého priečinok už neexistuje, a SpaceTide vám ukáže, čo sa stalo. V správcovi súborov sa priečinok automaticky otvorí, keď disk opäť pripojíte.
- **Prepínajte alebo vkladajte súbory, priečinky a disky na ľubovoľnej stránke** a program vykoná príslušné akcie: Premenuje, skopíruje/presunie a vymaže ich, pridá ich do zoznamu, vyhľadá duplicitné súbory a obnoví ich, zobrazí najväčšie súbory, typy súborov a zmeny na disku, a nájde aplikáciu alebo hru, ku ktorej daný súbor patrí. Priečinok, ktorý prepnete do poľa **Cieľ** pri operácii Kopírovať/Presunúť, sa stane cieľovým priečinkom.
- **Skopírované cesty fungujú rovnako ako samotné súbory.** Skopírujte cestu v Prieskumníku súborov, správu alebo text a stlačte **Ctrl+V**: údaje o využití disku a Správca súborov sa zobrazia tam a ostatné stránky ich budú používať. **Ctrl+Shift+C** skopíruje cestu aktuálne otvoreného priečinka, keď nie je vybraný žiadny objekt.
- Napíšte príkaz, napríklad `cmd` alebo `code .`, a program sa spustí v aktuálnom otvorenom priečinku.
- **Pripojenia SFTP a FTP** sa otvárajú v Správcovi súborov. Prezerajte súbory a kopírujte ich v oboch smeroch. SFTP vyžaduje heslo alebo kľúčový súbor. Ak sa pripojenie preruší, SpaceTide sa automaticky pripojí a pokračuje v kopírovaní. Ak chcete používať iné nástroje na serverových súboroch, najprv ich skopírujte do lokálneho priečinka.
- **Funkcia Vrátiť späť… umožňuje vrátiť sa k predchádzajúcim zmenám.** Ak ste odvtedy opäť premenovali alebo presunuli tie isté súbory, **Vrátiť späť…** zobrazí, ktoré neskoršie operácie je potrebné najprv vrátiť, a vykoná ich v správnom poradí. Predtým všetko skontroluje a oznámi, čo sa nedá vrátiť a prečo, napríklad súbor, ktorý sa zmenil, alebo disk, ktorý nie je pripojený. Žiadne údaje sa neprepíšu.
- Funkcia **História** v ponukách **Kopírovať / Presunúť** a **Odstrániť** vám umožňuje vrátiť sa k predchádzajúcej úlohe v tom istom okne. Minimalizujte aktuálne spustenú úlohu, aby ste mohli spustiť ďalšiu, a potom ju znova otvorte z histórie. V **Denníku akcií** sa tiež zaznamenávajú úlohy spustené inde.
- **História vrátení späť** v časti **Nastavenia → História a údaje** uchováva toľko záznamov, koľko si želáte: každý jednotlivý priebeh, ľubovoľný počet priebehov alebo toľko, koľko sa zmestí do prideleného priestoru.
- Funkcia **Porovnať** označuje rozdiely medzi dvoma priečinkami. Funkcia **Porovnať oba priečinky…** zobrazí zoznam všetkých súborov z oboch priečinkov vedľa seba, vrátane všetkých podriečinkov, v samostatnom okne.
- Vedľa položiek **Denník akcií** a **História skenovaní** nájdete **Denník chýb**. Uvádza, čo sa nepodarilo, ktorých súborov sa to týkalo a prečo. Môžete v ňom vyhľadávať a uložiť ho ako súbor CSV.
- **Zobrazovanie ciest pri prejdení myšou:** pri prejdení myšou nad súborom alebo priečinkom sa zobrazí jeho celá cesta. V časti **Nastavenia → Veľkosti a dátumy** môžete namiesto toho zobraziť cestu zo zobrazeného priečinka.
- Jednoducho preťahujte obrázky z prehliadača a prílohy z e-mailu priamo do priečinka.
- **Náhľad** v správcovi súborov zobrazuje vybraný súbor, jeho veľkosť, dátumy a atribúty. Môžete prehrať hudbu a videá alebo vybrať priečinok, aby ste si prezreli jeho obsah. **Stĺpce priečinkov** zobrazujú cestu nad zoznamom súborov. Vyberte priečinok, čím otvoríte ďalší stĺpec, alebo vyberte súbor, ktorý sa zobrazí nižšie.
- **Rozloženie → Uložiť predvoľbu…** v správcovi súborov uchová panely s ich priečinkami a záložkami pod daným názvom a jedným kliknutím ich opäť otvorí. **Ctrl+Shift+T** obnoví záložky a panely, ktoré ste zatvorili.
- **Možnosti** v každom paneli vám umožňujú farebne odlíšiť názvy súborov podľa typu, zistiť veľkosť priečinkov, otvoriť nové okno, vytlačiť zoznam alebo ho exportovať do formátu CSV. **Exportovať všetko…** exportuje všetky panely naraz. Každý zoznam zodpovedá vyhľadávaniu, zoradeniu a viditeľným stĺpcom daného panela.
- **Úrovne priečinkov** v zobrazení využitia disku a v každej štruktúre priečinkov: tenké čiary ukazujú, do ktorého priečinka patrí každý prvok. Farebné čiary, odtiene alebo farebné názvy robia to isté – vyberte si, čo sa vám najľahšie číta, v ponuke **Nastavenia → Využitie disku**.
- Pásik pod položkou **Využitie disku** zobrazuje, aké typy súborov zapĺňajú vybranú priečinku, a dĺžka stĺpcov zodpovedá veľkosti súborov v danej priečinku, pričom začína pri názve každej priečinku.
- **Využitie disku** zobrazuje výsledky vyhľadávania podľa typu súboru a podiel priestoru, ktorý zaberajú vo vybratom umiestnení. Na spodnom paneli sa zobrazuje najväčšia nájdená položka. Ak sú všetky výsledky súbory, zobrazí sa aj ich priemerná veľkosť.
- Možnosti **Otvoriť na stránke Správca súborov** a **Zobraziť vo Využití disku** sa nachádzajú v kontextovom menu (menu po kliknutí pravým tlačidlom myši), takže môžete pokračovať v práci so súborom alebo priečinkom na inej stránke. V rovnakom menu sa v sekcii **Nástroje** nachádzajú možnosti, pomocou ktorých môžete vybrať jeden alebo viacero súborov a použiť na ne akcie ako premenovanie, vyhľadanie duplikátov, kopírovanie/presúvanie, mazanie alebo obnovenie.
- Funkcie **kopírovania, presúvania a vkladania v správcovi súborov** sú spustené na vlastnom module SpaceTide, rovnakom ako v aplikácii Kopírovať/Presunúť.
- **Nové** funkcie v správcovi súborov umožňujú vytvoriť priečinok, textový súbor alebo súbor akéhokoľvek typu, ktorý ponúkajú vaše programy v systéme Windows, napríklad dokument Word.
- **Prilepte snímku obrazovky** pomocou klávesovej skratky **Ctrl+V** a správca súborov vytvorí z nej obrázok. Funkcia **Prilepiť** sa nachádza v ponuke, ktorá sa zobrazí po kliknutí pravým tlačidlom myši, a práve prilepený obsah bude vybraný.
- Funkcia **Odstrániť** sa vás raz spýta, priamo tam, kde sa nachádzate: **Kôš** alebo **Odstrániť natrvalo**. V časti **Metóda** môžete najprv vybrať možnosť prepísania súborov.
- V správcovi súborov zobrazuje obrys aktívny panel. Ak máte tri alebo viac panelov, začiarknite políčka vedľa ich záložiek alebo kliknite na ich hlavičky pomocou klávesovej skratky **Ctrl+kliknutie**, aby ste vybrali panely pre funkcie **Vymeniť**, **Rovnaký priečinok** a **Porovnať**.
- Každá záložka si pamätá vlastné zobrazenie **Tohto počítača**. Vyhľadávajte iba v aktuálnom priečinku, filtrujte podľa jednej alebo viacerých farieb štítkov, alebo kliknite pravým tlačidlom myši na súbor a vytvorte tak skratku systému Windows.
- **Jedna farba naraz.** Kliknite na farbu v legende grafu alebo mapy a rozsvietia sa iba súbory s touto farbou. Ak chcete, aby zostali rozsvietené, kliknite ešte raz. Opätovným kliknutím zobrazíte všetky súbory.
- Usporiadajte stránky podľa vlastného uváženia: jednoducho ich názvy potiahnite na požadované miesto v hornej časti alebo kliknite na jednu z nich pravým tlačidlom myši.
- **Zobrazenie → Obnoviť všetky rozloženia…** obnoví pôvodné usporiadanie, veľkosti a viditeľnosť sekcií v celej aplikácii. Otvorené karty a ich priečinky zostanú na svojom mieste.
- **Nastavenia** teraz obsahujú štyri skupiny s dvoma novými podstránkami. **Klávesnica** zobrazuje bežné klávesy na obrázku klávesnice a **Prieskumník** obsahuje všetko, čo SpaceTide v ňom ponúka.
- V časti **Informácie** otvorí možnosť **Čo je nové** poznámky k vydaniu v jazyku aplikácie. Možnosť **Odporučiť priateľom** skopíruje krátku správu s odkazom na SpaceTide. Môžete tiež pridať finančný príspevok.
- Pri inštalácii môžete do ponuky pravého tlačidla myši v Prieskumníkovi pridať položku **SpaceTide…**. Táto možnosť je predvolene vypnutá.
- **Ďalších 12 jazykov**, celkovo 37: bulharský, čínsky (tradičný), chorvátsky, dánsky, fínsky, grécky, hebrejský, maďarský, nórsky, rumunský, srbský a slovenský. Angličtina používaná v Británii a Kanade, francúzština používaná v Kanade a portugalčina používaná v Portugalsku majú vlastné výrazy, pretože ľudia v týchto krajinách používajú odlišné slová a frázy. SpaceTide sa spúšťa v jazyku vášho systému Windows a všetky jazyky nájdete v ponuke **Nastavenia → Všeobecné**.
- **Linux (WSL)** má pri výbere umiestnenia vlastnú skupinu. Môžete skenovať spustené distribúcie a pripojené oddiely, hľadať v nich duplikáty a kopírovať z nich súbory. Správca súborov zobrazuje umiestnenia spustených distribúcií Linuxu samostatne. Pri skenovaní skupiny **Tento počítač** sa skenujú iba disky systému Windows.
- Keď potrebujete distribúciu systému Linux, spustite ju v časti **Prehľad**. SpaceTide ju ponechá dostupnú aj po skenovaní. Pri ukončení sa aplikácia opýta, či má zastaviť distribúciu, ktorú sama spustila. V priečinku /mnt/wsl/ môžete tiež odpojiť overený oddiel a ponechať disk pripojený.
- **Duplicitné súbory v službe Google Drive** sa nachádzajú bez toho, aby ste museli sťahovať svoje súbory. SpaceTide porovnáva kontrolné súčty, ktoré má desktopová verzia služby Google Drive už uloženú vo vašom počítači, a nevyžaduje zadávanie hesla. Môžete ho používať spolu s ostatnými diskami.
- **Duplicitné súbory v službách OneDrive, Dropbox a Box:** súbory vo vašom počítači sa porovnávajú rovnako ako akékoľvek iné. Súbory, ktoré sa nachádzajú iba v cloude, sa nikdy nestiahnu, a aplikácia SpaceTide vám ukáže, koľko takýchto súborov zostalo. Tiež vám oznámi, kedy sa odstránené kópie vymažú aj z cloudu.
- **Zoznamy na čistenie** v programe Čistenie: zapnite súbor winapp2.ini, ktorý obsahuje zoznam súborov, ktoré zostávajú po odinštalovaní viac ako 2 000 programov, a SpaceTide zobrazí, čo našiel vo vašom počítači. Súbor winapp3.ini je určený pre pokročilých používateľov a obsahuje upozornenie. Žiadna položka nie je označená špeciálne pre vás, funkcia **Zobraziť pravidlo** vám ukáže, odkiaľ každá položka pochádza, a zoznamy sa aktualizujú bez potreby novej verzie programu SpaceTide. Veľká vďaka patrí projektu [Winapp2](https://github.com/MoscaDotTo/Winapp2).
- Tie isté zoznamy môžu vymazať **záznamy registra**, napríklad nedávno otvorené súbory. To je užitočná funkcia. SpaceTide najprv vytvorí zálohu a po otvorení súboru sa všetko obnoví do pôvodného stavu.
- **Dôkladný test rýchlosti** v časti **Stav disku**. Vyberte, čo chcete testovať, aká veľká má byť súbor a ako často sa má test opakovať. Obsahuje rozsiahle aj malé bloky, ktoré sa testujú postupne alebo súčasne, čítajú a zapisujú sa naraz a používa 16 vlákien pre NVMe SSD. Výsledky sa zobrazujú v jednotkách MB/s, GB/s, blokov za sekundu alebo čas odozvy. SpaceTide indikuje, či sú výsledky typické pre daný disk, a označuje tie, ktoré sú nižšie.
- **Každý výsledok testu rýchlosti sa ukladá.** Graf zobrazuje všetky testy konkrétneho disku, takže okamžite vidíte, či sa jeho rýchlosť znížila. Kliknite na jeden z nich, aby ste si pozreli všetky údaje, a funkcia **Kopírovať výsledky** ich vloží do správy.
- **Po celom disku** sa číta pevný disk od začiatku až po koniec a zobrazuje sa, ako rýchlo sa dá čítať v rôznych jeho častiach. Miesto, kde má disk problémy s čítaním, je vizuálne odlíšené.
- **Čo systém Windows našiel na disku.** Informácia **Stav disku** uvádza, kedy systém Windows naposledy skontroloval disk na prítomnosť chýb (prostredníctvom nástroja chkdsk), ako tento proces prebehol a kedy bol disk naposledy opravený. Zobrazuje sa tiež celá správa. Aplikácia SpaceTide musí byť spustená s oprávneniami správcu.
- **Kedy bude disk plný?** Funkcia **Zmeny na disku** zobrazuje, ako sa využitý priestor zvyšuje, a odhaduje, kedy bude disk plný, ak bude rásť rovnakým tempom ako v posledných týždňoch.
- **Označte celú sekciu** v nástroji Čistenie pomocou začiarkávacieho políčka vedľa jej názvu alebo kliknutím pravým tlačidlom myši a zadajte jej názov do poľa **Filtrovať podľa názvu**, aby sa zobrazila iba táto sekcia.

### Zmenené

- **Funkcia Explore sa teraz nazýva Využitie disku**, pretože práve na to slúži: zobrazuje, čím sú vaše disky zaplnené. Grafy, zoznam, vyhľadávanie, filtre a záložky sú stále k dispozícii. V hornej časti sa najprv nachádzajú **Prehľad**, **Využitie disku** a **Správca súborov**, potom ďalšie zobrazenia vašich skenov a nakoniec nástroje.
- V zobrazení Využitie disku sa na začiatku zobrazuje päť stĺpcov. Po rozšírení zoznamu sa už nezobrazujú ďalšie stĺpce.
- Farby priečinkov nastavte podľa využitého miesta alebo počtu súborov. Môžete tiež vybrať farbu pre každý typ súboru alebo jednu farbu pre všetky priečinky.
- Kontextové menu pri pravom kliknutí v časti **Využitie disku** je teraz kratšie. Možnosť **Otvoriť na stránke Správca súborov** sa nachádza v hornej časti a to, čo v ňom už nie je, sa nachádza v samotnom menu.
- **SpaceTide je teraz dostupný ako otvorený zdrojový kód** pod licenciou GNU General Public License (GPL-3.0). Môžete ho používať, čítať, upravovať, meniť a zdieľať. Každý, kto ho ďalej šíri, musí poskytnúť jeho zdrojový kód pod rovnakou licenciou. Staršie verzie si ponechávajú pôvodnú licenciu, pod ktorou boli vydané.
- Súbory, ktoré vložíte alebo presuniete do sekcie **Využitie disku** a **Správca súborov**, teraz automaticky kopíruje samotný SpaceTide a zobrazuje ich v časti **Úlohy**, kde ich môžete pozastaviť, zastaviť a skontrolovať. Ak chcete používať okno kopírovania z Prieskumníka súborov aj naďalej, zapnite možnosť **Používať toto okno aj v SpaceTide** v časti **Nastavenia → Prieskumník súborov**.
- Súbory, ktoré prepnete pravým tlačidlom myši v časti **Využitie disku** a **Správca súborov**, vyžadujú potvrdenie, či ich chcete skopírovať alebo presunúť.
- **Zobrazenie → Usporiadať rozloženie** funguje tak, že závisí od toho, kam presúvate myš: pohybom nadol sa časť prvku umiestni v dolnej časti, pohybom nahor v hornej časti a pohybom na iný prvok sa tieto dva prvky vymenia. Funguje to aj pri pohybe za okraj stránky.
- **Pridať súbory alebo priečinky…** v nástrojoch Premenovať, Kopírovať / Presunúť a Odstrániť otvorí priamo okno na výber súborov. Medzi priečinkami prechádzajte pomocou cesty nad zoznamom. Označené položky zostanú začiarknuté.
- **Zmeny na disku**, predtým nazývané „Zmeny“, teraz zobrazuje názvy súborov. Vypisuje všetko, čo je nové, čo sa pridalo, zmenšilo alebo vymazalo medzi dvoma skenovaniami, až po najmenší súbor, a uvádza, kedy bol nájdený. Prvé skenovanie s touto verziou spustí zoznam súborov. Predtým boli známe iba priečinky s veľkosťou 1 MB alebo viac. **Nedávno zapísané údaje** tiež zobrazujú názvy súborov.
- **Naplánované prehľadávania uchovávajú záznam o všetkých vašich zmenách v priebehu času** a práve tým začína ich stránka v časti **Nastavenia**. Zobrazuje, ako takýto záznam vyzerá, tlačidlo otvára **Zmeny na disku** a obsahuje informácie o tom, čo je potrebné, aby prehľadávania fungovali samostatne: systémová lišta a spustenie spolu so systémom Windows. Po prvom prehľadaní disku ponúka funkcia **Zmeny na disku** možnosť ich nastaviť.
- **Kompletné skenovanie iba jednej zložky.** Šípka vedľa možnosti **Aktualizovať** opätovne prečíta všetko v otvorenej zložke, prípadne celý disk, ak si to želáte. Trvá to dlhšie ako pri použití možnosti Aktualizovať, ktorá prečíta len to, čo sa zmenilo, a to je uvedené aj v ponuke. **Ctrl+F5** vykoná túto operáciu pre otvorenú zložku. V **Správcovi súborov** má každý panel vlastnú šípku. Táto rovnaká funkcia už nie je dostupná v ponukách jednotlivých strán.
- **Vyprázdnenie koša** je na diskoch s formátom NTFS oveľa rýchlejšie a zobrazuje, ako ďaleko už proces pokročil, pričom sú k dispozícii možnosti **Pozastaviť** a **Zastaviť**. Po presunutí súboru do koša pomocou možnosti **Odstrániť**, sa hneď vedľa nachádza možnosť **Vyprázdniť Kôš…** a tiež možnosť **Vrátiť späť**, takže môžete uvoľniť miesto bez toho, aby ste museli otvárať nástroj na čistenie.
- **Denník akcií** obsahuje všetky zmeny, ktoré SpaceTide urobil vo vašich diskoch, vrátane nových priečinkov, komprimovaných súborov a odinštalovaných aplikácií. Vyprázdnenie koša zobrazuje, koľko položiek bolo odstránených a koľko miesta zaberali. Ak ste prerušili spustenie alebo ak po ňom niečo zostalo, denník uvádza, čo sa vykonalo a čo nie.
- **História skenovaní** a časy trvania skenovania ukazujú, ktorý disk bol prečítaný pomocou funkcie **Rýchle skenovanie** a ktorý pomocou funkcie **Štandardné skenovanie**, a tiež vysvetľujú dôvod.
- **Zoznam priečinkov v časti „Použitie disku“ má farby, ktoré sa zhodujú s farbami grafu vedľa neho**, takže okamžite vidíte, ktorý priečinok zodpovedá ktorej časti grafu.
- Pohon, ktorý je takmer plný, sa teraz všade zobrazuje oranžovou farbou, a to v časti **Prehľad**, v časti **Využitie disku** a v zoznamoch, a nie len na niektorých miestach.
- **Stav disku** zobrazuje teplotu, opotrebovanie a ďalšie údaje v grafickej forme, takže vidíte, čo je v poriadku a o koľko sa údaje odchyľujú od limitu. Zoznam SMART obsahuje limity pre každú hodnotu a uvádza, od kedy sa daná hodnota začala zvyšovať. **Čo by pomohlo**, ukazuje, kedy je pomalý disk takmer plný.
- **Správca súborov** zobrazuje, koľko miesta zaberá každý súbor a priečinok, pomocou grafického ukazovateľa za jeho názvom. V ponuke **Možnosti → Pruhy veľkosti** ich môžete vypnúť.
- Aktívny panel **Správcu súborov** má tenký okraj. Použite jeho vlastné menu **Možnosti** na zmenu vzhľadu, stĺpcov a navigácie v priečinkoch bez toho, aby ste menili nastavenia ostatných panelov.
- **Kopírovať / Presunúť** zobrazuje, koľko dát sa nezmestí, keď je cieľový disk príliš malý, a **Zobraziť, čo zaberá miesto na disku C:** otvorí daný disk v nástroji **Využitie disku**.
- Vyberte si súbor v časti **Duplikáty** a mapa naraz zobrazí obrysy všetkých jeho kópií. Ak sa niektoré z nich nachádzajú v priečinku, ktorý mapa nezobrazuje, uvedie, kde sa nachádzajú.
- Súbor stránkovania a súbor režimu hibernácie už nie sú zobrazené v časti **Zmeny na disku**. Jedno začiarkávacie políčko ich opäť zobrazí a v zozname sú vždy dostupné.
- Funkcia **Čistenie** presunie položky, ktoré už nevyžadujú čistenie, na koniec zoznamu a označí ich ako **Už je čisté**. Zobrazuje tiež, koľko miesta na disku je teraz voľné a koľko bude voľné po vykonaní operácie.
- Funkcia **Premenovať** v hornej časti zobrazuje, koľko mien sa zmenilo, koľko zostalo nezmenených a prečo.
- Malé grafické znázornenia vedľa zoznamov majú farby zodpovedajúce typom súborov a sú ľahšie čitateľné.
- Ukážte myšou na riadok v časti **Odstrániť**, **Typy súborov** alebo **Čistenie**. Na mape sa zobrazí jeho umiestnenie rovnako ako v ostatných zoznamoch.
- V časti **Prehľad** sa nachádzajú tlačidlá namiesto pôvodných pomlčiek: **Zmerať teraz**, ktoré zobrazí, koľko miesta môže funkcia Čistenie uvoľniť, **Hľadať teraz**, ktoré vyhľadá duplicitné súbory, a **Plán skenovania…**, ktoré zobrazí zmeny za posledných 30 dní.
- V časti **Duplikáty** teraz pri každej skupine vidíte počet kópií a typ súboru namiesto názvu jednej z kópií. Pod skupinou sú naďalej uvedené úplné cesty k jednotlivým kópiám.
- Funkcie **Duplikáty** a **Obnova** uchovávajú výsledky a akcie so súbormi pohromade. Môžete znova prehľadať tie isté umiestnenia. Pred prepnutím na iné umiestnenie sa vás SpaceTide opýta, či chcete vymazať výsledky a značky. Ak ich chcete ponechať, vyberte možnosť **Zrušiť**.
- V časti **Obnova** môžete po stlačení tlačidla **Pozastaviť** pokračovať v tom istom skenovaní. Tlačidlo **Zastaviť** ho ukončí a ponechá doterajšie výsledky. Počas skenovania môžete zbaliť časť **Prehľadané disky**.
- Pásik pod položkami **Najväčšie súbory** a **Typy súborov** zobrazuje, čo je momentálne zobrazené, keď nie je vybraná žiadna položka.
- Riadok v spodnej časti okna je kratší. **Denníky** otvorí posledný použitý súbor denníka a zobrazí počet nových chýb a štít symbolizuje administrátorské práva.
- Mapa v časti **Zmeny na disku** zobrazuje len to, čo sa zmenilo. Čím väčší je obdĺžnik, tým rozsiahlejšia bola zmena. Kliknite naň, aby ste ho našli v zozname.
- Funkcia vyhľadávania teraz plne podporuje **najväčšie súbory** a **typy súborov**, rovnako ako aj v časti **Využitie disku**: môžete vyhľadávať podľa názvu, veľkosti, typu, času poslednej úpravy a ďalších kritérií. K dispozícii je aj nápoveda a história vašich predchádzajúcich vyhľadávaní. Ak chcete zobraziť iba súbory s veľkosťou viac ako 1 GB, zadajte `size:>1gb` alebo kliknite na možnosť **Viac ako 1 GB** v sekcii **Filtre**.
- **Sprievodca** sa otvorí vedľa vyhľadávacieho poľa. Kliknite späť do poľa, aby ste sa vrátili k nedávnym vyhľadávaním a návrhom, aj keď už máte v poli zadaný dotaz. **Sprievodca premenovaním** sa otvorí vedľa pravidiel.
- Nápis **Nájdené** a lupa označujú výsledky hľadania. Keď zúžite existujúci zoznam, zobrazí sa nápis **Filtre** a lievik. Čas hľadania vidíte vpravo dole, počty a veľkosti vľavo.
- Vymažte obsah vyhľadávacieho poľa, aby ste videli nedávne vyhľadávania a skratky pre typy súborov, veľkosti a dátumy. Ak chcete tieto návrhy skryť, zatvorte ich a vyberte možnosť **Už nezobrazovať** alebo vypnite funkciu **Návrhy hľadania** v časti **Nastavenia → Rozloženie**.
- Funkcia **Duplikáty** rýchlejšie zobrazuje nájdené duplicitné súbory. Na pevných diskoch sa po niekoľkých sekundách namiesto niekoľkých minút zobrazí zoznam všetkých skupín rozsiahlych súborov a SpaceTide pokračuje v ich porovnávaní, zatiaľ čo vy ich sledujete. Ak je funkcia **Najmenší súbor → Porovnať celý obsah** vypnutá, vyhľadávanie sa tým ukončí. Pred vymazaním sa stále vykonáva úplné porovnanie kópie.
- Okno reaguje rýchlo aj vtedy, keď nástroj **Duplikáty** prehľadáva celý disk a nachádza veľa kópií. Pri pribúdaní výsledkov sa vaša pozícia v zozname nemení.
- V časti Duplikáty vyberte v ponuke **Najmenší súbor** možnosť **Ľubovoľná veľkosť**, ak chcete vyhľadať aj tie najmenšie súbory.
- Opätovné vyhľadávanie duplicitných súborov preskočí súbory, ktoré sa nezmenili, a to teraz na všetkých diskoch s formátom NTFS.
- Trvalé odstránenie priečinka je rýchlejšie, ak sa v ňom nachádzajú všetky súbory v jednej podriadenej zložke, napríklad v rozbalenom projekte. Pred odstránením sa stále overí každý súbor.
- Funkcia **Obnova** rýchlejšie vyhľadáva hudobné súbory a súbory GZIP v prázdnom priestore na disku. Predtým prečítala každý súbor dvakrát: raz, aby našla jeho koniec, a raz, aby ho overila.
- Hľadanie duplicitných súborov ako administrátor je teraz rovnako rýchle ako predtým. Pri mnohých súboroch sa používal spôsob čítania, ktorý bol na väčšine počítačov pomalší.
- **SpaceTide sa spúšťa rýchlejšie** a vyžaduje menej pamäte. Okno a výsledky posledného skenovania sa zobrazia rýchlejšie, a to aj vtedy, keď otvoríte priečinok pomocou tohto nástroja priamo z Prieskumníka súborov.
- Strana **Kopírovať / Presunúť** reaguje rýchlejšie na počítačoch bez grafickej karty a pri používaní služby Vzdialenej plochy.
- **Uložené skeny a záznamy o vykonaných úpravách** zaberajú menej miesta na vašom počítači a otvárajú sa rovnako rýchlo ako predtým.
- **Rozsiahle skeny** menej zaťažujú váš počítač. Keď hromadne mažte, premenovávate alebo presúvate viaceré súbory, SpaceTide ukladá sken až po prerušení procesu, namiesto toho, aby ho ukladal po každej jednej operácii. Vďaka tomu dlhé zoznamy s mnohými vybratými súbormi reagujú rýchlejšie a potrebujú menej pamäte.
- Pri hľadaní v možnosti **Pridať súbory alebo priečinky…** a v oknách, ktoré umožňujú vybrať jednotky a priečinky, sa teraz používajú aj vaše uložené skeny, takže výsledky sa zobrazia okamžite, zatiaľ čo predtým musel program SpaceTide prehľadať danú jednotku.
- **Pri hromadnom premenovávaní celých diskov** sa všetko spočíta naraz od posledného skenovania, a to aj v prípade miliónov súborov. Predtým program SpaceTide opakovane čítal každý priečinok na disku a začínal znova vždy, keď ste začiarkli alebo odčiarkli iný disk. Funkcia **Pridať** číta iba to, čo sa zmenilo od posledného skenovania.
- Súbor s viacerými názvami (pevnými prepojeniami) nájdete pod každým z nich. Jeho veľkosť sa naďalej počíta iba raz a pri ostatných názvoch je označenie **Zdieľané**.
- Správy, ktoré boli v minulosti skrátené alebo obsahovali technické údaje, sú teraz formulované ako celé vety v bežnom jazyku, napríklad: „Bol vykonaný úplný sken, pretože využitý priestor na disku sa zmenil viac, než sa očakával.“ V každom zozname je uvedený dôvod, prečo nebol daný súbor skopírovaný, presunutý, vymazaný alebo obnovený, a to priamo pod jeho názvom.
- Keď vyjde nová verzia, jej karta sa automaticky otvorí, keď ste v aplikácii SpaceTide. Dotychas sa zobrazovalo len tlačidlo **Aktualizovať**.
- V edícii **SpaceTide Free** už neplatia limity 100 súborov a 10 GB pri kopírovaní, presúvaní, čistení ani komprimovaní. Bezplatné sú aj naplánované skenovania a história zmien na disku. Môžete premenovať jednotlivé položky, obnoviť položky z Koša, hľadať duplikáty a zobraziť náhľad súborov, ktoré sa dajú obnoviť.
- **Platená verzia** umožňuje hromadne premenovať položky, uložiť súbory obnovené po trvalom odstránení a odstrániť nadbytočné kópie zo skupín duplikátov alebo ich nahradiť pevnými prepojeniami. Pridáva aj vkladanie cez SpaceTide v Prieskumníkovi, príkaz v ponuke Koša, upozornenia na nedostatok miesta, export a príkazový riadok.
- Pri prechode zo **SpaceTide Free** inštalátor počká, kým vyberiete, či má SpaceTide spracúvať vkladanie súborov v Prieskumníkovi.

### Opravené

- Kópia na disk, ktorý môžete odpojiť, sa vytvorí iba vtedy, keď sú všetky súbory na disku. Malé súbory na USB diskoch a kópie na externé disky pripojené cez Thunderbolt, eSATA alebo FireWire mohli byť stále v procese kopírovania, keď SpaceTide oznámil, že je to hotové. Funkcia **Čakať, kým je každá kópia na disku** v ponuke **Nastavenia → Kopírovať / Presunúť** teraz čaká aj na malé súbory.
- Dokončené kopírovanie sa mohlo zobraziť ako nová, ešte nespustená úloha. **História** teraz rozlišuje dokončenú úlohu a nasledujúci prázdny zoznam.
- **Denník akcií** mohol ponúkať možnosť **Vrátiť späť**, aj keď už bolo potvrdené, že položka v Koši nie je. Nedostupná akcia teraz zmizne.
- Pri zmene disku v časti **Obnova** mohli zostať zobrazené výsledky z predchádzajúceho disku a možnosť **Prehľadať voľné miesto** nebola dostupná. Teraz sa táto možnosť na karte **Odstránené natrvalo** vzťahuje na aktuálny disk, ak je vybratý celý.
- V zobrazení priečinka „Koš“ sa už nezobrazujú ovládacie prvky na skenovanie trvalo vymazaných súborov.
- Ak ste zadali len operátor, napríklad `video:`, vyhľadávanie sa mohlo zobraziť ako filter bez údaja o čase. Teraz vidíte nápis **Nájdené** a čas hľadania.
- Umiestnenia WSL sa mohli zobraziť ako ciele kopírovania. V SpaceTide sú teraz prístupné iba na čítanie. Nemožno v nich premenovať, presúvať ani odstraňovať položky vrátane duplikátov.
- Prepnutie nastavenia z možnosti **Podľa úrovne priečinka** môže spôsobiť, že spodná časť stránky nebude viditeľná. Poloha posúvania sa teraz automaticky upravuje, keď farby úrovní zmiznú.
- Po stlačení tlačidla **Pozastaviť** počet nadbytočných kópií ešte chvíľu rástol.
- Po vykonaní duplicitného vyhľadávania sa môže zobrazenie zoznamu začať uprostred a pri veľkom počte farebných súborov môže byť v legende vynechaný najčastejší typ.
- Keď je na kopírovanie alebo presúvanie potrebná práva správcu, SpaceTide si o ne požiada a potom to urobí sám. Kedysi to odovzdával aplikácii Prieskurník alebo ponúkal reštart. Teraz to funguje tak, že keď prilepíte v Prieskurníku, v **Správcovi súborov** a v časti **Využitie disku**, a aj pri operáciách **Kopírovať / Presunúť**, a to aj vtedy, keď to potrebujú len niektoré zo súborov. Nový priečinok, prilepený obrázok a súbory extrahované z archívu sa môžu uložiť do priečinka, ako napríklad Program Files, rovnakým spôsobom. Kedysi pri odstraňovaní chráneného súboru zostal pôvodný súbor s nesprávnym dôvodom.
- Potom, čo program SpaceTide sám niečo zmenil, napríklad vymazal súbory alebo vyprázdnil kôš, ďalšie **Aktualizovanie** mohlo prečítať celý disk. Na veľkom pevnom disku to trvalo približne pol minúty. Teraz číta iba to, čo sa zmenilo, rovnako ako aj v iných prípadoch, aj keď zatvoríte program SpaceTide po vykonaní zmien a znovu ho spustíte.
- Vyhľadávanie pomocou regulárneho výrazu môže skončiť správou „Použitý vzor trvá príliš dlho pri niektorých názvoch“, ak sú názvy veľmi rozsiahle, napríklad v priečinkoch systému Windows. Takéto názvy sa teraz hľadajú rovnako ako všetky ostatné, ale oveľa rýchlejšie.
- Presunutie tisícov jednotlivých súborov do iného priečinka na tom istom disku by mohlo trvať niekoľko minút. Teraz to trvá len pár sekúnd a funkcia **Vrátiť späť** pri takomto presune je dvakrát rýchlejšia.
- Stlačením **Ctrl+Z** hneď po kopírovaní, vytvorení priečinka alebo trvalom odstránení sa mohla vrátiť späť staršia akcia, napríklad predchádzajúci presun. Skratka teraz vráti späť iba poslednú akciu. Pri staršej akcii zostáva tlačidlo **Vrátiť späť**.
- Disk sa môže skenovať dvakrát súčasne, napríklad pomocou funkcie **Aktualizovať** alebo tlačidla v ponuke **Prehľad** počas trvania skenovania. Teraz sa každý disk skenuje postupne, jeden po druhom. Ostatné disky sú pri tom ignorované alebo čakajú na svoju radu.
- **Zmeny na disku** neboli zaznamenané pri každej aktualizácii. Teraz sa každé skenovanie a každá aktualizácia – či už ide o disk, priečinok alebo viacero z nich – sleduje a môžete porovnávať ľubovoľné dve z nich.
- Naplánované skenovanie jedného disku nezasiahlo **tento počítač** ani inú skupinu, do ktorej disk patrí, takže v časti **Zmeny na disku** sa nezobrazili žiadne nové informácie. Momentálne je disk aktualizovaný a to aj počas toho, ako si ho prezeráte, a po reštarte.
- V otvorenom okne výberu mohol chýbať uspatý alebo virtuálny disk. Zoznam teraz zisťuje aj písmená diskov, ktoré pribudnú bez upozornenia systému Windows. Tlačidlo **Aktualizovať** alebo kláves **F5** obnoví zoznam diskov a zachová váš výber.
- Keď sú všetky disky zahrnuté v pláne, SpaceTide ich prečíta dvakrát a vy ich tiež skenujete naraz, napríklad pomocou možnosti **Tento počítač**. Každý disk sa teraz prečíta raz.
- Upozornenia týkajúce sa disku, ktorý sa rýchlo zapĺňa, sa teraz zobrazujú aj pre disky, ktoré sú skenované súčasne.
- Naplánované skenovania pri zatvorenom okne trvali oveľa dlhšie ako pri otvorenom okne a neustále zaťažovali procesor. Teraz sú niekoľkonásobne rýchlejšie a stále umožňujú, aby ste mohli nerušene pokračovať v práci.
- **Naplánované skenovania** zobrazovali nasledujúce tri časy, aj keď nebol vybraný žiadny disk. Teraz sa zobrazuje, čo chýba.
- **Prehľad** uvádza, že keď sa skenoval jeden z diskov v skupine, boli skenované všetky disky v danej skupine. Každý disk má teraz vlastný časový údaj.
- Skenovanie niekoľkých diskov bolo v časti **História skenovaní** označené ako **Štandardné skenovanie** hneď, ako sa jeden z nich takýmto spôsobom prečítal, napríklad Google Drive. Teraz sa tam zobrazuje **Rýchle a štandardné skenovanie**.
- Disk, ktorý bol najprv naskenovaný bez administrátorských práv, pri každom obnovení zostal pri pomalšom štandardnom skenovaní, aj keď neskôr bežal SpaceTide s administrátorskými právami. Pri ďalšom obnovení sa prepne na rýchle skenovanie a pri ňom zostane. V časti **História skenovaní** je uvedené, prečo bol daný sken vykonaný ako štandardný sken.
- Aplikácia SpaceTide sa môže automaticky zatvoriť, keď sa zmení veľkosť okna počas toho, ako funkcia **Čistenie** opätovne meria daný objekt.
- Aplikácia SpaceTide zostala otvorená a zobrazovala chybové hlásenie, keď sa používateľ odhlásil z Windows alebo keď bola nainštalovaná aktualizácia, pričom sa zároveň pýtala, čo má robiť pri zatvorení.
- Ak ste v Prieskumníku súborov viackrát použili príkaz „Vložiť“, rýchle vloženie sa mohlo stratiť zo zoznamu prenosov a zobrazovalo sa v samostatnom okne.
- Dve aktualizácie bez reštartu systému Windows medzi nimi by mohli pri reštarte obnoviť staršiu verziu funkcie kopírovania v Prieskumníku súborov. Inštalácia to teraz zabraňuje.
- Aplikácia SpaceTide sa pôvodne spúšťala v angličtine, aj keď ste si pri inštalácii vybrali iný jazyk. Teraz sa spúšťa v jazyku, ktorý ste si vybrali.
- **Typy súborov** zahŕňajú stránkový súbor a súbor pre režim hibernácie systému Windows ako **Programy** alebo všetky ovládače ako súčasť **Systému**. Každý z nich je zaradený do správnej kategórie, podobne ako na mape, ktorá je umiestnená vedľa neho.
- Na mape v ponuke **Odstrániť** sa otvorí priečinok so súbormi, ktoré ste uviedli, ale zostane v ňom aj po tom, čo bude zoznam opäť prázdny. Teraz sa zobrazuje všetko.
- Potom, čo ste otvorili možnosť **Zmeny na disku** a vybrali iný vzhľad, niektoré farby starého vzhľadu zostali zobrazené aj na iných stránkach.
- V arabčine, perzštine a urdčine bolo na stránke **Prehľad** ťažké prečítať percento využitia disku, keď cez číslo prechádzala čiara znázorňujúca hladinu vody.
- Funkcia **Stav disku** teraz dokáže čítať údaje z pevných diskov a diskov SATA SSD v mnohých USB krytoch a viacpätových šasiach (DAS), vrátane údajov o ich teplote a hodnotách SMART. Pre tieto disky musí byť aplikácia SpaceTide spustená s administrátorskými právami.
- Po rýchlom skenovaní SpaceTide omylom považoval súbory a priečinky v službách OneDrive, Dropbox a Box za prepojenia. Pri presune na iný disk sa tieto súbory preskakovali a priečinky sa nedali premenovať.
- Ak ste odstránili jeden z názvov súboru s viacerými pevnými prepojeniami, pri ďalšej aktualizácii zoznamu zmizol údaj o jeho veľkosti. Teraz sa veľkosť zobrazí pri zostávajúcom názve.
- Funkcia **Premenovať** by mohla vynechať súbor, ktorého názov sa mení iba medzi veľkými a malými písmenami, ak iný súbor chce použiť rovnaký názov.
- Kliknutím na zbalenú tablu **Náhľad** v správcovi súborov sa už aktívny panel nezmení.
- V správcovi súborov sa môže stať, že obrázky v koláži fotografií sa pri zmene veľkosti panela zmenia na jednoduché ikony.
- V ruštine, ukrajinčine, poľštine, češtine, slovenčine, srbčine, chorvátčine a rumunčine sa teraz po číslovkách používa správny tvar podstatného mena. Napríklad v ruštine sa zobrazuje „3 файла“ namiesto „3 файлов“.
- Pri prehľadávaní voľného miesta na disku sa už funkcia **Obnova** nezasekne na poškodenom súbore ZIP.
- Pri hľadaní sa v sekciách **Posledných 7 dní**, **Posledných 30 dní** a podobných zobrazovali aj súbory s dátumom v budúcnosti. Teraz už sa nezobrazujú.
- Keď ste porovnávali obsah dvoch priečinkov, súbor, ktorý sa nedal prečítať, bol označený ako **Zmenený**. Spoločnosť SpaceTide teraz uvádza, že tento súbor sa nedal prečítať.
- Ak by aplikácia SpaceTide nemohla na chvíľu prečítať údaje o predchádzajúcich testoch rýchlosti, ďalší test by spustil nový záznam a staršie výsledky by sa stratili. Teraz sú však uložené.
- Informácia o tom, koľko miesta zostáva na disku, ktorý je takmer plný, sa dá nájsť v každom vzhľade. V svetlých a kontrastných vzhľadoch bol text na vybranom disku zobrazený tmavou farbou na tmavom pozadí.
- Náhľad správcu súborov v nastaveniach teraz správne zobrazuje obsah aj v úzkych oknách, a to aj v prípade, že je stĺpec „Názov“ široký.

[SpaceTide](../readme/README.sk.md) · [English](../../CHANGELOG.md)
