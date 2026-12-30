# SpaceTide · Nyheter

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
  <strong>Norsk bokmål</strong> |
  <a href="CHANGELOG.fi.md">Suomi</a> |
  <a href="CHANGELOG.cs.md">Čeština</a> |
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

### Ny

- **Logger → Varsler**. De siste 200 meldingene beholdes til du lukker SpaceTide.
- **Lagringsplassen din over tid.** **Diskendringer** viser hva som ble lagt til og hva som ble frigjort i løpet av hver time, dag, uke eller måned, i fargene som tilsvarer mappene der det skjedde. **Lag** viser hvordan hver mappe vokste eller krympet, og **Linje** viser kun den brukte plassen. Ved siden av diagrammet har mappene som endret seg mest en liten linje hver. Zoom ved hjelp av musehjulet, dra i markørene, og listen og kartet viser filene bak dem.
- **Timeplanlagte skanninger.** I **Diskendringer** kan du bruke **Skann automatisk** til å velge en tidsplan og se når neste skanning skal utføres. På disker som støtter det, leser SpaceTide kun de dataene som har endret seg siden forrige skanning.
- **Velg hva som skal skannes etter planen** under **Innstillinger → Planlagte skanninger**: merk av for stasjoner, legg til mapper og grupper flere av dem med et navn. Hver gruppe viser når neste skanning skal utføres. Skanninger av forskjellige stasjoner kjøres samtidig, og bare de på samme stasjon venter på hverandre.
- **Ikonet viser at en skanning pågår.** Ved siden av klokken roterer en grønn sirkel, og knappen i oppgavelinjen har en grønn prikk. **Innstillinger → Generelt** slår den av.
- **Varsler om diskplass** vises nå som et kort ved siden av klokken. De dukker opp når en disk nesten er full, så lenge SpaceTide kjører, og ikke bare etter en planlagt skanning. Ett klikk viser hva som fyller disken, og **Vis ikke igjen for D:** avslutter varslene for den aktuelle disken. Velg grenseverdien, enten som en prosentandel eller i GB, og diskene du vil overvåke i **Innstillinger → Generelt**, eller slå av varslene.
- **Et lite vindu for papirkurven.** Når du velger **Tøm med SpaceTide…** i menyen til papirkurven, får du et eget vindu for bekreftelse og fremdrift, med **Pause** og **Stopp**. Hovedvinduet til SpaceTide åpnes ikke lenger.
- **Ikonet ved klokken forblir synlig** så lenge SpaceTide kjører, også mens vinduet er åpent. Klikk på det for å gå tilbake til vinduet. **Innstillinger → Generelt → Vis ikon i systemfeltet** skjuler det.
- **Farger for hvert diagram.** Under **Innstillinger → Diagrammer** finner du nå alle diagrammene fra alle sidene samlet på ett sted, inkludert de som viser endringer i disk, kopiering/flytting, omdøping, gjenoppretting, opprydding og status for lagringsenheten. De tilpasser seg temaet ditt, og hvert diagram kan ha sine egne farger. Et bilde viser nøyaktig hva du endrer, og dine forhåndsinnstillinger fungerer for alle diagrammene.
- **Filbehandler**, en ny side der du kan jobbe med mappene dine: åpne så mange du vil ved siden av hverandre, hver med sine egne faner, og kopier eller flytt filer mellom dem ved hjelp av en knapp, et tastetrykk, musen eller høyreklikkmenyen.
- **Nye standardinnstillinger for panelene.** Gå til **Innstillinger → Filbehandler**, og velg separate visninger og sorteringsalternativer for mapper og **Denne PC-en**. Angi kolonnerekkefølge og -bredde, mappnavigasjon, skjulte elementer, størrelsesindikatorer og mer. Forhåndsvisningen følger valgene dine. Åpne paneler beholder sine innstillinger.
- **Søk i filbehandleren.** Forstørrelsesglasset i et panel eller ved å bruke **Ctrl+F** finner et navn i mappen med alt innhold, på hele disken eller på hele PC-en, mens du skriver. Den har alt det samme som søket i **Diskbruk** har: veiledningen, dine nylige søk og filtre etter type, størrelse og siste endring. Kopier, gi nytt navn eller slett direkte i resultatene. En disk som aldri har blitt skannet, blir skannet i mellomtiden, slik at neste søk går umiddelbart.
- **Forslag til skanning.** Et kort i hjørnet foreslår en skanning når ingen skanninger er utført på en disk ennå, slik at søkene dine blir raske fra starten av. Skann hele PC-en med ett klikk, velg disker, eller fortsett å jobbe. Når du lukker det, spør den om du vil vise det igjen.
- **Avbrutte skanninger blir registrert.** Hvis SpaceTide ble lukket under en skanning, vil dette vises ved neste oppstart. Programmet viser hvilke stasjoner som fortsatt mangler og tilbyr å fullføre skanningen.
- Plasser panelene slik du ønsker. Dra ett panel ved siden av, over eller under et annet, og se umiddelbart hvordan de vil stå. Dra en fane ut i et eget panel, eller velg et ferdig oppsett. SpaceTide husker panelene, fanene og størrelsene deres.
- Dra filer fra ett panel til et annet, og SpaceTide spør om du vil kopiere eller flytte dem. **Husk valget mitt** gjør at valget lagres permanent, og du finner det igjen under **Innstillinger → Filbehandler**.
- **Dobbeltklikk eller enkeltklikk.** Velg under **Innstillinger → Filbehandler** hvordan mapper skal åpnes i filbehandleren.
- **Visningen** viser en mappe med detaljer, som en enkel liste, fliser, miniatyrbilder i to størrelser eller et bildegalleri, og plasserer et **mappetre** ved siden av. Trykk på **mellomromstasten** for å få en større forhåndsvisning, og bla gjennom mappen med piltastene.
- I filbehandleren kan du velge **Alternativer** → **Sorter etter**, eller høyreklikke for å sortere etter navn, størrelse, siste endring eller type i alle visninger. Bare i **Detaljer** vises kolonneoverskrifter.
- **Merk** filer og mapper med farger, legg til en beskrivelse, og velg et ikon for en mappe. De følger med elementet når du endrer navn på det eller flytter det.
- **ZIP-, 7z-, RAR- og TAR-filer** åpnes som mapper. Bla gjennom innholdet, kopier ut det du trenger, pakk ut alt til en ny mappe, eller lag en ZIP-fil av det du har valgt. Utpakking bruker alle kjernene i PC-en din. En **ISO-fil** åpnes som en stasjon. Andre formater enn ZIP krever Windows 11 eller en oppdatert versjon av Windows 10.
- **Fest** en mappe fra et panel ved hjelp av knappen nederst i mappens sti. De festede mappene og stasjonene dine vises på én linje over panelene, og du trenger bare ett klikk for å få tilgang til dem. Dra de festede elementene for å endre rekkefølgen. Hurtigtastene følger den nye rekkefølgen.
- Klikk på en **markør** for en enhet som er koblet fra, eller hvis mappen ikke lenger finnes, så vil SpaceTide fortelle deg hva som skjedde. I filbehandleren åpnes mappen automatisk når du kobler til enheten igjen.
- **Slipp eller lim inn filer, mapper og stasjoner på hvilken som helst side**, så gjør den det som passer: Gi nytt navn, kopier/flytt og slett, legg dem til i listen, finn duplikater og gjenopprett, vis de største filene, filtypene og endringene på disken, og finn mappen eller appen en fil tilhører. En mappe som slippes på **Mål** under Kopier/Flytt, blir målet.
- **Kopierte stier fungerer på samme måte som selve filene.** Kopier en sti i Filutforsker, en melding eller en tekst, og trykk **Ctrl+V**: Diskbruken og filbehandleren vil bruke den, og de andre sidene vil også gjøre det. **Ctrl+Shift+C** kopierer stien til den åpne mappen når ingenting er valgt.
- Skriv inn en kommando som f.eks. `cmd` eller `code .`, og angi banen, så starter den i den åpne mappen.
- **SFTP- og FTP-tilkoblinger** åpnes i filbehandleren. Bla gjennom filer og kopier dem i begge retninger. SFTP godtar et passord eller en nøkkelfil. Hvis tilkoblingen brytes, kobler SpaceTide seg til igjen og fortsetter kopieringen. For å bruke andre verktøy på serverfiler, kopier dem først til en lokal mappe.
- **Angre-funksjonen går tilbake gjennom senere endringer.** Hvis du har omdøpt eller flyttet de samme filene på nytt etter det, viser **Angre…** hvilke senere operasjoner som må angres først, og angir dem i riktig rekkefølge. Den sjekker alt på forhånd og sier hva som ikke kan angres, og hvorfor, for eksempel en fil som har blitt endret eller en stasjon som ikke er koblet til. Ingenting blir overskrevet.
- **Logg** under **Kopier / Flytt** og **Slett** lar deg gå tilbake til en oppgave i samme vindu. Minimer en pågående oppgave for å starte en annen liste, og åpne deretter den første igjen fra loggen. **Handlingsloggen** registrerer også oppgaver som er startet andre steder.
- **Angreloggen** under **Innstillinger → Logg og data** lagrer så mye du ønsker: hver kjøring, så mange kjøringer du velger, eller så mye som får plass i det tildelte området.
- **Sammenlign** viser hva som er forskjellig mellom to mapper. **Sammenlign begge mappene…** viser alle filene fra begge mapper side om side, sammen med alle undermappene, i et eget vindu.
- **Feillogg**, sammen med **handlingslogg** og **skannelogg**: hva som ikke fungerte, hvilke filer det gjaldt, og årsakene. Du kan søke i den og lagre den som en CSV-fil.
- **Vis filsti når musen holdes over:** Filer og mapper viser hele filstien når du holder musepekeren over dem. **Innstillinger → Størrelser og datoer** kan vise dette fra den åpne mappen i stedet.
- Dra bilder fra en nettleser og vedlegg fra en e-post direkte inn i en mappe.
- **Forhåndsvisning** i filbehandleren viser den valgte filen, størrelsen, datoene og egenskapene. Du kan spille av musikk og videoer eller velge en mappe for å se en oversikt over innholdet. **Mappekolonner** viser banen over fillisten. Velg en mappe for å åpne neste kolonne, eller en fil for å velge den nedenfor.
- **Oppsett → Lagre mal…** i filbehandleren lagrer panelene med mappene og fanene under et navn, og ett klikk åpner dem igjen. **Ctrl+Shift+T** gjenoppretter fanene og panelene du lukket.
- **Alternativer** i hvert panel lar deg fargekode filnavn etter type, telle størrelsen på mapper, åpne et nytt vindu, skrive ut listen eller eksportere den til CSV. **Eksporter alle…** eksporterer alle panelene samtidig. Hver liste følger panelenes søk, sorteringsrekkefølge og synlige kolonner.
- **Mappenivåer** i diskbruksvisningen og i hvert mappetre: tynne linjer viser hvilket mappe hvert element tilhører. Fargede linjer, fargetoner eller fargede navn gjør det samme – velg det som er enklest å lese, under **Innstillinger → Diskbruk**.
- Feltet under **Diskbruk** viser hvilke filtyper som fyller den valgte mappen. Størrelsesstolpene begynner der mappenavnene begynner.
- **Diskbruk** viser søkeresultatene fordelt etter filtype og hvor mye plass de tar opp. Den nederste delen viser det største treffet, og for filer alene, gjennomsnittsstørrelsen.
- **Åpne i Filbehandler** og **Vis i Diskbruk** finnes i høyreklikkmenyen, slik at du kan fortsette å arbeide med en fil eller mappe på den andre siden. **Verktøy** i samme meny sender én eller flere av dem videre til funksjonene Gi nytt navn, Finn duplikater, Kopier/Flytt, Slett og Gjenopprett.
- **Kopier, flytt og lim inn i filbehandleren**, som kjører på SpaceTides egen plattform – den samme som i Kopier/Flytt.
- **Ny** i filbehandleren lar deg opprette en mappe, en tekstfil eller en fil av hvilken som helst type som programmene dine tilbyr i Windows, for eksempel et Word-dokument.
- **Lim inn et skjermbilde** med **Ctrl+V**, og filbehandleren lager et bilde av det. Alternativet **Lim inn** finnes i høyreklikkmenyen, og det du limte inn, blir markert.
- **Slett** spør én gang, der du er: **Papirkurv** eller **Slett permanent**. Under **Metode** kan du velge at filene først skal overskrives.
- I filbehandleren viser oversikten det aktive panelet. Hvis du har tre eller flere paneler, kan du merke av i boksene ved siden av fanene deres, eller bruke **Ctrl+klikk** på overskriftene for å velge paneler for **Bytt plass**, **Samme mappe** og **Sammenlign**.
- Hver fane husker sin egen visning for **Denne PC-en**. Søk kun i den gjeldende mappen, filtrer etter én eller flere etikettfarger, eller høyreklikk på en fil for å opprette en snarvei for Windows.
- **Én farge om gangen.** Pek på en farge i forklaringen til et diagram eller et kart, og bare filene med den fargen vil forbli fremhevet. Klikk på den for å beholde det slik, og klikk igjen for å se alt.
- Ordne sidene slik du ønsker: dra navnene øverst, eller høyreklikk på en av dem.
- **Vis → Tilbakestill alle oppsett …** gjenoppretter rekkefølgen, størrelsene og synligheten til seksjonene i hele appen. Åpne faner og mappene deres forblir på sin plass.
- **Innstillinger** har nå fire grupper, med to nye sider. **Tastatur** viser de vanlige tastene på et bilde av et tastatur, og **Filutforsker** inneholder alt SpaceTide gjør der.
- Under **Om** åpner **Nyheter** utgivelsesnotatene på språket som er valgt i appen. **Del med en venn** kopierer en kort melding med en lenke til SpaceTide. Du kan også gi et lite bidrag som takk.
- Under installasjonen kan du legge til **SpaceTide…** i høyreklikkmenyen i Filutforsker. Avmerkingsboksen er ikke krysset av som standard.
- **12 språk til**, totalt 37: bulgarsk, kinesisk (tradisjonell), kroatisk, dansk, finsk, gresk, hebraisk, ungarsk, norsk, rumensk, serbisk og slovakisk. Engelsk fra Storbritannia og Canada, fransk fra Canada og portugisisk fra Portugal har sine egne ord og uttrykk, der folk i disse landene bruker forskjellige formuleringer. SpaceTide starter på språket som er valgt i Windows, og under **Innstillinger → Generelt** finner du alle språkene.
- **Linux (WSL)** har fått en egen gruppe i stedsvelgeren. Du kan skanne distribusjoner som kjører, og monterte partisjoner, finne duplikater og kopiere filer ut. Filbehandleren viser aktive Linux-plasseringer i en egen liste. En skanning av **Denne PC-en** omfatter bare Windows-stasjoner.
- Start en Linux-distribusjon under **Oversikt** når du trenger den. SpaceTide holder den tilgjengelig etter skanningen. Når du avslutter, spør programmet før det stopper en distribusjon som det selv har startet. Du kan også avmontere en bekreftet partisjon under /mnt/wsl/ uten å koble fra disken.
- **Duplikater i Google Drive** finnes uten at du trenger å laste ned filene dine. SpaceTide sammenligner kontrollsummene som Google Drive for skrivebord allerede har lagret på PC-en din, og ber ikke om passord. Du kan søke i den sammen med de andre stasjonene dine.
- **Duplikater i OneDrive, Dropbox og Box:** Filer på PC-en din sammenlignes som alle andre filer. Filer som bare finnes i skyen, lastes aldri ned, og SpaceTide viser hvor mange den har utelatt. Den forteller deg også når kopiene du sletter, forsvinner fra skyen.
- **Ryddelister** i Opprydding: aktiver winapp2.ini, en liste over hva mer enn 2000 programmer etterlater seg, og SpaceTide viser hva den finner på PC-en din. winapp3.ini er for eksperter, og kommer med en advarsel. Ingenting er markert for deg, **Vis regelen** forteller hvor hvert element kommer fra, og listene oppdateres uten at du trenger en ny versjon av SpaceTide. Tusen takk til [Winapp2](https://github.com/MoscaDotTo/Winapp2).
- De samme listene kan også slette **registeroppføringer**, for eksempel nylig åpnede filer. Dette er et eget valg. SpaceTide lagrer først en sikkerhetskopi, og når du åpner filen, blir alt gjenopprettet.
- **En grundig hastighetstest** i **Diskhelse**. Velg hva du vil teste, hvor stor filen skal være, og hvor ofte hver test skal kjøres. Den har store og små datablokker, én om gangen eller flere samtidig, lesing og skriving samtidig, og 16 tråder for NVMe SSD-er. Se resultatene som MB/s, GB/s, blokker per sekund eller responstid. SpaceTide viser om resultatene er normale for en slik disk og markerer de som er lavere.
- **Alle hastighetstester lagres.** En graf viser alle testene for en disk, slik at du umiddelbart kan se om den har blitt tregere. Klikk på en av dem for å se alle detaljene, og **Kopier resultatene** overfører informasjonen til en melding.
- **Over hele disken:** Programmet leser en harddisk fra starten til slutten og viser hvor rask den er på de ulike stedene. Et område der det er problemer med å lese data, vil skille seg ut.
- **Hva Windows fant på en disk.** **Diskhelse** viser når Windows sist utførte en kontroll av disken for feil (chkdsk), hvordan den endte, og når den sist reparerte noe, samt hele rapporten. SpaceTide må kjøres med administratorrettigheter.
- **Når vil disken være full?** **Diskendringer** viser hvor mye av den tilgjengelige plassen som er i bruk, og anslår omtrent når disken vil være full, dersom utviklingen fortsetter i samme tempo som de siste ukene.
- **Merk en hel seksjon** i «Rydd opp» ved å bruke boksen ved siden av navnet eller ved å høyreklikke, og skriv inn navnet i **«Filtrer etter navn»** for å bare vise denne.

### Endret

- **Explore heter nå Diskbruk**, fordi det er hva funksjonen brukes til: den viser hva som fyller opp lagringsenhetene dine. Diagrammene, listen, søkefunksjonen, filtrene og favorittene er fortsatt tilgjengelige. Øverst finner du **Oversikt**, **Diskbruk** og **Filbehandler**, deretter de andre visningene av skanningene dine, og til slutt verktøyene.
- Diskbruk viser fem kolonner som standard. Det dukker ikke lenger opp flere kolonner når du gjør listen bredere.
- Velg mappefarger etter brukt plass eller antall filer. Du kan også velge en farge for hver filtype eller bruke én farge for alle mapper.
- Høyreklikkmenyen i **Diskbruk** er nå kortere. **Åpne i Filbehandler** ligger øverst, og det som ikke lenger finnes der, er fjernet fra menyen.
- **SpaceTide er nå åpen kildekode**, og lisensieres under GNU General Public License (GPL-3.0). Du kan bruke, lese, bygge, endre og dele den. Den som videreformidler den, må tilby kildekoden under samme lisens. Tidligere versjoner beholder lisensen de ble levert med.
- Filer du limer inn eller drar til **Diskbruk** og **Filbehandler**, kopieres nå av selve SpaceTide og vises i **Oppgaver**, der du kan sette dem på pause, stoppe dem og sjekke fremdriften. For kopi-vinduet i Filutforsker, aktiver **Bruk dette vinduet i SpaceTide også** under **Innstillinger → Filutforsker**.
- Filer som slepes til **Diskbruk** eller **Filbehandler** ved hjelp av høyreklikk, spør om de skal kopieres eller flyttes.
- **Visning → Ordne oppsettet** fungerer avhengig av hvor du beveger musen: ned plasserer en del nederst, opp plasserer den øverst, og hvis du beveger musen over en annen del, bytter de to plass. Det fungerer også hvis du beveger musen forbi kanten av siden.
- **Legg til filer eller mapper…** åpner direkte i filvelgeren for «Gi nytt navn», «Kopier/flytt» og «Slett». Naviger ved hjelp av stien over listen, og behold valgene dine mens du går videre.
- **Diskendringer**, tidligere kalt Endringer, viser nå filnavnene. Den viser alt som er nytt, har økt i størrelse, blitt mindre eller blitt slettet mellom to skanninger, helt ned til den minste filen, og når det ble oppdaget. Den første skanningen med denne versjonen starter listen over filer. Før det var det bare mapper på 1 MB eller mer som ble registrert. **Nylig skrevne data** viser også filnavn.
- **Planlagte skanninger registrerer alle endringene dine over tid**, og det er det som nå står først på siden deres i **Innstillinger**. Den viser hvordan en slik oversikt ser ut, en knapp åpner **Diskendringer**, og hva skanningene trenger for å kjøre av seg selv, finner du der: systemfeltet og oppstart sammen med Windows. Etter den første skanningen av en disk, tilbyr **Diskendringer** å konfigurere dem.
- **Fullstendig skanning av bare én mappe.** Pilikonet ved siden av **Oppdater** leser alt innholdet i den åpne mappen på nytt, eller hele disken hvis du ønsker det. Det tar lenger tid enn en vanlig oppdatering, som bare leser det som har endret seg, og menyen informerer om dette. **Ctrl+F5** utfører handlingen for den åpne mappen. I **Filbehandler** har hvert panel sitt eget pilikon. Den samme kommandoen finnes ikke lenger i menyene på sidene.
- **Tømming av papirkurven** går mye raskere på NTFS-stasjoner, og den viser hvor langt prosessen har kommet, med **Pause** og **Stopp**. Etter at du har flyttet noe til papirkurven ved å bruke **Slett**, er **Tøm papirkurven…** plassert rett ved siden av **Angre**, slik at du kan frigjøre plass uten å åpne Opprydding.
- **Handlingsloggen** inneholder nå all informasjon om endringer SpaceTide gjør på harddiskene dine, inkludert nye mapper, komprimerte filer og avinstallerte apper. Når du tømmer papirkurven, vises hvor mange elementer som ble slettet og hvor mye plass de opptok. En kjøring som du avbrøt, eller som etterlot seg noe, viser hva som ble gjort og hva som ikke ble gjort.
- **Skanneloggen** og skanningstidene viser hvilken stasjon som ble lest med **hurtigskanning** og hvilken med **standardskanning**, og hvorfor.
- **Fargene i listen over mapper i «Diskplass» samsvarer med fargene i diagrammet ved siden av**, slik at du umiddelbart kan se hvilken mappe som representerer hvilken del av diagrammet.
- En disk som nesten er full, vises nå med oransje farge overalt – i **Oversikten**, i **Diskbruk** og i listene, og ikke bare på enkelte steder.
- **Diskhelse** viser temperatur, slitasje og andre målinger på en skala, slik at du kan se hva som er bra og hvor langt unna grenseverdien det er. SMART-listen viser grenseverdien for hver verdi, og sier hvor lenge siden det begynte å øke. **Dette kan hjelpe** deg med å finne ut når en treg disk nesten er full.
- **Filbehandleren** viser hvor mye plass hver fil og mappe tar opp, ved hjelp av en stolpe bak hver rad. **Alternativer → Størrelsesstolper** slår dem av.
- Det aktive **filbehandler**-panelet har en tynn ramme. Bruk dets egne **alternativer** for å endre visningen, kolonnene og mappnavigasjonen uten å endre de andre panelene.
- **Kopier / Flytt** viser hvor mye som ikke får plass når destinasjonsområdet er for lite, og **Se hva som fyller C:** åpner den stasjonen i **Diskbruk**.
- Velg et sett i **Duplikater**, så vil kartet vise alle kopiene samtidig. Hvis noen av dem ligger i en mappe som ikke vises på kartet, vil det opplyse hvor de befinner seg.
- Sidevekslingsfilen og dvalefilen dekker ikke lenger kartet i **Diskendringer**. Du kan vise dem igjen med en avmerkingsboks. De står alltid i listen.
- **Opprydding** flytter elementer som ikke trenger å ryddes opp i, til **Allerede ryddet** nederst i listen, og viser hvor mye ledig plass det er på disken nå og etterpå.
- **Gi nytt navn** viser øverst hvor mange navn som endres, hvor mange som forblir uendret, og hvorfor.
- De små diagrammene ved siden av listene har fargene som tilsvarer filtypene, og de er lettere å lese.
- Pek på en rad i **Slett**, **Filtyper** eller **Opprydding**, så viser kartet hvor den er, som i de andre listene.
- **Oversikt** har nå knapper der det tidligere bare var en strek: **Mål nå** for å se hvor mye plass Ryddeprogrammet kan frigjøre, **Søk nå** for å finne duplikater, og **Planlagte skanninger…** for å se hva som har endret seg de siste 30 dagene.
- **Duplikater** viser hvor mange kopier et sett inneholder og hvilken type fil det er, i stedet for bare navnet på én av dem. Kopiene nedenfor viser hele filbanen, som før.
- I **Duplikater** og **Gjenopprett** vises resultatene og filhandlingene sammen. Du kan skanne de samme plasseringene på nytt. Før du bytter plassering, spør SpaceTide om du vil fjerne resultatene og markeringene. Velg **Avbryt** for å beholde dem.
- I **Gjenopprett** kan du velge **Pause** for å fortsette den samme skanningen senere. **Stopp** avslutter skanningen og beholder resultatene så langt. Du kan folde sammen **Gjennomsøkte stasjoner** mens skanningen pågår.
- Feltet under **Største filer** og **Filtyper** beskriver innholdet i listen når ingenting er valgt.
- Linjen nederst i vinduet er kortere. **Logger** åpner den siste loggfilen du brukte og teller nye feil, og et skjold symboliserer administratorrettigheter.
- Kartet i **Diskendringer** viser nøyaktig hva som har endret seg. Jo større boksen er, desto større er endringen. Klikk på en av dem for å finne den i listen.
- **Største filer** og **Filtyper** kan nå søkes i full bredde, på samme måte som i **Diskbruk**: etter navn, størrelse, type, siste endring og mer, med veiledning og dine nylige søk. Skriv `size:>1gb` eller klikk på **Mer enn 1 GB** under **Filtre** for å bare se filer som er større enn 1 GB.
- **Veiledningen** åpnes ved siden av søkefeltet. Klikk tilbake i feltet for å gå tilbake til tidligere søk og forslag, selv om du allerede har skrevet inn et søkeord. **Veiledningen for Gi nytt navn** åpnes ved siden av reglene.
- **Funnet** og et forstørrelsesglass viser søkeresultatene. **Filtrert** og en trakt indikerer når du har begrenset en eksisterende liste. Søkeresultatene viser hvor lang tid søket har tatt nederst til høyre, med antall og størrelser på venstre side.
- Tøm søkefeltet for å se nylige søk og hurtigtaster for filtyper, størrelser og datoer. For å skjule disse forslagene, lukk dem og velg **Ikke vis igjen**, eller slå av **Søkeforslag** under **Innstillinger → Oppsett**.
- **Duplikater** viser hva det finner mye raskere. På en harddisk vises alle sett med store filer etter noen få sekunder i stedet for flere minutter, og SpaceTide fortsetter å sammenligne dem fullstendig mens du ser på. Hvis **«Minst fil → Sammenlign hele innholdet»** er slått av, avsluttes søket der. En kopi sammenlignes fortsatt fullstendig før den slettes.
- Vinduet reagerer raskt mens **Duplikater** søker gjennom en hel stasjon, uansett hvor mange kopier det finner. Listen holder seg på samme sted mens nye resultater kommer inn.
- Den **minste filen** i «Duplikater» har **alle størrelser**, også for de aller minste filene.
- Søket etter duplikater hopper nå over filer som ikke har blitt endret, og dette gjelder for alle NTFS-stasjoner.
- Det går raskere å slette en mappe permanent når alt innholdet i den ligger under én enkelt mappe, for eksempel et utpakket prosjekt. Hver fil blir fortsatt kontrollert før den slettes.
- **Gjenopprett** finner musikk- og GZIP-filer i ledig plass på en harddisk raskere. Tidligere leste den hver fil to ganger: én gang for å finne slutten av filen, og én gang for å kontrollere at den var komplett.
- Søking etter duplikater som administrator er nå like raskt som uten. For mange filer brukte den en metode for å lese filene som var tregere på de fleste PC-er.
- **SpaceTide åpnes raskere** og krever mindre minne. Vinduet og den siste skanningen vises raskere, også når du åpner en mappe ved hjelp av programmet fra Filutforsker.
- Siden for **kopiering/flytting** av filer fungerer raskere på PC-er uten et dedikert grafikkort og via Remote Desktop.
- **Lagrede skanninger og angrefunksjonen** tar mindre plass på datamaskinen din, og åpnes like raskt som før.
- **Store skanninger** belaster datamaskinen din mindre. Når du sletter, omdøper eller flytter flere elementer etter hverandre, lagrer SpaceTide skanningen én gang når du stopper i stedet for etter hvert element. Lange lister med mange valgte filer reagerer raskere og krever mindre minne.
- Når du søker i **Legg til filer eller mapper…** og i vinduene der du velger stasjoner og mapper, brukes nå også de lagrede skanningene dine, slik at treffene vises umiddelbart, i stedet for at SpaceTide må gå gjennom hele stasjonen først.
- **Hele stasjoner i «Gi nytt navn»** telles samtidig fra forrige skanning, også med millioner av filer. Tidligere leste SpaceTide hver enkelt mappe på stasjonen på nytt, og startet på nytt hver gang du valgte eller fjernet en annen stasjon. **Legg til** leser bare det som har endret seg siden skanningen.
- Et søk finner filer med flere navn (harde koblinger) under hvert av navnene. Størrelsen telles fortsatt bare én gang, og de andre navnene er merket **Delt**.
- Meldinger som tidligere var avkortet eller inneholdt teknisk sjargong, er nå hele setninger formulert med vanlige ord, for eksempel: «Det ble utført en fullstendig skanning fordi den brukte lagringsplassen på disken endret seg mer enn forventet.» I hver liste finner du årsaken til at noe ikke ble kopiert, flyttet, slettet eller gjenopprettet, rett under navnet.
- Når en ny versjon er tilgjengelig, åpnes kortet automatisk mens du er i SpaceTide. Fram til nå har bare knappen «**Oppdater**» blitt vist.
- **SpaceTide Free** fjerner begrensningene på 100 filer og 10 GB. Kopier, flytt, rydd opp og komprimer uten disse begrensningene. Planlagte skanninger og historikk for endringer på disken er også gratis. Du kan gi individuelle elementer nytt navn, gjenopprette elementer fra papirkurven, finne duplikater og forhåndsvise filer som kan gjenopprettes.
- Med **betalingsversjonen** kan du gi mange filer nye navn samtidig, lagre filer som er gjenopprettet etter permanent sletting, og fjerne ekstra kopier i duplikatgrupper eller erstatte dem med harde koblinger. Du får også innliming i Filutforsker, en menykommando for papirkurven, varsler om lite ledig plass, eksport og kommandolinje.
- Når du oppgraderer fra **SpaceTide Free**, venter installasjonsprogrammet til du har valgt om SpaceTide skal håndtere innliming i Filutforsker.

### Fikset

- En kopi til en stasjon du kan koble fra, fullføres bare når alle filene er overført. Små filer på USB-stasjoner og kopier til eksterne stasjoner via Thunderbolt, eSATA eller FireWire, kan fortsatt være underveis når SpaceTide indikerer at prosessen er fullført. **Vent til hver kopi er på stasjonen** i **Innstillinger → Kopier / Flytt** venter nå også på små filer.
- En fullført kopi kan vises som en ny jobb som aldri ble startet. **Loggen** skiller nå den fullførte jobben fra den neste tomme listen.
- **Handlingslogg** kunne fortsatt tilby **Angre** selv etter at det var bekreftet at elementet ikke lenger var i papirkurven. Nå skjules valget når handlingen ikke kan angres.
- Når du byttet stasjon i **Gjenopprett**, kunne resultatene fra den forrige stasjonen bli stående slik at **Søk i ledig plass** var utilgjengelig. Nå følger valget stasjonen du har valgt i sin helhet under **Slettet permanent**.
- Visningen for «Papirkurv» viser ikke lenger kontrollene for å søke etter filer som er slettet permanent.
- Et søk med bare en operator som `video:` kunne vises som et filter uten søketid. Nå vises **Funnet** og tidtakeren.
- WSL-plasseringer kunne feilaktig vises som mål for kopiering. SpaceTide gir nå bare lesetilgang til dem, også ved navneendring, sletting, flytting og fjerning av duplikater.
- Hvis du endrer innstillingen fra **Etter mappenivå**, kan det hende at bunnen av siden ikke vises. Rulleposisjonen justeres nå når fargene for de ulike nivåene forsvinner.
- Etter **Pause** fortsatte antallet ekstraeksemplarer å øke en stund.
- Etter en duplikatsøk kan listen starte midt på, og med mange fargerike filer kan nøkkelen under kartet utelate den vanligste typen.
- Når en kopi eller flytting krever administratorrettigheter, ber SpaceTide om disse og utfører operasjonen selv. Tidligere ble oppgaven overført til Filutforsker, eller det ble foreslått å starte programmet på nytt. Dette gjelder nå også når du limer inn i Filutforsker, i **Filbehandler** og **Diskbruk**, og under **Kopier / Flytt**, selv om bare noen av filene krever det. En ny mappe, et bilde som limes inn, og filer som hentes ut av et arkiv, kan plasseres i en mappe som Programfiler på samme måte. Tidligere førte utklipping av en beskyttet fil til at originalen ble liggende igjen med feil begrunnelse.
- Etter at SpaceTide selv har gjort endringer, for eksempel slettet filer eller tømt papirkurven, kan neste **oppdatering** lese hele disken på nytt. På en stor harddisk tok dette omtrent et halvt minutt. Nå leser den bare det som har blitt endret, slik den gjør til vanlig, også når du lukker SpaceTide etter endringen og starter den på nytt.
- Et søk med et regulært uttrykk kan ende med meldingen «Mønsteret tar for lang tid å behandle for noen av filnavnene», der filnavnene er svært lange, slik som i Windows-mappene. Slike filnavn søkes nå på samme måte som andre, men mye raskere.
- Det kunne ta flere minutter å flytte tusenvis av enkeltfiler til en annen mappe på samme stasjon. Nå tar det sekunder, og **Angre** går dobbelt så raskt etter en slik flytting.
- Hvis du trykket på **Ctrl+Z** rett etter at du kopierte noe, opprettet en mappe eller slettet noe permanent, kunne du angre en tidligere handling, for eksempel en flytting. Nå gjelder snarveien bare den siste handlingen. Knappen **Angre** er fortsatt tilgjengelig for den tidligere handlingen.
- En lagringsenhet kan skannes to ganger samtidig, for eksempel ved å bruke **Oppdater** eller en knapp i **Oversikt** mens en skanning pågår. Nå blir hver lagringsenhet lest av én skanning om gangen. De andre hopper over den eller venter på den.
- **Diskendringer** ble ikke registrert ved hver eneste oppdatering. Nå teller hver enkelt skanning og oppdatering, enten det gjelder en disk, en mappe eller flere sammen, og du kan sammenligne hvilke som helst to av dem.
- En planlagt skanning av en enkelt disk nådde ikke frem til **Denne PC-en** eller en annen gruppe som disken tilhører, så **Diskendringer** viste ingen nye endringer der. Disken er nå oppdatert, også mens du ser på den og etter en omstart.
- En inaktiv lagringsenhet eller en virtuell lagringsenhet kan mangle i et åpent utvalgsvindu. Listen kontrollerer nå om det finnes lagringsenhetsbokstaver som vises uten at Windows sender en varselmelding. **Oppdater** eller **F5** oppdaterer lagringsenhetene uten at du mister dine valgte elementer.
- Nå som alle stasjonene er inkludert i planen, vil SpaceTide lese hver stasjon to ganger, og du kan også skanne dem sammen, for eksempel ved hjelp av **Denne PC-en**. Hver stasjon leses én gang nå.
- Advarslene om at en lagringsenhet er full, gjelder nå også for lagringsenheter som skannes samtidig.
- Planlagte skanninger med lukket vindu tok mye lenger tid enn med åpent vindu, og holdt prosessoren opptatt. Nå er de flere ganger raskere, og de forstyrrer fortsatt det du holder på med.
- **Planlagte skanninger** viste de neste tre tidspunktene, selv når ingen stasjon var valgt. Nå vises det hva som mangler.
- **Oversikt** viste at alle stasjonene i en gruppe ble skannet når én av dem ble det. Hver enkelt har nå sin egen tid.
- En skanning av flere disker ble kalt **Standardskanning** i **Skanneloggen** så snart en av dem ble lest på den måten, for eksempel Google Drive. Nå står det **Hurtig- og standardskanning**.
- En stasjon som først ble skannet uten administratorrettigheter, fortsatte å bruke den tregere standardskanningen ved hver oppdatering, selv da SpaceTide senere ble kjørt med administratorrettigheter. Ved neste oppdatering byttes det nå til hurtigskanning, og den brukes deretter. **Skanneloggen** viser hvorfor en skanning var en standardskanning.
- SpaceTide kunne lukke seg hvis størrelsen på vinduet ble endret mens **Opprydding** målte et element på nytt.
- SpaceTide forble åpen og viste en feilmelding da Windows avsluttet sesjonen, eller da en oppdatering ble installert, samtidig som den spurte hva du ønsket å gjøre når du lukket programmet.
- Når du limte inn flere ganger i Filutforsker, kunne det hende at en hurtig utført innliming manglet fra listen over overføringer og hadde et eget vindu.
- To oppdateringer uten å starte Windows på nytt mellom dem, kan føre til at en eldre funksjon for kopiering i Filutforsker blir aktivert igjen ved neste omstart. Oppsettet hindrer dette nå.
- SpaceTide startet opprinnelig på engelsk, selv om du hadde valgt et annet språk da du installerte det. Nå åpnes det på språket du valgte.
- **Filtyper** kategoriserte sidefilen og hvilemodusfilen til Windows som **programmer**, eller alle drivere som **system**. Hver filtype er kategorisert der den hører hjemme nå, slik det vises på kartet ved siden av.
- Kartet i **Slett** åpner mappen med filene du har listet opp, men forblir åpent selv når listen er tom igjen. Nå viser den alt igjen.
- Etter at du åpnet **Diskendringer**, førte det til at noen av fargene fra det gamle utseendet ble værende på andre sider når du valgte et annet utseende.
- På arabisk, persisk og urdu var prosentandelen i vannet på en kjøretur i **Oversikt** vanskelig å lese, spesielt der overflaten gikk gjennom bildet.
- **Diskhelse** kan nå lese data fra harddisker og SATA SSD-er i de fleste USB-kabinetter og flerports-enheter (DAS), inkludert temperatur- og SMART-verdier. For disse diskene må SpaceTide kjøres med administratorrettigheter.
- Etter en hurtigskanning tolket SpaceTide feilaktig filer og mapper i OneDrive, Dropbox og Box som koblinger. Filene ble hoppet over ved flytting til en annen stasjon, og mappene kunne ikke gis nytt navn.
- Når du slettet ett av flere navn på samme fil (harde koblinger), forsvant filstørrelsen ved neste oppdatering. Nå vises den ved navnet som står igjen.
- **Gi nytt navn** kan føre til at en fil utelates hvis navnet bare endres mellom store og små bokstaver, mens en annen fil ønsker å bruke det samme navnet.
- I filbehandleren bytter du ikke lenger aktivt panel ved å klikke på den sammenfoldede ruten **Forhåndsvisning**.
- I filbehandleren kunne bildene i en fotovegg endres til vanlige ikoner når panelet endret størrelse.
- Substantivene får nå riktig form etter tall på russisk, ukrainsk, polsk, tsjekkisk, slovakisk, serbisk, kroatisk og rumensk. På russisk står det for eksempel «3 файла» i stedet for «3 файлов».
- Når **Gjenopprett** skanner ledig plass på en stasjon, stopper ikke skanningen lenger opp ved en skadet ZIP-fil.
- Søk med **Siste 7 dager**, **Siste 30 dager** og lignende valg kunne også vise filer datert i fremtiden. Nå utelates de.
- Da du sammenlignet innholdet i to mapper, ble en fil som ikke kunne leses, markert som **Endret**. SpaceTide opplyser nå at den ikke kunne leses.
- Hvis SpaceTide ikke klarte å hente frem resultatene fra tidligere hastighetstester, startet den neste testen en ny registrering, og de tidligere resultatene gikk tapt. Nå er de lagret.
- Hvor mye lagringsplass som er igjen på en nesten full disk, kan du se i hvert tema. I de lyse temaene og i høy kontrast-temaet var bakgrunnen mørk på den valgte disken.
- Forhåndsvisningen av filbehandleren i innstillingsmenyen tilpasser seg nå smale vinduer, selv med en bred navnekolonne.

[SpaceTide](../readme/README.nb.md) · [English](../../CHANGELOG.md)
