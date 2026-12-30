# SpaceTide · Šta je novo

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
  <a href="CHANGELOG.hr.md">Hrvatski</a> |
  <strong>Srpski</strong> |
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

- **Dnevnici → Obaveštenja**. Poslednjih 200 poruka se čuva dok ne zatvorite SpaceTide.
- **Vaš prostor za skladištenje tokom vremena.** **Promene na disku** prikazuju šta je dodato i šta je oslobođeno u svakom satu, danu, nedelji ili mesecu, u bojama odgovarajućih fascikli. **Slojevi** pokazuju kako se svaka fascikla povećavala ili smanjivala, a **Linija** prikazuje samo iskorišćen prostor. Pored grafikona, fascikle koje su najviše promenjene imaju malu liniju pored sebe. Zumirajte pomoću točkića miša, povlačite markere, a lista i mapa prikazuju datoteke koje se nalaze iza njih.
- **Skeniranje svakog sata.** U sekciji **Promene na disku**, koristite opciju **Skeniraj automatski** da biste odabrali raspored i videli kada je sledeće skeniranje zakazano. Na drajvovima koji to podržavaju, SpaceTide čita samo one podatke koji su se promenili od poslednjeg skeniranja.
- **Izaberite šta će se skenirati prema rasporedu**, u **Postavke → Planirana skeniranja**: označite diskove, dodajte fascikle i grupišite nekoliko njih pod jednim imenom. Svaka grupa prikazuje kada je sledeći zakazani sken. Skeniranje različitih diskova se vrši istovremeno, a samo oni na istom disku čekaju da se završi prethodni sken.
- **Ikona pokazuje da je skeniranje u toku.** Oko sata se okreće zeleni prsten, a na dugmetu trake zadataka nalazi se zelena tačka. **Postavke → Opšte** isključuje ovu funkciju.
- **Upozorenja o prostoru na disku** sada se prikazuju kao kartica pored sata. Pojavljuju se kada je prostor na disku skoro pun, sve dok je aplikacija SpaceTide aktivna, a ne samo nakon zakazanog skeniranja. Jednim klikom možete videti šta zauzima prostor na disku, a opcija **„Ne prikazuj ponovo za D:“** isključuje upozorenja za taj disk. Izaberite limit, kao procenat ili u GB, i diskove koje želite da pratite u **Postavke → Opšte**, ili isključite upozorenja.
- **Mali prozor za Korpu za otpatke.** Komanda **Isprazni pomoću programa SpaceTide…** u meniju Korpe za otpatke traži potvrdu i prikazuje napredak u zasebnom prozoru sa dugmadima **Pauziraj** i **Zaustavi**. Glavni prozor programa SpaceTide više se ne otvara zbog toga.
- **Ikona pored sata ostaje** sve dok je aplikacija SpaceTide pokrenuta, kao i dok je njen prozor otvoren. Kliknite na nju da biste se vratili u prozor. **Postavke → Opšte → Pokaži ikonu u traci zadataka** je sakriva.
- **Boje za svaki grafikon.** **Postavke → Grafikoni** sada sadrži grafike sa svih stranica na jednom mestu, uključujući i one za promene na disku, kopiranje/premeštanje, preimenovanje, oporavak, čišćenje i stanje diska. Oni prate vašu temu, a svaki može imati sopstvene boje. Slika pokazuje tačno šta menjate, a vaše unapred podešene opcije važe za sve njih.
- **Menadžer datoteka**, nova stranica za rad sa vašim folderima: otvorite onoliko koliko želite, jedan pored drugog, svaki sa sopstvenim tabovima, i kopirajte ili premestite datoteke između njih pomoću dugmeta, tastera, miša ili menija koji se otvara desnim klikom.
- **Podrazumevane postavke novih panela.** U odeljku **Postavke → Menadžer datoteka** odaberite zasebne prikaze i način sortiranja za fascikle i **Ovaj računar**. Podesite redosled i širinu kolona, kretanje kroz fascikle, prikaz skrivenih stavki, trake veličine i još mnogo toga. Pregled se prilagođava vašem izboru. Otvoreni paneli zadržavaju svoje postavke.
- **Pretraga u Upravniku datoteka.** Lupa u panelu ili **Ctrl+F** pronalazi ime u folderu, uključujući sve što se nalazi unutra, na celom disku ili na celom računaru, dok kucate. Ima sve što ima i pretraga u **Zauzeću diska**: vodič, vaše poslednje pretrage i filteri po tipu, veličini i poslednjoj izmeni. Kopirajte, preimenujte ili obrišite direktno u rezultatima. Disk koji nikada nije skeniran se skenira u međuvremenu, tako da je sledeća pretraga trenutna.
- **Predlozi za skeniranje.** Kartica u uglu nudi opciju skeniranja kada neki disk još nije skeniran, tako da vaše pretrage budu brze od samog početka. Skenirajte ceo računar jednim klikom, izaberite diskove ili nastavite sa radom. Kada ga zatvorite, program će vas pitati da li želite da se ponovo prikaže.
- **Primjećuju se prekinuti skenovi.** Ako je program SpaceTide zatvoren tokom skeniranja, to će biti naznačeno pri sledećem pokretanju, a biće navedeni i drajvovi koji još uvek nedostaju, uz ponudu da se skeniranje dovrši.
- Postavite panele kako želite. Prevučite jedan pored, iznad ili ispod drugog i odmah vidite kako će svi izgledati, izvucite karticu u zaseban panel ili odaberite gotov raspored. SpaceTide pamti panele, njihove kartice i veličine.
- Prevucite datoteke iz jednog panela u drugi i SpaceTide će vas pitati da li želite da ih kopirate ili premestite. Opcija **Zapamti moj izbor** definiše ovo trajno, a ponovo možete da je podesite u **Postavke → Menadžer datoteka**.
- **Dvostruki ili jednostruki klik.** U odeljku **Postavke → Menadžer datoteka** odaberite kako se otvaraju fascikle u Menadžeru datoteka.
- **Prikaz** prikazuje fasciklu kao detaljan prikaz, običnu listu, pločice, minijature u dve veličine ili zid fotografija, i postavlja **Stablo fascikli** pored nje. Pritisnite **Razmaknicu** za veći pregled i pregledajte fasciklu pomoću tastera sa strelicama.
- U menadžeru datoteka, izaberite **Opcije** → **Sortiraj po** ili kliknite desnim tasterom miša da biste sortirali po imenu, veličini, poslednjoj izmeni ili tipu u bilo kom prikazu. Samo prikaz **Detalji** pokazuje zaglavlja kolona.
- **Označite** datoteke i fascikle bojama, dodajte im belešku i izaberite ikonu za fasciklu. Oni ostaju povezani sa elementom čak i kada ga preimenujete ili premestite.
- **ZIP, 7z, RAR i TAR datoteke** se otvaraju kao folderi. Pregledajte sadržaj, kopirajte samo ono što vam je potrebno, izvadite sve u novi folder ili napravite ZIP datoteku od onoga što ste odabrali. Izvlačenje podataka koristi sve jezgre vašeg računara. **ISO datoteka** se otvara kao drajv. Za formate koji nisu ZIP potrebni su Windows 11 ili ažurirana verzija Windows 10.
- **Fiksirajte** folder panela pomoću dugmeta na kraju njegove putanje. Vaši fiksirani folderi i diskovi nalaze se u jednom redu iznad panela, a svaki je udaljen samo jednim klikom. Prevucite zakačene stavke da biste im promenili redosled. Prečice na tastaturi prate novi redosled.
- Ako kliknete na **zakačenu stavku** čiji disk nije povezan ili čija fascikla više ne postoji, SpaceTide će vam reći šta se dogodilo. U Menadžeru datoteka fascikla se automatski otvara kada ponovo povežete disk.
- **Prebacite ili zalepite datoteke, fascikle i diskove na bilo koju stranicu**, i program će obaviti odgovarajuću akciju: Preimenovanje, kopiranje/premeštanje i brisanje dodaju ih na listu, pretraga duplikata i oporavak vrši se tamo, prikazuju se najveće datoteke, tipovi datoteka i promene na disku, a aplikacije i igre pronalaze aplikaciju kojoj datoteka pripada. Fascikla prebačena na **Odredište** prilikom kopiranja/premeštanja postaje odredište.
- **Kopirane putanje funkcionišu kao i same datoteke.** Kopirajte putanju iz Istraživača datoteka, poruke ili teksta i pritisnite **Ctrl+V**. Stranice Zauzeće diska i Menadžer datoteka otvoriće tu lokaciju, a ostale stranice će koristiti putanju. Kada ništa nije izabrano, **Ctrl+Shift+C** kopira putanju otvorene fascikle.
- Unesite komandu kao što je `cmd` ili `code .`, gde se nalazi putanja, i ona će se izvršavati u otvorenoj fascikli.
- Veze putem protokola **SFTP i FTP** otvaraju se u Menadžeru datoteka. Pregledajte datoteke i kopirajte ih u oba smera. Za SFTP možete koristiti lozinku ili datoteku sa ključem. Ako se veza prekine, SpaceTide je ponovo uspostavlja i nastavlja kopiranje. Da biste koristili druge alate, prvo kopirajte datoteke sa servera u lokalnu fasciklu.
- **Opozovi… vraća promene unazad, počevši od poslednjih.** Ako ste ponovo preimenovali ili premestili iste datoteke, **Opozovi…** prikazuje koje kasnije operacije treba prvo vratiti i zatim ih poništava u ispravnom redosledu. Pre toga proverava sve i objašnjava šta se ne može vratiti i zašto, kao što je datoteka koja je izmenjena ili disk koji nije povezan. Ništa se ne prepisuje.
- **Istorija** u opcijama **Kopiraj / premesti** i **Izbriši** omogućava vam da se vratite na zadatak u istom prozoru. Smanjite veličinu aktivnog zadatka da biste pokrenuli drugi, a zatim ga ponovo otvorite iz istorije. **Dnevnik radnji** takođe beleži zadatke koji su pokrenuti negde drugo.
- **Istorija opoziva** u **Postavke → Istorija i podaci** čuva onoliko koliko želite: svaki pokretani proces, onoliko procesa koliko odaberete ili onoliko koliko stane u prostor koji mu odredite.
- **Uporedi** označava razlike između dve fascikle. **Uporedi obe fascikle….** prikazuje sve datoteke iz obe fascikle jedna pored druge, zajedno sa svim podfasciklama, u zasebnom prozoru.
- **Dnevnik grešaka**, pored **Dnevnika radnji** i **Istorije skeniranja**: šta nije funkcionisalo, sa navedenim datotekama i razlozima. Možete ga pretražiti i sačuvati kao CSV datoteku.
- **Prikaz putanje pri premeštanju kursora:** kada premeštate kursor iznad datoteka i fascikla, prikazuje se njihova puna putanja. U sekciji **Postavke → Veličine i datumi** možete da podesite da se putanja prikazuje umesto iz otvorene fascikle.
- Jednostavno povucite slike iz pregledača i priloge iz e-pošte direktno u folder.
- **Pregled** u Menadžeru datoteka prikazuje izabrani fajl, njegovu veličinu, datume i atribute. Možete puštati muziku i video zapise ili odabrati fasciklu da biste videli mapu njenog sadržaja. **Kolone fascikli** prikazuju putanju iznad liste fajlova. Izaberite fasciklu da biste otvorili sledeću kolonu, ili fajl da biste ga izabrali ispod.
- **Raspored → Sačuvaj šablon…** u menadžeru datoteka čuva panele sa njihovim folderima i karticama pod određenim imenom, a jednim klikom ih ponovo otvara. **Ctrl+Shift+T** vraća kartice i panele koje ste zatvorili.
- **Opcije** u svakom panelu omogućavaju vam da obojite imena datoteka prema tipu, izračunate veličinu foldera, otvorite novi prozor, odštampate listu ili je izvezete u CSV format. **Izvezi sve….** izvozi sve panele zajedno. Svaka lista prati pretragu, redosled sortiranja i vidljive kolone panela.
- **Nivoi fascikli** u prikazu zauzetosti diska i u svakoj strukturi fascikli: tanke linije pokazuju kojoj fascikli pripada svaki element. Obojene linije, nijanse ili obojena imena imaju istu funkciju, odaberite ono što vam je najlakše za čitanje, u **Postavke → Zauzeće diska**.
- Traka ispod odeljka **Zauzeće diska** prikazuje koje vrste datoteka zauzimaju prostor u odabranom folderu, a grafički prikaz veličine počinje tamo gde počinje i ime svakog foldera.
- **Zauzeće diska** prikazuje rezultate pretrage po tipu datoteke i procenat prostora koji zauzimaju na izabranoj lokaciji. Donja traka prikazuje najveću pronađenu stavku, a ako su svi rezultati datoteke, i njihovu prosečnu veličinu.
- **Otvori u: Menadžer datoteka** i **Prikaži u: Zauzeće diska** se nalaze u meniju koji se otvara desnim klikom, tako da možete nastaviti sa radom na nekoj datoteci ili folderu na drugoj stranici. **Alatke** u istom meniju omogućavaju preusmeravanje jedne ili više datoteka/foldera na opcije: Preimenuj, Duplikati, Kopiraj / Premesti, Obriši i Vrati.
- Za **kopiranje, premeštanje i lepljenje u Menadžeru datoteka** SpaceTide koristi isti mehanizam kao na stranici Kopiraj / premesti.
- **Novo** u Menadžeru datoteka omogućava kreiranje fascikle, tekstualne datoteke ili bilo koje druge vrste datoteke koju nude vaše aplikacije u sistemu Windows, kao što je, na primer, Word dokument.
- **Nalepite snimak ekrana** pomoću prečice **Ctrl+V**, a menadžer datoteka će napraviti sliku tog snimka. Opcija **Nalepi** se nalazi u meniju koji se otvara desnim klikom, i ono što ste nalepili biće izabrano.
- **Izbriši** pita jednom, tačno tamo gde se nalazite: **Korpa za otpatke** ili **Trajno izbriši**. U sekciji **Metod** možete prvo da podesite prepisivanje fajlova.
- U menadžeru datoteka, okvir prikazuje aktivni panel. Ako imate tri ili više panela, označite polja pored njihovih kartica ili kliknite na njihove zaglavlja uz držanje tastera **Ctrl** da biste odabrali panele za **Razmenu**, **Istu fasciklu** i **Upoređivanje**.
- Svaka kartica pamti svoj sopstveni prikaz za **Ovaj računar**. Pretražujte samo trenutnu fasciklu, filtrirajte po jednoj ili više boja oznaka ili desnim klikom na datoteku kreirajte prečicu za Windows.
- **Samo jedna boja.** Pokazite na boju u legendi grafikona ili mape, i samo datoteke te boje će ostati osvetljene. Kliknite da biste zadržali to stanje, a zatim kliknite ponovo da biste videli sve.
- Postavite stranice u željeni redosled: povucite njihova imena na vrh, ili desnim klikom izaberite neku od njih.
- **Prikaz → Resetuj sve rasporede…** vraća redosled, veličine i vidljivost sekcija u celoj aplikaciji. Otvorene kartice i njihove fascikle ostaju na istom mestu.
- **Postavke** sada imaju četiri grupe, sa dve nove stranice. **Tastatura** prikazuje svakodnevne tastere na slici tastature, a **Istraživač datoteka** sadrži sve funkcije koje SpaceTide nudi u tom delu.
- U sekciji **O programu**, **Šta je novo** otvara beleške o ažuriranju na jeziku koji koristite u aplikaciji. Opcija **Podeli sa prijateljem** kopira kratku poruku sa linkom ka SpaceTide-u. Takođe, možete ostaviti donaciju.
- Pri instalaciji možete dodati stavku **SpaceTide…** u meni koji se otvara desnim klikom u Istraživaču datoteka. Ta opcija je podrazumevano isključena.
- **Još 12 jezika**, ukupno 37: bugarski, kineski (tradicionalni), hrvatski, danski, finski, grčki, hebrejski, mađarski, norveški, rumunski, srpski i slovački. Engleski jezik iz Britanije i Kanade, francuski iz Kanade i portugalski iz Portugala imaju svoje specifične reči i izraze, jer ljudi u tim zemljama drugačije govore. SpaceTide počinje sa jezikom vašeg Windows-a, a svi jezici se nalaze u **Postavke → Opšte**.
- **Linux (WSL)** ima zasebnu grupu u prozoru za izbor lokacija. Možete skenirati pokrenute distribucije i montirane particije, tražiti duplikate u njima i kopirati datoteke iz njih. Menadžer datoteka zasebno prikazuje lokacije pokrenutih Linux distribucija. Skeniranje grupe **Ovaj računar** obuhvata samo Windows diskove.
- U odeljku **Pregled** pokrenite distribuciju sistema Linux kada vam zatreba. SpaceTide je ostavlja dostupnom i posle skeniranja. Pri izlasku aplikacija traži potvrdu pre zaustavljanja distribucije koju je sama pokrenula. Možete i da demontirate proverenu particiju u /mnt/wsl/ bez isključivanja diska.
- **Duplikati u Google Drive-u** se pronalaze bez potrebe da preuzimate datoteke. SpaceTide upoređuje kontrolne zbirove koje Google Drive za desktop već ima na vašem računaru i ne zahteva unos lozinke. Možete ga koristiti zajedno sa ostalim vašim diskovima.
- **Duplikati u OneDrive-u, Dropbox-u i Box-u:** datoteke na vašem računaru se upoređuju kao i sve ostale. Datoteke koje se nalaze samo u oblaku nikada se ne preuzimaju, a SpaceTide vam govori koliko ih je izostavljeno. Takođe, obaveštava vas kada kopije koje uklanjate budu uklonjene i iz oblaka.
- **Liste za čišćenje** u programu Čišćenje: uključite winapp2.ini, listu svih podataka koje ostavlja više od 2.000 programa, i SpaceTide će prikazati šta je pronašao na vašem računaru. winapp3.ini je namenjen iskusnim korisnicima, uz upozorenje. Ništa nije obeleženo za vas, **Prikaži pravilo** pokazuje odakle potiče svaki element, a liste se ažuriraju bez potrebe za novom verzijom programa SpaceTide. Veliko hvala [Winapp2](https://github.com/MoscaDotTo/Winapp2)-u.
- Iste liste mogu da obrišu **unose u registratoru**, kao što su nedavno otvoreni fajlovi. To je zasebna opcija. SpaceTide prvo pravi rezervnu kopiju, a otvaranje fajla vraća sve u prvobitno stanje.
- **Detaljan test brzine** u sekciji **Stanje diska**. Izaberite šta želite da testirate, koliko je veliki fajl i koliko često će se test pokretati. Ima velike i male blokove, jedan po jedan ili više odjednom, čitanje i pisanje istovremeno, i 16 niti za NVMe SSD-ove. Pogledajte rezultate kao MB/s, GB/s, broj blokova u sekundi ili vreme odziva. SpaceTide pokazuje da li su rezultati uobičajeni za takav disk i označava one koji su niži.
- **Svaki test brzine se čuva.** Grafik prikazuje sve testove za određeni disk, tako da odmah možete videti da li je postao sporiji. Kliknite na jedan od njih da biste videli sve detalje, a opcija **Kopiraj rezultate** će ih ubaciti u poruku.
- **Preko celog diska**, program čita tvrd disk od početka do kraja i prikazuje koliko je brz na različitim mestima. Mesto na kojem ima problema sa čitanjem se ističe.
- **Šta je Windows pronašao na disku.** **Stanje diska** pokazuje kada je Windows poslednji put proverio disk za greške (chkdsk), kako se ta provera završila i kada je poslednji put nešto popravljeno, i prikazuje ceo izveštaj. SpaceTide mora da se pokreće sa administratorskim pravima.
- **Kada će se disk napuniti?** Funkcija **Promene na disku** prikazuje koliko se prostora koristi i predviđa kada će se disk napuniti, ako se trend nastavi istom brzinom kao i prethodnih nedelja.
- **Označite celu sekciju** u alatu za čišćenje pomoću polja pored njenog imena ili desnim klikom, i ukucajte njeno ime u polje **Filtriraj po imenu** da biste videli samo nju.

### Izmenjeno

- **Explore sada se zove Zauzeće diska**, jer upravo to i radi: prikazuje šta zauzima prostor na vašim diskovima. Njegovi grafikoni, lista, pretraga, filteri i oznake i dalje su tu. Na vrhu se prvo nalaze **Pregled**, **Zauzeće diska** i **Menadžer datoteka**, zatim ostali prikazi vaših skeniranja, a potom i alati.
- Prikaz Zauzeće diska u početku ima pet kolona. Proširivanjem liste više se ne prikazuju dodatne kolone.
- Podesite boje fascikli prema zauzetom prostoru ili broju datoteka. Možete i da izaberete boju za svaki tip datoteke ili jednu boju za sve fascikle.
- Desni klik meni u sekciji **Zauzeće diska** je sada kraći. Opcija **Otvori u: Menadžer datoteka** se nalazi na vrhu, a ono što više ne sadrži može se pronaći u tom meniju.
- **SpaceTide je sada otvorenog koda**, pod GNU opštom javnom licencom (GPL-3.0). Možete ga koristiti, čitati, kompajlirati, menjati i deliti. Svako ko ga dalje distribuira mora da ponudi njegov izvorni kod pod istom licencom. Prethodne verzije zadržavaju licencu koju su prvobitno imale.
- Datoteke koje nalepite ili prevučete na stranice **Zauzeće diska** i **Menadžer datoteka** sada kopira sam SpaceTide. Kopiranje možete da pauzirate, zaustavite ili proverite u odeljku **Zadaci**. Ako želite da se kao ranije otvara prozor za kopiranje Istraživača datoteka, uključite **Koristi ovaj prozor i u programu SpaceTide** u odeljku **Postavke → Istraživač datoteka**.
- Datoteke koje se premeštaju desnim tasterom miša u sekciji **Zauzeće diska** i **Menadžeru datoteka** postavljaju pitanje da li ih želite kopirati ili premestiti.
- **Prikaz → Rasporedi prikaz** funkcioniše u zavisnosti od toga gde pomerate miš: ako ga pomerite nadole, deo će se postaviti na dno, ako ga pomerite nagore, deo će se postaviti na vrh, a ako ga pomerite preko drugog dela, ta dva dela će zameniti mesta. Takođe funkcioniše i kada miš pređe ivicu stranice.
- **Dodaj datoteke ili fascikle…** – otvara se direktno u prozoru za odabir datoteka za opcije „Preimenuj“, „Kopiraj/Premesti“ i „Izbriši“. Navigirajte putem putanje iznad liste i zadržite svoje selekcije tokom procesa.
- **Promene na disku**, ranije nazvane „Promene“, sada prikazuje imena datoteka. Prikazuje sve što je novo, povećano, smanjeno ili izbrisano između dva skeniranja, sve do najmanje datoteke, i kada je pronađeno. Prvo skeniranje sa ovom verzijom pokreće listu datoteka. Pre toga, poznate su samo fascikle od 1 MB ili više. **Nedavno upisani podaci** takođe prikazuju imena datoteka.
- **Zakazani skenovi čuvaju evidenciju svih vaših promena tokom vremena**, i upravo time sada počinje njihova stranica u **Postavkama**. Prikazuje kako takva evidencija izgleda, dugme otvara **Promene na disku**, a sve što je potrebno da se skenovi pokreću sami nalazi se tu: sistemna traka i pokretanje sa Windows-om. Nakon prvog skeniranja diska, **Promene na disku** nude mogućnost podešavanja.
- **Potpuno skeniranje samo jedne fascikle.** Strelica pored opcije **Osveži** ponovo čita sve datoteke u otvorenoj fascikli, ili celu particiju ako to želite. Ovo traje duže od običnog osvežavanja, koje čita samo one datoteke koje su se promenile, a to je i navedeno u meniju. **Ctrl+F5** izvršava ovo za otvorenu fasciklu. U **Menadžeru datoteka**, svaki panel ima svoju strelicu. Ista komanda više nije dostupna u menijima stranica.
- **Ispražnjavanje korpe za otpatke** je mnogo brže na NTFS drajvovima i prikazuje koliko je proces napredovao, sa opcijama **Pauziraj** i **Zaustavi**. Nakon što prebacite nešto u korpu pomoću opcije **Izbriši**, opcija **Isprazni Korpu za otpatke…** se nalazi odmah pored opcije **Opozovi**, tako da možete osloboditi prostor bez otvaranja alata za čišćenje.
- **Dnevnik radnji** sada sadrži sve promene koje SpaceTide pravi na vašim diskovima, uključujući nove fascikle, komprimirane datoteke i deinstalirane aplikacije. Pražnjenje korpe za otpatke pokazuje koliko je stavki izbrisano i koliko prostora su zauzimale. Pokretanje koje ste prekinuli ili koje je ostavilo nešto za sobom, pokazuje šta je urađeno, a šta ne.
- **Istorija skeniranja** i vremena skeniranja pokazuju koji je disk skeniran pomoću opcije **Brzo skeniranje**, a koji pomoću opcije **Standardno skeniranje**, i zašto.
- **Lista foldera u prikazu iskorišćenosti diska ima boje koje odgovaraju bojama grafikona pored njega**, tako da odmah možete videti koji je folder povezan sa kojim delom grafikona.
- Drajv koji je skoro pun sada je obojen u žutu boju svuda, u **Pregledu**, u **Zauzeću diska** i u listama, a ne samo na nekim mestima.
- **Stanje diska** prikazuje temperaturu, stepen istrošenosti i ostale vrednosti na skalama, tako da možete videti šta je u redu, a šta je blizu granice. SMART lista ima definisanu granicu za svaku vrednost i pokazuje od kada se određena vrednost povećava. **Šta bi pomoglo** pokazuje kada je spor disk zapravo skoro pun.
- **Menadžer datoteka** prikazuje koliko prostora zauzima svaki fajl i folder pomoću trake iza reda. Opcija **Opcije → Trake veličine** isključuje te trake.
- Aktivni panel **Menadžera datoteka** ima tanku ivicu. Koristite njegov sopstveni meni **Opcija** da biste promenili prikaz, kolone i navigaciju po folderima, a da ne menjate druge panele.
- **Kopiraj / premesti** prikazuje koliko podataka ne može da se kopira/premišti kada je odredište premalo, a opcija **Pogledaj šta zauzima prostor na disku C:** otvara taj disk u prikazu **Zauzeća diska**.
- Izaberite skup u sekciji **Duplikati**, i mapa će odjednom prikazati sve njegove kopije. Ako se neke nalaze u fascikli koju mapa ne prikazuje, biće naznačeno gde se nalaze.
- Datoteka za virtuelnu memoriju i datoteka za režim mirovanja više ne prikazuju mapu u sekciji **Promene na disku**. Jedna opcija ih vraća, a lista ih uvek sadrži.
- **Čišćenje** premesta stavke za koje nema potrebe za čišćenjem na kraj liste, u sekciju **Već je čisto**, i prikazuje koliko prostora na disku je sada slobodno, kao i koliko će biti slobodno nakon čišćenja.
- Funkcija **Preimenuj** prikazuje na vrhu koliko se imena promenilo, koliko je ostalo isto i zašto.
- Mali grafici pored listi imaju boje koje odgovaraju tipovima datoteka i lakši su za čitanje.
- Ukažite na red u sekcijama **Izbriši**, **Tipovi datoteka** ili **Čišćenje**, i mapa će prikazati gde se on nalazi, kao i u ostalim listama.
- **Pregled** sada ima dugmad umesto samo crtice: **Izmeri sada** za ono što program za čišćenje može da oslobodi, **Pretraži sada** za duplikate i **Planirana skeniranja….** za ono što se promenilo u poslednjih 30 dana.
- **Duplikati** prikazuju koliko kopija ima određeni skup i koja je vrsta datoteke, umesto samo naziva jedne od njih. Kopije prikazane ispod sadrže njihove pune putanje, kao i ranije.
- Na stranicama **Duplikati** i **Oporavi** zajedno se prikazuju rezultati i radnje sa datotekama. Možete ponovo skenirati iste lokacije. Pre promene lokacija SpaceTide vas pita da li želite da obrišete rezultate i oznake. Izaberite **Otkaži** da biste ih zadržali.
- Na stranici **Oporavi** dugme **Pauziraj** omogućava da kasnije nastavite isto skeniranje. Dugme **Zaustavi** završava skeniranje i zadržava dosadašnje rezultate. Tokom skeniranja možete skupiti odeljak **Pretraženi diskovi**.
- Kada ništa nije izabrano, traka na dnu stranica **Najveće datoteke** i **Tipovi datoteka** prikazuje šta se nalazi na listi.
- Linija na dnu prozora je kraća. **Dnevnici** otvaraju poslednji korišćeni dnevnik i broje nove greške, a štit predstavlja administratorska prava.
- Mapa u sekciji **Promene na disku** prikazuje samo ono što se promenilo. Što je veći okvir, to je veća promena. Kliknite na neki okvir da biste ga pronašli na listi.
- **Najveće datoteke** i **Tipovi datoteka** sada imaju potpunu funkcionalnost pretrage, isto kao i u sekciji **Zauzeće diska**: pretraga se može obaviti po imenu, veličini, tipu, poslednjoj izmeni i drugim kriterijumima, uz pomoć vodiča i istorije vaših prethodnih pretraga. Unesite `size:>1gb` ili kliknite na **Više od 1 GB** u sekciji **Filteri** da biste videli samo datoteke veće od 1 GB.
- **Vodič** se otvara pored polja za pretragu. Kliknite ponovo u polje da biste se vratili na nedavne pretrage i predloge, čak i ako je upit već unet. **Vodič za preimenovanje** se otvara pored pravila.
- **Pronađeno** i lupa označavaju rezultate pretrage. **Filtrirano** i levak pokazuju kada ste suzili postojeću listu. Pretrage prikazuju proteklo vreme u donjem desnom uglu, sa brojem i veličinom stavki na levoj strani.
- Obrišite polje za pretragu da biste videli nedavne pretrage i prečice za tipove datoteka, veličine i datume. Da biste sakrili ove predloge, zatvorite ih i izaberite opciju **Ne prikazuj ponovo**, ili isključite opciju **Predlozi za pretragu** u **Postavke → Raspored**.
- **Duplikati** prikazuju rezultate mnogo brže. Na tvrdom disku, svi skupovi velikih datoteka se prikazuju za nekoliko sekundi, umesto za nekoliko minuta, a SpaceTide nastavlja da ih upoređuje u potpunosti dok vi posmatrate. Ako je opcija **Najmanja datoteka → Uporedi celu sadržinu** isključena, pretraga se završava na tom mestu. Kopija se i dalje upoređuje u potpunosti pre nego što bude izbrisana.
- Prozor ostaje brz dok **Duplikati** pretražuju ceo disk, bez obzira na broj pronađenih kopija, i lista ostaje na mestu gde ste, dok se dodaju nove stavke.
- Da biste pronašli i najmanje datoteke, na stranici Duplikati u meniju **Najmanja datoteka** izaberite **Bilo koja veličina**.
- Ponovno pretraživanje u potrazi za duplikatima preskače datoteke koje se nisu promenile, i to sada na svim NTFS particijama.
- Brisanje fascikle zauvek je brže kada se svi njeni sadržaji nalaze unutar jedne glavne fascikle, kao što je to slučaj sa raspakovanim projektom. Svaka datoteka se i dalje proverava pre nego što bude obrisana.
- **Oporavi** brže pronalazi muzičke datoteke i GZIP fajlove u slobodnom prostoru na disku. Pre toga je čitao svaki od njih dva puta, jednom da bi pronašao njegov kraj, a drugi put da bi ga proverio.
- Pretraga duplikata kao administrator sada je podjednako brza kao i bez tih privilegija. Za veliki broj datoteka, korišćen je način čitanja koji je bio sporiji na većini računara.
- **SpaceTide se otvara brže** i zauzima manje memorije. Prozor i poslednji rezultat skeniranja su dostupni ranije, takođe i kada otvorite neku fasciklu pomoću njega iz Istraživača datoteka.
- Stranica **Kopiraj / premesti** brže reaguje na računarima bez grafičke kartice i pri korišćenju udaljene radne površine.
- **Sačuvani snimci i istorija poništavanja** zauzimaju manje prostora na vašem računaru i otvaraju se jednako brzo kao i ranije.
- **Velike skenirane slike** manje opterećuju vaš računar. Kada obrišete, preimenujete ili premestite više stavki jedna za drugom, SpaceTide čuva sken samo jednom kada napravite pauzu, umesto nakon svake pojedinačne akcije, a duge liste sa velikim brojem izabranih datoteka reaguju brže i zahtevaju manje memorije.
- Pretraga u opciji **Dodaj datoteke ili fascikle…** i u prozorima koji omogućavaju odabir diskova i fascikli sada koristi i vaše sačuvane skenirane podatke, tako da se rezultati pojavljuju odmah, za razliku od prethodne verzije SpaceTide-a, gde je bilo potrebno da program prvo pretraži disk.
- **Svi diskovi u funkciji „Preimenuj“** se obračunavaju odjednom, počevši od poslednjeg skeniranja, čak i ako sadrže milione datoteka. Pre toga, SpaceTide je ponovo čitao svaki folder na disku i ponovo započinjao proces svaki put kada biste označili ili poništili izbor za neki drugi disk. **Dodaj** čita samo ono što se promenilo od poslednjeg skeniranja.
- Datoteku sa više imena (čvrstih veza) pretraga pronalazi pod svakim od tih imena. Veličina se i dalje računa samo jednom, a uz ostala imena stoji oznaka **Deljeno**.
- Poruke koje su bile skraćene ili tehničke sada su celovite rečenice, izražene jednostavnim jezikom, kao što je: „Izvršeno je potpuno skeniranje jer se iskorišćeni prostor na disku promenio više nego što se očekivalo.” U svakoj listi, razlog zašto nešto nije kopirano, premesteno, izbrisano ili vraćeno u prvobitno stanje, nalazi se odmah ispod njegovog naziva.
- Kada je dostupna nova verzija, njena kartica se automatski otvara dok ste u programu SpaceTide. Do sada se pojavljivao samo dugme **Ažuriraj**.
- U izdanju **SpaceTide Free** više nema ograničenja od 100 datoteka i 10 GB pri kopiranju, premeštanju, čišćenju i komprimovanju. Besplatni su i planirana skeniranja i istorija promena na disku. Možete preimenovati pojedinačne stavke, vratiti stavke iz Korpe za otpatke, tražiti duplikate i pregledati datoteke koje se mogu oporaviti.
- **Plaćena verzija** omogućava grupno preimenovanje stavki, čuvanje datoteka oporavljenih nakon trajnog brisanja i uklanjanje dodatnih kopija iz grupa duplikata ili njihovu zamenu čvrstim vezama. Dodaje i lepljenje putem programa SpaceTide u Istraživaču datoteka, komandu u meniju Korpe za otpatke, upozorenja o nedostatku prostora, izvoz i komandnu liniju.
- Pri prelasku sa izdanja **SpaceTide Free** program za instalaciju čeka da izaberete da li će SpaceTide obavljati lepljenje u Istraživaču datoteka.

### Popravljeno

- Kopiranje na disk koji možete isključiti završava se samo kada su svi fajlovi preneti na njega. Mali fajlovi na USB diskovima, kao i kopije na eksterne diskove preko Thunderbolt-a, eSATA ili FireWire-a, mogu još uvek da budu u procesu prenosa kada SpaceTide obavesti da je proces završen. **Čekaj da svaka kopija bude na disku** u **Postavke → Kopiraj / premesti** sada čeka i male fajlove.
- Završeno kopiranje moglo je da se prikaže kao novi, još nepokrenuti zadatak. **Istorija** sada razlikuje završeni zadatak od sledeće prazne liste.
- **Dnevnik radnji** je mogao da ponudi opciju **Opozovi** čak i kada je potvrđeno da stavke više nema u Korpi za otpatke. Nedostupna radnja se sada više ne prikazuje.
- Pri promeni diska na stranici **Oporavi** mogli su ostati prikazani rezultati prethodnog diska, a opcija **Pretraži slobodan prostor** ostati nedostupna. Na kartici **Trajno izbrisano** ta se opcija sada odnosi na trenutno izabrani disk ako je izabran u celini.
- U prikazu Korpe za otpatke više se ne prikazuju kontrole za traženje trajno izbrisanih datoteka.
- Ako je upit sadržao samo operator kao što je `video:`, mogao je da se prikaže kao filter bez vremena pretrage. Sada se prikazuju oznaka **Pronađeno** i tajmer.
- Lokacije u WSL-u ranije su mogle da se pojave kao odredišta za kopiranje. Sada su u programu SpaceTide dostupne samo za čitanje. Na tim lokacijama nije moguće preimenovati, premeštati ni brisati stavke, uključujući duplikate.
- Prebacivanje sa opcije **Po nivou fascikle** u Postavkama može dovesti do toga da donji deo stranice bude van vidokruga. Pozicija skrola sada se prilagođava kada boje nivoa nestanu.
- Nakon klika na **Pauziraj** broj dodatnih kopija je još neko vreme rastao.
- Nakon pretrage duplikata, lista može da počne od sredine, a ako je mnogo datoteka u boji, ključ ispod mape može da izostavi najčešći tip.
- Kada su za kopiranje ili premeštanje potrebna administratorska prava, SpaceTide ih zatraži i sam obavi radnju. Ranije ju je prepuštao Istraživaču datoteka ili nudio ponovno pokretanje. Ovo važi za lepljenje u Istraživaču datoteka, u **Menadžeru datoteka** i na stranici **Zauzeće diska**, kao i za **Kopiraj / premesti**, čak i ako su prava potrebna samo za neke datoteke. Na isti način u fasciklu kao što je Program Files možete dodati novu fasciklu, nalepljenu sliku i datoteke iz arhive. Ranije bi nakon isecanja zaštićene datoteke original ostao na mestu uz pogrešno objašnjenje.
- Nakon što je SpaceTide sam nešto promenio, kao što su obrisane datoteke ili ispražnjena korpa za otpatke, sledeće **Osveži** može ponovo da očita celu particiju. Na velikom hard disku to je trajalo pola minuta. Sada čita samo ono što se promenilo, kao i u drugim situacijama, uključujući i kada zatvorite SpaceTide nakon promene i ponovo ga pokrenete.
- Pretraga pomoću regularnog izraza može da završi porukom „Izraz zahteva previše vremena za obradu nekih imena”, pri čemu su ta imena veoma duga, kao što je to slučaj sa folderima u sistemu Windows. Takva imena se sada pretražuju kao i sva ostala, i to nekoliko puta brže.
- Premeštanje više hiljada pojedinačnih datoteka u drugu fasciklu na istom disku moglo je da traje nekoliko minuta. Sada traje nekoliko sekundi, a komanda **Opozovi** za takav prenos radi dvostruko brže.
- Ako biste odmah posle kopiranja, pravljenja fascikle ili trajnog brisanja pritisnuli **Ctrl+Z**, mogli ste da opozovete stariju radnju, na primer ranije premeštanje. Sada prečica opoziva samo poslednju radnju. Za stariju radnju i dalje postoji dugme **Opozovi**.
- Disk može da bude skeniran dva puta istovremeno, na primer pomoću opcije **Osveži** ili dugmeta na stranici **Pregled** dok je skeniranje u toku. Sada svaki disk se skenira jednom po jednom. Ostali diskovi se ili preskaču ili čekaju na red.
- **Promene na disku** nisu primećene pri svakom osvežavanju. Sada se svako skeniranje i osvežavanje računa, bilo da se radi o jednom disku, jednoj fascikli ili više njih zajedno, i možete uporediti bilo koje dve od njih.
- Zakazano skeniranje jednog diska nije obuhvatilo **ovaj računar** ili neku drugu grupu kojoj disk pripada, pa su **promene na disku** tamo pokazale da nema ništa novo. Sada je ažuriran, takođe i dok ga pregledate i nakon ponovnog pokretanja.
- U otvorenom prozoru za izbor mogao je da nedostaje uspavani ili virtuelni disk. Lista sada otkriva i slova diskova koja se pojave bez obaveštenja sistema Windows. Izaberite **Osveži** ili pritisnite **F5** da ažurirate listu diskova i zadržite izbor.
- Sada kada su svi diskovi dodati u raspored, SpaceTide će dva puta pročitati diskove koje takođe skenirate zajedno, na primer sa **Ovaj računar**. Svaki disk će biti pročitan jednom.
- Upozorenja o disku koji se brzo puni sada se prikazuju i za diskove koji se skeniraju istovremeno.
- Zakazani skenovi sa zatvorenim prozorom trajali su mnogo duže nego sa otvorenim, i držali su procesor zauzetim. Sada su nekoliko puta brži i dalje omogućavaju da nesmetano obavljate ono što radite.
- **Planirana skeniranja** su prikazivala sledeća tri puta, čak i kada nije bio odabran nijedan disk. Sada se prikazuje šta nedostaje.
- **Pregled** je pokazao da su svi diskovi u grupi skenirani kada je jedan od njih skeniran. Svaki sada ima svoje vreme.
- Skeniranje nekoliko diskova je nazvano **Standardno skeniranje** u **Istoriji skeniranja** čim je jedan od njih na taj način pročitan, kao što je Google Drive. Sada piše **Brzo i standardno skeniranje**.
- Drajv je prvo skeniran bez administratorskih prava, i pri svakom osvežavanju je korišćen sporiji „Standard“ način skeniranja, čak i kada je SpaceTide kasnije pokrenut sa administratorskim pravima. Sledeće osvežavanje sada koristi brži „Fast“ način skeniranja i ostaje na njemu. **Istorija skeniranja** pokazuje zašto je određeno skeniranje izvršeno pomoću „Standard“ načina.
- SpaceTide bi se mogao sam zatvoriti kada bi se veličina prozora promenila, dok bi funkcija **Čišćenje** ponovo merila neki element.
- SpaceTide je ostao otvoren uz pojavu greške kada se korisnik odjavio sa sistema Windows ili kada je instalirano ažuriranje, dok je istovremeno prikazivao poruku u kojoj pita šta treba da se uradi prilikom zatvaranja programa.
- Kada biste više puta nalepili datoteke u Istraživaču datoteka, brzo završeno lepljenje moglo je da izostane sa liste prenosa i da dobije zaseban prozor.
- Ako biste instalirali dva ažuriranja bez ponovnog pokretanja sistema Windows između njih, nakon ponovnog pokretanja mogla je da se vrati starija komponenta za kopiranje u Istraživaču datoteka. Program za instalaciju to sada sprečava.
- SpaceTide je prvobitno pokrenut na engleskom jeziku, čak i ako ste prilikom instalacije odabrali drugi jezik. Sada se otvara na jeziku koji ste odabrali.
- **Tipovi datoteka** su uključivali datoteku stranice i datoteku za režim mirovanja sistema Windows kao **Programe**, ili sve drajvere kao **Sistem**. Svaki od njih je izbrojan tamo gde mu je sada mesto, kao na mapi pored njega.
- Mapa u opciji **Izbriši** otvara folder sa fajlovima koje ste naveli, ali ostaje u njemu i kada je lista ponovo prazna. Sada se vraća na prikaz svih fajlova.
- Nakon što ste otvorili **Promene na disku**, odabir drugog izgleda ostavio je neke boje starog izgleda na drugim stranicama.
- Na arapskom, persijskom i urdu jeziku, procenat koji se prikazuje u grafičkom prikazu na stranici **Pregled** bio je teško čitljiv, jer linija grafikona prolazi kroz njega.
- **Stanje diska** sada očitava podatke sa tvrdih diskova i SATA SSD-ova u većini USB kućišta i višepojatnih uređaja (DAS), uključujući njihovu temperaturu i SMART vrednosti. Za ove diskove, SpaceTide mora da se pokreće kao administrator.
- Nakon brzog skeniranja SpaceTide je pogrešno prepoznavao datoteke i fascikle iz servisa OneDrive, Dropbox i Box kao veze. Pri premeštanju na drugi disk te datoteke su se preskakale, a fascikle se nisu mogle preimenovati.
- Ako biste izbrisali jedno od imena datoteke sa više čvrstih veza, pri sledećem osvežavanju nestao bi podatak o veličini. Sada se veličina prikazuje uz preostalo ime.
- Opcija **Preimenuj** može izostaviti datoteku čije se ime menja samo između velikih i malih slova, kada druga datoteka želi isto ime.
- Klik na skupljeno okno **Pregled** u menadžeru datoteka više ne menja aktivni panel.
- U Menadžeru datoteka, slike foto-zida mogle bi da se pretvore u obične ikone kada bi se promenila veličina panela.
- Imenice posle brojeva sada imaju pravilan oblik na ruskom, ukrajinskom, poljskom, češkom, slovačkom, srpskom, hrvatskom i rumunskom. Na primer, na ruskom se prikazuje „3 файла“ umesto „3 файлов“.
- Pri skeniranju slobodnog prostora na disku funkcija **Oporavi** više ne zastaje kada naiđe na oštećenu ZIP datoteku.
- U pretrazi, opcije **Poslednjih 7 dana**, **Poslednjih 30 dana** i slične su sada isključene, jer su ranije prikazivale i datoteke sa datumom u budućnosti.
- Kada ste uporedili sadržaj dve fascikle, fajl koji nije mogao da se pročita je označen kao **Promenjeno**. SpaceTide sada kaže da ga nije mogao da pročita.
- Ako SpaceTide na trenutak ne bi mogao da pročita svoj zapis o testovima brzine, sledeći test bi započeo novi zapis, a prethodni rezultati bi bili izgubljeni. Sada su sačuvani.
- Koliko prostora je preostalo na disku koji je skoro pun, može se videti u svakoj temi. U svetlim temama i u temi sa visokim kontrastom, prikaz je bio tamni elementi na tamnoj pozadini na odabranom disku.
- Pregled menadžera datoteka u postavkama sada staje u uske prozore čak i kada je kolona „Ime“ široka.

[SpaceTide](../readme/README.sr.md) · [English](../../CHANGELOG.md)
