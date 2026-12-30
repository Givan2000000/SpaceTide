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
  <strong>Svenska</strong> |
  <a href="CHANGELOG.da.md">Dansk</a> |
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

### Nytt

- **Loggar → Aviseringar**. De senaste 200 meddelandena sparas tills du stänger SpaceTide.
- **Din lagring över tid.** **Diskändringar** visar vad som lades till och vad som frigjordes under varje timme, dag, vecka eller månad, med de färger som motsvarar mapparna där det skedde. **Lager** visar hur varje mapp växte eller minskade, och **Linje** visar endast den använda lagringsutrymmet. Bredvid diagrammet har de mappar som ändrades mest en liten linje vardera. Zooma med musens scrollhjul, dra i markörerna, så visas filerna bakom dem i listan och på kartan.
- **Timvisa genomsökningar.** I **Diskändringar** använder du **Skanna automatiskt** för att välja ett schema och se när nästa genomsökning är planerad. På enheter som stöder det läser SpaceTide bara de data som har ändrats sedan den senaste genomsökningen.
- **Välj vad som ska genomsökas enligt schemat** under **Inställningar → Schemalagda skanningar**: markera de enheter du vill genomsöka, lägg till mappar och dela in flera av dem i grupper med ett namn. Varje grupp visar när nästa genomsökning är planerad. Genomsökningar av olika enheter körs samtidigt, och endast de som gäller samma enhet väntar på varandra.
- **Ikonen visar att en genomsökning pågår.** Bredvid klockan roterar en grön cirkel, och knappen i aktivitetsfältet har en grön prick. **Inställningar → Allmänt** används för att stänga av funktionen.
- **Varningar om diskutrymme** visas nu som ett kort bredvid klockan. De dyker upp när en enhet nästan är full, så länge SpaceTide körs, och inte bara efter en schemalagd genomsökning. Ett klick visar vad som fyller enheten, och **Visa inte igen för D:** avslutar varningarna för den enheten. Välj gränsen, antingen som en andel eller i GB, och vilka enheter som ska övervakas under **Inställningar → Allmänt**, eller stäng av varningarna helt.
- **Ett litet fönster för Papperskorgen.** Välj **Töm Papperskorgen med SpaceTide…** i Papperskorgens meny. Du får bekräfta tömningen och se förloppet i ett eget fönster med knapparna **Pausa** och **Stoppa**. Huvudfönstret i SpaceTide öppnas inte längre för detta.
- **Ikonen bredvid klockan visas** så länge SpaceTide är igång, även när programmets fönster är öppet. Klicka på den för att återgå till fönstret. **Inställningar → Allmänt → Visa ikon i aktivitetsfältet** döljer den.
- **Färger för varje diagram.** Under **Inställningar → Diagram** hittar du nu alla diagram från alla sidor på ett och samma ställe, inklusive de som visar ändringar i disken, kopiering/flyttning, namnändring, återställning, rensning och enhetens status. De anpassas efter ditt valda tema, och varje diagram kan ha sina egna färger. En bild visar exakt vad du ändrar, och dina förinställningar fungerar för alla diagram.
- **Filhanterare**, en ny sida där du kan arbeta med dina mappar: öppna så många du vill bredvid varandra, var och en med egna flikar, och kopiera eller flytta filer mellan dem med en knapp, ett tangenttryck, musen eller genom att högerklicka.
- **Nya standardinställningar för panelen.** Gå till **Inställningar → Filhanterare** och välj separata vyer och sorteringsalternativ för mappar och **Den här datorn**. Ange kolumnordning och bredd, mappnavigering, dolda objekt, storleksindikatorer med mera. Förhandsvisningen anpassas efter dina val. Öppna paneler behåller sina inställningar.
- **Sök i filhanteraren.** Förstoringsglaset i en panel eller med **Ctrl+F** hittar ett namn i mappen, inklusive allt innehåll, på hela enheten eller på hela datorn, medan du skriver. Det har alla funktioner som sökningen i **Diskanvändning** har: vägledningen, dina senaste sökningar och filter baserade på typ, storlek och senaste ändring. Kopiera, döp om eller ta bort filer direkt i sökresultaten. Under tiden som du söker genomsöks även enheter som tidigare inte har skannats, vilket gör att nästa sökning går snabbare.
- **Förslag om genomsökning.** Ett kort i hörnet föreslår en genomsökning när en enhet ännu inte har genomsökts, så dina sökningar blir snabba från början. Genomsök hela datorn med ett enda klick, välj specifika enheter eller fortsätt arbeta. När du stänger programmet frågar det om du vill visa det igen.
- **Avbrutna genomsökningar upptäcks.** Om SpaceTide stängdes under en genomsökning visas detta vid nästa start, och programmet visar vilka enheter som fortfarande saknas samt erbjuder sig att slutföra genomsökningen.
- Placera ut panelerna som du vill. Dra en panel bredvid, ovanför eller under en annan och se direkt hur alla kommer att se ut tillsammans. Dra ut en flik för att skapa en egen panel, eller välj ett fördefinierat layoutalternativ. SpaceTide kommer ihåg panelerna, deras flikar och deras storlekar.
- Dra filer från en panel till en annan, så frågar SpaceTide om du vill kopiera eller flytta dem. Om du väljer **Kom ihåg mitt val** sparas inställningen permanent, och du kan ändra den igen under **Inställningar → Filhanterare**.
- **Dubbelklicka eller enkelklicka.** Välj i **Inställningar → Filhanterare** hur mappar ska öppnas i filhanteraren.
- I **Vyn** visas en mapp med detaljerad information, som en enkel lista, i form av rutor, miniatyrbilder i två storlekar eller som en fotovägg, och ett **mappträd** visas bredvid. Tryck på **mellanslagstangenten** för en större förhandsvisning och bläddra genom mappen med piltangenterna.
- I filhanteraren väljer du **Alternativ** → **Sortera efter** eller högerklickar för att sortera efter namn, storlek, senaste ändring eller typ i valfri vy. Endast i vyn **Information** visas kolumnrubriker.
- **Märk** filer och mappar med färger, lägg till en anteckning och välj en ikon för en mapp. Etiketterna följer med filen eller mappen när du döper om den eller flyttar den.
- **ZIP-, 7z-, RAR- och TAR-filer** öppnas som mappar. Titta inuti, kopiera bara det du behöver, packa upp allt till en ny mapp eller skapa en ZIP-fil med det du har valt. Uppackningen använder alla processorkärnor i din dator. En **ISO-fil** öppnas som en enhet. För andra filformat än ZIP krävs Windows 11 eller en uppdaterad version av Windows 10.
- **Fäst** en mapp från en panel genom att använda knappen längst ned i mappens sökväg. Dina fästa mappar och enheter visas på en och samma rad ovanför panelerna, och du når dem med ett enda klick. Dra de fästa objekten för att ändra ordningen. Kortkommandona följer den nya ordningen.
- Klicka på en **ikon** för en enhet som är urkopplad eller vars mapp inte längre finns, så berättar SpaceTide vad som hände. I filhanteraren öppnas mappen automatiskt när du ansluter enheten igen.
- **Dra och släpp filer, mappar och enheter på valfri sida**, så utför programmet lämpliga åtgärder: döp om, kopiera/flytta och ta bort, lägg till dem i listan, sök efter dubbletter och återställ, visa de största filerna, filtyperna och ändringar på enheten, eller hitta den app som en fil tillhör. En mapp som du drar och släpper på **Mål** i Kopiera/Flytta blir destinationsmappen.
- **Kopierade sökvägar fungerar på samma sätt som filerna själva.** Kopiera en sökväg i Utforskaren, ett meddelande eller en text och tryck på **Ctrl+V**: Diskhanteringen och filhanteraren kommer då att använda den sökvägen, och de andra sidorna gör likadant. **Ctrl+Shift+C** kopierar sökvägen till den öppna mappen när inget är markerat.
- Skriv ett kommando som t.ex. `cmd` eller `code .`, och ange sökvägen, så startar programmet i den öppna mappen.
- **SFTP- och FTP-anslutningar** öppnas i filhanteraren. Bläddra bland filer och kopiera dem i valfri riktning. SFTP accepterar ett lösenord eller en nyckelfil. Om anslutningen bryts återansluter SpaceTide och fortsätter kopieringen. För att använda andra verktyg på serverfiler, kopiera dem först till en lokal mapp.
- **Ångra går tillbaka genom senare ändringar.** Om du har döpt om eller flyttat samma filer igen sedan dess, visar **Ångra…** vilka senare åtgärder som måste återställas först och återställer dem i rätt ordning. Den kontrollerar allt i förväg och meddelar vad som inte kan återställas och varför, till exempel en fil som har ändrats eller en enhet som inte är ansluten. Ingenting skrivs över.
- I **Historik** under **Kopiera / Flytta** och **Ta bort** kan du återgå till ett tidigare genomfört jobb i samma fönster. Minimera ett pågående jobb för att starta en annan lista, och öppna sedan det igen från Historik. **Åtgärdsloggen** registrerar också jobb som har startats på andra ställen.
- **Ångringshistoriken** under **Inställningar → Historik och data** sparar så mycket du vill: varje körning, så många körningar du väljer, eller så mycket som får plats i det utrymme du avsätter för det.
- **Jämför** markerar vad som skiljer sig mellan två mappar. **Jämför båda mapparna…** visar alla filer från båda mapparna sida vid sida, inklusive alla undermappar, i ett eget fönster.
- **Fellogg**, tillsammans med **Åtgärdslogg** och **Skanningshistorik**: vad fungerade inte, vilka filer var det och vad var orsakerna? Du kan söka i loggen och spara den som en CSV-fil.
- **Visar sökväg vid muspekning:** filer och mappar visar sin fullständiga sökväg när du håller muspekaren över dem. Under **Inställningar → Storlekar och datum** kan du istället visa sökvägen från den öppna mappen.
- Dra och släpp bilder från en webbläsare och bilagor från ett e-postmeddelande direkt till en mapp.
- I filhanteraren visas den valda filen, dess storlek, datum och egenskaper i **förhandsgranskningen**. Du kan spela musik och videor eller välja en mapp för att se en översikt över dess innehåll. **Mappkolumnerna** visar sökvägen ovanför filförteckningen. Välj en mapp för att öppna nästa kolumn, eller en fil för att markera den nedan.
- **Layout → Spara förinställning…** i filhanteraren sparar panelerna med deras mappar och flikar under ett namn, och med ett enda klick öppnas de igen. **Ctrl+Shift+T** återställer de flikar och paneler som du stängde.
- **Alternativ** i varje panel låter dig ändra färg på filnamnen baserat på filtyp, räkna antalet filer i varje mapp, öppna ett nytt fönster, skriva ut listan eller exportera den till CSV. **Exportera alla…** exporterar alla paneler tillsammans. Varje lista följer panelens sökinställningar, sorteringsordning och synliga kolumner.
- **Mappnivåer** visas i diskhanteringen och i varje mappstruktur: tunna linjer visar vilken mapp varje objekt tillhör. Färgade linjer, nyanser eller färgade namn gör samma sak – välj det alternativ som du tycker är lättast att läsa, under **Inställningar → Diskanvändning**.
- Listen under **Diskanvändning** visar vilka typer av filer som fyller den valda mappen, och storleksindikatorerna börjar där varje mapps namn står.
- **Diskanvändning** visar sökresultaten uppdelade efter filtyp och hur stor del av platsen varje filtyp tar upp. Den nedre delen visar det största resultatet och, för enbart filer, den genomsnittliga filstorleken.
- **Öppna i Filhanterare** och **Visa i Diskanvändning** finns i snabbmenyn som visas när du högerklickar, så att du kan fortsätta arbeta med en fil eller mapp på den andra sidan. Under **Verktyg** i samma meny kan du skicka en eller flera filer till funktionerna Byt namn, Hitta dubbletter, Kopiera/Flytta, Ta bort och Återställ.
- **Kopiera, flytta och klistra in i filhanteraren**, som körs på SpaceTides egen plattform – samma plattform som används i Kopiera/Flytta.
- **Nytt** i filhanteraren: Skapa en mapp, en textfil eller en fil av valfri typ som dina program erbjuder i Windows, till exempel ett Word-dokument.
- **Klistra in en skärmbild** med **Ctrl+V**, så tar filhanteraren ett foto av den. Alternativet **Klistra in** finns i snabbmenyn som visas när du högerklickar, och det du klistrade in kommer att markeras.
- **Ta bort** frågar en gång, precis där du befinner dig: **Papperskorgen** eller **Ta bort permanent**. Under **Metod** kan du välja att filerna först skrivs över.
- I filhanteraren visar översiktsvyn den aktiva panelen. Om du har tre eller fler paneler kan du markera rutorna bredvid deras flikar eller **Ctrl+klicka** på deras rubriker för att välja paneler för **Byt plats**, **Samma mapp** och **Jämför**.
- Varje flik kommer ihåg sin egen vy för **Den här datorn**. Sök bara i den aktuella mappen, filtrera efter en eller flera etikettfärger, eller högerklicka på en fil för att skapa en genväg i Windows.
- **Endast en färg.** Peka på en färg i förklaringen till ett diagram eller en karta, så kommer bara de filer som har den färgen att fortsätta att vara markerade. Klicka på den för att behålla det, och klicka igen för att se alla.
- Ordna sidorna som du vill: dra deras namn till önskad position längst upp eller högerklicka på en sida.
- **Vy → Återställ alla layouter…** återställer ordningen, storleken och synligheten för avsnitten i hela applikationen. Öppna flikar och deras mappar behåller sin position.
- **Inställningar** har nu fyra grupper, med två nya sidor. **Tangentbord** visar de vanliga tangenterna på en bild av ett tangentbord, och **Utforskaren** innehåller allt som SpaceTide gör där.
- Under **Om** öppnar **Nyheter** versionsinformationen på appens språk. **Dela med en vän** kopierar ett kort meddelande med en länk till SpaceTide. Du kan också lämna ett bidrag.
- Installationsprogrammet kan lägga till **SpaceTide…** i snabbmenyn som visas när du högerklickar i Utforskaren. Rutan är inte ikryssad från början.
- **12 språk till**, totalt 37: bulgariska, kinesiska (traditionell), kroatiska, danska, finska, grekiska, hebreiska, ungerska, norska, rumänska, serbiska och slovakiska. Engelska från Storbritannien och Kanada, franska från Kanada och portugisiska från Portugal har sina egna ord och uttryck, eftersom man säger saker på olika sätt där. SpaceTide startar på det språk som är inställt i ditt Windows-system, och du hittar alla språk under **Inställningar → Allmänt**.
- **Linux (WSL)** har en egen grupp i platsväljaren. Du kan skanna distributioner som körs och monterade partitioner, leta efter dubbletter där och kopiera filer därifrån. Filhanteraren visar platser i Linuxdistributioner som körs i en separat lista. En skanning av **Den här datorn** omfattar bara Windows-enheter.
- Starta en Linux-distribution under **Översikt** när du behöver den. SpaceTide håller den tillgänglig efter genomsökningen. När du avslutar frågar programmet innan det stoppar en distribution som det själv har startat. Du kan också avmontera en verifierad partition under /mnt/wsl/ utan att koppla från disken.
- **Dubletter i Google Drive** hittas utan att du behöver ladda ner dina filer. SpaceTide jämför kontrollsummorna som Google Drive för dator redan har lagrade på din dator och kräver inget lösenord. Du kan söka efter dubletter tillsammans med dina andra enheter.
- **Dubletter i OneDrive, Dropbox och Box:** filer på din dator jämförs som vanligt med andra filer. Filer som bara finns i molnet laddas aldrig ner, och SpaceTide visar hur många sådana filer som inte inkluderades i jämförelsen. Programmet visar också när de kopior du tar bort försvinner från molnet.
- **Rensningslistor** i Rensning: aktivera winapp2.ini, en lista över vad mer än 2 000 program lämnar kvar, och SpaceTide visar vad det hittar på din dator. winapp3.ini är avsedd för experter och innehåller en varning. Inget markeras automatiskt för dig, **Visa regeln** visar var varje objekt kommer ifrån, och listorna uppdateras utan att en ny version av SpaceTide krävs. Stort tack till [Winapp2](https://github.com/MoscaDotTo/Winapp2).
- Samma listor kan rensa **registerposter**, till exempel nyligen öppnade filer. Det är ett eget val. SpaceTide skapar först en säkerhetskopia, och när filen öppnas återställs allt.
- **Ett noggrant hastighetstest** i **Diskhälsa**. Välj vad du vill testa, hur stor filen är och hur ofta varje test ska köras. Det finns stora och små block, ett i taget eller flera samtidigt, läsning och skrivning kombinerat, samt 16 trådar för NVMe-SSD-enheter. Se resultaten som MB/s, GB/s, block per sekund eller svarstid. SpaceTide visar om resultaten är normala för den här typen av enhet och markerar de värden som är lägre än förväntat.
- **Alla hastighetstester sparas.** En graf visar alla tester för en enhet, så du kan direkt se om den har blivit långsammare. Klicka på ett test för att se alla dess detaljer, och med **Kopiera resultat** kan du lägga in det i ett meddelande.
- **Över hela disken** läser programmet hårddisken från början till slut och visar hur snabbt den är på olika ställen. Om det uppstår problem med att läsa data på ett visst ställe, blir det tydligt.
- **Vad Windows hittade på en enhet.** Under **Diskhälsa** visas när Windows senast kontrollerade en enhet för fel (chkdsk), hur den kontrollen avslutades och när något senast reparerades, samt hela rapporten. SpaceTide måste köras med administratörsrättigheter.
- **När kommer disken att vara full?** Funktionen **Diskändringar** visar hur det använda utrymmet utvecklas och uppskattar när disken kommer att vara full, om utvecklingen fortsätter i samma takt som under de senaste veckorna.
- **Markera ett helt avsnitt** i Rensa upp genom att klicka i rutan bredvid dess namn eller genom att högerklicka, och skriv sedan in namnet i **Filtrera efter namn** för att bara visa det avsnittet.

### Ändrat

- **Explore har nu fått namnet Diskanvändning**, eftersom det är vad funktionen används till: den visar vad som tar upp utrymme på dina enheter. Diagrammen, listan, sökfunktionen, filtren och möjligheten att fästa resultat finns fortfarande kvar. Längst upp visas först **Översikt**, **Diskanvändning** och **Filhanterare**, följt av de andra vyerna för dina skanningar och sedan verktygen.
- Diskanvändning visar från början fem kolumner. När du breddar listan visas inte längre några extra kolumner.
- Välj mappfärger efter använt utrymme eller antal filer. Du kan också välja en färg per filtyp eller använda samma färg för alla mappar.
- Högerklicksmenyn i **Diskanvändning** är nu kortare. Alternativet **Öppna i Filhanterare** finns längst upp, och det som inte längre finns där visas i menyn.
- **SpaceTide är nu öppen källkod**, och omfattas av GNU General Public License (GPL-3.0). Du får använda, läsa, bygga, ändra och dela den. Den som vidarebefordrar programmet måste göra det under samma licens och tillhandahålla källkoden. Tidigare versioner behåller de licenser som de ursprungligen omfattades av.
- Filer som du klistrar in eller släpper i **Diskanvändning** och **Filhanterare** kopieras nu av SpaceTide. Under **Uppgifter** kan du pausa, stoppa och kontrollera kopieringen. Om du vill använda Utforskarens kopieringsfönster som tidigare aktiverar du **Använd det här fönstret i SpaceTide också** under **Inställningar → Utforskaren**.
- När filer släpps med höger musknapp i **Diskanvändning** och **Filhanterare** visas en fråga om filerna ska kopieras eller flyttas.
- **Vy → Ordna layout** fungerar beroende på var du förflyttar musen: om du för musen nedåt placeras ett avsnitt längst ned, om du för den uppåt placeras det högst upp, och om du för musen över ett annat avsnitt byter de två avsnitt plats. Det fungerar även om du för musen utanför sidans kant.
- **Lägg till filer eller mappar…** öppnar direkt filväljaren för funktionerna Byt namn, Kopiera/Flytta och Ta bort. Navigera med hjälp av sökvägen ovanför listan och behåll dina val under tiden.
- **Diskändringar**, som tidigare kallades Ändringar, visar nu filnamnen. Den listar allt som är nytt, har ökat i storlek, minskat i storlek eller raderats mellan två genomsökningar, ända ner till den minsta filen, och när det upptäcktes. Den första genomsökningen med den här versionen startar listan över filer. Innan dess känns endast mappar på 1 MB eller mer igen. **Nyligen skrivna data** visar också filnamn.
- **Schemalagda genomsökningar sparar en historik över alla dina ändringar över tid**, och det är vad deras sida i **Inställningar** börjar med nu. Den visar hur en sådan historik ser ut, en knapp öppnar **Diskändringar**, och vad som krävs för att genomsökningarna ska kunna köras automatiskt visas där: systemfältet och start vid Windows-start. Efter den första genomsökningen av en enhet erbjuder **Diskändringar** att konfigurera detta.
- **Fullständig genomsökning av endast en mapp.** Pilknappen bredvid **Uppdatera** läser om allt innehåll i den öppna mappen, eller hela enheten om du vill det. Det tar längre tid än en vanlig uppdatering, som bara läser det som har ändrats, och det framgår av menyn. **Ctrl+F5** utför detta för den öppna mappen. I **Filhanteraren** har varje panel sin egen pilknapp. Samma kommando finns inte längre i menyerna på sidorna.
- **Att tömma papperskorgen** går mycket snabbare på NTFS-enheter, och du kan se hur långt det har kommit med hjälp av **Pausa** och **Stoppa**. Efter att du har flyttat något till papperskorgen genom att använda **Ta bort**, finns alternativet **Töm Papperskorgen…** precis bredvid **Ångra**, så du kan frigöra utrymme utan att öppna programmet för diskrensning.
- **Åtgärdsloggen** innehåller nu all information om vad SpaceTide har ändrat på dina enheter, inklusive nya mappar, komprimerade filer och avinstallerade program. Informationen om hur många objekt som raderats och hur mycket utrymme de tog upp visas när du tömmer papperskorgen. En körning som du avbröt eller som lämnade något kvar visar vad som utfördes och vad som inte utfördes.
- **Skanningshistoriken** och skanningstiderna visar vilken enhet som skannades med **Snabbskanning** och vilken med **Standardskanning**, samt varför.
- **Färgläggningen av mapparna i vyn för diskutrymme motsvarar färgerna i diagrammet bredvid**, så du kan direkt se vilken mapp som representerar vilken del av diagrammet.
- En enhet som nästan är full visas nu med en orange färg överallt, i **Översikten**, i **Diskanvändningen** och i listorna, och inte bara på vissa ställen.
- **Diskhälsa** visar temperatur, slitage och andra värden på en skala, så att du kan se vad som är bra och hur nära gränsvärdet det är. SMART-listan visar gränsvärdet för varje värde och anger sedan när ett värde har ökat. **Vad som skulle hjälpa** visar när en långsam disk nästan är full.
- **Filhanteraren** visar hur mycket utrymme varje fil och mapp tar upp genom att visa en stapel bakom varje rad. Under **Alternativ → Storleksstaplar** kan du stänga av den här funktionen.
- I **Filhanterare** har den aktiva panelen en tunn ram. Använd panelens egen meny **Alternativ** för att ändra vy, kolumner och mappnavigering utan att påverka de andra panelerna.
- **Kopiera / Flytta** visar hur mycket som inte får plats när destinationsenheten är för liten, och **Visa vad som fyller C:** öppnar den enheten i **Diskanvändning**.
- Välj en uppsättning i **Dubbletter**, så visar kartan alla dess kopior på en gång. Om några av dem finns i en mapp som kartan inte visar, anges var de finns.
- Sidfilen och filen för viloläge visas inte längre i listan under **Diskändringar**. Genom att kryssa i en ruta kan du lägga till dem igen, och de kommer alltid att finnas med i listan.
- **Rensning** flyttar de objekt som inte behöver rengöras till **Redan rent** längst ner i listan och visar hur mycket ledigt utrymme det finns på enheten nu och efteråt.
- **Byt namn** visar högst upp hur många namn som ändras, hur många som förblir oförändrade och varför.
- De små diagrammen bredvid listorna har samma färger som filtyperna och är lättare att läsa.
- Peka på en rad i **Ta bort**, **Filtyper** eller **Rensning**, så visar kartan var den finns, precis som i de andra listorna.
- **Översikt** har nu knappar där det tidigare bara fanns en strecklinje: **Mät nu** för att se hur mycket utrymme Rensning kan frigöra, **Sök nu** efter dubbletter och **Schemalagda skanningar…** för att se vad som har ändrats under de senaste 30 dagarna.
- **Dubbletter** visar hur många kopior en filuppsättning innehåller och vilken typ av fil det är, istället för bara namnet på en av dem. Kopiorna som visas nedan anger sina fullständiga sökvägar, precis som tidigare.
- **Dubbletter** och **Återställ** håller samman resultaten och filåtgärderna. Du kan söka igenom samma platser. Innan du byter plats frågar SpaceTide om du vill rensa resultaten och markeringarna. Välj **Avbryt** för att behålla dem.
- I **Återställ** kan du välja **Pausa** och sedan fortsätta samma skanning. **Stoppa** avslutar skanningen och behåller det som hittats hittills. Du kan fälla ihop **Genomsökta enheter** medan skanningen pågår.
- Texten under **De största filerna** och **Filtyper** visar vad som visas när inget är valt.
- Linjen längst ned i fönstret är kortare. **Loggar** öppnar den senaste loggfilen och räknar antalet nya fel, och en sköldsymbol representerar administratörsrättigheter.
- Kartan i **Diskändringar** visar exakt vad som har ändrats. Ju större rutan är, desto större är ändringen. Klicka på en ruta för att hitta den i listan.
- **De största filerna** och **Filtyperna** kan nu sökas igenom fullständigt, precis som i **Diskanvändning**: efter namn, storlek, typ, senaste ändring och mer, med hjälp av guiden och dina senaste sökningar. Skriv `size:>1gb` eller klicka på **Mer än 1 GB** under **Filter** för att endast visa filer som är större än 1 GB.
- **Guiden** öppnas bredvid sökfältet. Klicka tillbaka i fältet för att återgå till tidigare sökningar och förslag, även om du redan har skrivit in en fråga. **Guiden för namnbyte** öppnas bredvid reglerna.
- **Hittat** och ett förstoringsglas markerar sökresultat. **Filtrerat** och en tratt visar att du har begränsat en befintlig lista. Söktiden visas längst ned till höger och antal och storlekar till vänster.
- Rensa sökfältet för att se dina senaste sökningar och snabbkommandon för filtyper, storlekar och datum. För att dölja dessa förslag kan du stänga dem och välja **Visa inte igen**, eller stänga av **Sökförslag** under **Inställningar → Layout**.
- **Dubbletter** visar resultaten mycket snabbare. På en hårddisk listas alla uppsättningar av stora filer efter några sekunder istället för flera minuter, och SpaceTide fortsätter att jämföra dem i sin helhet medan du tittar. Om alternativet **Minsta fil → Jämför hela innehållet** är inaktiverat, avslutas sökningen där. En kopia jämförs fortfarande i sin helhet innan den raderas.
- Fönstret förblir snabbt medan funktionen **Dubbletter** söker igenom hela enheten, oavsett hur många kopior den hittar, och listan behåller sin position även när fler resultat visas.
- Välj **Valfri storlek** under **Minsta fil** i Dubbletter för att ta med även de allra minsta filerna.
- Sökningen efter dubbletter hoppar nu över filer som inte har ändrats, och detta gäller för alla NTFS-enheter.
- Att permanent ta bort en mapp går snabbare om alla filer i den finns i en enda undermapp, till exempel ett uppackat projekt. Varje fil kontrolleras fortfarande innan den tas bort.
- **Återställ** hittar musik- och GZIP-filer i det lediga utrymmet på en hårddisk snabbare. Tidigare läste programmet varje fil två gånger: först för att hitta slutet av filen och sedan för att kontrollera den.
- Att söka efter dubbletter som administratör går nu lika snabbt som tidigare. För många filer använde programmet en läsmetod som var långsammare på de flesta datorer.
- **SpaceTide startar snabbare** och kräver mindre minne. Fönstret och din senaste genomsökning visas tidigare, även när du öppnar en mapp med hjälp av programmet från Utforskaren.
- Sidan för **Kopiera / Flytta** fungerar snabbare på datorer utan grafikkort och via fjärråtkomst.
- **Sparade skanningar och ångringsfunktioner** tar upp mindre utrymme på din dator och öppnas lika snabbt som tidigare.
- **Stora skanningar** belastar din dator mindre. När du tar bort, döper om eller flyttar flera filer efter varandra sparar SpaceTide skanningen först när du pausar, istället för efter varje fil. Långa listor med många valda filer bearbetas snabbare och kräver mindre minne.
- När du söker i **Lägg till filer eller mappar…** och i de fönster där du väljer enheter och mappar används nu även dina sparade sökningar, vilket innebär att matchande resultat visas omedelbart, istället för att SpaceTide behöver genomsöka enheten först.
- **Hela enheter i funktionen ”Byt namn”** räknas nu på en gång från din senaste genomsökning, även om det handlar om miljontals filer. Tidigare läste SpaceTide varje mapp på enheten igen och startade om varje gång du valde eller avvalde en annan enhet. **Lägg till** läser bara det som har ändrats sedan den senaste genomsökningen.
- En sökning hittar en fil som har flera namn (hårda länkar) under vart och ett av dem. Filens storlek räknas fortfarande bara en gång, och dess andra namn visar att den är **Delad**.
- Meddelanden som tidigare var avkortade eller innehöll teknisk jargong är nu hela meningar skrivna på ett enkelt och begripligt sätt, till exempel: ”En fullständig genomsökning utfördes eftersom den använda lagringsutrymmet på enheten ändrades mer än förväntat.” I varje lista anges anledningen till varför något inte kunde kopieras, flyttas, raderas eller återställas, och det står direkt under objektets namn.
- När en ny version släpps öppnas kortet automatiskt medan du befinner dig i SpaceTide. Fram till nu har bara knappen **Uppdatera** visats.
- **SpaceTide Free** tar bort begränsningarna på 100 filer och 10 GB. Kopiera, flytta, rensa och komprimera utan dessa begränsningar. Schemalagda genomsökningar och historik över ändringar på disken är också gratis. Du kan döpa om enskilda objekt, återställa filer från papperskorgen, hitta dubbletter och förhandsgranska filer som kan återställas.
- Med **betalversionen** kan du byta namn på flera objekt samtidigt, spara filer som återställts efter permanent borttagning och ta bort extra kopior i dubblettgrupper eller ersätta dem med hårda länkar. Du får också stöd för att klistra in via SpaceTide i Utforskaren, ett kommando i Papperskorgens meny, varningar vid lågt diskutrymme, export och kommandoraden.
- När du uppgraderar från **SpaceTide Free** väntar installationsprogrammet på att du väljer om SpaceTide ska hantera filer som du klistrar in i Utforskaren.

### Åtgärdat

- En kopia till en enhet som du kan koppla bort slutförs först när alla filer har kopierats dit. Små filer på USB-enheter och kopior till externa enheter via Thunderbolt, eSATA eller FireWire kan fortfarande vara under överföring när SpaceTide meddelar att processen är klar. **Vänta tills varje kopia finns på enheten** i **Inställningar → Kopiera / Flytta** väntar nu även på små filer.
- En slutförd kopiering kunde visas som ett nytt jobb som ännu inte hade startat. **Historik** skiljer nu på det slutförda jobbet och nästa tomma lista.
- Under **Åtgärdslogg** kunde knappen **Ångra** visas trots att SpaceTide redan hade bekräftat att objektet inte fanns kvar i Papperskorgen. Nu försvinner knappen när åtgärden inte är tillgänglig.
- När du bytte enhet i **Återställ** kunde resultaten från den förra enheten ligga kvar och **Sök i ledigt utrymme** vara otillgängligt. Nu gäller alternativet den enhet som du har valt i sin helhet under **Permanent borttagna**.
- Visningen för papperskorgen visar inte längre kontrollerna för att söka efter filer som har raderats permanent.
- Om en sökning bara innehöll en operator som `video:` kunde den visas som ett filter utan söktid. Nu visas **Hittat** och en tidtagare.
- Platser i WSL kunde felaktigt visas som mål för kopiering. I SpaceTide är de nu skrivskyddade. Du kan varken byta namn på, flytta eller ta bort objekt där, inte heller när du tar bort dubbletter.
- Om du ändrar inställningen från **Efter mappnivå** kan det hända att sidans nedre del inte längre visas. Scrollningspositionen justeras nu när färgerna för de olika nivåerna försvinner.
- Antalet extra kopior fortsatte att öka en stund efter att du hade valt **Pausa**.
- Efter en sökning efter dubbletter kan listan börja på ett slumpmässigt ställe, och om det finns många filer med färgmarkeringar kan nyckeln under kartan utelämna den vanligaste typen.
- När en kopiering eller flytt kräver administratörsbehörighet ber SpaceTide om den och utför sedan åtgärden själv. Tidigare tog Utforskaren över eller så erbjöds du att starta om SpaceTide. Det här gäller när du klistrar in i Utforskaren, **Filhanterare** och **Diskanvändning** samt på sidan **Kopiera / Flytta**, även när bara vissa filer kräver behörighet. På samma sätt kan du lägga en ny mapp, en inklistrad bild eller uppackade filer i en mapp som Program Files. När du klippte ut en skyddad fil kunde originalet tidigare bli kvar med en felaktig förklaring.
- Efter att SpaceTide själv har gjort några ändringar, till exempel raderat filer eller tömt papperskorgen, kan nästa **uppdatering** läsa hela enheten igen. På en stor hårddisk tog det ungefär en halv minut. Nu läser den bara det som har ändrats, precis som den gör vid andra tillfällen, även när du stänger SpaceTide efter ändringen och startar det igen.
- En sökning med ett reguljärt uttryck kan resultera i meddelandet ”Mönstret tar för lång tid för vissa namn”, särskilt när namnen är väldigt långa, som de ofta är i Windows-mappar. Sådana namn söks nu på samma sätt som alla andra, men betydligt snabbare.
- Att flytta tusentals enskilda filer till en annan mapp på samma enhet kunde tidigare ta flera minuter. Nu går det på några sekunder, och funktionen **Ångra** för en sådan flyttoperation är dubbelt så snabb.
- Om du tryckte på **Ctrl+Z** direkt efter att ha kopierat, skapat en mapp eller tagit bort något permanent kunde du ångra en äldre åtgärd, till exempel en tidigare flytt. Nu ångrar genvägen bara det du gjorde senast. Knappen **Ångra** finns kvar för den tidigare åtgärden.
- En enhet kan nu skannas två gånger samtidigt, till exempel med hjälp av funktionen **Uppdatera** eller en knapp i **Översikten** medan en skanning pågår. Tidigare lästes varje enhet av en skanning åt gången. De andra enheterna hoppades över eller väntade på sin tur.
- **Diskändringar** upptäcktes inte vid varje uppdatering. Nu räknas varje genomsökning och uppdatering av en enhet, en mapp eller flera tillsammans, och du kan jämföra valfria två av dem.
- En schemalagd genomsökning av en enhet nådde inte fram till **Den här datorn** eller någon annan grupp som enheten tillhör, så **Diskändringar** visade ingenting nytt där. Enheten är nu uppdaterad av sig själv, även medan du tittar på den och efter en omstart.
- En vilande eller virtuell enhet kunde saknas i en öppen väljare. Listan upptäcker nu även enhetsbeteckningar som dyker upp utan avisering från Windows. Välj **Uppdatera** eller tryck på **F5** för att uppdatera listan utan att förlora dina val.
- Nu när alla enheter är inkluderade i schemat läser SpaceTide varje enhet två gånger, och du kan även välja att skanna dem tillsammans, till exempel genom att använda **Den här datorn**. Varje enhet läses nu en gång.
- Varningarna om att en hårddisk håller på att bli full visas nu även för hårddiskar som skannas samtidigt.
- Schemalagda genomsökningar med stängt fönster tog mycket längre tid än med öppet fönster och belastas processorn mer. Nu är de flera gånger snabbare och påverkar fortfarande inte det du gör.
- **Schemalagda skanningar** visade de tre nästkommande tidpunkterna, även när ingen enhet hade valts. Nu visas vad som saknas.
- **Översikt** visar att alla enheter i en grupp genomsöks när en av dem genomsöks. Varje enhet har nu sin egen tidstämpel.
- En skanning av flera enheter kallades **Standardskanning** i **Skanningshistoriken** så snart som en av dem hade skannats på det sättet, till exempel Google Drive. Nu står det **Snabb- och standardskanning**.
- En enhet som först skannades utan administratörsrättigheter fortsatte att använda den långsammare standardskanningen vid varje uppdatering, även när SpaceTide senare kördes med administratörsrättigheter. Vid nästa uppdatering används nu snabbare skanning och den bibehålls. **Skanningshistoriken** visar varför en viss skanning utfördes som en standardskanning.
- SpaceTide kan stängas automatiskt när fönstret ändrar storlek medan funktionen **Rensning** mäter ett objekt igen.
- SpaceTide förblev öppet och visade ett felmeddelande när Windows loggade ut eller när en uppdatering installerades, samtidigt som programmet frågade vad användaren ville göra när programmet stängdes.
- När du klistrade in något flera gånger i Utforskaren kunde det hända att en snabbt utförd kopiering saknades i listan över överföringar och hade ett eget fönster.
- Två uppdateringar i rad utan att starta om Windows kan återställa en äldre version av kopieringsfunktionen i Utforskaren vid nästa omstart. Installationen förhindrar detta nu.
- SpaceTide startade tidigare på engelska, även om du hade valt ett annat språk när du installerade programmet. Nu öppnas det på det språk du valde.
- **Filtyper** räknade sidfilen och vilolägesfilen i Windows som **Program**, eller alla drivrutiner som **System**. Varje filtyp räknas där den hör hemma nu, precis som på kartan bredvid.
- Kartan i **Ta bort** öppnar mappen med de filer du har listat, men den stannar kvar i mappen även när listan är tom igen. Nu visas alla filer igen.
- Efter att du hade öppnat **Diskändringar** och valt ett annat utseende, fanns det kvar vissa färger från det gamla utseendet på andra sidor.
- På arabiska, persiska och urdu var det svårt att läsa procenttalet på **Översikt** där vattenlinjen i bilden av enheten gick genom siffrorna.
- **Diskhälsa** kan nu läsa information från hårddiskar och SATA-SSD-enheter i de flesta USB-höljen och flerfacksförvaringar (DAS), inklusive temperatur och SMART-värden. För dessa enheter måste SpaceTide köras med administratörsrättigheter.
- Efter en snabbskanning misstog SpaceTide filer och mappar i OneDrive, Dropbox och Box för länkar. Filerna hoppades över vid flytt till en annan enhet och det gick inte att byta namn på mapparna.
- När du raderade ett av filnamnen för en fil som har flera hårda länkar, försvann storleksinformationen helt vid nästa uppdatering. Det återstående filnamnet visar nu rätt storlek.
- Funktionen **Byt namn** kan utelämna en fil vars namn endast ändras mellan versaler och gemener, även om en annan fil vill ha samma namn.
- I filhanteraren ändras inte längre den aktiva panelen när du klickar på den hopfällda rutan **Förhandsgranska**.
- I filhanteraren kunde bilderna i ett fotoväggsgalleri förvandlas till vanliga ikoner när panelen ändrade storlek.
- Substantiv efter tal har nu rätt form på ryska, ukrainska, polska, tjeckiska, slovakiska, serbiska, kroatiska och rumänska. På ryska står det till exempel ”3 файла” i stället för ”3 файлов”.
- När **Återställ** söker igenom det lediga utrymmet på en enhet fastnar sökningen inte längre vid en skadad ZIP-fil.
- I en sökning visade **senaste 7 dagarna**, **senaste 30 dagarna** och liknande alternativ även filer med ett framtida datum. Dessa visas inte längre.
- När du jämförde innehållet i två mappar, angavs en fil som inte kunde läsas som **Ändrad**. SpaceTide meddelar nu att den inte kunde läsas.
- Om SpaceTide under en kort stund inte kunde läsa av resultaten från tidigare hastighetstester, startade nästa test en ny mätning och de tidigare resultaten försvann. Nu sparas de.
- Hur mycket utrymme som finns kvar på en nästan full disk kan man se i varje tema. I de ljusa temana och i högkontrasttemat var det svårt att urskilja informationen på den valda disken eftersom bakgrunden och texten hade samma mörka färg.
- Förhandsvisningen av filhanteraren i inställningarna anpassar sig nu till smala fönster, även om kolumnen för namn är bred.

[SpaceTide](../readme/README.sv.md) · [English](../../CHANGELOG.md)
