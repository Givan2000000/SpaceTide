<p align="center">
  <a href="../../README.md">English</a> |
  <a href="README.de.md">Deutsch</a> |
  <a href="README.es.md">Español</a> |
  <a href="README.fr.md">Français</a> |
  <a href="README.it.md">Italiano</a> |
  <a href="README.nl.md">Nederlands</a> |
  <a href="README.pl.md">Polski</a> |
  <a href="README.pt.md">Português (Brasil)</a> |
  <a href="README.sv.md">Svenska</a> |
  <a href="README.cs.md">Čeština</a> |
  <strong>Türkçe</strong> |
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

<p align="center"><sub>Bu sayfa, <a href="../../README.md">İngilizce README</a> dosyasının çevirisidir. <a href="https://github.com/zitahdev/SpaceTide/issues">Bir hata görürseniz bize bildirin</a>.</sub></p>

<div align="center">

<img src="../../src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### Sürücünüz dolu. Nedenini saniyeler içinde görün.

Windows bilgisayarınızdaki sürücüler için hızlı ve güzel bir uygulama. Onları neyin doldurduğunu gösterir, istediğiniz dosyayı yaklaşık bir milisaniyede bulur, gereksizleri temizler. Üstelik dosyaları kopyalar, yeniden adlandırır ve kurtarır.

<a href="https://www.spacetide.app/tr/get"><img src="images/tr/button-free.svg" width="250" alt="Ücretsiz indirin" /></a>
<a href="https://www.spacetide.app/tr/get"><img src="images/tr/button-full.svg" width="250" alt="Tam uygulamayı alın, tek seferlik $10" /></a>

