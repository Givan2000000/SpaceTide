# SpaceTide · Co je nového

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
  <strong>Čeština</strong> |
  <a href="CHANGELOG.sk.md">Slovenčina</a> |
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

### Novinky

- **Protokoly → Oznámení**. Posledních 200 zpráv se uchovává do zavření aplikace SpaceTide.
- **Vývoj vašeho úložiště v čase.** Graf **Změny na disku** zobrazuje, co bylo v každé hodině, dni, týdnu nebo měsíci přidáno a uvolněno, a to pomocí barev odpovídajících složkám, ve kterých k těmto změnám došlo. **Vrstvy** ukazují, jak se jednotlivé složky rozšiřovaly nebo zmenšovaly, a **Čára** zobrazuje pouze využitý prostor. Vedle grafu jsou u složek, ve kterých došlo k největším změnám, zobrazeny malé čáry. Pro přiblížení použijte kolečko myši, táhněte za značky a seznam a mapa zobrazí soubory, které se za nimi nacházejí.
- **Pravidelné kontroly (každou hodinu).** V části **Změny na disku** použijte možnost **Skenovat automaticky** a nastavte si plán, abyste viděli, kdy bude probíhat další kontrola. U disků, které to podporují, SpaceTide načítá pouze data, která se změnila od poslední kontroly.
- **Vyberte, co se má v rámci plánovaného skenování kontrolovat** v části **Nastavení → Plánované skenování**: zaškrtněte disky, přidejte složky a seskupte několik z nich do skupin s názvem. U každé skupiny se zobrazí, kdy proběhne příští skenování. Skenování různých disků probíhá současně a pouze skenování na stejném disku se navzájem čeká.
- **Ikona signalizuje, že probíhá skenování.** Vedle hodin se v ní otáčí zelený kruh a tlačítko na hlavním panelu má zelenou tečku. **Nastavení → Obecné** tuto funkci vypne.
- **Upozornění na místo na disku** se nyní zobrazují jako karta vedle hodin. Objeví se, když je disk téměř plný, a to za předpokladu, že běží program SpaceTide, a to nejen po naplánovaném skenování. Jedním kliknutím se zobrazí, čím je disk zaplněn, a volba **„Už nezobrazovat pro D:“** ukončí upozornění pro daný disk. Nastavte limit, buď v procentech, nebo v GB, a vyberte disky, které chcete sledovat, v nabídce **Nastavení → Obecné**, případně můžete upozornění vypnout.
- **Malé okno pro koš.** **Vyprázdnění pomocí SpaceTide…** – tato možnost se zobrazuje v nabídce koše a průběh operace se zobrazuje v samostatném okně, přičemž jsou k dispozici možnosti **Pozastavit** a **Zastavit**. Samotný program SpaceTide se již pro tento účel neotevírá.
- **Ikona vedle hodin zůstává viditelná**, dokud je spuštěný program SpaceTide, a to i v případě, že je jeho okno otevřené. Kliknutím na ni se vrátíte zpět do okna. Chcete-li ji skrýt, vypněte možnost **Nastavení → Obecné → Zobrazit ikonu v oznamovací oblasti**.
- **Barvy pro každý graf.** V části **Nastavení → Grafy** nyní najdete grafy ze všech stránek na jednom místě, včetně grafů změn disku, kopírování/přesouvání, přejmenování, obnovy, čištění a stavu disku. Grafy se přizpůsobují vašemu motivu a každý z nich může mít vlastní barvy. Obrázek přesně ukazuje, co měníte, a vaše předvolby fungují pro všechny grafy.
- **Správce souborů**, nová stránka pro práci se složkami: otevřete si tolik složek, kolik chcete, a uspořádejte je vedle sebe. Každá složka může mít vlastní záložky a soubory můžete mezi nimi kopírovat nebo přesouvat pomocí tlačítka, klávesové zkratky, myši nebo kontextového menu (kliknutí pravým tlačítkem).
- **Nová výchozí nastavení panelu.** V části **Nastavení → Správce souborů** vyberte samostatné zobrazení a řazení pro složky a **Tento počítač**. Nastavte pořadí a šířku sloupců, navigaci ve složkách, zobrazení skrytých položek, indikátory velikosti a další možnosti. Náhled se přizpůsobí vašim volbám. Otevřené panely si zachovají nastavení.
- **Vyhledávání v správci souborů.** Lupa v panelu nebo klávesová zkratka **Ctrl+F** najde zadaný název ve složce, a to včetně všech jejích podadresářů, na celém disku nebo v celém počítači, a to v reálném čase, jak píšete. Nabízí všechny funkce, které má vyhledávání v části **Využití disku**: průvodce, historii posledních vyhledávání a filtry podle typu, velikosti a data poslední změny. Kopírujte, přejmenovávejte nebo mažte přímo v seznamu výsledků. Během vyhledávání se současně provede skenování disků, které dosud nebyly prohledány, takže další vyhledávání bude probíhat okamžitě.
- **Doporučení pro skenování.** V rohu obrazovky se zobrazí karta, která nabídne provedení skenování, pokud daný disk ještě nebyl skenován, takže vaše vyhledávání bude od začátku rychlé. Můžete provést skenování celého počítače jedním kliknutím, vybrat konkrétní disky nebo pokračovat v práci. Po zavření se vás program zeptá, zda má nabídku zobrazit znovu.
- **Přerušené skenování je zaznamenáno.** Pokud byl program SpaceTide během skenování uzavřen, při dalším spuštění se tato skutečnost zobrazí, vypíší se disky, které stále chybí, a nabídne se dokončení skenování.
- Rozložte panely tak, jak chcete. Přetáhněte jeden vedle druhého, nad nebo pod něj a okamžitě uvidíte, jak budou všechny vypadat. Vytáhněte záložku do samostatného panelu nebo vyberte již připravené rozvržení. SpaceTide si pamatuje panely, jejich záložky i jejich velikosti.
- Přetáhněte soubory z jednoho panelu do druhého a SpaceTide se vás zeptá, zda je chcete kopírovat nebo přesouvat. Volba **Zapamatovat si volbu** toto nastavení trvale uloží a najdete ji také v nabídce **Nastavení → Správce souborů**.
- **Dvojité kliknutí nebo jedno kliknutí.** V nastavení **Nastavení → Správce souborů** zvolte, jak se mají složky otevírat ve Správci souborů.
- **Zobrazení** zobrazuje složku jako podrobné informace, jednoduchý seznam, dlaždice, miniatury ve dvou velikostech nebo jako fotografickou zeď a umisťuje **Strom složek** vedle ní. Stisknutím klávesy **Mezerník** zobrazíte náhled ve velké velikosti a procházejte složku pomocí šipek.
- V aplikaci Správce souborů vyberte **Možnosti** → **Řadit podle** nebo klikněte pravým tlačítkem myši a seřaďte soubory podle názvu, velikosti, data poslední změny nebo typu v libovolném zobrazení. Pouze v zobrazení **Podrobnosti** se zobrazují záhlaví sloupců.
- **Označte** soubory a složky pomocí barev, přidejte k nim poznámku a vyberte ikonu pro složku. Tyto označení zůstanou u daného souboru nebo složky i po jeho přejmenování nebo přesunutí.
- **Soubory ZIP, 7z, RAR a TAR** se otevírají jako složky. Prohlédněte si jejich obsah, zkopírujte pouze to, co potřebujete, extrahujte vše do nové složky nebo vytvořte ze zvolených souborů ZIP archiv. Extrakce využívá všechny jádra vašeho počítače. **Soubor ISO** se otevírá jako disk. Pro formáty jiné než ZIP je vyžadován systém Windows 11 nebo aktualizovaná verze systému Windows 10.
- **Připněte** složku panelu pomocí tlačítka na konci její cesty. Všechny vaše připnuté složky a disky se zobrazí v jednom řádku nad panely, přičemž ke každému z nich se dostanete jedním kliknutím. Přetažením změníte pořadí připnutých položek. Klávesové zkratky se přizpůsobí novému pořadí.
- Klikněte na **ikonu** disku, který je odpojený, nebo jehož složka již neexistuje, a SpaceTide vám sdělí, co se stalo. V nástroji Správce souborů se složka automaticky otevře, když disk znovu připojíte.
- **Přetáhněte nebo vložte soubory, složky a disky na libovolnou stránku** a program provede příslušné operace: Přejmenuje, zkopíruje/přesune a smaže je, přidá je do seznamu, vyhledá duplikáty a obnoví je, zobrazí největší soubory, typy souborů a změny na disku, a u aplikací a her najde aplikaci, ke které daný soubor patří. Složka přetažená na **Cíl** při operaci kopírování/přesunu se stane cílovou složkou.
- **Zkopírované cesty fungují stejně jako samotné soubory.** Zkopírujte cestu v Průzkumníku souborů, v zprávě nebo v textu a stiskněte **Ctrl+V**: Tím se cesta vloží do nástroje pro sledování využití disku a správce souborů, a ostatní stránky ji také použijí. **Ctrl+Shift+C** zkopíruje cestu otevřené složky, i když není nic vybráno.
- Zadejte příkaz, například `cmd` nebo `code .`, a program se spustí v aktuálně otevřené složce.
- **Připojení SFTP a FTP** se otevírají v Správci souborů. Prohlížejte soubory a kopírujte je v obou směrech. SFTP vyžaduje heslo nebo klíčový soubor. Pokud se připojení přeruší, SpaceTide se znovu připojí a pokračuje v kopírování. Chcete-li používat další nástroje se soubory na serveru, nejprve je zkopírujte do místní složky.
- **Funkce Vrátit zpět prochází zpětně všechny provedené změny.** Pokud jste od té doby znovu přejmenovali nebo přesunuli stejné soubory, **Vrátit zpět…** zobrazí, které pozdější operace je třeba nejprve vrátit, a provede je ve správném pořadí. Nejdříve vše zkontroluje a sdělí, co nelze vrátit a proč, například pokud se soubor změnil nebo pokud není připojen disk. Nic se nepřepisuje.
- Funkce **Historie** v možnostech **Kopírovat / Přesunout** a **Odstranit** vám umožní vrátit se k určité úloze ve stejném okně. Minimalizujte spuštěnou úlohu, abyste mohli spustit jinou, a poté ji znovu otevřete z Historie. **Protokol akcí** také zaznamenává úlohy spuštěné jinde.
- **Historie vrácení zpět** v části **Nastavení → Historie a data** uchovává tolik dat, kolik si přejete: každé spuštění, libovolný počet spuštění, nebo tolik dat, kolik se vejde do přiděleného prostoru.
- Funkce **Porovnat** zvýrazní rozdíly mezi dvěma složkami. Funkce **Porovnat obě složky…** zobrazí seznam všech souborů z obou složek vedle sebe, včetně všech podsložek, v samostatném okně.
- **Protokol chyb**, vedle **protokolu akcí** a **historie skenování**: co nefungovalo, včetně souborů a důvodů. Můžete v něm vyhledávat a uložit jej jako soubor CSV.
- **Zobrazení cesty při najetí myší:** soubory a složky zobrazí svou úplnou cestu, když na ně najedete kurzorem myši. V nastavení **Nastavení → Velikosti a data** můžete místo toho zobrazit cestu z aktuálně otevřené složky.
- Přetáhněte obrázky z prohlížeče a přílohy z e-mailu přímo do složky.
- **Náhled** v správci souborů zobrazuje vybraný soubor, jeho velikost, datumy a atributy. Můžete přehrávat hudbu a videa nebo vybrat složku a zobrazit si její obsah. **Sloupce složek** zobrazují cestu nad seznamem souborů. Vyberte složku a otevřete další sloupec, nebo vyberte soubor a zobrazte jej pod ním.
- **Rozložení → Uložit předvolbu…** v nástroji pro správu souborů uchová panely s jejich složkami a záložkami pod určitým názvem a jedním kliknutím je znovu otevře. **Ctrl+Shift+T** obnoví záložky a panely, které jste zavřeli.
- **Možnosti** v každém panelu vám umožňují nastavit barvu názvů souborů podle typu, zobrazit velikost složek, otevřít nové okno, vytisknout seznam nebo jej exportovat do formátu CSV. **Exportovat vše…** exportuje všechny panely najednou. Každý seznam se řídí vyhledáváním, řazením a zobrazenými sloupci daného panelu.
- **Úrovně složek** v části „Využití disku“ a v každém stromu složek: tenké čáry ukazují, do které složky daný prvek patří. Stejnou funkci plní i barevné čáry, odstíny nebo barevná označení, vyberte si, co se vám nejlépe čte, v nabídce **Nastavení → Využití disku**.
- Pás pod položkou **Využití disku** zobrazuje, jaké typy souborů zabírají místo ve vybrané složce, a délka sloupců odpovídá velikosti každé složky, přičemž sloupce začínají tam, kde začíná název složky.
- **Využití disku** zobrazuje výsledky vyhledávání rozdělené podle typu souboru a podílu dané složky. Spodní lišta ukazuje největší shodu a v případě samotných souborů také průměrnou velikost.
- Možnosti **Otevřít na stránce Správce souborů** a **Zobrazit na stránce Využití disku** najdete v kontextové nabídce (zobrazí se po kliknutí pravým tlačítkem myši), takže můžete pokračovat v práci se souborem nebo složkou na jiné stránce. V téže nabídce najdete v sekci **Nástroje** možnosti pro přejmenování, nalezení duplicit, kopírování/přesouvání, mazání a obnovu jednoho nebo více souborů či složek.
- Funkce **kopírování, přesouvání a vkládání** v aplikaci Správce souborů běží na vlastním modulu SpaceTide, stejném jako v aplikaci Kopírovat / Přesouvat.
- Funkce **Nové** v správci souborů umožňuje vytvořit složku, textový soubor nebo jakýkoli jiný typ souboru, který vaše programy v systému Windows nabízejí, například dokument Word.
- **Vložte snímek obrazovky** pomocí klávesové zkratky **Ctrl+V** a Správce souborů z něj vytvoří obrázek. Možnost **Vložit** najdete v kontextové nabídce (zobrazí se po kliknutí pravým tlačítkem myši) a bude vybraný obsah, který jste vložili.
- Funkce **Odstranit** se vás jednou zeptá, a to přímo v místě, kde se nacházíte: **Koš** nebo **Trvale odstranit**. V sekci **Metoda** můžete nejprve nastavit, aby byly soubory přepsány.
- V nástroji Správce souborů zobrazuje obrys aktivní panel. Pokud máte tři nebo více panelů, zaškrtněte políčka vedle jejich záhlaví nebo na ně klikněte pomocí klávesové zkratky **Ctrl+klik**, abyste vybrali panely pro funkce **Prohodit**, **Stejná složka** a **Porovnat**.
- Každá záložka si pamatuje vlastní zobrazení pro **Tento počítač**. Vyhledávejte pouze v aktuální složce, filtrujte podle jedné nebo více barev štítků, nebo klikněte pravým tlačítkem na soubor a vytvořte tak zkratku systému Windows.
- **Pouze jedna barva.** Klikněte na barvu v legendě grafu nebo mapy a rozsvítí se pouze soubory s touto barvou. Kliknutím udržíte toto nastavení a dalším kliknutím zobrazíte všechny soubory.
- Uspořádejte stránky podle vlastního uvážení: přetáhněte jejich názvy v horní části nebo na ně klikněte pravým tlačítkem myši.
- **Zobrazení → Resetovat všechna rozložení…** obnoví pořadí, velikosti a viditelnost sekcí v celé aplikaci. Otevřené karty a jejich složky zůstanou na svém místě.
- **Nastavení** nyní obsahuje čtyři skupiny a dvě nové stránky. **Klávesnice** zobrazuje běžně používané klávesy na obrázku klávesnice a **Průzkumník souborů** obsahuje všechny funkce, které SpaceTide v této oblasti nabízí.
- V sekci **O aplikaci** otevře možnost **Co je nového** okno s poznámkami k nové verzi v jazyce, který máte nastavený v aplikaci. Pomocí možnosti **Doporučit příteli** můžete zkopírovat krátkou zprávu s odkazem na SpaceTide. Můžete také přidat finanční příspěvek.
- Při instalaci lze přidat možnost **SpaceTide…** do kontextového menu (zobrazovaného po kliknutí pravým tlačítkem myši) v Průzkumníku souborů. Počátečně není tato možnost aktivní (zaškrtnutá).
- **Dalších 12 jazyků**, celkem tedy 37: bulharština, čínština (tradiční), chorvatština, dánština, finština, řečtina, hebrejština, maďarština, norština, rumunština, srbština a slovenština. Angličtina používaná ve Velké Británii a v Kanadě, francouzština používaná v Kanadě a portugalština používaná v Portugalsku mají svá vlastní specifika, takže se tam lidé vyjadřují trochu jinak. SpaceTide začíná v jazyce vašeho systému Windows a **Nastavení → Obecné** najdete všechny dostupné jazyky.
- **Linux (WSL)** má vlastní skupinu v nástroji pro výběr umístění. Můžete prohledávat spuštěné distribuce a připojené oddíly, najít duplikáty a kopírovat z nich soubory. Správce souborů zobrazuje aktivní umístění v Linuxu v samostatném seznamu. Při skenování položky **Tento počítač** se prohledávají jen jednotky Windows.
- V části **Přehled** spusťte podle potřeby distribuci Linuxu. SpaceTide ji po skenování ponechá spuštěnou. Při ukončení se vás zeptá, zda má zastavit distribuci, kterou sám spustil. V adresáři /mnt/wsl/ můžete také odpojit ověřený oddíl a ponechat disk připojený.
- **Duplikáty v aplikaci Google Drive** jsou nalezeny bez nutnosti stahovat soubory. SpaceTide porovnává kontrolní součty, které aplikace Google Drive pro stolní počítače již má uloženy ve vašem počítači, a nevyžaduje zadání hesla. Můžete v ní vyhledávat společně s dalšími disky.
- **Duplikáty v OneDrive, Dropbox a Box:** Soubory na vašem počítači jsou porovnávány stejně jako jakékoli jiné soubory. Soubory, které se nacházejí pouze v cloudu, se nestahují, a SpaceTide vám sdělí, kolik jich bylo opomenuto. Také vás informuje o tom, kdy se kopie, které odstraníte, smažou i z cloudu.
- **Seznamy pro čištění** v nástroji Čištění: zapněte soubor winapp2.ini, což je seznam věcí, které po sobě zanechává více než 2 000 programů, a SpaceTide zobrazí, co na vašem počítači našel. Soubor winapp3.ini je určen pro pokročilé uživatele a obsahuje varování. Nic není automaticky označeno, **Zobrazit pravidlo** ukazuje, odkud každý záznam pochází, a seznamy se aktualizují bez nutnosti nové verze SpaceTide. Velké díky autorům [Winapp2](https://github.com/MoscaDotTo/Winapp2).
- Stejné seznamy mohou vymazat **záznamy registru**, například nedávno otevřené soubory. To je užitečná funkce. SpaceTide nejprve vytvoří zálohu a po otevření souboru se vše vrátí do původního stavu.
- **Důkladný test rychlosti** v části **Stav disku**. Vyberte, co chcete testovat, jak velký má být soubor a jak často se má každý test opakovat. Obsahuje velké i malé bloky dat, které lze testovat postupně nebo současně, provádí operace čtení a zápisu a využívá 16 vláken pro NVMe SSD. Výsledky se zobrazují v jednotkách MB/s, GB/s, počtu bloků za sekundu nebo v podobě doby odezvy. SpaceTide vám sdělí, zda jsou výsledky obvyklé pro daný typ disku, a označí ty, které jsou nižší.
- **Každý výsledek testu rychlosti je uložen.** Graf zobrazuje všechny testy daného disku, takže okamžitě vidíte, zda se jeho rychlost snížila. Kliknutím na jeden z výsledků zobrazíte všechny jeho údaje a pomocí možnosti **Kopírovat výsledky** je můžete vložit do zprávy.
- **Po celém disku** se provede čtení pevného disku od začátku do konce a zobrazí se, jak rychle se data čtou v různých jeho částech. Místo, kde se vyskytují problémy při čtení, je zvýrazněno.
- **Co systém Windows našel na disku.** Informace o **stavu disku** uvádějí, kdy systém Windows naposledy provedl kontrolu disku na přítomnost chyb (chkdsk), jak tato kontrola dopadla a kdy byl disk naposledy opraven, a zobrazují celou zprávu. Aplikace SpaceTide musí být spuštěna s oprávněními správce.
- **Kdy bude disk plný?** Funkce **Změny na disku** zobrazuje, jak se vyvíjí využití místa na disku, a odhaduje, kdy bude disk plný, pokud se bude využití nadále zvyšovat stejným tempem jako v posledních týdnech.
- **Označte celou sekci** v nástroji Čištění pomocí pole vedle jejího názvu nebo kliknutím pravým tlačítkem myši a poté zadejte její název do pole **Filtrovat podle názvu**, abyste viděli pouze tuto sekci.

### Změny

- **Funkce Explore se nyní nazývá Využití disku**, protože přesně to dělá: zobrazuje, čím jsou vaše disky zaplněny. Grafy, seznam, vyhledávání, filtry a možnosti označování zůstávají beze změny. V horní části se nejprve zobrazují **Přehled**, **Využití disku** a **Správce souborů**, poté další zobrazení vašich skenů a nakonec nástroje.
- V zobrazení Využití disku se zpočátku zobrazuje pět sloupců. Při rozšíření seznamu se už další sloupce nezobrazí.
- Nastavte barvy složek podle využitého místa nebo počtu souborů. Můžete také vybrat barvu pro každý typ souboru nebo použít jednu barvu pro všechny složky.
- Kontextové menu při pravém kliknutí v části **Využití disku** je nyní kratší. Možnost **Otevřít na stránce Správce souborů** se nachází nahoře a položky, které v něm již nejsou, najdete v tomto menu.
- **SpaceTide je nyní k dispozici jako open source**, pod licencí GNU General Public License (GPL-3.0). Můžete jej používat, prohlížet, upravovat, měnit a sdílet. Kdokoli jej bude dále šířit, musí zpřístupnit jeho zdrojový kód pod stejnou licencí. Starší verze si ponechávají původní licenci, pod kterou byly vydány.
- Soubory, které vkládáte nebo přetahujete do sekcí **Využití disku** a **Správce souborů**, nyní kopíruje přímo SpaceTide a zobrazuje je v části **Úlohy**, kde je můžete pozastavit, zastavit a zkontrolovat. Pro okno kopírování z Průzkumníka souborů, jako tomu bylo i dříve, zapněte možnost **Používat toto okno i v SpaceTide** v nastavení **Nastavení → Průzkumník souborů**.
- Soubory, které přetáhnete pravým tlačítkem myši do sekce **Využití disku** nebo **Správce souborů**, vyvolají dotaz, zda je chcete kopírovat nebo přesouvat.
- **Zobrazení → Uspořádat rozložení** funguje podle toho, kam přesunete kurzor myši: pohyb dolů umístí daný prvek do spodní části, pohyb nahoru do horní části a pohyb nad jiný prvek způsobí, že si oba prvky vymění pozice. Funguje to i mimo okraj stránky.
- **Přidat soubory nebo složky…** – tato možnost se otevře přímo v okně pro výběr souborů, kde můžete provádět operace Přejmenovat, Kopírovat/Přesouvat a Smazat. Procházejte soubory pomocí cesty zobrazené nad seznamem a postupně vybírejte požadované položky.
- **Změny na disku**, dříve nazývané „Changes“, nyní zobrazují názvy souborů. Vypisuje vše, co je nové, zvětšilo se, zmenšilo se nebo bylo smazáno mezi dvěma skeny, a to až po nejmenší soubor, a také čas, kdy bylo nalezeno. První sken s touto verzí spustí seznam souborů. Předtím byly známy pouze složky o velikosti 1 MB nebo více. **Nedávno zapsaná data** také zobrazují názvy souborů.
- **Pravidelné kontroly uchovávají záznam všech vašich změn v průběhu času** a právě tím začíná nyní jejich stránka v části **Nastavení**. Zobrazuje, jak takový záznam vypadá, otevírá se okno **Změny na disku** a obsahuje informace o tom, co je potřeba pro automatické spouštění kontrol: systémová lišta a spuštění s Windows. Po první kontrole disku nabízí možnost nastavení automatického spouštění v části **Změny na disku**.
- **Kompletní prohledání pouze jedné složky.** Šipka vedle možnosti **Aktualizovat** znovu přečte veškerý obsah otevřené složky, případně celého disku, pokud si to přejete. Tato operace trvá déle než možnost Aktualizovat, která čte pouze změněné soubory, a to je uvedeno v nabídce. Stisknutím klávesové zkratky **Ctrl+F5** provedete prohledání otevřené složky. Ve **Správci souborů** má každý panel vlastní šipku. Stejný příkaz již není k dispozici v nabídkách jednotlivých stránek.
- **Vyprázdnění koše** je na discích s formátem NTFS mnohem rychlejší a zobrazuje, jak daleko proces pokročil, přičemž nabízí možnosti **Pozastavit** a **Zastavit**. Poté, co přesunete soubor do koše pomocí příkazu **Odstranit**, se hned vedle tlačítka **Vrátit zpět** zobrazí možnost **Vysypat Koš…**, takže můžete uvolnit místo, aniž byste museli otevírat nástroj pro čištění.
- **Protokol akcí** nyní obsahuje veškeré změny, které SpaceTide provádí na vašich discích, včetně nových složek, komprimovaných souborů a odinstalovaných aplikací. Vyprázdnění koše ukazuje, kolik položek bylo odstraněno a kolik místa zabíraly. Ukončený proces nebo proces, který po sobě něco zanechal, zobrazuje, co bylo provedeno a co ne.
- **Historie skenování** a časy skenování ukazují, který disk byl načten pomocí **Rychlého skenování** a který pomocí **Standardního skenování**, a také proč.
- **Seznam složek v části „Využití disku“ má stejné barvy jako graf, který je vedle něj**, takže okamžitě vidíte, která složka odpovídá které části grafu.
- Disk, který je téměř plný, je nyní všude zvýrazněn oranžovou barvou – v části **Přehled**, v části **Využití disku** i v seznamech, a to nejen na některých místech.
- **Stav disku** zobrazuje teplotu, opotřebení a další hodnoty na stupnicích, takže vidíte, co je v pořádku a jak daleko je hodnota od limitu. V seznamu SMART je uveden limit pro každou hodnotu a je zde uvedeno, od kdy se daná hodnota začala zvyšovat. **Co by pomohlo**, ukazuje, kdy pomalý disk začíná být téměř plný.
- **Správce souborů** zobrazuje, kolik místa zabírá každý soubor a složka, pomocí pruhu za daným řádkem. Volba **Možnosti → Pruhy velikosti** ji vypne.
- Aktivní panel **Správce souborů** má tenký obrys. Pomocí jeho vlastního menu **Možnosti** můžete změnit zobrazení, sloupce a navigaci v adresářích, aniž byste ovlivnili ostatní panely.
- **Kopírovat / Přesunout** zobrazuje, kolik dat se nevešlo, protože cílový disk je příliš malý, a **Zobrazit, čím je disk C: zaplněn**, otevře daný disk v nástroji **Využití disku**.
- Vyberte sadu v části **Duplicity** a mapa najednou zobrazí obrysy všech jejích kopií. Pokud se některé kopie nacházejí ve složce, kterou mapa nezobrazuje, uvede, kde se nacházejí.
- Soubor stránkování a soubor pro režim hibernace se již nezobrazují v části **Změny na disku**. Jedno zaškrtávací políčko je vrátí zpět a seznam je vždy obsahuje.
- Funkce **Čištění** přesune položky, u kterých není třeba provádět žádné úkony, do sekce **Už je čisto** na konec seznamu a zobrazí, kolik místa na disku je nyní volných a kolik bude volných po provedení čištění.
- Funkce **Přejmenovat** v horní části zobrazuje, kolik názvů se změnilo, kolik zůstalo beze změny a proč.
- Malé grafické prvky vedle seznamů mají barvy odpovídající typům souborů, díky čemuž se v nich lépe orientuje.
- Klikněte na řádek v sekci **Odstranit**, **Typy souborů** nebo **Čištění** a mapa zobrazí jeho umístění, stejně jako u ostatních seznamů.
- V části **Přehled** se nyní nacházejí tlačítka tam, kde dříve byl pouze oddělovač: **Změřit nyní**, které ukáže, kolik místa může nástroj Čištění uvolnit, **Hledat nyní**, které vyhledá duplikáty, a **Naplánované skeny…**, které zobrazí změny za posledních 30 dní.
- **Duplicity** zobrazuje, kolik kopií daná sada obsahuje a o jaký typ souboru se jedná, namísto toho, aby zobrazovala pouze název jedné z nich. Kopie uvedené níže zobrazují své úplné cesty, stejně jako dříve.
- Funkce **Duplicity** a **Obnovit** uchovávají výsledky a akce souborů pohromadě. Můžete znovu prohledat stejné lokace. Před přepnutím na jiné lokace se SpaceTide zeptá, zda chcete výsledky a značky vymazat. Chcete-li je ponechat, vyberte možnost **Zrušit**.
- V režimu **Obnovit** vám možnost **Pozastavit** umožní pokračovat ve stejném skenování. Volba **Zastavit** skenování ukončí a ponechá nalezené soubory. Během práce můžete minimalizovat okno **Prohledané disky**.
- Pruh pod položkami **Největší soubory** a **Typy souborů** zobrazuje, co je uvedeno, když není vybráno nic.
- Řádek ve spodní části okna je kratší. **Protokoly** otevře poslední použitý soubor protokolu a zobrazí počet nových chyb a štít symbolizuje administrátorská práva.
- Mapa v části **Změny na disku** zobrazuje pouze ty změny, které nastaly. Čím větší je rámeček, tím významnější je změna. Kliknutím na něj můžete najít danou změnu v seznamu.
- Funkce vyhledávání nyní plně podporuje **největší soubory** a **typy souborů**, stejně jako v sekci **Využití disku**: můžete vyhledávat podle názvu, velikosti, typu, data poslední změny a dalších kritérií. K dispozici je také nápověda a seznam vašich posledních vyhledávání. Chcete-li zobrazit pouze soubory větší než 1 GB, zadejte do vyhledávacího pole `size:>1gb` nebo klikněte na možnost **Více než 1 GB** v sekci **Filtry**.
- **Průvodce** se otevře vedle vyhledávacího pole. Kliknutím zpět do pole se vrátíte k posledním vyhledáváním a návrhům, a to i v případě, že jste již zadali dotaz. **Průvodce přejmenováním** se otevře vedle pravidel.
- **Nalezeno** – ikona lupy označuje výsledky vyhledávání. **Filtry** – ikona trychtýře se zobrazí, když jste zúžili stávající seznam. U vyhledávání se v pravém dolním rohu zobrazuje uplynulý čas a vlevo počty a velikosti.
- Vymažte obsah vyhledávacího pole a zobrazí se vám nedávná hledání a zkratky pro typy, velikosti a data souborů. Chcete-li tato doporučení skrýt, zavřete je a vyberte možnost **Už nezobrazovat**, nebo vypněte funkci **Návrhy hledání** v nabídce **Nastavení → Rozložení**.
- Funkce **Duplicity** zobrazí nalezené duplicity mnohem rychleji. Na pevném disku se seznam všech sad velkých souborů zobrazí během několika sekund namísto několika minut a SpaceTide pokračuje v jejich porovnávání, zatímco vy je prohlížíte. Pokud je možnost **Nejmenší soubor → Porovnat celý obsah** vypnutá, vyhledávání se tímto ukončí. Kopie se stále porovnává v plném rozsahu před jejím smazáním.
- Okno reaguje rychle, i když na stránce **Duplicity** prohledáváte celý disk, bez ohledu na počet nalezených kopií. Jak přibývají další výsledky, seznam zůstává na místě, kde jej právě prohlížíte.
- U duplicitních souborů má **nejmenší soubor** **libovolnou velikost**, a to i u těch nejmenších souborů.
- Opětovné vyhledávání duplicit přeskočí soubory, které se nezměnily, a to nyní na všech discích s formátem NTFS.
- Trvalé smazání složky je rychlejší, pokud se v ní nachází pouze jeden hlavní obsah, například rozbalený projekt. Před smazáním je každý soubor stále zkontrolován.
- Funkce **Obnovit** rychleji vyhledává hudební soubory a soubory GZIP v nepoužité části disku. Dříve četla každý soubor dvakrát: jednou, aby našla jeho konec, a podruhé, aby jej zkontrolovala.
- Vyhledávání duplicitních souborů jako administrátor je nyní stejně rychlé jako dříve. U mnoha souborů se používal způsob čtení, který byl na většině počítačů pomalejší.
- **SpaceTide se spouští rychleji** a vyžaduje méně paměti. Okno a výsledky posledního skenování se zobrazí dříve, a to i v případě, že jej použijete k otevření složky přímo z Průzkumníka souborů.
- Stránka pro funkci **Kopírovat / Přesunout** reaguje rychleji na počítačích bez grafické karty a při použití vzdálené plochy.
- **Uložené skeny a záznamy o provedených změnách** zabírají na vašem počítači méně místa a otevírají se stejně rychle jako dříve.
- **Rozsáhlé skeny** méně zatěžují váš počítač. Když smažete, přejmenujete nebo přesunete několik položek postupně, SpaceTide uloží sken až po krátké pauze, nikoli po každé jednotlivé operaci. Dlouhé seznamy s mnoha vybranými soubory reagují rychleji a vyžadují méně paměti.
- Při vyhledávání v možnostech **Přidat soubory nebo složky…** a v oknech pro výběr disků a složek se nyní využívají i vaše uložené skeny, takže výsledky se zobrazí okamžitě, zatímco dříve musel SpaceTide nejprve projít celý disk.
- Při funkci **Hromadné přejmenování celých disků** se všechny změny počítají najednou od posledního skenování, a to i v případě milionů souborů. Dříve program SpaceTide znovu procházel každý adresář na disku a restartoval proces pokaždé, když jste zaškrtli nebo odškrtli jiný disk. Funkce **Přidat** nyní načítá pouze ty změny, které nastaly od posledního skenování.
- Má-li soubor více názvů (pevné odkazy), najdete ho pod každým z nich. Jeho velikost se stále započítává jen jednou a u ostatních názvů se zobrazuje **Sdílené**.
- Zprávy, které byly dříve neúplné nebo obsahovaly technické termíny, jsou nyní formulovány jako celistvé věty v běžném jazyce, například: „Byl proveden úplný průzkum, protože využitý prostor na disku se změnil více, než se očekávalo.“ V každém seznamu je přímo pod názvem položky uveden důvod, proč nebyla daná položka zkopírována, přesunuta, smazána nebo obnovena.
- Když vyjde nová verze, její karta se automaticky otevře, když používáte aplikaci SpaceTide. Dosud se zobrazovalo pouze tlačítko **Aktualizovat**.
- **SpaceTide Free** odstraňuje omezení na 100 souborů a 10 GB. Kopírujte, přesouvejte, čistěte a komprimujte soubory bez těchto omezení. Plánované kontroly a historie změn disku jsou také zdarma. Můžete přejmenovávat jednotlivé položky, obnovovat soubory z koše, vyhledávat duplikáty a prohlížet soubory, které lze obnovit.
- **Placená verze** přidává funkci hromadného přejmenování, ukládání obnovených souborů po trvalém odstranění, odstraňování nadbytečných kopií duplicitních sad nebo jejich nahrazování pevnými odkazy, integraci s funkcí vkládání v Průzkumníku souborů, příkaz do nabídky Koše, upozornění na nedostatek místa, možnosti exportu a příkazový řádek.
- Při přechodu z verze **SpaceTide Free** na placenou verzi program čeká, až se rozhodnete, zda má SpaceTide zpracovávat vkládání obsahu v Průzkumníku souborů.

### Opravy

- Kopie na disk, který můžete odpojit, se dokončí až poté, co budou všechny soubory na disku. Menší soubory na USB discích a kopie na externí disky připojené přes Thunderbolt, eSATA nebo FireWire mohou být stále v procesu kopírování, i když SpaceTide hlásí, že je hotovo. Funkce **Čekat, až bude každá kopie na disku** v nabídce **Nastavení → Kopírovat / Přesunout** nyní čeká i na menší soubory.
- Dokončené kopírování se mohlo zobrazit jako nová, dosud nezahájená úloha. **Historie** nyní rozlišuje dokončenou úlohu a další prázdný seznam.
- Jakmile se potvrdí, že položka už není v koši, **Protokol akcí** přestane nabízet možnost **Vrátit zpět**.
- Přepínání disků v nástroji **Obnovit** může způsobit, že výsledky z předchozího disku zůstanou na obrazovce a možnost **Prohledat volné místo** bude nedostupná. Tato možnost nyní sleduje vybraný celý disk v kategorii **Trvale smazáno**.
- Zobrazení složky „Koš“ již neobsahuje ovládací prvky pro vyhledávání trvale smazaných souborů.
- Když dotaz obsahoval jen operátor, například `video:`, někdy se zobrazil jako filtr bez údaje o době hledání. Teď se zobrazí **Nalezeno** i časovač.
- Umístění WSL se dříve mohla zobrazovat jako cíle pro kopírování. SpaceTide je nyní považuje za umístění určená pouze pro čtení, a to i v případech přejmenování, mazání, přesouvání a odstraňování duplicit.
- Přepnutí z možnosti **Podle úrovně složky** v nastavení může způsobit, že se spodní část stránky nezobrazí. Pozice posuvníku se nyní upravuje, když barvy úrovní zmizí.
- Po **Pozastavení** se počet dodatečných výtisků ještě nějakou dobu zvyšoval.
- Po provedení vyhledávání duplicit může seznam začínat uprostřed a pokud je mnoho souborů zobrazeno v barvách, může se stát, že klíč pod mapou nezobrazí nejběžnější typ.
- Pokud je pro kopírování nebo přesouvání souborů nutné administrátorské oprávnění, SpaceTide si o něj požádá a poté operaci provede sám. Dříve předával řízení aplikaci Průzkumník souborů nebo nabízel restart systému. Nyní to funguje tak, že i když vkládáte soubory v aplikaci Průzkumník souborů, ve **Správci souborů** a v nástroji **Využití disku**, nebo při operacích **Kopírovat / Přesunout**, a dokonce i když je nutné oprávnění pouze pro některé soubory, nové soubory se mohou umisťovat do složky, jako je například Program Files, stejným způsobem. Dříve, pokud jste chtěli „oříznout“ chráněný soubor, ponechával se původní soubor s nesprávným důvodem.
- Poté, co program SpaceTide sám něco změnil, například smazal soubory nebo vyprázdnil koš, mohl by následující příkaz **Aktualizovat** znovu načíst celý disk. Na velkém pevném disku to trvalo půl minuty. Nyní načítá pouze to, co se změnilo, stejně jako v jiných případech, a to i poté, co jste program SpaceTide po provedení změn zavřeli a znovu spustili.
- Vyhledávání pomocí regulárního výrazu může skončit hlášením „Vyhodnocování výrazu trvá u některých názvů příliš dlouho“, a to v případě, že jsou názvy velmi dlouhé, jako tomu bývá u složek ve Windows. Takové názvy se nyní vyhledávají stejně jako ostatní, ale mnohem rychleji.
- Přesunutí tisíců jednotlivých souborů do jiné složky na stejném disku mohlo dříve trvat několik minut. Nyní to trvá jen několik sekund a možnost **Vrátit zpět** takové přesunutí je dvakrát rychlejší.
- Po kopírování, vytvoření složky nebo trvalém odstranění mohla zkratka **Ctrl+Z** vrátit starší akci, například předchozí přesun. Nyní se vztahuje jen na poslední akci, pokud ji lze vrátit. Tlačítko **Vrátit zpět** u staršího kroku zůstává k dispozici.
- Během jednoho skenování lze disk naskenovat dvakrát, například pomocí funkce **Aktualizovat** nebo tlačítka v části **Přehled**. Nyní se každý disk načítá postupně během jednoho skenování. Ostatní disky jsou buď vynechány, nebo se čeká, až bude probíhat jejich skenování.
- **Změny na disku** nebyly zaznamenány při každém obnovení. Nyní se počítá každé skenování a obnovení, ať už se jedná o disk, složku nebo několik z nich dohromady, a můžete porovnat libovolné dvě z nich.
- Naplánované skenování jednoho disku nezahrnovalo **Tento počítač** ani jinou skupinu, do které disk patří, takže v části **Změny na disku** se nezobrazily žádné nové informace. Nyní je disk automaticky aktualizován, a to i během prohlížení a po restartu.
- V okně pro výběr může chybět spící disk nebo virtuální disk. Seznam nyní kontroluje, zda se v něm nezobrazují písmena disků, u kterých se nezobrazilo upozornění systému Windows. **Aktualizací** (pomocí klávesy **F5**) se disky aktualizují, aniž byste ztratili své předchozí výběry.
- Když jsou všechny disky zařazeny do plánu, SpaceTide je přečte dvakrát a vy je současně prohledáte, například pomocí možnosti **Tento počítač**. Každý disk je nyní přečten jednou.
- Upozornění na to, že se disk plní, se nyní zobrazují i pro disky, které jsou skenovány současně.
- Naplánované kontroly provedené se zavřeným oknem trvaly mnohem déle než s otevřeným oknem a neustále zatěžovaly procesor. Nyní jsou několikanásobně rychlejší a stále umožňují, abyste mohli nerušeně pokračovat ve své práci.
- **Plánované skenování** zobrazovalo následující tři časy, a to i v případě, že nebyl vybrán žádný disk. Nyní se zobrazuje, co chybí.
- **Přehled** uvádí, že při skenování jednoho z disků ve skupině byly provedeny skeny všech disků této skupiny. Každý disk má nyní vlastní časové razítko.
- Skenování několika disků bylo v části **Historie skenování** označeno jako **Standardní skenování** hned poté, co byl jeden z nich tímto způsobem přečten, například Google Drive. Nyní je zde uvedeno **Rychlé a standardní skenování**.
- Disk, který byl poprvé naskenován bez administrátorských práv, při každém obnovení zůstal u pomalejšího standardního skenování, a to i poté, co byl SpaceTide spuštěn s administrátorskými právy. Při dalším obnovení se nyní přepne na rychlé skenování a u něj zůstane. V **historii skenování** je uvedeno, proč bylo určité skenování provedeno jako standardní.
- Aplikace SpaceTide se mohla sama zavřít, když se velikost okna změnila a funkce **Čištění** znovu měřila daný objekt.
- Aplikace SpaceTide zůstávala otevřená a zobrazovala chybové hlášení, když se uživatel odhlásil z Windows nebo byla nainstalována aktualizace, přičemž současně se uživatele ptala, co má dělat při zavření aplikace.
- Pokud jste v Průzkumníku souborů opakovaně vkládali obsah, mohlo se stát, že se rychle provedený vklad nezobrazoval v seznamu provedených operací a měl vlastní okno.
- Dvě aktualizace bez nutnosti restartu systému Windows by mohly po restartu obnovit starší verzi funkce kopírování v Průzkumníku souborů. Nyní to instalační program zabraňuje.
- SpaceTide se původně spouštěl v angličtině, i když jste si při instalaci vybrali jiný jazyk. Nyní se otevírá v jazyce, který jste si zvolili.
- **Typy souborů** zahrnovaly stránkový soubor a hibernační soubor systému Windows, které byly zařazeny do kategorie **Programy**, nebo všechny ovladače, které byly zařazeny do kategorie **Systém**. Každý z nich je nyní počítán v příslušné kategorii, stejně jako je to znázorněno na mapě vedle něj.
- Mapa v nabídce **Odstranit** otevře složku se soubory, které jsou uvedeny v seznamu, ale zůstane v ní i poté, co je seznam znovu prázdný. Nyní se opět zobrazuje celý obsah.
- Poté, co jste otevřeli možnost **Změny na disku**, výběr jiného vzhledu způsobil, že některé barvy původního vzhledu zůstaly i na ostatních stránkách.
- V arabštině, perštině a urdštině bylo obtížné odečíst procentuální hodnotu v grafu „**Přehled**“, protože povrch grafu procházel přes danou oblast.
- Funkce **Stav disku** nyní dokáže číst data z pevných disků a SATA SSD disků i v mnoha USB pouzdrech a vícešachtových skříních (DAS), včetně údajů o jejich teplotě a hodnot SMART. Pro tyto disky musí být aplikace SpaceTide spuštěna s oprávněními správce.
- Po rychlém skenování SpaceTide chybně považoval soubory a složky ve službách OneDrive, Dropbox a Box za odkazy. Při přesouvání na jiný disk se tyto soubory přeskakovaly a složky nešlo přejmenovat.
- Když smažete jeden název souboru, který má více pevných odkazů, při dalším obnovení se úplně ztratí informace o jeho velikosti. Zbývající název souboru nyní obsahuje správné informace o velikosti.
- Funkce **Přejmenovat** by mohla vynechat soubor, jehož název se mění pouze mezi velkými a malými písmeny, pokud jiný soubor požaduje stejný název.
- Kliknutím na sbalený panel **Náhled** ve správci souborů se už aktivní panel nezmění.
- V aplikaci Správce souborů se může stát, že obrázky ve fotografické koláži se změní na jednoduché ikony, když se změní velikost jejího panelu.
- Čísla se nyní v ruštině, ukrajinštině, polštině, češtině, slovenštině, srbštině, chorvatštině a rumunštině čtou správně, například „3 файла“ místo „3 файлов“.
- Při prohledávání volného místa na disku se už funkce **Obnovit** nezasekne na poškozeném souboru ZIP.
- Při vyhledávání se v sekcích **Posledních 7 dní**, **Posledních 30 dní** a podobně zobrazovaly i soubory s datem v budoucnu. Nyní jsou tyto soubory z výsledků vyřazeny.
- Při porovnávání obsahu dvou složek byl soubor, který nešlo načíst, označen jako **Změněný**. SpaceTide nyní uvádí, že jej nebylo možné načíst.
- Pokud by SpaceTide nemohl po určitou dobu načíst záznam o provedených testech rychlosti, spustil by se nový test a předchozí výsledky by byly ztraceny. Nyní jsou však uchovávány.
- Informace o zbývajícím volném místě na disku, který je téměř plný, lze najít v každém tématu. Ve světlých a vysoce kontrastních tématech se zobrazovalo tmavé pozadí na zvoleném disku.
- Náhled správce souborů v nastavení nyní správně zobrazuje obsah i v užších oknech, a to i při širokém sloupci „Název“.

[SpaceTide](../readme/README.cs.md) · [English](../../CHANGELOG.md)
