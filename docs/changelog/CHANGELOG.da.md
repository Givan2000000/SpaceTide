# SpaceTide · Nyheder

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
  <strong>Dansk</strong> |
  <a href="CHANGELOG.nb.md">Norsk bokmål</a> |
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

### Nyt

- **Logs → Meddelelser**. De seneste 200 beskeder gemmes, indtil du lukker SpaceTide.
- **Din lagerplads over tid.** **Diskændringer** viser, hvad der blev tilføjet, og hvad der blev frigivet i hver time, dag, uge eller måned, i de farver, der svarer til de mapper, hvor det skete. **Lag** viser, hvordan hver enkelt mappe voksede eller svandt, og **Linje** viser kun den anvendte plads. Ved siden af diagrammet har de mapper, der ændrede sig mest, hver deres lille linje. Zoom ved hjælp af musehjulet, træk i markørerne, og listen og kortet viser de filer, der ligger bagved.
- **Timelige scanninger.** Under **Diskændringer** kan du bruge **Scan automatisk** til at vælge en tidsplan og se, hvornår den næste scanning finder sted. På drev, der understøtter det, læser SpaceTide kun de data, der er blevet ændret siden den seneste scanning.
- **Vælg, hvad der skal scannes efter planen**, under **Indstillinger → Planlagte scanninger**: marker de drev, du vil inkludere, tilføj mapper, og opret grupper med flere af dem, hvor hver gruppe får et navn. Hver gruppe viser, hvornår den næste scanning finder sted. Scanninger af forskellige drev køres samtidig, og kun de drev, der er i samme gruppe, venter på hinanden.
- **Ikonet viser, at en scanning er i gang.** Ved siden af uret drejer en grøn ring rundt, og knappen i proceslinjen har en grøn prik. **Indstillinger → Generelt** slår funktionen fra.
- **Advarsler om diskplads** vises nu som et kort ved siden af uret. De dukker op, når en harddisk næsten er fuld, så længe SpaceTide kører, og ikke kun efter en planlagt scanning. Et enkelt klik viser, hvad der fylder harddisken, og **Vis ikke igen for D:** stopper advarslerne for den pågældende disk. Vælg grænsen, enten som en procentdel eller i GB, og de diske, der skal overvåges, under **Indstillinger → Generelt**, eller slå advarslerne fra.
- **Et lille vindue til papirkurven.** **Tøm med SpaceTide…** i papirkurvens menu spørger og viser fremskridtet i et separat vindue, med knapperne **Pause** og **Stop**. SpaceTide åbner ikke længere dette vindue.
- **Ikonet ved uret forbliver synligt**, så længe SpaceTide kører, også mens dets vindue er åbent. Klik på det for at vende tilbage til vinduet. Skjul det ved at slå **Indstillinger → Generelt → Vis ikon i systembakken** fra.
- **Farver til hvert diagram.** Under **Indstillinger → Diagrammer** finder du nu alle diagrammer fra alle sider samlet ét sted, inklusive dem, der viser ændringer i disken, kopiering/flytning, omdøbning, gendannelse, oprydning og drevets tilstand. De tilpasser sig dit tema, og hvert enkelt diagram kan have sine egne farver. Et billede viser præcis, hvad du ændrer, og dine forudindstillede indstillinger gælder for dem alle.
- **Filhåndtering**, en ny side, hvor du kan arbejde med dine mapper: åbn så mange, som du vil, side om side, hver med sine egne faner, og kopier eller flyt filer mellem dem ved hjælp af en knap, et tastaturgenvejskommando, musen eller højreklikmenuen.
- **Nye standardindstillinger for paneler.** Gå til **Indstillinger → Filhåndtering**, og vælg separate visninger og sorteringsmuligheder for mapper og **Denne pc**. Indstil rækkefølgen og bredden af kolonner, mappevisning, skjulte elementer, størrelsesindikatorer og mere. Forhåndsvisningen tilpasses dine valg. Åbne paneler bevarer deres indstillinger.
- **Søg i filhåndteringen.** Forstørrelsesglasset i et panel eller ved at bruge **Ctrl+F** finder et navn i mappen med alt indhold, på hele drevet eller på hele computeren, mens du skriver. Det har alle de funktioner, som søgningen i **Diskforbrug** har: vejledningen, dine seneste søgninger og filtre efter type, størrelse og seneste ændring. Kopier, omdøb eller slet direkte i resultaterne. Et drev, der aldrig er blevet scannet, scannes i mellemtiden, så den næste søgning sker øjeblikkeligt.
- **Foreslå scanning.** Et kort i hjørnet foreslår en scanning, hvis der endnu ikke er blevet udført en scanning af enheden, så dine søgninger kan starte hurtigt. Scan hele computeren med et enkelt klik, vælg specifikke drev, eller fortsæt med dit arbejde. Når du lukker programmet, spørger det, om du vil se det igen.
- **Afbrudte scanninger registreres.** Hvis SpaceTide blev lukket under en scanning, vil programmet informere om dette ved næste opstart, angive hvilke drev der stadig mangler, og tilbyde at fuldføre scanningen.
- Placer panelerne, som du ønsker det. Træk et panel hen ved siden af, over eller under et andet, og se straks, hvordan de alle vil stå. Træk en fane ud, så den danner et separat panel, eller vælg et færdigt layout. SpaceTide husker panelerne, deres faner og deres størrelser.
- Træk filer fra et panel til et andet, og SpaceTide spørger, om du vil kopiere eller flytte dem. **Husk mit valg** afgør det én gang for alle, og under **Indstillinger → Filhåndtering** kan du ændre det igen.
- **Dobbeltklik eller enkeltklik.** Vælg under **Indstillinger → Filhåndtering**, hvordan mapper åbnes i filhåndteringen.
- **Visning** viser en mappe som detaljer, en simpel liste, fliser, miniaturebilleder i to størrelser eller et fotovæg, og placerer et **mappetræ** ved siden af. Tryk på **mellemrumstasten** for at få vist et stort forhåndsvisningsbillede, og naviger gennem mappen med piletasterne.
- I Filhåndteringen skal du vælge **Muligheder** → **Sortér efter**, eller højreklikke for at sortere efter navn, størrelse, seneste ændring eller type i alle visninger. Kun i **Detaljer** vises kolonneoverskrifterne.
- **Mærk** filer og mapper med farver, tilføj en note, og vælg et ikon til en mappe. Mærkningen følger med filen eller mappen, når du omdøber eller flytter den.
- **ZIP-, 7z-, RAR- og TAR-filer** åbnes som mapper. Gå ind i dem, kopier kun det, du har brug for, udpak alt til en ny mappe, eller lav en ZIP-fil med det, du har valgt. Udpakning bruger alle kernerne i din pc. En **ISO-fil** åbnes som et drev. Andre formater end ZIP kræver Windows 11 eller en opdateret version af Windows 10.
- **Fastgør** en mappe fra et panel ved hjælp af knappen for enden af mappens sti. Dine fastgjorte mapper og drev vises på én linje over panelerne, og du kan få adgang til dem med et enkelt klik. Træk de fastgjorte elementer for at ændre rækkefølgen. Tastaturgenvejene følger den nye rækkefølge.
- Klik på et **ikon**, der repræsenterer et drev, som er blevet taget ud, eller en mappe, der ikke længere findes, og SpaceTide vil fortælle dig, hvad der skete. I filhåndteringen åbnes mappen automatisk, når du tilslutter drevet igen.
- **Træk eller indsæt filer, mapper og drev på en hvilken som helst side**, og programmet udfører den relevante handling: Omdøb, kopier/flyt og slet, tilføj dem til listen, find dubletter og gendan filer, vis de største filer, filtyper og ændringer på disken, eller find det program, som en fil hører til. En mappe, der trækkes over på **Destination** i Kopier/Flyt, bliver destinationsmappen.
- **Kopierede stier fungerer på samme måde som selve filerne.** Kopier en sti i Stifreksplorer, en besked eller en tekst, og tryk på **Ctrl+V**: Diskanvendelse og filhåndtering vil blive vist der, og de andre sider vil bruge den. **Ctrl+Shift+C** kopierer stien til den åbne mappe, når intet er markeret.
- Skriv en kommando som f.eks. `cmd` eller `code .`, hvor stien angives, og den åbnes i den mappe, du har valgt.
- **SFTP- og FTP-forbindelser** åbnes i filhåndteringen. Gennemse filer, og kopier dem i begge retninger. SFTP accepterer enten en adgangskode eller en nøglefil. Hvis forbindelsen afbrydes, genopretter SpaceTide forbindelsen og fortsætter kopieringen. For at bruge andre værktøjer på serverfiler skal du først kopiere dem til en lokal mappe.
- **Fortryd går tilbage gennem de efterfølgende ændringer.** Hvis du har omdøbt eller flyttet de samme filer igen siden da, viser **Fortryd…**, hvilke af de efterfølgende handlinger der skal fortrydes først, og den fortryder dem i den korrekte rækkefølge. Den tjekker alt på forhånd og angiver, hvad der ikke kan fortrydes, og hvorfor, f.eks. en fil, der er blevet ændret, eller et drev, der ikke er tilsluttet. Intet overskrives.
- **Historik** i **Kopiér / Flyt** og **Slet** giver dig mulighed for at vende tilbage til en opgave i det samme vindue. Minimer en igangværende opgave for at starte en ny liste, og åbn den derefter igen fra historikken. **Handlingsloggen** registrerer også opgaver, der er startet andre steder.
- **Fortryd-historik** under **Indstillinger → Historik og data** gemmer så meget, som du ønsker: hver enkelt kørsel, et vilkårligt antal kørsler, eller så meget, som der er plads til i det angivne område.
- **Sammenlign** viser, hvad der adskiller to mapper fra hinanden. **Sammenlign begge mapper…** viser alle filer fra begge mapper side om side, inklusive alle undermapper, i et separat vindue.
- **Fejllog**, ud over **Handlingslog** og **Scanningshistorik**: hvad gik galt, hvilke filer var involveret, og hvorfor. Du kan søge i loggen og gemme den som en CSV-fil.
- **Vis sti ved museover:** Filer og mapper viser deres fulde sti, når du holder musen over dem. Under **Indstillinger → Størrelser og datoer** kan du i stedet få vist stien fra den åbne mappe.
- Træk og slip billeder fra en browser og vedhæftede filer fra en e-mail direkte ind i en mappe.
- **Forhåndsvisning** i filhåndteringen viser den valgte fil, dens størrelse, datoer og egenskaber. Du kan afspille musik og video eller vælge en mappe for at se et overblik over indholdet. **Mappekolonner** viser stien over fillisten. Vælg en mappe for at åbne den næste kolonne, eller en fil for at vælge den nedenfor.
- **Layout → Gem forudindstilling…** i filhåndteringen gemmer panelerne med deres mapper og faner under et navn, og et enkelt klik åbner dem igen. **Ctrl+Shift+T** genåbner de faner og paneler, du har lukket.
- **Muligheder** i hvert panel giver dig mulighed for at farvelægge filnavne efter type, tælle mappestørrelser, åbne et nyt vindue, udskrive listen eller eksportere den til CSV. **Eksportér alle…** eksporterer alle paneler samlet. Hver liste følger panelets søgning, sorteringsrækkefølge og synlige kolonner.
- **Mappeniveauer** i diskforbrug og i hvert enkelt mappehierarki: tynde linjer viser, hvilken mappe hvert element tilhører. Farvede linjer, farvetoner eller farvede navne gør det samme – vælg den løsning, du synes er nemmest at læse, under **Indstillinger → Diskforbrug**.
- Strimlen under **Diskforbrug** viser, hvilke typer filer der fylder den valgte mappe, og størrelsesindikatorerne starter ved hver enkelt mappes navn.
- **Diskforbrug** fordeler søgeresultaterne efter filtype og viser, hvor stor en del af den valgte placering de fylder. Den nederste bjælke viser det resultat, der fylder mest. Hvis alle resultater er filer, vises også den gennemsnitlige filstørrelse.
- **Åbn i Filhåndtering** og **Vis i Diskforbrug** findes i højreklikmenuen, så du kan fortsætte med en fil eller mappe på den anden side. **Værktøjer** i samme menu sender en eller flere af dem videre til funktionerne Omdøb, Dubletter, Kopier/Flyt, Slet og Gendan.
- **Kopier, flyt og indsæt i filhåndteringen**, som kører på SpaceTides egen platform – den samme som i Kopier/Flyt.
- **Ny** i filhåndteringen giver dig mulighed for at oprette en mappe, en tekstfil eller en fil af enhver type, som dine programmer tilbyder i Windows, f.eks. et Word-dokument.
- **Sæt et skærmbillede ind** ved hjælp af **Ctrl+V**, og filhåndteringen opretter et billede af det. Funktionen **Sæt ind** findes i højreklikmenuen, og det, du har sat ind, er markeret.
- **Slet** spørger én gang, lige der hvor du er: **Papirkurv** eller **Slet permanent**. Under **Metode** kan du vælge at filerne først overskrives.
- I Filhåndteringen viser oversigten det aktive panel. Hvis der er tre eller flere paneler, skal du markere afkrydsningsfelterne ud for deres faner eller **Ctrl+klikke** på deres overskrifter for at vælge paneler til **Byt om**, **Samme mappe** og **Sammenlign**.
- Hver fane husker sin egen visning af **Denne pc**. Søg kun i den aktuelle mappe, filtrer efter en eller flere farver, eller højreklik på en fil for at oprette en genvej til Windows.
- **Kun én farve ad gangen.** Peg på en farve i forklaringen til et diagram eller et kort, og kun de filer med den pågældende farve vil forblive fremhævede. Klik på den for at beholde denne indstilling, og klik igen for at se alle filer.
- Arranger siderne i den rækkefølge, du ønsker: træk deres navne op til toppen, eller højreklik på en side.
- **Visning → Nulstil alle layout…** gendanner rækkefølgen, størrelsen og synligheden af sektionerne i hele appen. Åbne faner og deres mapper forbliver på deres plads.
- **Indstillinger** har nu fire grupper med to nye sider. **Tastatur** viser de almindelige taster på et billede af et tastatur, og **Stifinder** indeholder alt, hvad SpaceTide kan gøre der.
- Under **Om** åbner **Nyheder** udgivelsesnoterne på appens sprog. **Del med en ven** kopierer en kort besked med et link til SpaceTide. Du kan også give drikkepenge.
- Under opsætningen kan du tilføje **SpaceTide…** til højreklikmenuen i Stifinder. Afkrydsningsfeltet er som standard ikke markeret.
- **12 yderligere sprog**, i alt 37: bulgarsk, kinesisk (traditionel), kroatisk, dansk, finsk, græsk, hebraisk, ungarsk, norsk, rumænsk, serbisk og slovakisk. Engelsk fra Storbritannien og Canada, fransk fra Canada og portugisisk fra Portugal har hver deres egne udtryk, hvor folk der taler det på en anden måde. SpaceTide starter på det sprog, som dit Windows-system er indstillet til, og under **Indstillinger → Generelt** finder du dem alle.
- **Linux (WSL)** har sin egen gruppe i lokalitetsvælgeren. Du kan scanne kørende distributioner og monterede partitioner, finde dubletter og kopiere filer ud. Filhåndtering viser aktive Linux-placeringer på en særskilt liste. En scanning af **Denne pc** omfatter kun Windows-drev.
- Start en Linux-distribution under **Oversigt**, når du har brug for den. SpaceTide holder den tilgængelig efter scanningen. Når du afslutter programmet, spørger det, før det stopper en distribution, det selv har startet. Du kan også afmontere en bekræftet partition under /mnt/wsl/ uden at frakoble disken.
- **Dubletter i Google Drive** findes uden at downloade dine filer. SpaceTide sammenligner de kontrolsummer, som Google Drive til desktop allerede har på din pc, og beder ikke om et kodeord. Du kan søge i den sammen med dine andre drev.
- **Dubletter i OneDrive, Dropbox og Box:** Filerne på din pc sammenlignes på samme måde som alle andre filer. Filer, der kun findes i skyen, downloades aldrig, og SpaceTide viser, hvor mange der blev udeladt. Den fortæller dig også, hvornår de kopier, du sletter, også forsvinder fra skyen.
- **Oprydningslister** i Oprydning: aktiver winapp2.ini, en liste over de filer, som mere end 2.000 programmer efterlader, og SpaceTide viser, hvad programmet finder på din pc. winapp3.ini er beregnet til eksperter og indeholder en advarsel. Intet markeres automatisk for dig, **Vis reglen** viser, hvor hver enkelt fil stammer fra, og listerne opdateres uden at kræve en ny version af SpaceTide. Mange tak til [Winapp2](https://github.com/MoscaDotTo/Winapp2).
- De samme lister kan rydde op i **registreringsposter**, f.eks. nyligt åbnede filer. Det er et valg i sig selv. SpaceTide gemmer først en sikkerhedskopi, og når filen åbnes, gendannes alt.
- **En grundig hastighedstest** i **Drevtilstand**. Vælg, hvad der skal testes, hvor stor filen er, og hvor ofte hver test skal udføres. Den indeholder både store og små datablokke, enten én ad gangen eller flere på én gang, med både læse- og skriveoperationer, og 16 tråde til NVMe SSD’er. Se resultaterne som MB/s, GB/s, blokke pr. sekund eller svartid. SpaceTide angiver, om resultaterne er normale for denne type drev, og markerer dem, der er lavere end forventet.
- **Alle hastighedstests gemmes.** Et diagram viser alle testresultater for enheden, så du straks kan se, om den er blevet langsommere. Klik på et resultat for at se alle detaljer, og **Kopiér resultater** indsætter dem i en besked.
- **Hen over hele disken** læser programmet data fra en harddisk fra start til slut og viser, hvor hurtigt det kan læse data forskellige steder. Et sted, hvor der opstår problemer med at læse data, vil fremstå tydeligt.
- **Hvad Windows fandt på et drev.** **Drevtilstand** viser, hvornår Windows sidst har kontrolleret et drev for fejl (chkdsk), hvordan det gik, og hvornår der sidst blev foretaget en reparation, samt hele rapporten. SpaceTide skal køres med administratorrettigheder.
- **Hvornår vil drevet være fyldt op?** **Diskændringer** viser, hvor meget af den tilgængelige plads der er brugt, og anslår, hvornår drevet vil være fyldt op, hvis udviklingen fortsætter i samme tempo som de seneste uger.
- **Marker et helt afsnit** i Rengøring ved at bruge afkrydsningsfeltet ud for navnet eller ved at højreklikke, og skriv derefter navnet i **Filtrér efter navn**, så du kun ser det pågældende afsnit.

### Ændringer

- **Explore hedder nu Diskforbrug**, fordi det er formålet: det viser, hvad der fylder dine drev. Alle dets diagrammer, lister, søgefunktioner, filtre og fastgjorte elementer er stadig tilgængelige. Øverst vises **Oversigt**, **Diskforbrug** og **Filhåndtering**, efterfulgt af de andre visninger af dine scanninger og derefter værktøjerne.
- Diskforbrug viser som udgangspunkt fem kolonner. Der vises ikke længere ekstra kolonner, når du gør listen bredere.
- Indstil mappefarver efter anvendt plads eller antal filer. Du kan også vælge en farve til hver filtype eller bruge én farve til alle mapper.
- Højreklikmenuen i **Diskforbrug** er blevet kortere. **Åbn i Filhåndtering** er øverst, og det, der ikke længere er med, findes nu i denne menu.
- **SpaceTide er nu open source**, og udgives under GNU General Public License (GPL-3.0). Du må bruge, læse, bygge, ændre og dele det. Enhver, der videregiver det, skal tilbyde kildekoden under den samme licens. Tidligere versioner beholder den licens, de oprindeligt blev udgivet med.
- Filer, du kopierer eller trækker ind i **Diskforbrug** og **Filhåndtering**, kopieres nu af selve SpaceTide og vises i **Opgaver**, hvor du kan sætte dem på pause, stoppe dem og kontrollere dem. For kopi-vinduet i Filhåndtering, som før, skal du aktivere **Brug også dette vindue i SpaceTide** under **Indstillinger → Stifinder**.
- Når du trækker filer over til **Diskforbrug** eller **Filhåndtering** og slipper dem med højre museknap, bliver du spurgt, om du vil kopiere eller flytte dem.
- **Visning → Tilpas layout** fungerer afhængigt af, hvor du bevæger musen: Hvis du bevæger musen nedad, placeres et element nederst, hvis du bevæger den opad, placeres det øverst, og hvis du bevæger den hen over et andet element, bytter de to elementer plads. Det fungerer også, selvom du bevæger musen ud over siden.
- **Tilføj filer eller mapper…** åbner direkte i filvælgeren til omdøbning, kopiering/flytning og sletning. Naviger ved hjælp af stien øverst i listen, og bevar dine valg undervejs.
- **Diskændringer**, tidligere kaldet Ændringer, viser nu filnavnene. Den viser alt, der er nyt, er blevet større, mindre eller er blevet slettet mellem to scanninger, helt ned til den mindste fil, og hvornår det blev fundet. Den første scanning med denne version starter listen over filer. Før det var det kun mapper på 1 MB eller mere, der blev registreret. **Senest skrevne data** viser også filnavne.
- **Planlagte scanninger gemmer en oversigt over alle dine ændringer over tid**, og det er det, som siden i **Indstillinger** nu starter med at vise. Den viser, hvordan sådan en oversigt ser ud, en knap åbner **Diskændringer**, og hvad scanningerne skal gøre for at køre automatisk, står der: systembakken og start sammen med Windows. Efter den første scanning af en disk tilbyder **Diskændringer** at konfigurere dem.
- **Udfør en fuld scanning af kun én mappe.** Pilknappen ved siden af **Opdater** scanner alt indhold i den åbne mappe igen, eller hele drevet, hvis du ønsker det. Det tager længere tid end en almindelig opdatering, som kun scanner det, der er blevet ændret, og det fremgår af menuen. **Ctrl+F5** udfører handlingen for den åbne mappe. I **Filhåndtering** har hvert panel sin egen pilknap. Den samme kommando findes ikke længere i menuerne på de enkelte sider.
- **Tømning af papirkurven** går meget hurtigere på NTFS-drev, og der vises en statuslinje, der angiver, hvor langt processen er, med knapperne **Pause** og **Stop**. Når du har flyttet noget til papirkurven ved at bruge **Slet**, er knappen **Tøm papirkurven…** placeret lige ved siden af knappen **Fortryd**, så du kan frigøre plads uden at åbne programmet til oprydning.
- **Handlingsloggen** viser nu alle ændringer, som SpaceTide foretager på dine drev, inklusive nye mapper, komprimerede filer og afinstallerede programmer. Når du tømmer papirkurven, får du at vide, hvor mange elementer der blev slettet, og hvor meget plads de optog. En proces, som du stoppede, eller som efterlod noget, viser, hvad der blev gjort, og hvad der ikke blev gjort.
- **Scanningshistorikken** og scanningsvarighederne viser, hvilken disk der blev læst med **Hurtig scanning**, og hvilken med **Standardscanning**, samt hvorfor.
- **Mappelisten i sektionen "Diskbrug" har de samme farver som diagrammet ved siden af**, så du straks kan se, hvilken mappe der svarer til hvilken del af diagrammet.
- En disk, der næsten er fyldt, vises nu med en ravgul farve overalt – i **Oversigten**, under **Diskforbrug** og i listerne – og ikke kun på enkelte steder.
- **Drevtilstand** viser temperatur, slitage og andre målinger på en skala, så du kan se, hvad der er normalt, og hvor langt værdierne er fra grænseværdien. SMART-listen angiver grænseværdien for hver værdi og viser, hvornår en værdi begyndte at stige. **Hvad der ville hjælpe** angiver, hvornår et langsomt drev er ved at være næsten fyldt.
- **Filhåndtering** viser, hvor meget plads hver fil og mappe optager, ved hjælp af en bjælke bag hver række. Under **Muligheder → Størrelsesbjælker** kan du slå dem fra.
- Det aktive **filhåndteringspanel** har en tynd omkreds. Brug dets egne **muligheder** i menuen til at ændre visningen, kolonnerne og mappebrowseren uden at ændre de andre paneler.
- **Kopiér / Flyt** viser, hvor meget der ikke kan være, når destinationsmappen er for lille, og **Se hvad der fylder C:** åbner det drev i **Diskforbrug**.
- Vælg et sæt i **Dubletter**, og kortet viser alle dets kopier på én gang. Hvis nogle af dem ligger i en mappe, som kortet ikke viser, angiver det, hvor de befinder sig.
- Sidefilen og filen til dvaletilstand vises ikke længere på kortet i **Diskændringer**. En enkelt afkrydsningsboks kan bruges til at få dem vist igen, og listen indeholder altid disse filer.
- **Oprydning** flytter de elementer, der ikke indeholder noget, der skal ryddes op i, til **Allerede rent** nederst på listen og viser, hvor meget plads der er ledig på drevet nu og efterfølgende.
- **Omdøb** viser øverst, hvor mange navne der ændres, hvor mange der forbliver uændrede, og hvorfor.
- De små diagrammer ved siden af listerne har de samme farver som filtyperne, og de er lettere at aflæse.
- Klik på en række i **Slet**, **Filtyper** eller **Oprydning**, og kortet viser, hvor den befinder sig, ligesom det gør med de andre lister.
- **Oversigt** har nu knapper, hvor der før kun var en streg: **Mål nu** for at se, hvor meget plads Oprydning kan frigøre, **Søg nu** efter dubletter og **Planlagte scanninger…** for at se, hvad der er ændret i løbet af de seneste 30 dage.
- **Dubletter** viser, hvor mange kopier et sæt indeholder, og hvilken type fil det er, i stedet for kun at vise navnet på én af dem. Kopierne nedenfor viser deres fulde sti, som før.
- I **Dubletter** og **Genskab** vises resultater og filhandlinger sammen. Du kan scanne de samme placeringer igen. Før du skifter placering, spørger SpaceTide, om du vil rydde resultaterne og markeringerne. Vælg **Annuller** for at beholde dem.
- I **Genskab** giver **Pause** dig mulighed for at fortsætte den samme scanning. **Stop** afslutter scanningen og gemmer det, der er fundet indtil videre. Du kan minimere **Gennemsøgte drev**, mens programmet arbejder.
- Stripsen under **Største filer** og **Filtyper** viser, hvad der er på listen, når intet er markeret.
- Linjen nederst i vinduet er kortere. **Logfiler** åbner den senest anvendte logfil og tæller nye fejl, og et skjold symboliserer administratorrettigheder.
- Kortet i **Diskændringer** viser præcis, hvad der er blevet ændret. Jo større feltet er, desto større er ændringen. Klik på et felt for at finde det i listen.
- **Største filer** og **Filtyper** kan nu søges fuldt ud, ligesom i **Diskforbrug**: efter navn, størrelse, type, seneste ændring og mere til, med vejledning og dine seneste søgninger. Skriv `size:>1gb` eller klik på **Over 1 GB** under **Filtre** for kun at se filer, der er større end 1 GB.
- **Guiden** åbnes ved siden af søgefeltet. Klik tilbage i feltet for at vende tilbage til de seneste søgninger og forslag, selvom der allerede er indtastet en forespørgsel. **Guiden til omdøbning** åbnes ved siden af reglerne.
- **Fundet** og et forstørrelsesglas viser de fundne søgeresultater. **Filtreret** og en tragt indikerer, hvornår du har indsnævret en eksisterende liste. Søgeresultaterne viser den forløbne tid nederst til højre, mens antal og størrelser vises til venstre.
- Tøm søgefeltet for at se dine seneste søgninger og genveje til filtyper, -størrelser og -datoer. For at skjule disse forslag kan du lukke dem og vælge **Vis ikke igen**, eller slå **Søgeforslag** fra under **Indstillinger → Layout**.
- **Dubletter** viser resultaterne meget hurtigere. På en harddisk vises alle sæt af store filer efter få sekunder i stedet for flere minutter, og SpaceTide fortsætter med at sammenligne dem fuldt ud, mens du ser på. Hvis **Mindste fil → Sammenlign hele indholdet** er slået fra, afsluttes søgningen her. En kopi sammenlignes stadig fuldt ud, før den slettes.
- Vinduet forbliver hurtigt, mens **Dubletter** søger igennem hele drevet, uanset hvor mange kopier det finder, og listen bevarer den position, du er på, efterhånden som der dukker flere op.
- Den **mindste fil** i kategorien "Dubletter" har **alle størrelser**, også for de mindste filer.
- Søgningen efter dubletter springer nu også filer over, som ikke er blevet ændret, og dette gælder for alle NTFS-drev.
- Det går hurtigere at slette en mappe permanent, hvis alt indhold i mappen er placeret under én enkelt overordnet mappe, f.eks. et udpaket projekt. Hver fil kontrolleres stadig, før den slettes.
- **Genskab** finder musik- og GZIP-filer hurtigere i den ledige plads på en harddisk. Tidligere læste programmet hver fil to gange: først for at finde slutningen af filen og derefter for at kontrollere den.
- Søgningen efter dubletter som administrator er nu lige så hurtig som før. For mange filer brugte den en læsemetode, der var langsommere på de fleste computere.
- **SpaceTide åbner hurtigere** og kræver mindre hukommelse. Vinduet og din seneste scanning vises hurtigere, også når du åbner en mappe med det fra Stifinder.
- Siden for **Kopiér / Flyt** reagerer hurtigere på computere uden et grafikkort og via Remote Desktop.
- **Gemte scanninger og fortrydelseshandlinger** optager mindre plads på din computer og åbnes lige så hurtigt som før.
- **Store scanninger** belaster din computer mindre. Når du sletter, omdøber eller flytter flere ting efter hinanden, gemmer SpaceTide scanningen én gang, når du holder en pause, i stedet for efter hver enkelt handling. Lange lister med mange valgte filer reagerer hurtigere og kræver mindre hukommelse.
- Når du søger i **Tilføj filer eller mapper…** og i de vinduer, hvor du vælger drev og mapper, bruges dine gemte søgninger nu også, så resultaterne vises med det samme, hvor SpaceTide tidligere skulle gennemgå hele drevet.
- **Hele drev i funktionen Omdøb** tælles nu på én gang fra din seneste scanning, også selvom der er millioner af filer. Tidligere læste SpaceTide hver enkelt mappe på drevet igen og startede forfra, hver gang du valgte eller fjernede markeringen fra et andet drev. **Tilføj** læser kun det, der har ændret sig siden scanningen.
- En søgning finder en fil, som har flere navne (hårde links) under hvert af dem. Dens størrelse tælles stadig kun én gang, og dens andre navne angiver, at den er **delt**.
- Beskeder, der tidligere var afkortede eller tekniske, er nu hele sætninger formuleret i et almindeligt sprog, f.eks. "Der blev udført en fuld scanning, fordi den mængde plads, der blev brugt på drevet, ændrede sig mere end forventet." I hver liste står årsagen til, at noget ikke blev kopieret, flyttet, slettet eller gendannet, lige under navnet.
- Når en ny version udgives, åbnes kortet automatisk, mens du er i SpaceTide. Indtil nu har der kun været knappen **Opdater**.
- **SpaceTide Free** fjerner begrænsningerne på 100 filer og 10 GB. Kopier, flyt, ryd op og komprimer filer uden disse begrænsninger. Planlagte scanninger og historik over ændringer på disken er også gratis. Du kan omdøbe enkelte elementer, gendanne filer fra papirkurven, finde dubletter og få et forhåndsvisning af filer, der kan gendannes.
- Den **betalte version** tilføjer masseomdøbning, mulighed for at gemme filer gendannet efter permanent sletning, fjernelse af ekstra kopier i dubletsæt eller erstatning med hårde links, integration med Sæt ind i Stifinder, en kommando i Papirkurvens menu, advarsler om lav diskplads, eksport og kommandolinjen.
- Når du opgraderer fra **SpaceTide Free**, venter programmet på, at du vælger, om SpaceTide skal håndtere kopierede elementer i Stifinder.

### Rettelser

- En kopi til et drev, som du kan frakoble, er først fuldført, når alle filer er overført. Små filer på USB-drev og kopier til eksterne drev via Thunderbolt, eSATA eller FireWire kan stadig være i gang, selvom SpaceTide angiver, at processen er færdig. **Vent, til hver kopi er på drevet** i **Indstillinger → Kopiér / Flyt** venter nu også på små filer.
- En færdiggjort kopi kan fremstå som en ny opgave, der aldrig er blevet påbegyndt. **Historik** adskiller nu den færdiggjorte opgave fra den næste tomme liste.
- I **Handlingslog** forsvinder **Fortryd** nu, når det er bekræftet, at elementet ikke længere er i papirkurven.
- Hvis du skifter drev i **Genskab**, kan resultaterne fra det forrige drev forblive synlige på skærmen, og funktionen **Søg i ledig plads** vil muligvis ikke være tilgængelig. Denne indstilling følger nu det valgte drev under **Permanent slettet**.
- Visningen af papirkurven viser ikke længere de knapper, der bruges til at søge efter permanent slettede filer.
- En søgning med kun én operator som `video:` kunne vises som et filter uden angivelse af søgetiden. Nu vises både **Fundet** og tidsmåleren.
- WSL-placeringer kunne tidligere vises som kopidestinationer. SpaceTide behandler dem nu som skrivebeskyttede, også i forbindelse med omdøbning, sletning, flytning og fjernelse af dubletter.
- Hvis du ændrer indstillingen fra **Efter mappeniveau** i indstillingsmenuen, kan det betyde, at den nederste del af siden ikke længere vises. Rullepositionen justeres nu, når farverne for de forskellige niveauer forsvinder.
- Efter **Pause** fortsatte antallet af ekstra eksemplarer med at stige i et stykke tid.
- Efter en søgning efter dubletter kan listen starte midt på, og hvis der er mange farvede filer, kan nøglen under oversigten udelade den mest almindelige type.
- Når kopiering eller flytning kræver administratorrettigheder, beder SpaceTide om dem og udfører selv opgaven. Tidligere blev opgaven overladt til Stifinder, eller du blev tilbudt at genstarte. Det gælder nu ved indsætning i Stifinder, **Filhåndtering** og **Diskforbrug** samt under **Kopiér / Flyt**, også når kun nogle filer kræver rettighederne. På samme måde kan du oprette en mappe, indsætte et billede eller pakke filer ud i en mappe som Program Files. Når du klippede en beskyttet fil, blev originalen tidligere liggende med en forkert forklaring.
- Efter at SpaceTide selv havde foretaget ændringer, f.eks. slettet filer eller tømt papirkurven, kunne den næste **opdatering** læse hele drevet igen. På en stor harddisk tog det omkring et halvt minut. Nu læser den kun de ændrede data, som den også gør på andre tidspunkter, selv når du lukker SpaceTide efter ændringen og starter det igen.
- En søgning med et regulært udtryk kan resultere i beskeden "Mønsteret tager for lang tid at behandle for visse navne", især når navne er meget lange, som det ofte er tilfældet i Windows-mapper. Sådanne navne søges nu på samme måde som alle andre, og processen er flere gange hurtigere.
- Det kan tage flere minutter at flytte tusindvis af enkelte filer til en anden mappe på samme drev. Nu tager det kun få sekunder, og funktionen **Fortryd** for en sådan flytning er dobbelt så hurtig.
- Umiddelbart efter kopiering, oprettelse af en mappe eller permanent sletning kunne **Ctrl+Z** fortryde en tidligere handling, f.eks. en flytning. Nu gælder genvejen kun den seneste handling, hvis den kan fortrydes. Knappen **Fortryd** er stadig tilgængelig for det tidligere trin.
- En harddisk kan scannes to gange på samme tid, f.eks. ved hjælp af **Opdater** eller en knap i **Oversigt**, mens en scanning er i gang. Nu læses hver harddisk én gang ad gangen. De andre springes over eller venter på, at den aktuelle harddisk er færdig.
- **Diskændringer** blev ikke registreret ved hver eneste opdatering. Nu tæller hver enkelt scanning og opdatering – uanset om det er en enkelt disk, en mappe eller flere sammen – og du kan sammenligne to af dem.
- En planlagt scanning af en enkelt disk nåede ikke frem til **Denne pc** eller en anden gruppe, som disken tilhører, så **Diskændringer** viste ingen nye oplysninger. Den er nu automatisk opdateret, også mens du ser på den, og efter en genstart.
- En inaktiv harddisk eller et virtuelt drev kan mangle i en åben liste. Listen kontrollerer nu, om der findes drevbogstaver, som vises uden at udløse en Windows-meddelelse. **Opdater** eller tryk på **F5** for at opdatere listen over drev uden at miste dine valg.
- Nu hvor alle drev er tilføjet til planen, læser SpaceTide hvert drev to gange, og du kan også scanne dem sammen, f.eks. ved hjælp af **Denne pc**. Hvert drev læses nu én gang.
- Advarslerne om, at en harddisk er ved at være fyldt, gælder nu også for harddiske, der scannes samtidigt.
- Planlagte scanninger, hvor vinduet var lukket, tog meget længere tid end med vinduet åbent, og belastede processoren. Nu er de flere gange hurtigere og forstyrrer stadig ikke det, du er i gang med.
- **Planlagte scanninger** viste de næste tre tidspunkter, selvom der ikke var valgt noget drev. Nu viser den, hvad der mangler.
- **Oversigt** viste, at alle drev i en gruppe blev scannet, når et af dem blev det. Hvert drev har nu sin egen tidsstempel.
- En scanning af flere drev blev kaldt **Standardscanning** i **Scanningshistorik**, så snart et af dem blev læst på den måde, f.eks. Google Drive. Nu står der **Hurtig- og standardscanning**.
- Et drev, der først blev scannet uden administratorrettigheder, fortsatte med at bruge den langsommere standardscanning ved hver opdatering, selv efter at SpaceTide senere blev kørt med administratorrettigheder. Den næste opdatering skifter nu til hurtigscanning og fortsætter med denne. **Scanningshistorikken** viser, hvorfor en scanning var en standardscanning.
- SpaceTide kunne lukke af sig selv, når vinduet ændrede størrelse, mens **Oprydning** var i gang med at måle et element igen.
- SpaceTide forblev åben og viste en fejlmeddelelse, når Windows loggede brugeren ud, eller når der blev installeret en opdatering, samtidig med at den spurgte, hvad der skulle ske, når programmet lukkedes.
- Når du indsatte noget flere gange i Stifinder, kunne en hurtig indsættelse mangle i listen over overførte elementer og have sit eget vindue.
- To opdateringer uden at genstarte Windows imellem kan få en ældre funktion til kopiering i Stifinder til at fungere igen ved næste genstart. Opsætningen forhindrer dette nu.
- SpaceTide startede oprindeligt på engelsk, selvom du havde valgt et andet sprog under installationen. Nu åbner det i det sprog, du har valgt.
- **Filtyper** kategoriserede sidefilen og dvalefilen i Windows som **Programmer**, eller alle drivere som **System**. Hver filtype er talt op, hvor den hører til nu, som det fremgår af kortet ved siden af.
- Kortet i **Slet** åbner mappen med de filer, du har vist, men forbliver åben, selv når listen er tom igen. Nu viser den alle filer igen.
- Efter at du havde åbnet **Diskændringer**, efterlod valget af et andet udseende nogle af farverne fra det gamle udseende på de andre sider.
- På arabisk, persisk og urdu var procenttallet i vandet på en rute, der vises i **Oversigten**, svært at læse, især hvor overfladen løber igennem den.
- **Drevtilstand** kan nu aflæse data fra både traditionelle harddiske og SATA SSD’er i de fleste USB-kabinetter og multi-bay-enheder (DAS), inklusive temperatur- og SMART-værdier. For disse drev skal SpaceTide køres med administratorrettigheder.
- Efter en hurtig scanning forvekslede SpaceTide filer og mapper i OneDrive, Dropbox og Box med links. Filerne blev sprunget over ved flytning til et andet drev, og mapperne kunne ikke omdøbes.
- Da du slettede ét filnavn fra en fil, der har flere (hårde links), mistede den efterfølgende opdatering fuldstændig informationen om filstørrelsen. Det resterende filnavn indeholder nu disse oplysninger.
- Funktionen **Omdøb** kan udelade en fil, hvis navn kun ændres mellem store og små bogstaver, når en anden fil ønsker at have det samme navn.
- I filhåndteringen skifter det aktive panel ikke længere, når du klikker på det sammenfoldede panel **Forhåndsvisning**.
- I Filhåndteringen kunne billederne i et fotovæg-album blive til almindelige ikoner, når panelet ændrede størrelse.
- Tal læses korrekt på russisk, ukrainsk, polsk, tjekkisk, slovakisk, serbisk, kroatisk og rumænsk nu, f.eks. "3 файла" i stedet for "3 файлов".
- Når **Genskab** søger i ledig plads på et drev, går søgningen ikke længere i stå ved en beskadiget ZIP-fil.
- I en søgning viser **seneste 7 dage** og **seneste 30 dage** nu også filer med en dato, der ligger i fremtiden. Disse filer er blevet fjernet.
- Da du sammenlignede indholdet af to mapper, blev en fil, som ikke kunne læses, angivet som **Ændret**. SpaceTide oplyser nu, at den ikke kunne læses.
- Hvis SpaceTide i et kort øjeblik ikke kunne aflæse sine data fra tidligere hastighedstests, ville den næste test starte en ny registrering, og de tidligere resultater ville gå tabt. Nu gemmes de.
- Hvor meget plads der er tilbage på en næsten fyldt disk, kan ses i alle temaer. I de lyse temaer og i høj kontrast-tilstanden var baggrunden mørk på den valgte disk.
- Filhåndteringens forhåndsvisning i Indstillinger tilpasser sig nu smalle vinduer, selvom navnekolonnen er bred.

[SpaceTide](../readme/README.da.md) · [English](../../CHANGELOG.md)