[Web sitesi](https://www.spacetide.app/tr/) &nbsp;·&nbsp; [Neler yapar](#tour) &nbsp;·&nbsp; [Ne kadar hızlı](#speed) &nbsp;·&nbsp; [Ücretsiz mi, tam sürüm mü](#free) &nbsp;·&nbsp; [Kendiniz derleyin](#build) &nbsp;·&nbsp; [Kullanım kılavuzu](../user-guide.md)

<sub>Windows 7 SP1'den 11'e, 64 bit &nbsp;·&nbsp; [FSL-1.1-MIT lisansı](../../LICENSE.md) &nbsp;·&nbsp; [PayPal ile bağış yapın](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD)</sub>

</div>

![SpaceTide dolu bir sürücüyü harita olarak gösteriyor, en büyük klasörü açıyor ve haritayı başka grafiklere dönüştürüyor](../screenshots/tour.webp)

<p align="center"><strong>Reklam yok. Hesap yok. Taramalarınız bilgisayarınızda kalır.</strong></p>

<a id="speed"></a>

## Hızlı. Ölçtük de.

<img src="images/tr/speed-small-files.svg" alt="10.000 küçük dosyayı kopyalama: SpaceTide 0,57 s, Robocopy 1,07 s, FastCopy 1,85 s, TeraCopy 2,79 s, Windows 11,17 s" width="100%" />

<img src="images/tr/speed-large-file.svg" alt="5 GB'lık tek dosyayı kopyalama: SpaceTide 1,31 s, FastCopy 1,46 s, Robocopy 1,51 s, Windows 2,21 s, TeraCopy 3,43 s" width="100%" />

<img src="images/tr/speed-scan.svg" alt="3,3 TB'lık sürücünün haritası: SpaceTide 1,41 s, WizTree 6,56 s, WinDirStat 7,29 s, TreeSize Free 23,72 s" width="100%" />

**İstediğiniz dosya yaklaşık bir milisaniyede.** SpaceTide, yazdığınız her harfte 3 milyon dosya adının üzerinden 1,7 ms'de geçer.

**12 kopyalama testinin 10'unda en hızlısı**: Windows, Robocopy, TeraCopy ve FastCopy'ye karşı. Üstelik 20.000 dosyayı 0,43 s'de yeniden adlandırır.

Tek bir bilgisayardaki medyan süreler: Windows 11, Ryzen 9 9950X3D, Samsung 990 PRO ve Crucial T705 SSD'ler. Tarama, SpaceTide Free 1.4.0 ile ölçüldü. Kopyalamada süre, her dosya sürücüye yazılana kadar işler. Windows, Dosya Gezgini'nin kendi kopyalamasıdır, penceresi olmadan çalıştırıldı; Robocopy de dört ayardan en hızlısıyla çalıştı. Sizin sürücüleriniz ve dosyalarınızla süreler farklı olur.

[Kazanamadıklarımız dahil tüm kopyalama sonuçları](../copy-benchmarks.md) &nbsp;·&nbsp; [Tüm tarama sonuçları](../benchmarks.md) &nbsp;·&nbsp; [Web sitesindeki grafikler](https://www.spacetide.app/tr/benchmarks)

<a id="uses"></a>

## Siz onunla ne yapacaksınız?

- **Yeni oyun bu gece 80 GB istiyor.** **En büyük dosyalar** sayfasını açın; unutulmuş kayıtlar ve eski yükleyiciler en büyükten başlayarak sıralansın. **Uygulamalar ve oyunlar** her oyunun gerçekte ne kadar yer kapladığını gösterir, bitirdiklerinizi de kaldırır.
- **“Bu sürücü geçen ay yarı yarıya boştu.”** **Değişiklikler** iki taramayı karşılaştırır, hangi klasörlerin ne kadar büyüdüğünü gösterir.
- **400 GB'ın yeni SSD'ye taşınması gerekiyor.** Dosya Gezgini'nde yapıştırın, gerisini SpaceTide halletsin: tam hızda çalışır, duraklatıp sürdürebilirsiniz, asıl dosya kaldırılmadan önce de her dosya geri okunur.
- **İki milyon dosyanın içinden bir tanesi lazım.** `*.mp4 size:>1gb` yazın; siz satırı bitirmeden karşınızda.
- **Adı IMG_0001 olan 4.000 tatil fotoğrafı.** **Yeniden adlandır** onlara tarih, yer ve numara verir. Önce her yeni adı görürsünüz, isterseniz hepsini geri alırsınız.
- **Aynı fotoğrafların üç yedeği.** **Yinelenen dosyalar** yalnızca adları değil, dosyaların içindekileri karşılaştırır ve ne kadar yer geri kazanacağınızı gösterir.
- **Yanlış klasörü sildiniz.** **Kurtar** onu arar ve hangi dosyaların hâlâ sağlam olduğunu söyler.
- **Bu SSD yıpranıyor mu?** **Disk sağlığı** sade bir dille yanıtlar ve hızını yarım dakikadan kısa sürede ölçer.

<a id="tour"></a>

## Tura çıkın

### Sürücünüzü görmenin on beş yolu

Blok ne kadar büyükse o kadar çok yer kaplar. Üzerine gelin, kaydırıp içine girin, tıklayıp açın. İster tek grafik açın, ister aynı anda dört; hepsi bulunduğunuz klasörü izler.

![Aynı sürücü art arda ağaç haritası, güneş ışığı grafiği, kabarcıklar, akış grafiği, 3B pasta ve buz sarkıtı grafiği olarak](../screenshots/charts.webp)

### İstediğiniz dosyayı yaklaşık bir milisaniyede bulun

Sürücü tarandıktan sonra bir adın birkaç harfini yazın; daha parmağınız tuştan kalkmadan liste karşınızda. Boyut, tarih veya tür ekleyin, sonra bulduklarınızı Yeniden adlandır, Kopyala / Taşı veya Sil sayfasına gönderin.

![Yazılan her harfle arama sonuçları azalıyor, haritada bulundukları yerler aydınlanıyor](../screenshots/search-typing.webp)

### Gereksizleri temizleyin, boş alanın geri gelişini izleyin

**Temizleme** önbellekleri, eski güncelleme dosyalarını ve artıkları bulur, her birinin ne olduğunu söyler ve yalnızca işaretlediklerinizi siler.

![Temizleme önbellekleri birer birer kaldırırken sürücüdeki boş alan büyüyor](../screenshots/cleaning.webp)

### Binlerce dosyayı tek seferde yeniden adlandırın

Tarihler, numaralar, fotoğraf bilgileri ve şarkı etiketleri için kuralları üst üste dizin. Daha hiçbir şey değişmeden her yeni ad ekrandadır; sonradan hepsini geri alabilirsiniz.

![Bir kural yazılırken kameranın verdiği adlar tarihli ve numaralı adlara dönüşüyor](../screenshots/renaming.webp)

### Tam hızda kopyalayın ve taşıyın

Uygulamada ya da Dosya Gezgini'nde Ctrl+V ile. Dilediğiniz kadarını kuyruğa alın, istediğinizi duraklatın, her kopya da denetlensin.

![Kopyala / Taşı sayfası: neler gidiyor, ne kadar yer kaplıyor ve diğer sürücüde ne kadar yer kalıyor](../screenshots/copying.webp)

### Geri kalan her şeyin araçları da burada

<table>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/largest-files.png" alt="Bir sürücünün eski videolara göre filtrelenmiş en büyük dosyaları ve bulundukları yerler" width="100%"><br>
    <strong>En büyük dosyalar.</strong> Türe, yaşa veya ada göre sürücüdeki en büyük dosyalar. Bir bakışta neyin gidebileceğini anlarsınız.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/changes.png" alt="Sekiz hafta boyunca kullanılan alan ve büyüyen klasörler" width="100%"><br>
    <strong>Değişiklikler.</strong> Hangi klasörlerin ne zaman büyüdüğünü görün. Planlanmış taramalar sizi sürücü dolmadan uyarır.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/duplicates.png" alt="İki sürücüde kopyaları olan dosyalar ve kopyaların bulunduğu yerler" width="100%"><br>
    <strong>Yinelenen dosyalar.</strong> Sizde iki tane olan dosyalar ve birbirine benzeyen koca klasörler. Her birinden bir kopya her zaman kalır.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/apps-and-games.png" alt="Kapladıkları yere göre uygulamalar ve oyunlar, her birinin yanında bir Yüklemeyi Kaldır düğmesi" width="100%"><br>
    <strong>Uygulamalar ve oyunlar.</strong> Steam, Epic ve Battle.net oyunlarınızın ve tüm uygulamaların gerçek boyutu, yanında da bir kaldırma düğmesi.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/recover.png" alt="Bir sürücüde bulunan silinmiş dosyalar, her biri durumuyla birlikte" width="100%"><br>
    <strong>Kurtar.</strong> Silinen dosyaları Geri Dönüşüm Kutusu'nda, sürücünün kendisinde ve Windows geri yükleme noktalarında bulur, önce her birini denetler.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/drive-health.png" alt="Üç sürücünün sıcaklığı, yıpranması ve hızı, her biri için bir değerlendirmeyle" width="100%"><br>
    <strong>Disk sağlığı.</strong> Sıcaklık, yıpranma ve hız; ne anlama geldikleri ve ne yapmanız gerektiği.
  </td>
</tr>
</table>

### 28 tema, isterseniz kendi temanız

Koyu, açık, cıvıl cıvıl ya da sakin. Grafik renklerini, yazı tiplerini, simgeleri ve ilerleme çubuklarını seçin, sayfaları dilediğiniz gibi dizin ve uygulamayı 25 dilde kullanın.

![Aynı pencere art arda on bir temayla](../screenshots/themes.webp)

<details>
<summary><strong>Uygulamadaki diğer her şey</strong></summary>

- **Sil** dosyaları Geri Dönüşüm Kutusu'na taşır, kalıcı olarak siler ya da silmeden önce üzerlerine yazar. Windows'un kendisine dokunmaz.
- **Sabitlenen dizinler** bir tık uzağınızda, Ctrl+1 ile Ctrl+9 arasında.
- **Görevler** çalışan ya da bekleyen her şeyi gösterir. Duraklatın, durdurun veya sırayı değiştirin.
- **İşlem günlüğü** her kopyalamayı, taşımayı, yeniden adlandırmayı ve silmeyi saklar, geri alınabilenleri de geri alır. **Tarama geçmişi** taramalarınızı saklar.
- **Sıkıştır** oyunları ve klasörleri küçültür, hiçbir şey silmeden yer kazandırır.
- **İzinler**: tek bir dosya ya da bütün bir klasör için; CSV, Excel, HTML veya metin olarak dışa aktarılır.
- **Her şey klavyeden**: işlev tuşları, grafiklerde gezinmek için ok tuşları ve üç kısayol takımı. F1 hepsini listeler.
- **Linux (WSL)**, **exFAT** ve **FAT** sürücüleri, bir de ağ klasörleri.
- **Dışa aktarma**: taramalar, arama sonuçları ve grafikler CSV ve PNG olarak.
- **Renk körlüğü için renkler**, yüksek karşıtlıklı bir tema, daha büyük yazı ve sağdan sola Arapça, Farsça ve Urduca.
- Betikler için **komut satırı**:

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

[Kullanım kılavuzu](../user-guide.md) her sayfayı örneklerle gösterir. Yanlış bir çeviri mi gördünüz? [Bize bildirin](https://github.com/zitahdev/SpaceTide/issues).

</details>

<a id="suite"></a>

## Sürücülerinizin ihtiyaç duyacağı tek uygulama

| Yapmak istediğiniz | Çoğu kişinin kurduğu | SpaceTide'da |
| --- | --- | --- |
| Sürücüyü neyin doldurduğunu görmek | WinDirStat, WizTree veya TreeSize | **Göz at**, tek taramadan on beş grafik |
| Tam hızda kopyalamak ve taşımak | TeraCopy veya FastCopy | **Kopyala / Taşı**, Dosya Gezgini'nde Ctrl+V ile de |
| Yazarken her dosyayı bulmak | Everything | **Göz at** sayfasının arama kutusu |
| Binlerce dosyayı yeniden adlandırmak | Bulk Rename Utility | **Yeniden adlandır**, önizleme ve geri alma ile |
| Silinen dosyaları geri getirmek | Recuva | **Kurtar** |
| Sürücünün sağlığını kontrol etmek | CrystalDiskInfo | **Disk sağlığı** |

Hepsi 6,4 MB'lık tek bir indirmede.

<a id="free"></a>

## Ücretsiz başlayın. Hepsini isterseniz bir kez ödeyin.

| | SpaceTide Free | SpaceTide |
| --- | :---: | :---: |
| Her sürücüyü tarama, on beş grafiğin tümü, 28 temanın tümü | ✅ | ✅ |
| Ara, En büyük dosyalar, Yinelenen dosyalar, Değişiklikler, Disk sağlığı | ✅ | ✅ |
| Yeniden adlandırma ve geri yükleme | Bir seferde 100 dosya | ✅ Sınırsız |
| Kopyalama ve taşıma | Bir seferde 100 dosya, 10 GB | ✅ Sınırsız |
| Temizleme, sıkıştırma ve yinelenenleri kaldırma | Bir seferde 10 GB | ✅ Sınırsız |
| Silme, kaldırma ve geri alma | ✅ | ✅ |
| Dosya Gezgini'nde kopyalama, taşıma ve yapıştırma | | ✅ |
| Planlanmış taramalar, dışa aktarma, komut satırı | | ✅ |
| Fiyat | $0 | Tek seferlik $10, güncellemeler ücretsiz |

<div align="center">

<a href="https://www.spacetide.app/tr/get"><img src="images/tr/button-free.svg" width="250" alt="Ücretsiz indirin" /></a>
<a href="https://www.spacetide.app/tr/get"><img src="images/tr/button-full.svg" width="250" alt="Tam uygulamayı alın, tek seferlik $10" /></a>

</div>

Kendi bilgisayarlarınızdan istediğiniz kadarında kullanın; size göre değilse 30 gün içinde paranızı geri alın. Kaynak kodu herkese açık; dilerseniz [tam uygulamayı kendiniz ücretsiz derleyebilirsiniz](#build).

## Dosyalarınıza özen gösterir

- **Taramalarınız bilgisayarınızda kalır.** Hesap yok, reklam yok. Uygulama, daha yeni bir sürüm çıkıp çıkmadığını spacetide.app'e sorar; bunu kapatabilirsiniz. [Sorarken ne gönderir](https://www.spacetide.app/tr/privacy)
- **Olmadan önce görürsünüz.** Her silme, yeniden adlandırma ve temizleme neye dokunacağını gösterir; silinen dosyalar da siz aksini söylemedikçe Geri Dönüşüm Kutusu'na gider. Temizleme sayfası, onayladığınız öğeleri kalıcı olarak siler.
- **Asıl dosya en son gider.** Başka bir sürücüye taşırken, eskisi kaldırılmadan önce her yeni dosya geri okunur.
- **Fikrinizi mi değiştirdiniz?** Yeniden adlandırmaları ve taşımaları işlem günlüğünden geri alabilirsiniz.
- **İmzalı indirmeler.** Zitah LLC her sürümü imzalar ve her indirmenin SHA-256 değeri gösterilir.

## Başka bir araçtan mı geliyorsunuz?

<details>
<summary>SpaceTide'ın WizTree, WinDirStat, TreeSize, Everything ve diğerlerine kattıkları</summary>

| Kullandığınız araç | SpaceTide'ın kattıkları |
| --- | --- |
| [WizTree](https://www.spacetide.app/tr/wiztree-alternative) | İki taramayı karşılaştırma, yinelenenleri içeriğe göre bulma ve sürücüyü on beş grafikte görme. |
| [WinDirStat](https://www.spacetide.app/tr/windirstat-alternative) | İki tarama arasında hangi klasörlerin büyüdüğünü görme, sonra bulduklarınızı tek seferde taşıma ya da yeniden adlandırma. |
| [TreeSize](https://www.spacetide.app/tr/treesize-alternative) | Tarama geçmişi, yinelenenler, izinler, planlanmış taramalar ve komut satırı; hepsi $10'lık tek bir uygulamada, evde ve işte. |
| [SpaceSniffer](https://www.spacetide.app/tr/spacesniffer-alternative) | Ağaç haritasına ek on dört grafik daha, yanı başında sıralı bir liste ve sonradan karşılaştırabileceğiniz taramalar. |
| [Everything](https://www.spacetide.app/tr/everything-search-alternative) | Her sonucun yanında boyutu, sürücüde nerede durduğu ve tüm sonuçları tek seferde yeniden adlandırma ya da taşıma; geri alma dahil. |
| [Bulk Rename Utility](https://www.spacetide.app/tr/bulk-rename-utility-alternative) | İstediğiniz sırayla kurallar ve her adımın önizlemesi, tüm sürücüde yapılan bir aramadan gelen dosyalar ve sonradan geri alma. |
| [Recuva](https://www.spacetide.app/tr/recuva-alternative) | Her dosya, eksiksiz denmeden önce denetlenir; Windows geri yükleme noktaları da bakılacak bir yer daha. |
| [CrystalDiskInfo](https://www.spacetide.app/tr/crystaldiskinfo-alternative) | Gerekçesiyle birlikte bir değerlendirme, ne yapmanız gerektiğine dair tavsiye ve hız testi; yönetici hakları olmadan. |
| [CCleaner](https://www.spacetide.app/tr/ccleaner-alternative) | Her öğe silinmeden önce açıklanır; kayıt defteri temizleyicisi yok, arka plan hizmeti yok, abonelik yok. |

Diğer araçlar hakkında söylediklerimiz, o araçların kendi web sitelerinden gelir. [Karşılaştırma sayfaları](https://www.spacetide.app/tr/compare) kaynakları belirtir ve her aracın nerede daha iyi seçim olduğunu söyler. Bir hata mı buldunuz? [Bize bildirin](https://github.com/zitahdev/SpaceTide/issues).

</details>

## Gereksinimler

Windows 7 SP1'den Windows 11'e kadar, x64, [.NET Framework 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements) ile. Dosya Gezgini'nde SpaceTide ile kopyalamak için Windows 10 (derleme 19041 veya üstü) veya Windows 11 gerekir. SpaceTide yönetici hakları olmadan başlar ve bütün bir sürücünün en hızlı taraması için bu haklarla yeniden başlamayı önerir.

<a id="build"></a>

## Kendiniz derleyin

**Bu yolla tam uygulamayı ücretsiz derlersiniz.** Yalnızca Windows ve Microsoft'un derleme araçları gerekir.

1. [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/) uygulamasını **.NET desktop development** seçili olarak yükleyin.
2. Yukarıdan **Code → Download ZIP** seçeneğini seçin. Arşivi çıkarın ve **Spacetide.sln** dosyasını açın.
3. Araç çubuğunda **Release** seçin. **Build → Build Solution** (Ctrl+Shift+B) komutunu seçin.
4. Çıkardığınız klasörde `src\Spacetide\bin\Release\SpaceTide.exe` dosyasını açın.

Diğer derleme yolları, proje düzeni ve paketleme [İngilizce README](../../README.md#build) dosyasında.

## Daha fazla bilgi

- [Kullanım kılavuzu](../user-guide.md): uygulamanın her sayfası, örneklerle
- [SpaceTide nasıl çalışır](../how-it-works.md): Hızlı tarama, değişiklik günlüğü, kopya doğrulama, kurtarma ve disk sağlığı
- [Karşılaştırmalı testler](../benchmarks.md) ve [kopyalama testleri](../copy-benchmarks.md): sonuçlar ve kullanılanlar
- [Sürüm notları](../../CHANGELOG.md): her sürümde neler değişti
- [Katkıda bulunma](../../CONTRIBUTING.md): kaynak haritası, derleme, test ve ekran görüntüleri
- [Güvenlik ve gizlilik bildirimleri](../../SECURITY.md): bir sorunu özel olarak nasıl bildirirsiniz

## SpaceTide'ı destekleyin

SpaceTide size zaman kazandırıyorsa, [sizin için değeri kadarını PayPal ile bağışlayın](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD). Tutarı siz belirlersiniz. [Geri bildirimler ve hata raporları](https://github.com/zitahdev/SpaceTide/issues) da yardımcı olur.

## Kod imzalama politikası

Zitah LLC, SpaceTide Free dahil SpaceTide'ın Windows indirmelerini imzalar. [Sürüm yayımlama politikası](../RELEASING.md) kaynağı kimin incelediğini, indirmelerin nasıl derlendiğini ve bir imzanın nasıl denetleneceğini açıklar.

## Lisans

SpaceTide'ın kaynak kodu [Functional Source License (FSL-1.1-MIT)](../../LICENSE.md) kapsamında herkese açıktır. Onu evde ya da işte okuyabilir, derleyebilir, değiştirebilir ve kullanabilirsiniz; ancak satamaz veya rakip bir ticari üründe sunamazsınız. Ayrıca her sürüm, yayımlanmasından iki yıl sonra MIT lisanslı olur. Simge, xxHash ve ChainHash lisansları [üçüncü taraf bildirimlerinde](../../THIRD-PARTY-NOTICES.txt) yer alır.
