# SpaceTide · Što je novo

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
  <a href="CHANGELOG.sk.md">Slovenčina</a> |
  <a href="CHANGELOG.hu.md">Magyar</a> |
  <strong>Hrvatski</strong> |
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

### Novo

- **Zapisnici → Obavijesti**. Posljednjih 200 poruka čuva se dok ne zatvorite SpaceTide.
- **Vaš prostor za pohranu tijekom vremena.** **Promjene na disku** prikazuju što je dodano i što je oslobođeno u svakom satu, danu, tjednu ili mjesecu, u bojama mapa u kojima se to dogodilo. **Slojevi** pokazuju kako su se pojedine mape povećavale ili smanjivale, a **Crta** prikazuje samo iskorišteni prostor. Uz grafikon, mape koje su se najviše mijenjale imaju svaka malu crtu. Zumirajte pomoću kotačića miša, povlačite pokazivače, a popis i karta prikazuju datoteke koje se nalaze iza njih.
- **Satne provjere.** U odjeljku **Promjene na disku** koristite opciju **Skeniraj automatski** za postavljanje rasporeda i pregled vremena sljedeće provjere. Na diskovima koji to podržavaju, SpaceTide čita samo one podatke koji su se promijenili od posljednje provjere.
- **Odaberite što će se skenirati prema rasporedu** u izborniku **Postavke → Zakazana skeniranja**: označite pogone, dodajte mape i grupirajte nekoliko njih pod jednim nazivom. Za svaki od njih prikazuje se vrijeme sljedećeg skeniranja. Skeniranja različitih pogona pokreću se istovremeno, a samo oni koji se nalaze na istom pogonu čekaju jedan na drugi.
- **Ikona pokazuje da je skeniranje u tijeku.** Uz sat se nalazi zeleni prsten koji se okreće, a na gumbu na traci zadataka nalazi se zelena točka. **Postavke → Općenito** isključuje ovu opciju.
- **Upozorenja o prostoru na disku** sada se prikazuju kao kartica uz sat. Pojavljuju se kada je prostor na disku gotovo popunjen, sve dok je aplikacija SpaceTide aktivna, a ne samo nakon zakazanog skeniranja. Jednim klikom možete vidjeti što zauzima prostor na disku, a opcija **„Ne prikazuj ponovno za D:”** isključuje upozorenja za taj disk. Odaberite ograničenje, u obliku udjela ili u gigabajtima, i diskove koje želite pratiti u izborniku **Postavke → Općenito**, ili isključite upozorenja.
- **Mali prozor za koš za otpad.** **Prazni pomoću SpaceTidea…** u izborniku koša za otpad postavlja pitanje i prikazuje njegov napredak u zasebnom prozoru, s opcijama **Pauziraj** i **Zaustavi**. Sam SpaceTide više se ne otvara za tu svrhu.
- **Ikona uz sat ostaje** dokle god je aplikacija SpaceTide aktivna, uključujući i vrijeme dok je njezin prozor otvoren. Kliknite na nju da biste se vratili u prozor. Da biste je sakrili, isključite **Postavke → Općenito → Prikaži ikonu u području obavijesti**.
- **Boje za svaki grafikon.** U odjeljku **Postavke → Grafikoni** sada se nalaze grafički prikazi sa svih stranica, uključujući one koji prikazuju promjene na disku, kopiranje/premještanje, preimenovanje, oporavak, čišćenje i stanje diska. Oni se prilagođavaju vašoj temi, a svaki može imati vlastite boje. Slika prikazuje točno što mijenjate, a vaše unaprijed definirane postavke funkcioniraju za sve njih.
- **Upravitelj datoteka**, nova stranica za rad s vašim mapama: otvorite onoliko mapa koliko želite i prikazujte ih jedna pored druge, pri čemu svaka ima vlastite kartice, te kopirajte ili premještajte datoteke između njih pomoću gumba, tipke, miša ili izbornika koji se otvara desnim klikom.
- **Nova zadata podešavanja za ploče.** U odjeljku **Postavke → Upravitelj datoteka**, odaberite različite prikaze i načine sortiranja za mape i **Ovaj PC**. Postavite redoslijed i širinu stupaca, navigaciju mapama, prikaz skrivenih stavki, trake veličine i ostalo. Pregled prati vaše odabire. Otvorene ploče zadržavaju svoja podešavanja.
- **Pretraživanje u upravitelju datoteka.** Lupa u oknu ili **Ctrl+F** pronalazi naziv u mapi, uključujući sve njezine datoteke, na cijelom disku ili na cijelom računalu, dok tipkate. Ima sve značajke koje ima pretraživanje u odjeljku **Zauzeće diska**: vodič, vaše nedavne pretrage i filtri prema vrsti, veličini i zadnjoj promjeni. Kopirajte, preimenujte ili izbrišite datoteke izravno u rezultatima pretraživanja. U međuvremenu se skenira disk koji prije nije bio skeniran, tako da je sljedeće pretraživanje trenutno.
- **Prikaz prijedloga za skeniranje.** U kutu se prikazuje kartica koja nudi mogućnost skeniranja ako na disku još nije izvršeno skeniranje, kako bi vaše pretrage bile brze od samog početka. Skenirajte cijeli računar jednim klikom, odaberite diskove ili nastavite s radom. Kada ga zatvorite, program će vas pitati želite li ga ponovno prikazati.
- **Uočene su prekinute provjere.** Ako je program SpaceTide zatvoren tijekom provjere, pri sljedećem pokretanju prikazuje se obavijest, navode se diskovi koji još uvijek nedostaju i nudi se mogućnost dovršetka provjere.
- Postavite ploče kako želite. Povucite jednu pored, iznad ili ispod druge i odmah vidjet ćete kako će sve zajedno izgledati. Odvojite karticu i prebacite je u zasebnu ploču ili odaberite gotov raspored. SpaceTide pamti ploče, njihove kartice i veličine.
- Povucite datoteke iz jedne ploče u drugu i SpaceTide će vas pitati želite li ih kopirati ili premjestiti. Odabirom opcije **Zapamti moj odabir** trajno ćete odrediti željenu radnju, a ponovno možete to učiniti u izborniku **Postavke → Upravitelj datoteka**.
- **Dvostruki klik ili pojedinačni klik.** U odjeljku **Postavke → Upravitelj datoteka** odaberite kako se mape otvaraju u upravitelju datoteka.
- **Prikaz** prikazuje mapu u obliku detaljnog prikaza, jednostavnog popisa, pločica, sličica u dvije veličine ili kao zid fotografija, te postavlja **Stablo mapa** uz nju. Pritisnite **Razmaknicu** za veći pregled i pregledajte mapu pomoću tipki sa strelicama.
- U upravitelju datoteka odaberite **Mogućnosti** → **Sortiraj po** ili kliknite desnom tipkom miša da biste sortirali po nazivu, veličini, zadnjoj promjeni ili vrsti u bilo kojem prikazu. Samo prikaz **Pojedinosti** prikazuje naslove stupaca.
- **Označite** datoteke i mape bojama, dodajte im bilješku i odaberite ikonu za mapu. Oni ostaju povezani s datotekom ili mapom čak i nakon što je preimenujete ili premjestite.
- **ZIP, 7z, RAR i TAR datoteke** otvaraju se kao mape. Pregledajte sadržaj, kopirajte samo ono što vam treba, izdvojite sve u novu mapu ili stvorite ZIP datoteku od odabranih stavki. Izdvajanje koristi sva jezgra vašeg računala. **ISO datoteka** otvara se kao pogon. Za formate različite od ZIP-a potreban je Windows 11 ili ažurirani Windows 10.
- **Pričvrstite** mapu određenog panela pomoću gumba na kraju njegove putanje. Vaše pričvršćene mape i diskovi nalaze se u jednom retku iznad panela, a do svakog od njih možete doći jednim klikom. Povucite prikvačene stavke da biste promijenili njihov redoslijed. Tipkovni prečaci prate novi redoslijed.
- Kliknite na **ikonu** čiji je uređaj za pohranu isključen ili čija mapa više ne postoji, a SpaceTide će vam reći što se dogodilo. U upravitelju datoteka mapa se automatski otvara kada ponovno spojite uređaj za pohranu.
- **Povucite ili zalijepite datoteke, mape i diskove na bilo koju stranicu**, a program će obaviti odgovarajuće radnje: preimenovati, kopirati/premjestiti i izbrisati, dodati ih na popis, pronaći duplikate i oporaviti, prikazati najveće datoteke, vrste datoteka i promjene na disku, te pokazati mapu. Aplikacije i igre pronaći će aplikaciju kojoj pripada datoteka. Mapa koju povučete na **Odredište** u funkciji kopiranja/premještanja postaje odredište.
- **Kopirani putovi funkcioniraju na isti način kao i sami datoteke.** Kopirajte put u Programu za pregledavanje datoteka, poruku ili tekst i pritisnite **Ctrl+V**: prostor za prikaz korištenog diska i upravitelj datotekama preusmjerit će se tamo, a ostale stranice koristit će taj put. **Ctrl+Shift+C** kopira put otvorene mape kada ništa nije odabrano.
- Upišite naredbu poput `cmd` ili `code .`, a zatim navedite putanju, i program će se pokrenuti u otvorenoj mapi.
- **SFTP i FTP** veze se otvaraju u upravitelju datoteka. Pregledajte datoteke i kopirajte ih u bilo kojem smjeru. SFTP prihvaća lozinku ili datoteku ključa. Ako veza prekid, SpaceTide se ponovno povezuje i nastavlja kopiranje. Za korištenje drugih alata na datotekama na poslužitelju, prvo ih kopirajte u lokalnu mapu.
- **Poništi** vraća promjene unatrag, počevši od novijih. Ako ste u međuvremenu ponovno preimenovali ili premjestili iste datoteke, **Poništi…** prikazuje koje novije izvedbe treba prvo vratiti i zatim ih poništava u ispravnom redoslijedu. Sve provjerava unaprijed i objašnjava što se ne može vratiti i zašto, na primjer datoteku koja je promijenjena ili pogon koji nije povezan. Ništa se ne prepisuje.
- **Povijest** u odjeljcima **Kopiraj / Premjesti** i **Izbriši** omogućuje vam povratak na zadatak u istom prozoru. Minimizirajte zadatak koji je u tijeku da biste započeli novi popis, a zatim ponovno otvorite zadatak iz povijesti. **Zapisnik radnji** također bilježi zadatke koji su započeti na drugim mjestima.
- **Povijest poništavanja** u izborniku **Postavke → Povijest i podaci** pohranjuje onoliko podataka koliko želite: svaki pokretani postupak, onoliko pokretanih postupaka koliko odaberete ili onoliko koliko stane u dodijeljeni prostor.
- **Usporedi** označava razlike između dviju mapa. **Usporedi obje mape…** prikazuje popis svih datoteka iz obje mape, jednu pored druge, uključujući sve podmape, u zasebnom prozoru.
- **Zapisnik pogrešaka**, uz **zapisnik radnji** i **povijest skeniranja**: što nije funkcioniralo, zajedno s datotekama i razlozima. Možete ga pretražiti i spremiti kao CSV datoteku.
- **Prikaz putanje pri prelasku miša:** datoteke i mape prikazuju svoju punu putanju kada prelazite mišem iznad njih. U odjeljku **Postavke → Veličine i datumi** možete postaviti da se putanja prikazuje umjesto iz otvorene mape.
- Povucite slike iz preglednika i privitke iz e-pošte izravno u mapu.
- **Pretpregled** u upravitelju datoteka prikazuje odabrani fajl, njegovu veličinu, datume i atribute. Možete reproducirati glazbu i videozapise ili odabrati mapu kako biste vidjeli popis njezine sadržaje. **Stupci mapa** prikazuju put iznad popisa datoteka. Odaberite mapu da biste otvorili sljedeći stupac ili datoteku da biste je odabrali ispod.
- **Raspored → Spremi predložak…** u upravitelju datoteka pohranjuje panele s njihovim mapama i karticama pod određenim nazivom, a jednim klikom ih ponovno otvara. **Ctrl+Shift+T** vraća kartice i panele koje ste zatvorili.
- **Mogućnosti** u svakom oknu omogućuju vam da obojite nazive datoteka prema tipu, izračunate veličinu mapa, otvorite novi prozor, ispišete popis ili ga izvezete u CSV format. **Izvezi sve…** izvozi sva okna zajedno. Svaki popis prati pretraživanje i redoslijed sortiranja te vidljive stupce svakog okna.
- **Razine mapa** u prikazu iskorištenosti diska i u svakom stablju mapa: tanke linije pokazuju kojoj mapi pripada svaki element. Obojene linije, nijanse ili obojena imena imaju istu funkciju; odaberite ono što vam je najlakše za čitanje, u **Postavke → Zauzeće diska**.
- Traka ispod odjeljka **Zauzeće diska** prikazuje vrste datoteka koje zauzimaju prostor u odabranom direktoriju, a grafički prikaz veličine započinje na mjestu gdje se nalazi naziv svakog direktorija.
- **Zauzeće diska** prikazuje rezultate pretraživanja po vrsti datoteke i udio prostora koji zauzimaju na odabranom mjestu. Donja traka prikazuje najveću pronađenu stavku, a ako su svi rezultati datoteke, i njihovu prosječnu veličinu.
- **Otvori na stranici Upravitelj datoteka** i **Prikaži na stranici Zauzeće diska** nalaze se u izborniku koji se otvara desnim klikom, tako da možete nastaviti rad s datotekom ili mapom na drugoj stranici. **Alati** u istom izborniku omogućuju preusmjeravanje jedne ili više odabranih stavki na opcije Preimenuj, Duplikati, Kopiraj/Premjesti, Izbriši i Vrati.
- Funkcije **kopiranja, premještanja i lijepljenja** u upravitelju datoteka pokreću se na vlastitom mehanizmu programa SpaceTide, istom kao i u funkciji Kopiraj/Premjesti.
- **Novo** u upravitelju datoteka omogućuje stvaranje mape, tekstualne datoteke ili bilo koje druge vrste datoteke koju vaši programi nude u sustavu Windows, kao što je Wordov dokument.
- **Zalijepite snimku zaslona** pomoću tipkovne kratice **Ctrl+V**, a upravitelj datoteka će od nje izraditi sliku. Opcija **Zalijepi** nalazi se u izbornicima koji se otvaraju desnim klikom, a ono što ste zalijepili bit će odabrano.
- **Izbriši** pita jednom, točno na mjestu gdje se nalazite: **Koš za smeće** ili **Trajno izbriši**. U odjeljku **Način** možete prvo odabrati da se datoteke prepisuju.
- U upravitelju datoteka, okvir prikazuje aktivni panel. Ako imate tri ili više panela, označite polja uz njihove kartice ili kliknite na njihove naslove uz pritisnutu tipku **Ctrl**, kako biste odabrali panele za funkcije **Razmijeni**, **Ista mapa** i **Usporedi**.
- Svaka kartica pamti vlastiti prikaz za **Ovaj PC**. Pretražujte samo trenutnu mapu, filtrirajte prema jednoj ili više boja oznaka ili desnom tipkom miša kliknite na datoteku kako biste stvorili prečac za Windows.
- **Samo jedna boja.** Pokazite na boju u legendi grafikona ili karte i samo će datoteke te boje ostati osvijetljene. Kliknite na nju da tako i ostane, a zatim ponovno kliknite da biste vidjeli sve.
- Postavite stranice u željeni redoslijed: povucite njihova imena na vrh ili kliknite desnom tipkom miša na neku od njih.
- **Prikaz → Vrati sve zadane rasporede…** vraća izvorni redoslijed, veličine i vidljivost odjeljaka unutar aplikacije. Otvorene kartice i njihove mape ostaju na istom mjestu.
- **Postavke** sada imaju četiri grupe, s dvije nove stranice. **Tipkovnica** prikazuje uobičajene tipke na slici tipkovnice, a **Eksplorer za datoteke** sadrži sve funkcije koje SpaceTide nudi u tom dijelu.
- U odjeljku **O programu**, opcija **Što je novo** otvara bilješke o ažuriranju na jeziku vaše aplikacije. Opcija **Podijeli s prijateljem** kopira kratku poruku s poveznicom na SpaceTide. Također možete ostaviti donaciju.
- Postavka omogućuje dodavanje opcije **SpaceTide…** u izbornik koji se pojavljuje desnim klikom miša u programu File Explorer. Početno, okvir nije označен.
- **Još 12 jezika**, ukupno 37: bugarski, kineski (tradicionalni), hrvatski, danski, finski, grčki, hebrejski, mađarski, norveški, rumunjski, srpski i slovački. Engleski jezik u Velikoj Britaniji i Kanadi, francuski jezik u Kanadi i portugalski jezik u Portugalu imaju svoje specifične izraze, jer ljudi u tim zemljama koriste različite riječi. SpaceTide započinje na jeziku vašeg sustava Windows, a svi su jezici dostupni u izborniku **Postavke → Općenito**.
- **Linux (WSL)** ima vlastitu grupu u izborniku za odabir lokacije. Možete skenirati pokrenute distribucije i montirane particije, pronaći duplikate i kopirati datoteke s tih lokacija. Upravitelj datoteka zasebno prikazuje aktivne lokacije sustava Linux. Skeniranje lokacije **Ovaj PC** obuhvaća samo Windows diskove.
- U odjeljku **Pregled** pokrenite distribuciju sustava Linux kad vam zatreba. SpaceTide je ostavlja dostupnom nakon skeniranja. Pri izlasku traži potvrdu prije zaustavljanja distribucije koju je sam pokrenuo. Možete i odmontirati provjerenu particiju u /mnt/wsl/ bez odspajanja diska.
- **Duplikati u servisu Google Drive** mogu se pronaći bez preuzimanja datoteka. SpaceTide uspoređuje kontrolne zbrojeve koje aplikacija Google Drive za računala već ima na vašem računalu i ne traži unos lozinke. Možete ga pretraživati zajedno s ostalim diskovima.
- **Duplikati u uslugama OneDrive, Dropbox i Box:** datoteke na vašem računalu uspoređuju se kao i sve ostale. Datoteke koje se nalaze samo u oblaku nikada se ne preuzimaju, a SpaceTide vam pokazuje koliko ih je izostavljeno. Također vas obavještava kada se kopije koje uklanjate također uklanjaju iz oblaka.
- **Popisi za čišćenje** u programu Čišćenje: uključite datoteku winapp2.ini, popis stavki koje ostavlja više od 2000 programa, a SpaceTide prikazuje što pronalazi na vašem računalu. Datoteka winapp3.ini namijenjena je iskusnim korisnicima i sadrži upozorenje. Ništa nije označeno za vas, opcija **Prikaži pravilo** pokazuje odakle potječe svaki element, a popisi se ažuriraju bez potrebe za novom verzijom programa SpaceTide. Velika zahvala tvrtki [Winapp2](https://github.com/MoscaDotTo/Winapp2).
- Iste se liste mogu koristiti za brisanje **unosa registra**, kao što su nedavno otvorene datoteke. To je zasebna mogućnost. SpaceTide prvo sprema sigurnosnu kopiju, a otvaranje datoteke vraća sve u prvobitno stanje.
- **Detaljno testiranje brzine** u odjeljku **Stanje pogona**. Odaberite što želite testirati, kolika je veličina datoteke i koliko često će se test izvoditi. Dostupni su veliki i mali blokovi, testiranje može se obavljati jedan po jedan ili više istovremeno, uz istovremeno čitanje i pisanje, te 16 niti za NVMe SSD-ove. Rezultate možete vidjeti u MB/s, GB/s, broju blokova u sekundi ili vremenu odziva. SpaceTide prikazuje jesu li rezultati uobičajeni za takav pogon i označava one koji su niži.
- **Svi rezultati testa brzine se spremaju.** Grafikon prikazuje sve testove pojedinog diska, tako da odmah možete vidjeti je li postao sporiji. Kliknite na jedan od njih kako biste vidjeli sve detalje, a opcija **Kopiraj rezultate** prebacit će ih u poruku.
- **Preko cijelog diska** čitaju se podaci s tvrdog diska, od početka do kraja, i prikazuje se koliko je brz na svakom dijelu. Mjesto na kojem ima problema s čitanjem ističe se.
- **Što je Windows pronašao na disku.** Odjeljak **Stanje pogona** prikazuje kada je Windows zadnji put provjerio disk na prisutnost pogrešaka (chkdsk), kako je taj postupak završen i kada je zadnji put nešto popravljeno, te prikazuje cijeli izvještaj. SpaceTide se mora pokretati s administratorskim pravima.
- **Kada će se prostor na disku popuniti?** Funkcija **Promjene na disku** prikazuje trend iskorištenosti prostora i predviđa kada će se disk napuniti, uzimajući u obzir trenutnu brzinu korištenja iz posljednjih tjedana.
- **Označite cijeli odjeljak** u alatu za čišćenje pomoću kvadratića pored njegovog naziva ili desnim klikom, a zatim upišite njegov naziv u polje **Filtriraj po nazivu** kako biste vidjeli samo taj odjeljak.

### Promjene

- **Funkcija Explore sada se zove Zauzeće diska**, jer upravo to i čini: prikazuje što zauzima prostor na vašim diskovima. Njezini grafički prikazi, popis, funkcija pretraživanja, filtri i oznake i dalje su dostupni. Na vrhu se nalaze **Pregled**, **Zauzeće diska** i **Upravitelj datoteka**, a zatim ostali prikazi vaših skeniranja i alati.
- Zauzeće diska u početku prikazuje pet stupaca. Proširivanjem popisa više se ne prikazuju dodatni stupci.
- Obojite mape prema zauzetom prostoru ili broju datoteka. Možete i odabrati zasebnu boju za svaku vrstu datoteke ili jednu za sve mape.
- Izbornik koji se otvara desnim klikom miša u odjeljku **Zauzeće diska** sada je kraći. Opcija **Otvori na stranici Upravitelj datoteka** nalazi se na vrhu, a ono što više nije prisutno može se pronaći u tom izborniku.
- **SpaceTide je sada otvorenog koda**, pod licencom GNU General Public License (GPL-3.0). Možete ga koristiti, čitati, prilagođavati, mijenjati i dijeliti. Svatko tko ga dalje distribuira mora ponuditi njegov izvorni kod pod istom licencom. Ranije verzije zadržavaju licencu koju su imale.
- Datoteke koje zalijepite ili prebacite u odjeljke **Zauzeće diska** i **Upravitelj datoteka** sada kopira sam program SpaceTide, a prikazuju se u odjeljku **Zadaci**, gdje ih možete pauzirati, zaustaviti i provjeriti. Za prozor za kopiranje programa File Explorer, kao i prije, uključite opciju **Koristi ovaj prozor i u programu SpaceTide** u izborniku **Postavke → Eksplorer za datoteke**.
- Datoteke koje se prebacuju desnim gumbom miša u odjeljke **Zauzeće diska** i **Upravitelj datoteka** postavljaju pitanje želite li ih kopirati ili premjestiti.
- **Prikaz → Uredi raspored** funkcionira ovisno o tome kamo pomičete miš: ako ga pomaknete prema dolje, dio će se premjestiti na dno, ako ga pomaknete prema gore, dio će se premjestiti na vrh, a ako ga pomaknete na drugi dio, ta dva dijela će zamijeniti mjesta. Također funkcionira i izvan ruba stranice.
- **Dodaj datoteke ili mape…** – otvara izravno u pregledniku datoteka za funkcije „Preimenuj”, „Kopiraj/Premjesti” i „Izbriši”. Navigirajte pomoću putanje iznad popisa i označite željene stavke tijekom navigacije.
- **Promjene na disku**, koje su se ranije nazivale „Promjene”, sada prikazuju nazive datoteka. Navodi sve što je novo, povećano, smanjeno ili izbrisano između dva skeniranja, sve do najmanje datoteke, uz navođenje vremena kada je pronađeno. Prvo skeniranje s ovom verzijom pokreće popis datoteka. Prije toga, poznate su samo mape veličine 1 MB ili više. **Nedavno zapisani podaci** također prikazuju nazive datoteka.
- **Zakazana provjera redovito bilježi sve vaše promjene tijekom vremena**, a upravo time sada započinje njihova stranica u odjeljku **Postavke**. Prikazuje kako takva evidencija izgleda, a pritiskom na gumb otvara se **Promjene na disku** i prikazuje što je potrebno da se provjera pokrene samostalno: sustavska traka i pokretanje pri pokretanju sustava Windows. Nakon prve provjere diska, **Promjene na disku** nude mogućnost postavljanja.
- **Potpuno skeniranje samo jedne mape.** Strelica uz gumb **Osvježi** ponovno čita sve datoteke u otvorenoj mapi ili na cijelom disku, ako to želite. Ovaj postupak traje dulje od običnog osvježavanja, koje čita samo izmijenjene datoteke, a to je navedeno i u izborniku. **Ctrl+F5** izvršava ovu funkciju za otvorenu mapu. U **Upravitelju datoteka**, svaki panel ima svoju vlastitu strelicu. Isti se naredba više ne nalazi u izbornicima pojedinih stranica.
- **Ispraznjenje koša za smeće** puno je brže na NTFS diskovima i prikazuje koliko je proces napredovao, uz opcije **Pauziraj** i **Zaustavi**. Nakon što nešto premjestite u koš pomoću funkcije **Izbriši**, opcija **Isprazni koš za smeće…** nalazi se odmah pored opcije **Poništi**, tako da možete osloboditi prostor bez otvaranja alata za čišćenje.
- **Zapisnik radnji** sadrži sve promjene koje je SpaceTide napravio na vašim diskovima, uključujući nove mape, komprimirane datoteke i deinstalirane aplikacije. Pražnjenje košara za otpad pokazuje koliko je stavki izbrisano i koliko su prostora zauzimale. Izvođenje programa koji ste prekinuli ili koji je ostavio nešto nedovršeno, prikazuje što je učinjeno, a što ne.
- **Povijest skeniranja** i vrijeme trajanja skeniranja pokazuju koji je disk skeniran pomoću opcije **Brzo skeniranje**, a koji pomoću opcije **Standardno skeniranje**, te zašto.
- **Popis mapa u odjeljku „Iskorištenost diska” ima iste boje kao i grafikon uz njega**, tako da odmah možete vidjeti koja je mapa povezana s kojim dijelom grafikona.
- Pogon koji je gotovo pun sada je posvuda prikazan jantarnom bojom, u odjeljku **Pregled**, u **Zauzeću diska** i u popisima, a ne samo na nekim mjestima.
- **Stanje pogona** prikazuje temperaturu, stupanj istrošenosti i ostale vrijednosti na grafičkim prikazima, tako da možete vidjeti što je u dobrom stanju i koliko se približava granici. Na popisu SMART-a navedena je granica za svaku vrijednost, kao i od kada se određena vrijednost povećava. Odjeljak **Što bi pomoglo** pokazuje kada je spor pogon gotovo pun.
- **Upravitelj datoteka** prikazuje koliko prostora zauzima svaki pojedini fajl i mapa pomoću trake koja se nalazi iza svakog retka. Opcija **Mogućnosti → Trake veličine** isključuje te trake.
- Aktivni panel **Upravitelja datoteka** ima tanku obrubu. Upotrijebite njegov izbornik **Mogućnosti** za promjenu prikaza, stupaca i navigacije po mapama, a da pritom ne mijenjate ostale panele.
- **Kopiraj / Premjesti** prikazuje koliko podataka ne može biti kopirano/premješteno zbog nedovoljnog prostora na odredištu, a **Prikaži što zauzima prostor na disku C:** otvara taj disk u prikazu **Zauzeća diska**.
- Odaberite skup u odjeljku **Duplikati**, a karta će istovremeno prikazati sve njegove kopije. Ako se neke kopije nalaze u mapi koju karta ne prikazuje, bit će naznačeno gdje se nalaze.
- Datotečna stranica i datoteka za stanje mirovanja više se ne prikazuju na popisu u odjeljku **Promjene na disku**. Jednim klikom možete ih ponovno dodati, a one će uvijek biti prisutne na popisu.
- Funkcija **Čišćenje** premješta datoteke koje ne treba čistiti na kraj popisa i označava ih kao **Već čisto**, te prikazuje koliko je prostora na disku sada dostupno, a koliko će biti dostupno nakon čišćenja.
- Funkcija **Preimenuj** prikazuje na vrhu koliko se imena promijenilo, koliko je ostalo nepromijenjeno i zašto.
- Male grafičke ilustracije uz popise prikazuju boje različitih vrsta datoteka i olakšavaju čitanje.
- Pokazivačem odaberite red u odjeljcima **Izbriši**, **Vrste datoteka** ili **Čišćenje**, a na karti će se prikazati njegova lokacija, kao i u ostalim popisima.
- **Pregled** sada ima gumbe umjesto prijašnjih crtica: **Izmjeri sada** kako biste vidjeli koliko prostora program Čišćenje može osloboditi, **Pretraži sada** kako biste pronašli duplikate i **Zakazana skeniranja…** kako biste vidjeli što se promijenilo u posljednjih 30 dana.
- **Duplikati** prikazuju koliko kopija sadrži skup i o kojoj se vrsti datoteke radi, umjesto da prikazuje samo naziv jedne od njih. Kopije koje su navedene u nastavku prikazuju svoje pune putanje, kao i prije.
- **Duplikati** i **Oporavi** grupiraju rezultate i radnje s datotekama. Možete ponovno skenirati iste lokacije. Prije prebacivanja na druge lokacije, SpaceTide pita želite li izbrisati rezultate i oznake. Odaberite **Odustani** da biste ih zadržali.
- U odjeljku **Oporavi**, opcija **Pauziraj** omogućuje vam nastavak iste provjere. Opcija **Zaustavi** završava provjeru i zadržava sve što je do sada pronađeno. Dok provjera traje, možete sažeti odjeljak **Pretraženi pogoni**.
- Traka ispod odjeljaka **Najveće datoteke** i **Vrste datoteka** prikazuje što je navedeno kada ništa nije odabrano.
- Linija na dnu prozora je kraća. **Zapisnici** otvaraju zadnje korištene zapisnike i broje nove pogreške, a ikona štita označava administratorska prava.
- Na grafičkom prikazu u odjeljku **Promjene na disku** prikazuje se samo ono što se promijenilo. Što je okvir veći, promjena je veća. Kliknite na njega da biste ga pronašli na popisu.
- Sada je omogućena potpuna pretraga za **najveće datoteke** i prema **vrstama datoteka**, isto kao i u odjeljku **zauzeće diska**: prema nazivu, veličini, vrsti, zadnjoj izmjeni i drugim kriterijima, uz pomoć vodiča i vaših nedavnih pretraga. Upišite `size:>1gb` ili kliknite na **Više od 1 GB** u odjeljku **Filtri** kako biste vidjeli samo datoteke veće od 1 GB.
- **Vodič** se otvara uz polje za pretraživanje. Kliknite ponovno u polje kako biste se vratili na nedavne pretrage i prijedloge, čak i ako je upit već unesen. **Vodič za preimenovanje** se otvara uz pravila.
- **Pronađeno** i povećalo označavaju rezultate pretraživanja. **Filtrirano** i lijevak prikazuju kada ste suzili postojeću listu. Pretraživanja prikazuju proteklo vrijeme u donjem desnom kutu, uz brojeve i veličine na lijevoj strani.
- Obrišite polje za pretraživanje kako biste vidjeli nedavne pretrage i prečace za vrste datoteka, veličine i datume. Da biste sakrili ove prijedloge, zatvorite ih i odaberite **Više ne prikazuj** ili isključite opciju **Prijedlozi pretraživanja** u izborniku **Postavke → Raspored**.
- **Duplikati** prikazuju rezultate puno brže. Na tvrdom disku, svi skupovi velikih datoteka navode se nakon nekoliko sekundi, umjesto nekoliko minuta, a SpaceTide nastavlja uspoređivati sve datoteke dok vi pregledavate rezultate. Ako je opcija **Najmanja datoteka → Usporedi cijeli sadržaj** isključena, pretraživanje se zaustavlja. Kopija se i dalje u potpunosti uspoređuje prije nego što se izbriše.
- Prozor ostaje brz dok funkcija **Duplikati** pretražuje cijeli disk, bez obzira na broj pronađenih kopija, a popis ostaje na mjestu na kojem ste, dok se dodaju nove stavke.
- **Najmanja datoteka** u odjeljku „Duplikati” može imati **bilo koju veličinu**, čak i za najmanje datoteke.
- Ponovno pretraživanje u potrazi za duplikatima preskače datoteke koje se nisu promijenile, a sada se to primjenjuje na svim NTFS particijama.
- Trajno brisanje mape je brže kada se svi njeni sadržaji nalaze unutar jedne podmape, kao što je to slučaj s raspakiranim projektom. Svaka datoteka se i dalje provjerava prije nego što se obriše.
- Funkcija **Oporavi** brže pronalazi glazbene datoteke i GZIP arhive u slobodnom prostoru na disku. Prije je svaku datoteku dva puta učitavala: prvi put kako bi pronašla njezin kraj, a drugi put kako bi provjerila njezinu ispravnost.
- Pretraživanje duplikata kao administrator sada je jednako brzo kao i bez tih ovlasti. Za mnoge datoteke koristio se način čitanja koji je bio sporiji na većini osobnih računala.
- **SpaceTide se pokreće brže** i zahtijeva manje memorije. Prozor i posljednji rezultat skeniranja bit će dostupni ranije, čak i kada otvorite mapu pomoću njega iz programa Istraživač datoteka.
- Stranica za **kopiranje/premještanje** brže reagira na računalima bez grafičke kartice i pri korištenju udaljene radne površine.
- **Spremišteni skenirani dokumenti i povijest poništavanja** zauzimaju manje prostora na vašem računalu i otvaraju se jednako brzo kao i prije.
- **Velike skenirane datoteke** manje opterećuju vaš računar. Kada izbrišete, preimenujete ili premjestite više stavki jednu za drugom, SpaceTide pohranjuje sken samo jednom, kada ga privremeno zaustavite, umjesto nakon svake pojedinačne radnje. Dugi popisi s mnogo odabranih datoteka reagiraju brže i zahtijevaju manje memorije.
- Pretraživanje u izborniku **Dodaj datoteke ili mape…** i u prozorima za odabir pogona i mapa sada također koristi vaše prethodno pohranjene skenirane podatke, tako da se podudarnosti prikazuju odmah, za razliku od prijašnje verzije programa SpaceTide, gdje je program prvo morao pregledati pogon.
- **Svi diskovi u funkciji „Preimenuj”** obračunavaju se odjednom, počevši od zadnjeg skeniranja, čak i ako se radi o milijunima datoteka. Ranije je SpaceTide ponovno čitao svaku mapu na disku i ponovno započinjao postupak svaki put kada biste označili ili poništili odabir drugog diska. Funkcija **Dodaj** čita samo ono što se promijenilo od zadnjeg skeniranja.
- Pretraživanje pronalazi datoteku koja ima više naziva (tvrdi linkovi) pod svakim od njih. Njena veličina i dalje se računa samo jednom, a svi ostali nazivi označeni su kao **Dijeljeno**.
- Poruke koje su bile skraćene ili tehničke sada su cjelovite rečenice izražene jednostavnim jezikom, poput: „Izvedena je potpuna provjera jer se iskorišteni prostor na disku promijenio više nego što se očekivalo.” Na svakoj listi, razlog zašto nešto nije kopirano, premješteno, izbrisano ili vraćeno u prijašnje stanje nalazi se neposredno ispod naziva tog elementa.
- Kada je dostupna nova verzija, njezina kartica se automatski otvara dok ste u programu SpaceTide. Do sada se prikazivao samo gumb **Ažuriraj**.
- **SpaceTide Free** uklanja ograničenja od 100 datoteka i 10 GB. Kopirajte, premještajte, čistite i komprimirajte datoteke bez tih ograničenja. Planirano skeniranje i povijest promjena diska također su besplatni. Možete preimenovati pojedinačne stavke, vratiti stavke iz koša za smeće, pronaći duplikate i pregledati datoteke koje se mogu obnoviti.
- **Plaćena verzija** omogućuje skupno preimenovanje, spremanje oporavljenih datoteka nakon trajnog brisanja te uklanjanje suvišnih kopija iz svake skupine duplikata ili njihovu zamjenu čvrstim vezama. Uključuje i lijepljenje u Eksploreru za datoteke, naredbu u izborniku koša za smeće, upozorenja na manjak prostora, izvoz i naredbeni redak.
- Prilikom nadogradnje iz verzije **SpaceTide Free**, program će pričekati da odaberete želite li da SpaceTide upravlja kopiranjem i lijepljenjem u programu File Explorer.

### Ispravci

- Kopiranje na pogon koji se može isključiti dovršava se samo kada su svi podaci preneseni. Male datoteke na USB pogonima i kopije na vanjske pogone putem Thunderbolt, eSATA ili FireWire još uvijek bi mogle biti u procesu prijenosa kada SpaceTide obavijesti da je postupak završen. **Čekaj dok svaka kopija ne bude na pogonu** u odjeljku **Postavke → Kopiraj / Premjesti** sada čeka i male datoteke.
- Završena kopija može se prikazati kao novi zadatak koji nikada nije započeo. **Povijest** sada razlikuje završeni zadatak od sljedeće prazne liste.
- Kad se potvrdi da stavka više nije u košu za smeće, **Zapisnik radnji** više ne prikazuje mogućnost **Poništi**.
- Promjena pogona u funkciji **Oporavi** može ostaviti rezultate prethodnog pogona na zaslonu i onemogućiti opciju **Pretraži slobodan prostor**. Ta se opcija sada primjenjuje na cijeli odabrani pogon u opciji **Trajno izbrisano**.
- U prikazu koša za smeće više nema kontrola za pretraživanje trajno izbrisanih datoteka.
- Upit koji sadrži samo operator poput `video:` ponekad se prikazivao kao filtar bez trajanja pretraživanja. Sada se prikazuju **Pronađeno** i mjerač vremena.
- Lokacije WSL-a mogle su se prikazivati kao odredišta za kopiranje. SpaceTide ih sada tretira kao lokacije samo za čitanje, uključujući i u funkcijama preimenovanja, brisanja, premještanja i uklanjanja duplikata.
- Prebacivanje iz postavke **Po razini mape** može uzrokovati da donji dio stranice postane nevidljiv. Položaj pomicanja sada se prilagođava kada boje razina nestanu.
- Nakon što se pritisne tipka **Pauziraj**, broj dodatnih primjeraka nastavio je rasti još neko vrijeme.
- Nakon ponovnog pretraživanja, popis bi se mogao prikazati počevši od sredine, a budući da je mnogo datoteka u boji, ključ ispod popisa mogao bi izostaviti najčešći tip.
- Kada je za kopiranje ili premještanje datoteke potrebna administratorska prava, SpaceTide traži ta prava i zatim sam izvrši operaciju. Ranije je prepuštao tu zadaću programu File Explorer ili nudio mogućnost ponovnog pokretanja. To se sada primjenjuje i kada zalijepite datoteku u programu File Explorer, u **Upravitelju datoteka** i pri provjeri **Zauzeća diska**, kao i na opcijama **Kopiraj / Premjesti**, čak i ako je to potrebno samo za neke od datoteka. Nova mapa, zalijepljena slika i datoteke izvučene iz arhive mogu se na isti način premjestiti u mapu poput mape Program Files. Izrezivanje zaštićene datoteke ranije bi ostavljalo izvornu datoteku s pogrešnim razlogom.
- Nakon što je SpaceTide sam nešto promijenio, primjerice izbrisao datoteke ili ispraznio koš za otpatke, sljedeće **osvježavanje** moglo bi ponovno učitati cijeli disk. Na velikom tvrdom disku to je trajalo pola minute. Sada učitava samo ono što se promijenilo, kao i u drugim slučajevima, uključujući i kada zatvorite SpaceTide nakon promjene i ponovno ga pokrenete.
- Pretraživanje pomoću regularnog izraza može završiti porukom „Ovaj uzorak zahtijeva previše vremena za obradu određenih naziva”, što se događa kada su nazivi vrlo dugi, kao što je to slučaj s mapama u sustavu Windows. Takvi se nazivi sada pretražuju kao i svi ostali, ali nekoliko puta brže.
- Premještanje tisuća pojedinačnih datoteka u drugu mapu na istom disku moglo je trajati nekoliko minuta. Sada traje nekoliko sekundi, a naredba **Poništi** za takvo premještanje radi dvostruko brže.
- Odmah nakon kopiranja, stvaranja mape ili trajnog brisanja prečac **Ctrl+Z** mogao je poništiti stariju radnju, npr. ranije premještanje. Sada se odnosi samo na posljednju radnju ako ju je moguće poništiti. Gumb **Poništi** i dalje je dostupan za stariji korak.
- Pohranište se može skenirati dva puta istovremeno, na primjer pomoću funkcije **Osvježi** ili gumba na stranici **Pregled** dok je skeniranje u tijeku. Sada se svako pohranište skenira jednom po jednom. Ostala pohraništa se preskaču ili čekaju na red.
- **Promjene na disku** nisu zabilježene pri svakom osvježavanju. Sada se svako skeniranje i osvježavanje računa, bilo za jedan disk, jednu mapu ili više njih zajedno, a možete usporediti bilo koja dva od njih.
- Zakazano skeniranje jednog diska nije obuhvatilo **ovaj računal** ili neku drugu grupu kojoj taj disk pripada, pa su **promjene na disku** pokazale da nema novih podataka. Sada je ažuriran, čak i dok ga pregledavate i nakon ponovnog pokretanja.
- Moguće je da nedostaje pokretani disk ili virtualni disk u otvorenom izborniku. Popis sada provjerava postoje li slova diska bez odgovarajuće obavijesti sustava Windows. Odabirom opcije **Osvježi** ili pritiskom na tipku **F5** ažurirat će se popis diskova, a vi nećete izgubiti svoje odabire.
- S obzirom na to da su svi diskovi dodani u popis, SpaceTide će dva puta učitati podatke sa svih diskova, a vi ih možete skenirati zajedno, primjerice pomoću opcije **Ovaj PC**. Svaki se disk učitava samo jednom.
- Upozorenja o tome da se prostor na disku brzo popunjava sada se prikazuju i za diskove koji se skeniraju istovremeno.
- Zakazana skeniranja pri zatvorenom prozoru trajala su puno dulje nego pri otvorenom prozoru i neprekidno su opterećivala procesor. Sada su nekoliko puta brža i još uvijek omogućuju nesmetan rad ostalih programa.
- **Zakazana skeniranja** prikazivala su sljedeća tri puta, čak i kada nije odabran nijedan disk. Sada se prikazuje što nedostaje.
- **Pregled** je izvijestio da su svi diskovi u grupi skenirani kada je jedan od njih bio podvrgnut skeniranju. Svaki disk sada ima vlastito vrijeme.
- Skeniranje nekoliko diskova nazvano je **Standardno skeniranje** u **Povijesti skeniranja** čim je jedan od njih na taj način učitan, primjerice Google Drive. Sada piše **Brzo i standardno skeniranje**.
- Pogon koji je prvi put skeniran bez administratorskih prava i dalje je koristio sporiji standardni način skeniranja pri svakom osvježavanju, čak i kada je SpaceTide naknadno pokrenut s administratorskim pravima. Sljedeće osvježavanje sada prelazi na brzi način skeniranja i ostaje na njemu. **Povijest skeniranja** pokazuje zašto je određeni postupak skeniranja bio standardni.
- SpaceTide se mogao sam zatvoriti kada bi se veličina prozora promijenila, dok je funkcija **Čišćenje** ponovno mjerila neki element.
- Aplikacija SpaceTide ostala je otvorena uz pojavu pogreške nakon što se korisnik odjavio iz sustava Windows ili je instalirano ažuriranje, dok je istovremeno prikazivala poruku u kojoj pita što učiniti prilikom zatvaranja aplikacije.
- Ako ste više puta zalijepili nešto u Programu za istraživanje datoteka, može se dogoditi da se brzo obavljeno zalijevanje ne pojavi na popisu prijenosa i da ima vlastiti prozor.
- Dvije uzastopne nadogradnje bez ponovnog pokretanja sustava Windows mogu vratiti stariju verziju funkcije kopiranja u programu File Explorer pri sljedećem ponovnom pokretanju. Postavke to sada sprječavaju.
- SpaceTide je izvorno bio na engleskom jeziku, čak i ako ste prilikom instalacije odabrali neki drugi jezik. Sada se otvara na jeziku koji ste odabrali.
- **Vrste datoteka** uključuju datoteku stranice i datoteku za stanje mirovanja sustava Windows, koje se smatraju **programima**, ili sve upravljačke programe, koji se smatraju dijelom **sustava**. Svaka se datoteka računa tamo gdje joj je sadašnje mjesto, kao što je prikazano na odgovarajućoj lokaciji.
- Na karti u odjeljku **Izbriši** otvara se mapa s datotekama koje ste naveli, ali ostaje otvorena čak i kada je popis ponovno prazan. Sada ponovno prikazuje sve.
- Nakon što ste otvorili **Promjene na disku**, odabir drugog izgleda ostavio je neke boje starog izgleda na drugim stranicama.
- Na arapskom, perzijskom i urdu jeziku, postotak koji se prikazuje na grafu u dijelu **Pregled** bio je teško čitljiv jer je linija grafikona prolazila kroz taj dio.
- **Stanje pogona** sada očitava podatke s tvrdih diskova i SATA SSD-ova u većini USB kućišta i višepojutnih sustava (DAS), uključujući njihovu temperaturu i SMART vrijednosti. Za ove pogone, SpaceTide se mora pokretati s administratorskim pravima.
- Nakon brzog skeniranja SpaceTide je pogrešno prepoznavao datoteke i mape servisa OneDrive, Dropbox i Box kao veze. Te bi datoteke pri premještanju na drugi disk bile preskočene, a mape se nisu mogle preimenovati.
- Kada ste izbrisali jedno ime datoteke koja ima više tvrdih poveznica, sljedeće osvježavanje potpuno je izgubilo informaciju o njezinoj veličini. Ime koje je ostalo sada sadrži tu informaciju.
- Funkcija **Preimenuj** može izostaviti datoteku čije se ime mijenja samo između velikih i malih slova, ako druga datoteka želi imati isto ime.
- Klik na sažeto okno **Pretpregled** u upravitelju datoteka više ne mijenja aktivnu ploču.
- U upravitelju datoteka, slike fotozida mogle bi se pretvoriti u jednostavne ikone kada bi se promijenila veličina njegovog okvira.
- Brojevi se sada ispravno prikazuju na ruskome, ukrajinskom, poljskom, češkom, slovačkom, srpskom, hrvatskom i rumunjskom jeziku, primjerice „3 файла” umjesto „3 файлов”.
- Pri pretraživanju slobodnog prostora na disku funkcija **Oporavi** više ne zapinje na oštećenoj ZIP datoteci.
- U rezultatima pretraživanja za **zadnjih 7 dana** i **zadnjih 30 dana**, kao i u sličnim slučajevima, prikazivali su se i datoteke s datumom u budućnosti. Sada su te datoteke izostavljene.
- Kada ste usporedili sadržaj dviju mapa, datoteka koju nije bilo moguće otvoriti bila je označena kao **Promijenjena**. SpaceTide sada navodi da nije bilo moguće otvoriti tu datoteku.
- Ako bi se program SpaceTide nakratko nije mogao učitati i prikazati podatke o prethodnim testovima brzine, sljedeći test bi započeo novo spremanje podataka, a raniji rezultati bi bili izgubljeni. Sada se ti podaci pohranjuju.
- Možete vidjeti koliko prostora još ima na disku koji je gotovo pun u svakoj od tema. U svijetlim i kontrastnim temama, prikaz je bio tamni tekst na tamnoj pozadini za odabrani disk.
- Pregled upravitelja datoteka u postavkama sada se prilagođava užim prozorima, čak i kada je stupac „Naziv” širok.

[SpaceTide](../readme/README.hr.md) · [English](../../CHANGELOG.md)
