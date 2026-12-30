# SpaceTide · Mitä uutta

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
  <strong>Suomi</strong> |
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

### Uutta

- **Lokit → Ilmoitukset**. Viimeiset 200 viestiä säilyvät, kunnes suljet SpaceTiden.
- **Tallennustilan kehitys ajan myötä.** **Levyn muutokset** -kaavio näyttää, mitä kuhunkin kansioon lisättiin ja mitä siitä poistettiin tunnin, päivän, viikon tai kuukauden aikana, käyttäen kunkin kansion värejä. **Kerrokset** -näkymä näyttää, miten kukin kansio kasvoi tai pieneni, ja **Viiva** -näkymä näyttää ainoastaan käytetyn tilan. Kaavion vieressä on pieni viiva niiden kansioiden kohdalla, joissa tapahtui eniten muutoksia. Voit zoomata hiiren rullalla, siirtää merkkejä, jolloin luettelo ja kaavio näyttävät niihin liittyvät tiedostot.
- **Tuntiskannaukset.** Valitse **Levyn muutokset** -kohdasta **Skannaa automaattisesti**, jotta voit määrittää aikataulun ja nähdä, milloin seuraava skannaus on vuorossa. Niissä asemissa, jotka tukevat tätä ominaisuutta, SpaceTide lukee vain ne tiedot, jotka ovat muuttuneet edellisestä skannauksesta.
- **Valitse, mitkä kohteet skannataan aikataulun mukaisesti** kohdassa **Asetukset → Ajoitetut skannaukset**: valitse skannattavat asemat, lisää kansioita ja ryhmittele useita niistä nimen avulla. Jokaisesta ryhmästä näkyy, milloin seuraava skannaus on määrä suorittaa. Eri asemien skannaukset käynnistyvät samanaikaisesti, ja vain saman aseman kohteet odottavat toisiaan.
- **Kuvake ilmaisee, että skannaus on käynnissä.** Kellon ympärillä pyörii vihreä ympyrä, ja tehtäväpalkin painikkeessa on vihreä piste. **Asetukset → Yleiset** -kohdasta se voidaan kytkeä pois päältä.
- **Levytilahälytykset** näkyvät nyt korttina kellon vieressä. Ne ilmestyvät, kun asema on lähes täynnä, edellyttäen, että SpaceTide on käynnissä, eikä vain ajoitetun tarkistuksen jälkeen. Yhdellä klikkauksella näet, mikä täyttää aseman, ja valitsemalla **Älä näytä enää D:** -kohdassa, hälytykset kyseiselle asemalle lopetetaan. Valitse raja-arvo (esim. tietyn kokoisena tai gigatavuina) ja tarkistettavat asemat kohdasta **Asetukset → Yleiset**, tai poista hälytykset käytöstä.
- **Pieni ikkuna kierrätyskorille.** **Tyhjennä SpaceTiden avulla…** Kierrätyskorin valikossa näytetään tyhjennyksen edistyminen omassa ikkunassaan, ja siinä on **Keskeytä**- ja **Pysäytä**-painikkeet. Itse SpaceTide ei enää avaudu tätä varten.
- **Kellon vieressä oleva kuvake pysyy näkyvissä** niin kauan kuin SpaceTide on käynnissä, myös silloin, kun sen ikkuna on auki. Napsauta sitä palataksesi ikkunaan. Voit piilottaa sen poistamalla valinnan kohdasta **Asetukset → Yleiset → Näytä kuvake ilmaisinalueella**.
- **Värit jokaiseen kaavioon.** **Asetukset → Kaaviot** -osiossa on nyt kaikkien sivujen kaaviot yhdessä paikassa, myös levyjen muutosten, kopiointi-/siirtotoimintojen, uudelleennimeämisen, palautuksen, puhdistuksen ja aseman kunnon kaaviot. Ne noudattavat valittua teemaa, ja jokaisella kaaviolla voi olla omat värinsä. Kuvassa näkyy tarkalleen, mitä muutat, ja omat ennalta määritetyt asetuksesi toimivat kaikissa kaavioissa.
- **Tiedostonhallinta**, uusi sivusto kansioiden kanssa työskentelyyn: avaa niin monta kansiota kuin haluat vierekkäin, jokaisessa on omat välilehtensä, ja kopioi tai siirrä tiedostoja niiden välillä napin painalluksella, näppäimellä, hiirellä tai oikealla klikkauksella avautuvasta valikosta.
- **Uudet oletusasetukset paneeleille.** Valitse **Asetukset → Tiedostonhallinta** -kohdasta erilliset näkymät ja lajitteluperiaatteet kansioille ja **tälle tietokoneelle**. Määritä sarakkeiden järjestys ja leveys, kansioiden navigointi, piilotettujen kohteiden näyttö, kokopalkit ja muut asetukset. Esikatselu noudattaa valintojasi. Avoinna olevat paneelit säilyttävät asetuksensa.
- **Hae tiedostojen hallinnasta.** Suurennuslasi, joka on käytettävissä paneelissa tai **Ctrl+F** -näppäinyhdistelmällä, etsii nimeä kansiosta, mukaan lukien kaikki sen sisältö, koko asemalta tai koko tietokoneesta kirjoittaessasi. Siinä on kaikki samat ominaisuudet kuin **Levynkäytön** haussa: opas, viimeisimmät haut ja suodattimet tyypin, koon ja viimeisimmän muokkausajankohdan mukaan. Voit kopioida, nimetä uudelleen tai poistaa tiedostoja suoraan hakutuloksista. Samalla kun haku on käynnissä, myös aiemmin skannaamattomat asemat skannataan, joten seuraava haku on välitön.
- **Ehdotukset skannauksesta.** Pienessä ikkunassa näkyy ehdotus skannauksen aloittamisesta, jos tietokoneessa ei ole vielä suoritettu skannausta, jolloin hakusi ovat nopeita alusta alkaen. Voit skannata koko tietokoneen yhdellä napsautuksella, valita tiettyjä asemia tai jatkaa työskentelyä. Kun suljet ikkunan, se kysyy, haluatko sen näkyvän uudelleen.
- **Keskeytyneet skannaukset havaitaan.** Jos SpaceTide suljettiin skannauksen aikana, siitä ilmoitetaan seuraavan käynnistyksen yhteydessä. Ohjelma näyttää myös ne asemat, jotka puuttuvat edelleen, ja tarjoaa mahdollisuuden jatkaa skannausta.
- Asettele paneelit haluamallasi tavalla. Vedä yksi paneeli toisen viereen, sen päälle tai alle, niin näet heti, miten ne kaikki asettuvat. Voit myös vetää välilehden ulos ja luoda siitä oman paneelinsa tai valita valmiin asettelun. SpaceTide muistaa paneelit, niiden välilehdet ja niiden koot.
- Vedä tiedostoja yhdestä paneelista toiseen, niin SpaceTide kysyy, haluatko kopioida vai siirtää ne. Valitsemalla **Muista valintani** päätös on lopullinen, ja voit muuttaa asetusta kohdassa **Asetukset → Tiedostonhallinta**.
- **Kaksoisklikkaa tai yksittäisklikkaa.** Valitse kohdasta **Asetukset → Tiedostonhallinta**, miten kansiot avataan tiedostonhallinnassa.
- **Näkymä** näyttää kansion tiedot, luettelon, ruudukon, kaksi eri kokoa olevia pikkukuvia tai valokuvaseinän, ja asettaa **kansiopuun** sen viereen. Paina **Välilyönti**, niin saat suuremman esikatselukuvauksen, ja selaa kansiota nuolinäppäimillä.
- Tiedostonhallinnassa valitse **Valinnat** → **Lajitteluperuste** tai napsauta hiiren kakkospainikkeella lajitellaksesi tiedostot nimen, koon, viimeisimmän muokkausajan tai tyypin mukaan missä tahansa näkymässä. Vain **Tiedot**-näkymässä näkyvät sarakkeiden otsikot.
- **Merkitse** tiedostot ja kansiot väreillä, lisää niihin muistiinpano ja valitse kansiolle kuvake. Nämä merkinnät säilyvät, kun nimeät tiedoston tai siirrät sen.
- **ZIP-, 7z-, RAR- ja TAR-tiedostot** avautuvat kuin kansiot. Selaa niiden sisältöä, kopioi vain tarvitsemasi tiedostot, pura kaikki uuteen kansioon tai luo valitsemistasi tiedostoista ZIP-tiedosto. Purkutoiminto käyttää tietokoneesi kaikkia prosessoriytimiä. **ISO-tiedosto** avautuu kuin levyasema. Muut kuin ZIP-tiedostot vaativat Windows 11:n tai päivitetyn Windows 10:n.
- **Kiinnitä** paneelin kansio käyttämällä sen polun lopussa olevaa painiketta. Kiinnitetyt kansiot ja asemat näkyvät yhdellä rivillä paneelien yläpuolella, ja ne ovat kaikki yhden klikkauksen päässä. Muuta kiinnitettyjen kohteiden järjestystä vetämällä niitä. Pikanäppäimet noudattavat uutta järjestystä.
- Napsauta sitä **merkkiä**, jonka asema on irrotettu tai jonka kansiota ei enää ole olemassa, niin SpaceTide kertoo, mitä tapahtui. Tiedostonhallinnassa kansio avautuu automaattisesti, kun liität aseman uudelleen.
- **Vedä tai liitä tiedostoja, kansioita ja asemia mille tahansa sivulle**, ja ohjelma tekee sen, mikä on mahdollista: Nimeä uudelleen, kopioi/siirrä ja poista, lisää ne listaan, etsi kaksoiskappaleita ja palauta, etsi suurimmat tiedostot, tiedostotyypit ja levyn muutokset näyttävät kyseisen kansion, Sovellukset ja pelit löytävät sovelluksen, johon tiedosto kuuluu. Kun kansio vedetään **Kohdekansioon** kopiointi-/siirtotoiminnon aikana, siitä tulee kohdekansio.
- **Kopioidut polut toimivat samalla tavalla kuin itse tiedostot.** Kopioi polku Tiedostonhallinnasta, viestistä tai tekstistä ja paina **Ctrl+V**: Levytilan käyttö ja Tiedostonhallinta siirtyvät siihen, ja muut sivut käyttävät sitä. **Ctrl+Shift+C** kopioi avoimen kansion polun, kun mitään ei ole valittu.
- Kirjoita komento, kuten `cmd` tai `code .`, ja määritä polku, jolloin se käynnistyy avatussa kansiossa.
- **SFTP- ja FTP-yhteydet** avautuvat tiedostonhallinnassa. Selaa tiedostoja ja kopioi niitä haluamaasi suuntaan. SFTP hyväksyy salasanan tai avaintiedoston. Jos yhteys katkeaa, SpaceTide muodostaa yhteyden uudelleen ja jatkaa tiedostojen kopiointia. Jos haluat käyttää muita työkaluja palvelimella olevien tiedostojen kanssa, kopioi ne ensin paikalliseen kansioon.
- **Kumoa-toiminto palauttaa muutokset takaisin aikaisempaan tilaan.** Jos olet sen jälkeen nimennyt tai siirtänyt samoja tiedostoja uudelleen, **Kumoa…** -toiminto näyttää, mitkä myöhemmät muutokset on ensin palautettava, ja palauttaa ne oikeassa järjestyksessä. Se tarkistaa kaiken etukäteen ja ilmoittaa, mitä ei voida palauttaa ja miksi, esimerkiksi tiedoston, joka on muuttunut, tai aseman, joka ei ole liitettynä. Mikään ei ylikirjoiteta.
- Sivujen **Kopioi / Siirrä** ja **Poista** valikosta **Historia** voit palata tehtävään samassa ikkunassa. Pienennä käynnissä oleva tehtävä, aloita toinen luettelo ja avaa tehtävä sitten uudelleen historiasta. Myös muualta käynnistetyt tehtävät kirjataan kohtaan **Toimintoloki**.
- **Kumoushistoria** löytyy kohdasta **Asetukset → Historia ja tiedot**, ja se tallentaa niin paljon tietoa kuin haluat: jokaisen suorituskeran, valitsemasi määrän suorituskerroista tai niin paljon kuin sille varattuun tilaan mahtuu.
- **Vertaa** -toiminto näyttää, mitkä asiat eroavat kahdesta kansiosta. **Vertaa molempia kansioita…** -toiminto listaa kaikki kummankin kansion tiedostot vierekkäin, sisältäen kaikki alikansiot, omassa ikkunassaan.
- **Virheloki**, **toimintolokin** ja **skannaushistorian** ohella: mitä ei toiminut, mitkä tiedostot olivat kyseessä ja miksi. Voit etsiä siitä tietoja ja tallentaa sen CSV-tiedostona.
- **Polut näytetään, kun hiiri viedään päälle:** tiedostojen ja kansioiden täydellinen polku näytetään, kun viet hiiren niiden päälle. **Asetukset → Koot ja päivämäärät** -kohdasta voidaan näyttää polku avoimesta kansiosta.
- Vedä kuvia suoraan selaimesta ja liitetiedostoja sähköpostista haluamaasi kansioon.
- **Esikatselu** tiedostonhallinnassa näyttää valitun tiedoston, sen koon, päivämäärät ja ominaisuudet. Voit toistaa musiikkia ja videoita tai valita kansion nähdäksesi sen sisällön. **Kansiosarakkeet** näyttää polun tiedostoluettelon yläpuolella. Valitse kansio avataksesi seuraavan sarakkeen tai tiedosto valitaksesi sen luettelossa.
- **Asettelu → Tallenna esiasetus…** -toiminto tiedostonhallinnassa tallentaa paneelit kansioineen ja välilehtineen tietyn nimen alle, ja yhdellä klikkauksella ne avautuvat uudelleen. **Ctrl+Shift+T** -näppäinyhdistelmä palauttaa suljetut välilehdet ja paneelit.
- Jokaisen paneelin **valinnat** mahdollistavat tiedostonimien värittämisen tiedostotyypin mukaan, kansioiden koon laskemisen, uuden ikkunan avaamisen, luettelon tulostamisen tai sen viemisen CSV-muotoon. **Vie kaikki…** -toiminto vie kaikki paneelit yhdessä. Jokainen luettelo noudattaa paneelin hakuehtoja, lajittelujärjestystä ja näkyviä sarakkeita.
- **Kansiotasot** näkyvät levytilan käytön ja jokaisen kansiopuun yhteydessä: ohuet viivat osoittavat, mihin kansioon kukin kohde kuuluu. Värikkäät viivat, sävyt tai värikkäät nimet toimivat samalla tavalla – valitse se vaihtoehto, joka on mielestäsi helpoin lukea kohdasta **Asetukset → Levynkäyttö**.
- **Levynkäyttö**-kohdan alla oleva palkki näyttää, minkä tyyppiset tiedostot täyttävät valitun kansion, ja palkkien pituudet alkavat kohdasta, jossa kunkin kansion nimi on.
- **Levynkäyttö** näyttää hakutulokset tiedostotyypeittäin ja kertoo, kuinka suuren osan valitusta sijainnista ne vievät. Alapalkissa näkyy kooltaan suurin osuma. Jos kaikki osumat ovat tiedostoja, näet myös niiden keskikoon.
- **Avaa Tiedostonhallinta-sivulla** ja **Näytä Levynkäytössä** -toiminnot ovat saatavilla oikealla klikkauksella avautuvassa valikossa, joten voit jatkaa tiedoston tai kansion käsittelyä toisella sivulla. Samassa valikossa olevat **Työkalut** -toiminnot mahdollistavat yhden tai useamman tiedoston uudelleennimeämisen, kaksoiskappaleiden etsimisen, kopioimisen/siirtämisen, poistamisen ja palauttamisen.
- **Kopioi, siirrä ja liitä tiedostonhallinnassa** – tämä toiminto käyttää SpaceTiden omaa ydintä, samaa kuin Kopioi/Siirrä-toiminnossa.
- **Uusi** -toiminto tiedostonhallinnassa luo kansion, tekstitiedoston tai minkä tahansa muun tiedostotyypin, jonka Windows-ohjelmasi tukevat, esimerkiksi Word-dokumentin.
- **Liitä kuvakaappaus** käyttämällä **Ctrl+V** -näppäinyhdistelmää, ja tiedostonhallintaohjelma luo siitä kuvan. **Liitä**-toiminto löytyy oikeanpuoleisesta pikavalikosta, ja liittämäsi sisältö on valittuna.
- **Poista** -toiminto kysyy kerran, juuri siinä kohdassa, jossa olet: **Roskakori** vai **Poista pysyvästi**. **Menetelmä**-kohdasta voit valita, että tiedostot ensin korvataan uusilla tiedoilla.
- Tiedostonhallinnassa näkyvä rakenne osoittaa aktiivisen paneelin. Jos käytössä on kolme tai useampi paneeli, valitse niiden välilehtien vieressä olevat valintaruudut tai paina **Ctrl+klikkaa** niiden otsikoita valitaksesi paneelit, joita haluat käyttää toiminnoissa **Vaihda**, **Sama kansio** ja **Vertaa**.
- Jokainen välilehti muistaa oman **Tämä tietokone** -näkymänsä. Hae vain nykyisestä kansiosta, rajaa hakua yhden tai useamman värimerkinnän avulla tai napsauta tiedostoa hiiren kakkospainikkeella luodaksesi Windows-pikakuvakkeen.
- **Yksi väri kerrallaan.** Osoita hiirellä tietyn värin kohdalla kaavion tai kartan selitteessä, jolloin vain kyseisen värin tiedostot pysyvät valaistuina. Napsauta sitä, jotta se pysyy niin, ja napsauta uudelleen nähdäksesi kaikki tiedostot.
- Järjestä sivut haluamallasi tavalla: vedä niiden nimiä yläreunassa tai napsauta yhtä hiiren kakkospainikkeella.
- **Näkymä → Palauta kaikki asettelut…** palauttaa sovelluksen osioiden järjestyksen, koon ja näkyvyyden alkuperäiseksi. Avoinna olevat välilehdet ja niiden kansiot säilyvät ennallaan.
- **Asetukset**-osiossa on nyt neljä ryhmää ja kaksi uutta sivua. **Näppäimistö**-osiossa näkyy kuva näppäimistöstä, jossa on merkitty tavallisimmat näppäimet, ja **Resurssienhallinta**-osiossa on kaikki SpaceTiden toiminnot kyseisessä ympäristössä.
- **Tietoja**-osiossa **Mitä uutta** avaa julkaisutiedot sovelluksen kielellä. **Jaa ystävälle** kopioi lyhyen viestin, jossa on linkki SpaceTide-sovellukseen. Voit myös jättää tippiä.
- Asennusohjelma voi lisätä **SpaceTide**-sovelluksen tiedostojen selaimen oikeanpuoleiseen pikavalikkoon. Aluksi valintaruutu ei ole valittuna.
- **12 uutta kieltä**, yhteensä 37: bulgaria, kiina (perinteinen), kroatia, tanska, suomi, kreikka, heprea, unkari, norja, romania, serbia ja slovakia. Englannin eri versioita on käytössä Britanniassa ja Kanadassa, ranskan eri versioita Kanadassa ja portugalin eri versioita Portugalissa, ja niissä käytetään paikallisia sanontoja. SpaceTide käynnistyy Windows-järjestelmäsi kieliasetuksilla, ja **Asetukset → Yleiset** -kohdasta löydät kaikki kielet.
- **Linux (WSL)** näkyy omana ryhmänään sijaintia valittaessa. Voit skannata käynnissä olevia jakeluja ja liitettyjä osioita, etsiä kaksoiskappaleita ja kopioida tiedostoja niistä muualle. Tiedostonhallinta näyttää aktiiviset Linux-sijainnit erillisessä luettelossa. Kun skannaat kohteen **Tämä tietokone**, skannaus kattaa vain Windows-asemat.
- Käynnistä tarvittaessa Linux-jakelu kohdasta **Yleiskatsaus**. SpaceTide pitää sen käytettävissä skannauksen jälkeen. Kun suljet sovelluksen, se pyytää vahvistuksen ennen itse käynnistämänsä jakelun pysäyttämistä. Voit myös poistaa vahvistetun osion liitoksen polusta /mnt/wsl/ irrottamatta levyä.
- **Kaksoiskappaleet Google Drive -palvelussa** löytyvät ilman, että sinun tarvitsee ladata tiedostojasi. SpaceTide vertaa Google Driven työpöytäversiolla tietokoneellesi tallennettuja tarkistussummia, eikä se pyydä salasanaa. Voit etsiä kaksoiskappaleita yhdessä muiden levyasemien kanssa.
- **Kaksoiskappaleet OneDrivessa, Dropboxissa ja Boxissa:** tietokoneellasi olevia tiedostoja verrataan muihin tiedostoihin samalla tavalla. Vain pilvessä olevia tiedostoja ei koskaan ladata, ja SpaceTide ilmoittaa, kuinka monta tiedostoa jätettiin huomiotta. Se kertoo myös, milloin poistamasi kaksoiskappaleet poistetaan myös pilvestä.
- **Siivousluettelot** Siivous-ohjelmassa: ota käyttöön winapp2.ini, joka on luettelo yli 2 000 ohjelman jättämistä jäljistä, ja SpaceTide näyttää, mitä se löytää tietokoneeltasi. winapp3.ini on tarkoitettu asiantuntijoille, ja siinä on varoitus. Mikään ei ole valmiiksi merkitty, **Näytä sääntö** -toiminto kertoo, mistä kukin kohde on peräisin, ja luettelot päivittyvät ilman, että SpaceTide-ohjelmaa tarvitsee päivittää. Suuri kiitos [Winapp2](https://github.com/MoscaDotTo/Winapp2):lle.
- Samoilla luetteloilla voi poistaa **rekisterimerkintöjä**, kuten äskettäin avattujen tiedostojen luettelon. Tämä valitaan erikseen. SpaceTide tekee ensin varmuuskopion, ja tiedoston avaaminen palauttaa merkinnät.
- **Perusteellinen nopeustesti** kohdassa **Aseman kunto**. Valitse, mitä testataan, kuinka suuri tiedosto on ja kuinka usein kukin testi suoritetaan. Testissä käytetään sekä suuria että pieniä tiedostokokoja, joko yksi kerrallaan tai useita samanaikaisesti, ja se sisältää luku- ja kirjoitusoperaatioita sekä 16 säiettä NVMe SSD -asemille. Tulokset näytetään MB/s, GB/s, lohkoa sekunnissa tai vasteaikana. SpaceTide kertoo, ovatko tulokset tyypillisiä kyseiselle asemalle, ja merkitsee ne, jotka ovat odotettua alhaisempia.
- **Jokainen nopeustesti tallennetaan.** Kaaviossa näkyvät kaikki tietyn aseman testit, joten näet heti, jos sen nopeus on laskenut. Klikkaa mitä tahansa testiä nähdäksesi kaikki tiedot, ja **Kopioi tulokset** -toiminto lisää ne viestiin.
- **Koko levyn alueelta** luetaan kiintolevy sen alusta loppuun, ja havainnollistetaan, kuinka nopeasti tietoa voidaan lukea eri kohdista. Paikka, jossa lukeminen on hankalaa, erottuu selvästi.
- **Mitä Windows löysi asemalta.** **Aseman kunto** -osiossa näkyy, milloin Windows tarkisti aseman viimeksi virheiden varalta (chkdsk), miten tarkistus päättyi ja milloin siinä korjattiin viimeksi jotain, sekä koko raportti. SpaceTide on suoritettava järjestelmänvalvojan oikeuksilla.
- **Milloin asema tulee täyteen?** **Levyn muutokset** -ominaisuus näyttää, miten käytetty tallennustila kasvaa, ja arvioi, milloin asema tulee täyteen, jos nykyinen käyttöaste jatkuu samanlaisena kuin viime viikkoina.
- **Valitse koko osio** siivousnäkymässä joko valintaruudun avulla, joka on sen nimen vieressä, tai napsauttamalla sitä hiiren oikealla painikkeella, ja kirjoita sen nimi **Suodata nimellä** -kenttään, jotta näet vain kyseisen osion.

### Muutokset

- **Explore-osiota kutsutaan nyt nimellä Levynkäyttö**, koska se kuvaa juuri sitä: se näyttää, mikä täyttää kiintolevyjäsi. Sen kaaviot, luettelo, haku, suodattimet ja kiinnitystoiminnot ovat edelleen käytössä. Yläosassa ovat ensin **Yleiskatsaus**, **Levynkäyttö** ja **Tiedostonhallinta**, sitten muut skannaustulosten näkymät ja lopuksi työkalut.
- Levynkäyttö näyttää aluksi viisi saraketta. Luettelon leventäminen ei enää tuo näkyviin lisäsarakkeita.
- Määritä kansioiden värit käytetyn tilan tai tiedostomäärän mukaan. Voit myös valita oman värin kullekin tiedostotyypille tai käyttää samaa väriä kaikille kansioille.
- **Levynkäyttö**-näkymän oikealla klikkauksella avautuvassa valikossa on nyt vähemmän vaihtoehtoja. **Avaa Tiedostonhallinta-sivulla** -vaihtoehto on valikon yläosassa, ja kaikki muut aiemmin siellä olleet vaihtoehdot puuttuvat.
- **SpaceTide on nyt avoimen lähdekoodin ohjelmisto**, ja se on lisensoitu GNU General Public License (GPL-3.0) -lisenssillä. Voit käyttää, lukea, kehittää, muokata ja jakaa sitä. Jokaisen, joka levittää ohjelmistoa edelleen, on tarjottava sen lähdekoodi samalla lisenssillä. Aiemmat versiot säilyttävät alkuperäisen lisenssinsä.
- Kun liität tai siirrät tiedostoja **Levynkäyttö**- tai **Tiedostonhallinta**-näkymään, SpaceTide kopioi ne nyt itse ja näyttää ne **Tehtävät**-näkymässä, jossa voit keskeyttää, pysäyttää ja tarkistaa niiden tilan. Jos haluat käyttää Tiedostonhallinnan kopiointi-ikkunaa kuten aiemmin, ota **Käytä tätä ikkunaa myös SpaceTidessa** -asetus käyttöön kohdassa **Asetukset → Resurssienhallinta**.
- Kun tiedostoja pudotetaan hiiren oikealla painikkeella **Levynkäyttö**- tai **Tiedostonhallinta**-näkymään, järjestelmä kysyy, halutaanko ne kopioida vai siirtää.
- **Näkymä → Järjestä asettelu** -toiminto toimii sen mukaan, mihin hiiren viet: alaspäin vietäessä osa siirtyy sivun alareunaan, ylöspäin vietäessä yläreunaan, ja kun viet hiiren toisen osan päälle, ne vaihtavat paikkaa. Myös sivun reunan ulkopuolelle vieminen toimii.
- **Lisää tiedostoja tai kansioita…** avaa suoraan tiedostonvalitsimen, josta voit nimetä tiedostoja uudelleen, kopioida/siirtää niitä tai poistaa niitä. Navigoi käyttämällä yläreunassa olevaa polkua ja valitse haluamasi tiedostot samalla kun siirryt listassa.
- **Levyn muutokset** (aiemmin nimellä Changes) näyttää nyt tiedostojen nimet. Se luettelee kaiken uuden, kasvaneen, pienentyneen tai poistetun tiedon kahden tarkistuksen välillä, aina pienimpiin tiedostoihin asti, sekä sen, milloin se löydettiin. Ensimmäinen tarkistus tällä versiolla käynnistää tiedostoluettelon. Sitä ennen tiedetään vain 1 MB:n tai sitä suuremmat kansiot. **Äskettäin kirjoitetut tiedot** näyttää myös tiedostojen nimet.
- **Aikataulutetut tarkistukset pitävät kirjaa kaikista muutoksistasi ajan mittaan**, ja juuri tästä heidän sivunsa **Asetuksissa** alkaa nyt. Siinä näytetään, miltä tällainen kirjaus näyttää, ja siellä on painike, joka avaa **Levyn muutokset** -osion. Lisäksi siellä kerrotaan, mitä tarkistusten täytyy tehdä itsenäisesti: ne käynnistyvät järjestelmäalueelta ja Windowsin käynnistyksen yhteydessä. Ensimmäisen aseman tarkistuksen jälkeen **Levyn muutokset** -osio tarjoaa mahdollisuuden määrittää asetukset.
- **Koko kansio skannataan.** Nuolen vieressä oleva **Päivitä**-painike lukee uudelleen kaikki avoimen kansioon sisältämät tiedot tai koko aseman, jos niin haluat. Tämä kestää kauemmin kuin pelkkä Päivitä-toiminto, joka lukee vain muuttuneet tiedot, ja tämä on mainittu myös valikossa. **Ctrl+F5** suorittaa toiminnon avoimessa kansiossa. **Tiedostonhallinnassa** jokaisella paneelilla on oma nuoli. Sama komento ei enää ole sivujen valikoissa.
- **Roskakorin tyhjentäminen** on paljon nopeampaa NTFS-asemilla, ja siinä näkyy, kuinka pitkälle prosessi on edennyt. Käytettävissä ovat **Keskeytä**- ja **Pysäytä**-toiminnot. Kun olet siirtänyt jonkin kohteen roskakoriin **Poista**-toiminnolla, **Tyhjennä roskakori…** -vaihtoehto on aivan **Kumoa**-toiminnon vieressä, joten voit vapauttaa tilaa ilman, että sinun tarvitsee avata Siivousohjelmaa.
- **Toimintoloki** sisältää nyt kaikki SpaceTiden tekemät muutokset levyilläsi, mukaan lukien uudet kansiot, pakatut tiedostot ja poistetut sovellukset. Roskakorin tyhjentämisestä näet, kuinka monta kohdetta poistettiin ja kuinka paljon tilaa ne veivät. Suorituksesta, jonka keskeytit tai joka jätti jälkeensä jotain, näet, mitä tehtiin ja mitä ei.
- **Skannaushistoriasta** ja skannausajoista käy ilmi, mikä asema skannattiin **pikaskannauksella** ja mikä **tavallisella skannauksella**, sekä miksi.
- **Levytilan käytön näkymässä olevan kansioluettelon kansioilla on samat värit kuin viereisessä kaaviossa**, joten näet heti, mikä kansio vastaa mitäkin osaa kaaviosta.
- Lähes täynnä oleva asema näkyy nyt oranssina kaikkialla: **Yleiskatsauksessa**, **Levynkäytössä** ja luetteloissa, eikä vain joissakin paikoissa.
- **Aseman kunto** näyttää lämpötilan, kulumisen ja muut mittaustulokset asteikoilla, jotta näet, mikä on hyvä ja kuinka paljon arvot ovat poikenneet raja-arvosta. SMART-luettelossa on määritelty jokaisen arvon raja-arvo, ja siinä kerrotaan, milloin tietty arvo on alkanut kasvaa. **Mikä auttaisi** -osio kertoo, milloin hidas asema on lähes täynnä.
- **Tiedostonhallinta** näyttää, kuinka paljon tilaa kukin tiedosto ja kansio vie, käyttämällä palkkia niiden rivien takana. Valitsemalla **Valinnat → Kokopalkit** voit poistaa ne käytöstä.
- Aktiivisen **Tiedostonhallinta**-paneelin reunassa on ohut kehys. Käytä sen omaa **Valinnat**-valikkoa muuttaaksesi sen ulkoasua, sarakkeita ja kansioiden selaustapaa vaikuttamatta muihin paneeleihin.
- **Kopioi / Siirrä** -toiminto näyttää, kuinka paljon dataa ei mahdu kohdeasemaan, jos se on liian pieni, ja **Näytä, mikä täyttää C:**-aseman avaa kyseisen aseman **Levynkäyttö**-näkymässä.
- Valitse joukko kohdasta **Kaksoiskappaleet**, niin kartta näyttää kaikki sen kopiot kerralla. Jos joitain kopioita on kansiossa, jota kartta ei näytä, se ilmoittaa, missä ne ovat.
- Sivutustiedosto ja lepotilatiedosto eivät enää näy kartassa kohdassa **Levyn muutokset**. Yksi valintaruutu tuo ne takaisin, ja ne ovat aina luettelossa.
- **Siivous** siirtää kohteet, joissa ei ole siivottavaa, luettelon lopun **Jo siisti** -osioon. Näet myös, paljonko vapaata tilaa asemalla on nyt ja siivouksen jälkeen.
- **Nimeä uudelleen** -toiminto näyttää yläosassa, kuinka monen kohteen nimi muuttuu, kuinka monen nimi pysyy samana ja miksi.
- Luetteloiden vieressä olevissa pienissä kaavioissa käytetään tiedostotyyppien värejä, mikä helpottaa niiden tulkitsemista.
- Vie hiiren osoitin kohtaan **Poista**, **Tiedostotyypit** tai **Siivous**, niin kartalla näytetään sen sijainti, kuten muissakin luetteloissa.
- **Yleiskatsauksessa** on nyt painikkeita siellä, missä aiemmin oli vain viiva: **Mittaa nyt** -painike näyttää, kuinka paljon tilaa Puhdistus-työkalu voi vapauttaa, **Hae nyt** -painike etsii kaksoiskappaleita ja **Ajoitetut skannaukset…** -painike näyttää, mitä on muuttunut viimeisen 30 päivän aikana.
- **Kaksoiskappaleet** -osiossa näkyy, kuinka monta kopiota tietystä tiedostojoukosta on olemassa ja minkä tyyppinen tiedosto on kyseessä, eikä vain yhden kopion nimi. Alla olevissa kopioissa näkyy niiden täydelliset polut, kuten aiemminkin.
- Näkymissä **Kaksoiskappaleet** ja **Palautus** näet tulokset ja tiedostotoiminnot yhdessä. Voit tarkistaa samat sijainnit uudelleen. Ennen sijaintien vaihtamista SpaceTide kysyy, haluatko tyhjentää tulokset ja merkinnät. Säilytä ne valitsemalla **Peruuta**.
- **Palautus**-tilassa **Keskeytä**-toiminnon avulla voit jatkaa samaa hakua. **Pysäytä** lopettaa haun ja säilyttää tähän mennessä löydetyt tiedot. Voit piilottaa **Haetut asemat** -osion haun ollessa käynnissä.
- **Suurimmat tiedostot**- ja **Tiedostotyypit** -osioiden alla oleva teksti kertoo, mitä tietoja näytetään, kun mitään ei ole valittu.
- Ikkunan alareunassa oleva rivi on lyhyempi. **Lokit** avaa viimeksi käyttämäsi lokitiedoston ja laskee uusien virheiden määrän, ja suojakuvake edustaa järjestelmänvalvojan oikeuksia.
- **Levyn muutokset** -osiossa oleva kartta näyttää vain ne kohdat, joissa on tapahtunut muutoksia. Mitä suurempi ruutu, sitä merkittävämpi muutos. Napsauta ruutua löytääksesi sen luettelosta.
- **Suurimmat tiedostot** ja **Tiedostotyypit** ovat nyt täysin haettavissa, aivan kuten **Levynkäytössä**: voit hakea nimen, koon, tyypin, viimeisimmän muokkausajankohdan ja muiden ominaisuuksien perusteella. Käytettävissä on myös ohje ja luettelo viimeisimmistä hauistasi. Kirjoita `size:>1gb` tai napsauta **Yli 1 GB** -kohtaa **Suodattimet**-osiossa, jos haluat nähdä vain yli 1 gigatavun kokoiset tiedostot.
- **Opas** avautuu hakukentän vieressä. Napsauta kenttää uudelleen palataksesi äskettäisiin hakuihin ja ehdotuksiin, vaikka hakukenttään olisi jo kirjoitettu jotain. **Uudelleennimeämisen opas** avautuu sääntöjen vieressä.
- **Löytyi** ja suurennuslasi merkitsevät hakutuloksia. **Suodatettu** ja suppilo kertovat, että olet rajannut olemassa olevaa luetteloa. Hakuaika näkyy oikeassa alakulmassa ja lukumäärät sekä koot vasemmalla.
- Tyhjennä hakukenttä nähdäksesi viimeisimmät haut ja pikakuvakkeet tiedostotyypeille, -kooille ja -päivämääreille. Piilottaaksesi nämä ehdotukset, sulje ne ja valitse **Älä näytä enää** tai poista **Hakuehdotukset** käytöstä kohdassa **Asetukset → Asettelu**.
- **Kaksoiskappaleet**-toiminto näyttää löydetyt kaksoiskappaleet huomattavasti nopeammin. Kiintolevyllä kaikki suurten tiedostojen ryhmät listataan muutaman sekunnin kuluttua useiden minuuttien sijaan, ja SpaceTide jatkaa niiden vertailua samalla kun sinä tarkastelet niitä. Jos **Pienin tiedosto → Vertaa koko sisältöä** -asetus on pois päältä, haku päättyy tähän. Kopio verrataan kuitenkin edelleen kokonaisuudessaan ennen sen poistamista.
- Ikkuna pysyy nopeana, vaikka **Kaksoiskappaleet** -toiminto etsii koko kiintolevyn läpi, riippumatta siitä, kuinka monta kopiota se löytää, ja luettelo pysyy siinä kohdassa, jossa olet, kun uusia tuloksia tulee näkyviin.
- Kaksoiskappaleiden joukossa olevan **pienimmän tiedoston** koko on **mikä tahansa**, myös pienimpien tiedostojen kohdalla.
- Kaksoiskappaleiden etsintä ohittaa jälleen tiedostot, jotka eivät ole muuttuneet, ja tämä koskee nyt kaikkia NTFS-asemia.
- Kansion pysyvä poistaminen on nopeampaa, kun kaikki sen sisältö on yhdessä alikansiossa, esimerkiksi puretun projektin tapauksessa. Jokainen tiedosto tarkistetaan kuitenkin vielä ennen poistamista.
- **Palautus** löytää musiikki- ja GZIP-tiedostot aseman vapaasta tilasta nopeammin. Se luki jokaisen tiedoston aiemmin kahdesti: ensin etsiäkseen tiedoston loppua ja sitten tarkistaakseen sen.
- Kaksoiskappaleiden etsiminen järjestelmänvalvojan oikeuksilla on nyt yhtä nopeaa kuin ilman niitä. Monien tiedostojen kohdalla käytettiin lukutapaa, joka oli useimpien tietokoneiden kohdalla hitaampi.
- **SpaceTide käynnistyy nopeammin** ja vaatii vähemmän muistia. Ikkuna ja viimeisin skannaus ovat käytettävissä nopeammin, myös kun avaat kansiota sen avulla Tiedostonhallinnasta.
- **Kopioi/Siirrä**-sivu toimii nopeammin tietokoneissa, joissa ei ole erillistä näytönohjainta, ja kun käytetään etätyöpöytäyhteyttä.
- **Tallentamasi skannaukset ja kumoa-historia** vievät vähemmän tilaa tietokoneellasi, ja ne avautuvat yhtä nopeasti kuin aiemmin.
- **Suuret skannaukset** eivät kuormita tietokonettasi niin paljon. Kun poistat, nimeät uudelleen tai siirrät useita tiedostoja peräkkäin, SpaceTide tallentaa skannauksen vain kerran, kun keskeytät toiminnon, eikä jokaisen yksittäisen toimenpiteen jälkeen. Pitkät tiedostolistat, joissa on valittu useita tiedostoja, toimivat nopeammin ja vaativat vähemmän muistia.
- Kun etsitään vaihtoehtoja valinnassa **Lisää tiedostoja tai kansioita…** ja niissä ikkunoissa, joissa valitaan asemia ja kansioita, käytetään nyt myös tallennettuja hakutuloksia, joten osumat löytyvät heti, kun aiemmin SpaceTiden piti käydä asema läpi.
- **Nimeä uudelleen -toiminnossa** koko aseman tiedostot lasketaan kerralla viimeisimmän skannauksen perusteella, myös jos tiedostoja on miljoonia. Aiemmin SpaceTide luki jokaisen aseman kansiot uudelleen ja aloitti alusta aina, kun valitsit tai poistit valinnan toisesta asemasta. **Lisää** -toiminto lukee vain ne tiedot, jotka ovat muuttuneet viimeisimmän skannauksen jälkeen.
- Jos tiedostolla on useita nimiä (kiinteitä linkkejä), haku löytää sen kaikilla nimillä. Tiedoston koko lasketaan edelleen vain kerran, ja muiden nimien vieressä lukee **Jaettu**.
- Aikaisemmin katkaistut tai tekniset viestit ovat nyt kokonaisia lauseita arkikielessä, esimerkiksi: ”Suoritettiin täydellinen tarkistus, koska aseman käyttötilan muutos oli odotettua suurempi.” Jokaisen kohteen kohdalla syy siihen, miksi sitä ei kopioitu, siirretty, poistettu tai palautettu, on ilmoitettu sen nimen alla.
- Kun uusi versio julkaistaan, sen kortti avautuu automaattisesti, kun olet SpaceTidessä. Tähän asti näkyvillä oli vain **Päivitä**-painike.
- **SpaceTide Free** poistaa aiemmat 100 tiedoston ja 10 GB:n rajat kopioinnista, siirrosta, siivouksesta ja pakkauksesta. Myös ajastetut skannaukset ja levyn muutoshistoria ovat maksuttomia. Voit nimetä yksittäisiä kohteita uudelleen, palauttaa kohteita roskakorista, etsiä kaksoiskappaleita ja esikatsella palautettavia tiedostoja.
- **Maksullinen versio** tukee tiedostojen nimeämistä uudelleen erissä, pysyvästi poistettujen tiedostojen tallentamista palautuksen jälkeen sekä ylimääräisten kopioiden poistamista tai korvaamista kiinteillä linkeillä. Lisäksi saat liittämistoiminnon Resurssienhallintaan, komennon roskakorin valikkoon, levytilavaroitukset, vientitoiminnot ja komentorivin.
- Kun päivität **SpaceTide Free** -versiosta, asennusohjelma odottaa, että valitset, haluatko, että SpaceTide käsittelee kopiointitoiminnot Windowsin Resurssienhallinnassa.

### Korjaukset

- Kopiointi asemaan, jonka voi irrottaa, suoritetaan vasta, kun kaikki tiedostot ovat siinä. Pienet tiedostot USB-asemille ja kopiot ulkoisille asemille, jotka on liitetty Thunderbolt-, eSATA- tai FireWire-liitännällä, saattavat olla vielä siirtymässä, vaikka SpaceTide ilmoittaa, että prosessi on valmis. **Odota, kunnes jokainen kopio on asemalla** -asetus löytyy nyt kohdasta **Asetukset → Kopioi / Siirrä**, ja se ottaa nyt huomioon myös pienet tiedostot.
- Valmis versio voi näkyä uutena työnä, jota ei ole koskaan aloitettu. **Historia** -osio erottaa nyt valmiin työn seuraavasta tyhjästä luettelosta.
- Kun on varmistettu, ettei kohde ole enää roskakorissa, **Toimintoloki** ei enää näytä **Kumoa**-painiketta.
- Aseman vaihtaminen **Palautus**-toiminnossa voi jättää edellisen aseman tulokset näkyviin ja estää **Hae vapaasta tilasta** -toiminnon käytön. Tämä asetus koskee nyt valittua kokonaista asemaa **Pysyvästi poistetut** -osiossa.
- Roskakori-näkymässä ei enää näy ohjaimia pysyvästi poistettujen tiedostojen etsimiseen.
- Pelkästä hakuoperaattorista, kuten `video:`, koostuva haku saattoi näkyä suodattimena ilman hakuaikaa. Nyt näkyvissä ovat **Löytyi** ja ajastin.
- WSL-sijainnit saattoivat näkyä kopioinnin kohteina. Nyt SpaceTide sallii niissä vain lukemisen. Niissä ei voi nimetä, poistaa eikä siirtää tiedostoja tai poistaa kaksoiskappaleita.
- Jos poistat käytöstä asetuksissa vaihtoehdon **Kansiotason mukaan**, sivun alareuna saattaa jäädä näkyvistä. Nyt vieritysasento mukautuu, kun tasojen värit katoavat.
- **Keskeytyksen** jälkeen lisäkappaleiden määrä jatkoi kasvuaan jonkin aikaa.
- Kaksoiskappaleiden etsinnän jälkeen luettelo voi alkaa keskeltä, ja jos tiedostoja on paljon ja ne ovat värillisiä, avain, joka näkyy kartan alla, saattaa jättää pois yleisimmän tyypin.
- Kun kopiointi tai siirto vaatii järjestelmänvalvojan oikeudet, SpaceTide pyytää ne ja hoitaa tehtävän itse. Aiemmin se siirsi tehtävän Resurssienhallinnalle tai ehdotti sovelluksen käynnistämistä uudelleen. Tämä koskee liittämistä Resurssienhallinnassa sekä sivuja **Tiedostonhallinta**, **Levynkäyttö** ja **Kopioi / Siirrä**, vaikka vain osa tiedostoista vaatisi oikeudet. Voit myös luoda kansion, liittää kuvan tai purkaa tiedostoja arkistosta esimerkiksi Program Files -kansioon. Suojatun tiedoston leikkaaminen jätti aiemmin alkuperäisen paikalleen ja ilmoitti väärän syyn.
- Kun SpaceTide oli itse muuttanut jotain, esimerkiksi poistanut tiedostoja tai tyhjentänyt roskakorin, seuraava **Päivitä**-komento pystyi lukemaan koko aseman uudelleen. Suurella kiintolevyllä tämä vei puoli minuuttia. Nyt se lukee vain muutetut tiedot, kuten se tekee muulloinkin, myös silloin, kun suljet SpaceTiden muutosten jälkeen ja käynnistät sen uudelleen.
- Haku, jossa käytetään säännöllistä lauseketta, saattaa päättyä ilmoitukseen: ”Lausekkeen käsittely kestää liian kauan joissakin nimissä”, kun nimissä on hyvin pitkiä merkkijonoja, kuten Windows-kansioissa. Tällaisia nimiä haetaan nyt samalla tavalla kuin muita nimiä, mutta huomattavasti nopeammin.
- Tuhansien yksittäisten tiedostojen siirtäminen toiseen saman aseman kansioon voi viedä useita minuutteja. Nyt se vie vain muutaman sekunnin, ja tällaisen siirron **Kumoa**-toiminto on jopa kaksi kertaa nopeampi.
- Aiemmin **Ctrl+Z** saattoi heti kopioinnin, kansion luonnin tai pysyvän poiston jälkeen kumota vanhemman toiminnon, esimerkiksi siirron. Nyt pikanäppäin koskee vain viimeisintä toimintoa, jos sen voi kumota. Aiemman vaiheen **Kumoa**-painike säilyy käytettävissä.
- Levy voidaan skannata kahdesti samanaikaisesti, esimerkiksi käyttämällä **Päivitä**-toimintoa tai **Yleiskatsaus**-näkymän painiketta skannauksen aikana. Nyt jokainen levy skannataan vuorotellen. Muut levyt jätetään väliin tai niiden skannausta odotetaan.
- **Levyn muutoksia** ei havaittu jokaisen päivityksen yhteydessä. Nyt jokainen skannaus ja päivitys otetaan huomioon, olipa kyseessä yksittäinen asema, kansio tai useampi yhdessä, ja voit verrata niitä kahta valitsemaasi.
- Yhden aseman ajastettu skannaus ei päivittänyt ryhmää **Tämä tietokone** tai muuta aseman sisältävää ryhmää, joten **Levyn muutokset** ei näyttänyt niissä uutta tietoa. Nyt tiedot päivittyvät automaattisesti myös sivua katsellessasi ja uudelleenkäynnistyksen jälkeen.
- Valitusta levylistasta saattaa puuttua käytöstä poistettu tai virtuaalinen levy. Lista tarkistaa nyt, löytyykö sieltä levykirjaimia, joista ei ole annettu Windows-ilmoitusta. **Päivitä** tai paina **F5**, niin levyt päivittyvät ilman, että valintasi menetetään.
- Kun kaikki asemat on lisätty aikatauluun, SpaceTide lukee asemat kahdesti, ja voit myös skannata ne yhdessä, esimerkiksi käyttämällä **Tämä tietokone** -toimintoa. Kukin asema luetaan nyt kerran.
- Varoitukset siitä, että tallennustila on täynnä, koskevat nyt myös niitä asemia, jotka skannataan samanaikaisesti.
- Aiemmin, kun ikkuna oli suljettu, suunnitellut tarkistukset kestivät huomattavasti kauemmin kuin ikkuna avattuna, ja ne kuormittivat prosessoria. Nyt ne ovat useita kertoja nopeampia, eivätkä ne enää häiritse meneillään olevaa toimintoa.
- **Ajoitetut skannaukset** näyttivät seuraavat kolme ajankohtaa, vaikka mitään asemaa ei ollut valittu. Nyt siinä kerrotaan, mitä puuttuu.
- **Yleiskatsauksen** mukaan kaikki ryhmän asemat skannattiin, kun yksi niistä skannattiin. Jokaisella on nyt oma aikaleimansa.
- Useiden levyjen skannaus merkittiin **Skannaushistoriassa** nimellä **Tavallinen skannaus** heti, kun jokin niistä oli skannattu tällä tavalla, esimerkiksi Google Drive. Nyt siinä lukee **Pika- ja tavallinen skannaus**.
- Ensin skannattiin asema ilman järjestelmänvalvojan oikeuksia, ja se pysyi hitaammassa Tavallinen-skannauksessa jokaisen päivityksen jälkeen, vaikka myöhemmin SpaceTide suoritettiin järjestelmänvalvojan oikeuksilla. Seuraava päivitys käyttää nyt Nopeaa skannausta, ja se pysyy siinä. **Skannaushistoriasta** käy ilmi, miksi skannaus oli Tavallinen-skannaus.
- SpaceTide-ohjelma saattaa sulkeutua itsestään, kun ikkunan koko muuttuu samalla, kun **Siivous**-toiminto mittaa kohdetta uudelleen.
- SpaceTide pysyi avoinna ja näytti virheilmoituksen, kun Windows suljettiin tai päivitys asennettiin, samalla kun se kysyi, mitä tehdä, kun sovellus suljetaan.
- Kun liitit useita kohteita Tiedostonhallinnassa, nopea liittäminen saattoi puuttua siirtoluettelosta, ja sillä oli oma ikkunansa.
- Kaksi päivitystä peräkkäin ilman, että Windows käynnistetään uudelleen niiden välissä, voisi palauttaa vanhemman kopiointitoiminnon käyttöön Tiedostonhallinnassa seuraavan uudelleenkäynnistyksen yhteydessä. Asennus estää tämän nyt.
- SpaceTide käynnistyi alun perin englanniksi, vaikka olisitkin valinnut asennuksen yhteydessä toisen kielen. Nyt se avautuu valitsemallasi kielellä.
- **Tiedostotyypeissä** Windowsin sivutustiedosto ja lepotilatiedosto luokitellaan **ohjelmiksi** tai kaikki ajurit **järjestelmäksi**. Kukin niistä luokitellaan sen mukaan, mihin se nykyään kuuluu, kuten kartalla sen vieressä näkyy.
- **Poista**-toiminnon yhteydessä avautuvassa karttanäkymässä näytetään tiedostoluettelossa olevien tiedostojen kansio, mutta se pysyi siellä myös silloin, kun luettelo oli jälleen tyhjä. Nyt se näyttää kaiken sisällön uudelleen.
- Kun olet avannut **Levyn muutokset** -osion ja valinnut uuden ulkoasun, vanhan ulkoasun värit saattavat jäädä näkyviin muille sivuille.
- Arabian, persialaisen ja urdun kielissä veden osuutta osoittavan palkin lukuarvoa oli vaikea lukea **Yleiskatsaus**-näkymässä, koska palkki kulki sen läpi.
- **Aseman kunto** -toiminto tarkistaa nyt myös useimpien USB-koteloiden ja monilokeroisten DAS-laitteiden sisällä olevat kiintolevyt ja SATA SSD -levyt, näyttäen niiden lämpötilan ja SMART-arvot. Näiden levyjen kohdalla SpaceTide-ohjelma on käytettävä järjestelmänvalvojan oikeuksilla.
- Pikaskannauksen jälkeen SpaceTide luuli OneDriven, Dropboxin ja Boxin tiedostoja ja kansioita virheellisesti linkeiksi. Tiedostot jäivät siirtämättä toiselle asemalle eikä kansioita voinut nimetä uudelleen.
- Kun poistit yhden tiedoston nimen, jolla on useita (kovia linkkejä), seuraavan päivityksen jälkeen tiedoston koko katosi kokonaan. Nyt jäljellä olevalla nimellä tiedoston koko on oikein.
- **Nimeä uudelleen** -toiminto saattaa jättää huomiotta tiedoston, jonka nimi muuttuu vain suurten ja pienten kirjainten välillä, vaikka toinen tiedosto haluaisi käyttää samaa nimeä.
- Tiedostonhallinnassa aktiivinen paneeli ei enää vaihdu, kun napsautat kokoon kutistettua **Esikatselu**-ruutua.
- Tiedostonhallinnassa valokuvaseinän kuvat saattoivat muuttua yksinkertaisiksi kuvakkeiksi, kun sen paneelin koko muuttui.
- Numerot näkyvät nyt oikein venäjäksi, ukrainaksi, puolaksi, tšekiksi, slovakiksi, serbiaksi, kroatiaksi ja romaniaksi, esimerkiksi ”3 файла” eikä enää ”3 файлов”.
- Kun **Palautus** tarkistaa aseman vapaata tilaa, tarkistus ei enää juutu vioittuneeseen ZIP-tiedostoon.
- **Viimeisten 7 päivän** ja **viimeisten 30 päivän** hakutuloksissa näkyivät myös tiedostot, joiden päivämäärä oli tulevaisuudessa. Ne on nyt jätetty pois tuloksista.
- Kun vertasit kahden kansion sisältöä, tiedosto, jota ei voitu lukea, merkittiin **Muuttuneeksi**. SpaceTide ilmoittaa nyt, että sitä ei voitu lukea.
- Jos SpaceTide ei jostain syystä pystynyt lukemaan nopeustestien tuloksia hetken aikaa, seuraava testi käynnisti uuden tuloskirjauksen, ja aiemmat tulokset menetettiin. Nyt ne kuitenkin tallennetaan.
- Kuinka paljon tilaa on vielä jäljellä lähes täydessä asemassa, voi tarkistaa jokaisesta teemasta. Vaaleissa teemoissa ja suurikontrastisessa teemassa valittu asema näytti tummalta taustalla.
- Asetuksissa oleva tiedostonhallinnan esikatselu toimii nyt myös kapeissa ikkunoissa, vaikka nimikesarakkeen leveys olisi suuri.

[SpaceTide](../readme/README.fi.md) · [English](../../CHANGELOG.md)
