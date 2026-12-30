# SpaceTide · Yenilikler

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
  <a href="CHANGELOG.sr.md">Srpski</a> |
  <a href="CHANGELOG.bg.md">Български</a> |
  <a href="CHANGELOG.el.md">Ελληνικά</a> |
  <strong>Türkçe</strong> |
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

### Yeni

- **Günlükler → Bildirimler**. Son 200 ileti SpaceTide kapatılana kadar saklanır.
- **Zaman içindeki depolama alanınız.** **Disk değişiklikleri**, her saat, gün, hafta veya ayda eklenen ve boşaltılan verileri, bu işlemlerin gerçekleştiği klasörlerin renkleriyle gösterir. **Katmanlar**, her klasörün nasıl büyüdüğünü veya küçüldüğünü gösterirken, **Çizgi** ise yalnızca kullanılan alanı gösterir. Grafiğin yanında, en çok değişiklik gösteren klasörlerin her birinin yanında küçük bir çizgi bulunur. Fare tekerleğiyle yakınlaştırın, işaretçileri sürükleyin; liste ve harita, bunun arkasındaki dosyaları gösterir.
- **Saatlik taramalar.** **Disk değişiklikleri** bölümünde, bir zamanlama seçmek ve bir sonraki taramanın ne zaman yapılacağını görmek için **Otomatik tara** özelliğini kullanın. Bu özelliği destekleyen sürücülerde, SpaceTide yalnızca son taramadan sonra değişen verileri okur.
- **Ayarlanan tarama zamanlamasına göre hangi öğelerin taranacağını seçin**, **Ayarlar → Planlanmış taramalar** bölümünde: sürücüleri işaretleyin, klasörler ekleyin ve birkaçını bir adla gruplandırın. Her biri bir sonraki taramanın ne zaman yapılacağını gösterir. Farklı sürücülerin taranması aynı anda gerçekleşir ve yalnızca aynı sürücüdeki öğeler birbirini bekler.
- **Simge, bir taramanın çalıştığını gösterir.** Saat işaretinin etrafında yeşil bir halka döner ve görev çubuğu düğmesinde yeşil bir nokta belirir. **Ayarlar → Genel** bölümünden bu özelliği kapatabilirsiniz.
- **Disk alanı uyarıları** artık saat yanında görünen bir bildirimdir. SpaceTide çalışır durumda olduğu sürece, bir sürücü neredeyse dolduğunda bu bildirim belirir ve yalnızca planlı bir taramadan sonra değil, her zaman görünür. Tek bir tıklama ile sürücüyü neyin doldurduğunu görebilirsiniz ve **D: için tekrar gösterme** seçeneği, bu sürücü için uyarıları sonlandırır. **Ayarlar → Genel** bölümünden, bir sınır (paylaşım olarak veya GB cinsinden) ve izlenecek sürücüleri seçebilir veya uyarıları tamamen kapatabilirsiniz.
- **Geri Dönüşüm Kutusu için küçük bir pencere.** Geri Dönüşüm Kutusu menüsündeki **Geri Dönüşüm Kutusu’nu SpaceTide ile boşalt…** komutu onayınızı ister ve ilerlemeyi **Duraklat** ve **Durdur** düğmeleri olan ayrı bir pencerede gösterir. Bu işlem için artık SpaceTide'ın ana penceresi açılmaz.
- **Saat yanındaki simge**, SpaceTide çalışır olduğu ve penceresi açıkken görünmeye devam eder. Pencereye geri dönmek için üzerine tıklayın. **Ayarlar → Genel → Sistem tepsisi simgesini göster** seçeneği, simgeyi gizler.
- **Her grafik için renkler.** **Ayarlar → Grafikler** bölümünde artık tüm sayfaların grafikleri tek bir yerde toplanmıştır; bunlar arasında Disk değişiklikleri, Kopyala/Taşı, Yeniden Adlandır, Kurtar, Temizle ve Sürücü sağlığı da bulunmaktadır. Bu grafikler temanızı takip eder ve her birinin kendine özgü renkleri olabilir. Bir resim, tam olarak neyi değiştirdiğinizi gösterir ve önceden tanımladığınız ayarlar tüm grafikler için geçerlidir.
- **Dosya yöneticisi**, klasörlerinizle çalışabileceğiniz yeni bir sayfa: istediğiniz kadarını yan yana açın, her birinin kendi sekmeleri olsun ve bir düğme, bir kısayol tuşu, fare veya sağ tıklama menüsü kullanarak dosyaları bunlar arasında kopyalayın veya taşıyın.
- **Yeni panel varsayılanları.** **Ayarlar → Dosya yöneticisi** bölümünde, klasörler ve **Bu bilgisayar** için ayrı görünümler ve sıralama seçenekleri belirleyin. Sütun sırasını ve genişliklerini, klasörlerdeki gezinmeyi, gizli öğeleri, boyut çubuklarını ve daha fazlasını ayarlayın. Önizleme, yaptığınız seçimleri takip eder. Açık paneller, ayarlarını korur.
- **Dosya yöneticisinde arama yapın.** Bir paneldeki veya **Ctrl+F** kısayoluyla etkinleştirilen büyüteç, klasör içindeki her şeyi, tüm sürücüyü veya tüm bilgisayarı tararken yazdığınız metne göre bir ad bulur. Bu özellik, **Disk kullanımı** bölümündeki arama özelliğinin tüm avantajlarını sunar: rehber, son aramalarınız ve tür, boyut ve son değişiklik tarihine göre filtreleme seçenekleri. Sonuçlar içinde doğrudan kopyalama, yeniden adlandırma veya silme işlemleri yapabilirsiniz. Aynı zamanda daha önce taranmamış bir sürücü de taranır, böylece sonraki arama anında sonuç verir.
- **Tarama önerileri.** Köşedeki bir kart, henüz tarama yapılmamış bir sürücü bulunduğunda tarama yapma seçeneği sunar, böylece aramalarınız en başından itibaren hızlı olur. Tek bir tıklamayla tüm bilgisayarı tarayın, sürücüleri seçin veya çalışmaya devam edin. Kapatıldığında, tekrar gösterilip gösterilmeyeceği sorulur.
- **Kesintiye uğrayan taramalar fark edilir.** SpaceTide, bir tarama sırasında kapatılmışsa, bir sonraki başlatmada bunu belirtir, hala eksik olan sürücüleri gösterir ve taramayı tamamlamayı teklif eder.
- Panelleri istediğiniz gibi yerleştirin. Bir paneli diğerinin yanına, üzerine veya altına sürükleyin ve hepsinin nasıl duracağını hemen görün, bir sekme çekerek kendi başına bir panel oluşturun veya hazır bir düzen seçin. SpaceTide, panelleri, sekmelerini ve boyutlarını hatırlar.
- Bir panelden diğerine dosyaları sürükleyin ve SpaceTide, bunları kopyalamak mı yoksa taşımak mı istediğinizi soracaktır. **Seçimimi hatırla** seçeneği bu tercihi kalıcı olarak kaydeder ve **Ayarlar → Dosya yöneticisi** bölümünden tekrar erişebilirsiniz.
- **Çift tıklayın veya tek tıklayın.** Dosya Yöneticisi'nde klasörlerin nasıl açılacağını **Ayarlar → Dosya Yöneticisi** bölümünden seçin.
- **Görünüm**, bir klasörü ayrıntılı olarak, düz bir liste halinde, büyük boyutlu resimler, iki farklı boyutta küçük resimler veya fotoğraflardan oluşan bir duvar şeklinde gösterir ve **Dizin ağacı**nı bunun yanına yerleştirir. Daha büyük bir önizleme için **Boşluk** tuşuna basın ve klasörde gezinmek için ok tuşlarını kullanın.
- Dosya yöneticisinde, **Seçenekler** → **Sıralama ölçütü** seçeneğini seçin veya herhangi bir görünümde ada, boyuta, son değişiklik tarihine veya türe göre sıralamak için sağ tıklayın. Yalnızca **Ayrıntılar** görünümünde sütun başlıkları görüntülenir.
- Dosya ve klasörleri renklerle etiketleyin, not ekleyin ve bir klasör için simge seçin. Dosyayı yeniden adlandırdığınızda veya taşıdığınızda bu özellikler korunur.
- **ZIP, 7z, RAR ve TAR dosyaları** klasörler gibi açılır. İçine bakın, ihtiyacınız olanları kopyalayın, her şeyi yeni bir klasöre çıkarın veya seçtiğiniz öğelerden bir ZIP dosyası oluşturun. Çıkarma işlemi, bilgisayarınızın tüm işlemcilerini kullanır. Bir **ISO dosyası** sürücü olarak açılır. ZIP dışındaki formatlar için Windows 11 veya güncellenmiş bir Windows 10 gerekir.
- Bir panelin klasörünü, yolunun sonundaki düğmeyi kullanarak sabitleyin. Sabitlenmiş klasörleriniz ve sürücüleriniz, panellerin üzerinde tek bir satırda yer alır ve her birine tek bir tıklamayla erişebilirsiniz. Sabitlenen öğelerin sırasını sürükleyerek değiştirin. Klavye kısayolları yeni sıraya göre güncellenir.
- Bağlantısı kesilmiş veya klasörü artık bulunmayan bir **sürücü simgesine** tıklayın; SpaceTide size ne olduğunu söyler. Dosya yöneticisinde, sürücüyü tekrar bağladığınızda klasör otomatik olarak açılır.
- **Herhangi bir sayfaya dosya, klasör ve sürücüleri sürükleyip bırakın veya yapıştırın**, program uygun olanı yapar: Yeniden adlandırır, Kopyala/Taşı ve Sil seçenekleriyle listeye ekler, Yinelenenleri ve Kurtarılabilir dosyaları arar, En büyük dosyaları, dosya türlerini ve disk değişikliklerini gösterir, Uygulamalar ve oyunlar ise bir dosyanın hangi uygulamaya ait olduğunu bulur. Kopyala/Taşı işleminde **Hedef** alanına bırakılan bir klasör, hedef klasör haline gelir.
- **Kopyalanan yollar, dosyalarla aynı şekilde çalışır.** Dosya Gezgini'nde bir yolu, bir mesajı veya bir metni kopyalayın ve **Ctrl+V** tuşlarına basın: Disk kullanımı ve Dosya yöneticisi bu yola yönlendirilir ve diğer sayfalar da bu yolu kullanır. **Ctrl+Shift+C**, hiçbir şey seçili değilken açık klasörün yolunu kopyalar.
- `cmd` veya `code .` gibi bir komut yazın; komut, belirtilen dizinde çalışmaya başlayacaktır.
- **SFTP ve FTP** bağlantıları Dosya yöneticisinde açılır. Dosyalara göz atabilir ve bunları her iki yönde de kopyalayabilirsiniz. SFTP için parola veya anahtar dosyası kullanabilirsiniz. Bağlantı kesilirse SpaceTide yeniden bağlanır ve kopyalamaya devam eder. Sunucudaki dosyalarda diğer araçları kullanmak için önce dosyaları yerel bir klasöre kopyalayın.
- **Geri Al…**, daha sonra yapılan değişiklikleri geriye doğru uygulayarak çalışır. O zamandan beri aynı dosyaların adını değiştirdiyseniz veya yerlerini değiştirdiyseniz, **Geri Al…** hangi işlemlerin öncelikle geri alınması gerektiğini gösterir ve bunları doğru sırada geri alır. Her şeyi önceden kontrol eder ve hangi işlemlerin geri alınamayacağını ve nedenini belirtir; örneğin, içeriği değişmiş bir dosya veya bağlı olmayan bir sürücü. Hiçbir şey üzerine yazılmaz.
- **Kopyala/Taşı** ve **Sil** işlemlerindeki **Geçmiş**, aynı pencerede devam eden bir işleme geri dönmenizi sağlar. Başka bir liste başlatmak için devam eden bir işlemi küçültün, ardından **Geçmiş** üzerinden tekrar açın. **İşlem günlüğü**, başka bir yerden başlatılan işlemleri de kaydeder.
- **Ayarlar → Geçmiş ve veriler** bölümündeki **Geri alma geçmişi**, istediğiniz kadar veri saklar: her bir çalıştırma, seçtiğiniz sayıda çalıştırma veya belirlediğiniz alana sığacak kadar veri.
- **Karşılaştır**, iki dizin arasındaki farklılıkları gösterir. **Her iki dizini karşılaştır…**, her iki dizindeki tüm dosyaları ve içlerindeki tüm alt dizinleri yan yana listeleyerek kendi penceresinde görüntüler.
- **Hata günlüğü**, **İşlem günlüğü** ve **Tarama geçmişi**nin yanında: hangi işlemlerin başarısız olduğu, hangi dosyalarla ilgili olduğu ve nedenleri belirtilir. Bu bilgileri arayabilir ve CSV dosyası olarak kaydedebilirsiniz.
- **İmleçle üzerine gelindiğinde yollar görüntülenir:** Dosya ve klasörlerin tam yolu, imleci üzerine getirdiğinizde gösterilir. **Ayarlar → Boyutlar ve tarihler** bölümünden, bunun yerine açık olan klasörden de görüntülenmesini sağlayabilirsiniz.
- Bir internet tarayıcısından resimleri ve bir e-postadaki ekleri doğrudan bir klasöre sürükleyip bırakın.
- Dosya yöneticisindeki **Önizleme**, seçilen dosyanın, boyutunun, tarihlerinin ve özelliklerinin görüntülenmesini sağlar. Müzik ve videoları oynatabilir veya bir klasörün içeriğinin haritasını görmek için bir klasör seçebilirsiniz. **Klasör sütunları**, dosya listesinin üzerinde klasör yolunu gösterir. Bir sonraki sütunu açmak için bir klasör veya bir dosyayı seçerek aşağıda görüntüleyebilirsiniz.
- Dosya yöneticisindeki **Düzen → Hazır ayarı kaydet…** seçeneği, panelleri klasörleri ve sekmeleriyle birlikte belirli bir ad altında saklar ve tek bir tıklamayla bunları tekrar açar. **Ctrl+Shift+T** kısayolu, kapattığınız sekmeleri ve panelleri geri getirir.
- Her paneldeki **Seçenekler**, dosya adlarını türe göre renklendirmenize, klasör boyutlarını saymanıza, yeni bir pencere açmanıza, listeyi yazdırmanıza veya CSV formatına aktarmanıza olanak tanır. **Tümünü dışa aktar…** tüm panelleri birlikte dışa aktarır. Her liste, panelin arama, sıralama düzenini ve görünür sütunlarını takip eder.
- **Disk kullanımı** ve her bir dizin ağacındaki **dizin düzeyleri**: ince çizgiler, her öğenin hangi dizine ait olduğunu gösterir. Renkli çizgiler, tonlar veya renkli isimler de aynı işlevi görür; **Ayarlar → Disk kullanımı** bölümünde, hangisinin okunması sizin için daha kolay olduğuna karar verebilirsiniz.
- **Disk kullanımı** bölümünün altındaki şerit, seçilen klasörün hangi tür dosyalarla dolduğunu gösterir ve boyut çubukları, her klasörün adının başladığı yerden itibaren çizilir.
- **Disk kullanımı**, arama sonuçlarını dosya türüne ve konumdaki pay oranına göre ayrıştırır. Alt kısımda en büyük eşleşme gösterilir ve yalnızca dosyalar için ortalama boyut belirtilir.
- **Dosya yöneticisi sayfasında aç** ve **Disk kullanımı sayfasında göster** seçenekleri sağ tıklama menüsünde bulunur; böylece diğer sayfadaki bir dosya veya klasör üzerinde işlem yapmaya devam edebilirsiniz. Aynı menüdeki **Araçlar** bölümü, seçilen dosya veya klasörleri yeniden adlandırma, yinelenenleri bulma, kopyalama/taşımaya, silmeye veya geri yüklemeye olanak tanır.
- **Dosya yöneticisinde kopyalama, taşıma ve yapıştırma** işlemleri, SpaceTide'ın kendi motoru üzerinde çalışır; bu motor, Kopyala/Taşı komutunda kullanılanla aynıdır.
- Dosya yöneticisindeki **Yeni** özelliği sayesinde, Windows'ta programlarınızın sunduğu herhangi bir türde dosya (örneğin, bir Word belgesi), klasör veya metin dosyası oluşturabilirsiniz.
- **Ctrl+V** tuşlarına basarak bir ekran görüntüsü **yapıştırın**, ardından Dosya Yöneticisi bu görüntüden bir resim oluşturacaktır. **Yapıştır** seçeneği sağ tıklama menüsünde bulunur ve yapıştırdığınız içerik seçili olarak işaretlenir.
- **Sil**, size bulunduğunuz yerde bir kez sorar: **Geri Dönüşüm Kutusu** veya **Kalıcı olarak sil**. **Yöntem** bölümünde, dosyaların önce üzerine yazılmasını sağlayabilirsiniz.
- Dosya yöneticisinde, ana hat aktif paneli gösterir. Üç veya daha fazla panel varsa, **Yer değiştir**, **Aynı klasör** ve **Karşılaştır** için panelleri seçmek üzere sekmelerinin yanındaki kutuları işaretleyin veya başlıklarına **Ctrl+tıklayın**.
- Her sekme, kendi **Bu Bilgisayar** görünümünü hatırlar. Yalnızca geçerli klasörde arama yapın, bir veya daha fazla etiket rengine göre filtre uygulayın veya bir Windows kısayolu oluşturmak için bir dosyaya sağ tıklayın.
- **Yalnızca tek bir renk.** Bir grafik veya haritanın açıklama bölümünde bir renge tıklayın; yalnızca o renkteki dosyalar vurgulanır. Bu şekilde kalmasını sağlamak için tekrar tıklayın ve her şeyi görmek için bir kez daha tıklayın.
- Sayfaları istediğiniz sıraya koyun: üst kısımdaki isimlerini sürükleyerek veya bir sayfaya sağ tıklayarak düzenleyebilirsiniz.
- **Görünüm → Tüm düzenleri sıfırla…** seçeneği, uygulama içindeki bölümlerin sırasını, boyutlarını ve görünürlüğünü önceki haline döndürür. Açık sekmeler ve klasörleri olduğu yerde kalır.
- **Ayarlar** bölümü artık dört gruptan oluşuyor ve iki yeni sayfa içeriyor. **Klavye**, bir klavye resminin üzerinde günlük olarak kullanılan tuşları gösteriyor ve **Dosya Gezgini**, SpaceTide'ın orada yaptığı her şeyi içeriyor.
- **Hakkında** bölümünde, **Yenilikler** seçeneği uygulamanızın dilinde yayın notlarını açar. **Bir arkadaşla paylaş** seçeneği, SpaceTide bağlantısı içeren kısa bir mesajı kopyalar. Ayrıca bahşiş de bırakabilirsiniz.
- Kurulum işlemi, Dosya Gezgini'nin sağ tıklama menüsüne **SpaceTide…** öğesini ekleyebilir. Başlangıçta bu seçenek işaretli değildir.
- **12 dil daha**, toplamda 37 dil: Bulgarca, Çince (Geleneksel), Hırvatça, Danca, Fince, Yunanca, İbranice, Macarca, Norveççe, Romence, Sırpça ve Slovakça. İngiliz İngilizcesi ve Kanada İngilizcesi, Kanada Fransızcası ve Portekiz Portekizcesi, bu bölgelerdeki insanların farklı şekilde kullandığı kendine özgü kelimelere sahiptir. SpaceTide, Windows sisteminizde kullanılan dilde başlar ve **Ayarlar → Genel** bölümünde tüm diller mevcuttur.
- Konum seçicisinde **Linux (WSL)** için ayrı bir grup var. Çalışan dağıtımları ve bağlanmış bölümleri tarayabilir, yinelenen dosyaları bulabilir ve dosyaları buradan başka konumlara kopyalayabilirsiniz. Dosya yöneticisi, çalışan Linux dağıtımlarındaki konumları ayrı bir bölümde listeler. **Bu bilgisayar** taraması yalnızca Windows sürücülerini kapsar.
- Gerektiğinde **Genel bakış** bölümünden bir Linux dağıtımı başlatın. SpaceTide, taramadan sonra dağıtımı kullanılabilir durumda tutar. Uygulamadan çıkarken kendi başlattığı bir dağıtımı durdurmadan önce onay ister. Diski ayırmadan /mnt/wsl/ altındaki doğrulanmış bir bölümün bağlantısını da kaldırabilirsiniz.
- **Google Drive'daki yinelenen dosyalar**, dosyalarınızı indirmeden tespit edilir. SpaceTide, masaüstü için olan Google Drive'ın bilgisayarınızda zaten bulunan sağlama toplamlarını karşılaştırır ve herhangi bir şifre istemez. Diğer sürücülerinizle birlikte arama yapabilirsiniz.
- **OneDrive, Dropbox ve Box'ta Yinelenen Dosyalar:** Bilgisayarınızdaki dosyalar diğerleriyle aynı şekilde karşılaştırılır. Yalnızca bulutta bulunan dosyalar asla indirilmez ve SpaceTide, kaç tanesinin göz ardı edildiğini belirtir. Ayrıca, kaldırdığınız kopyaların buluttan da silindiği zamanı size bildirir.
- Temizleme işleminde yer alan **temizleme listeleri**: winapp2.ini'yi etkinleştirin; bu liste, 2.000'den fazla programın geride bıraktığı öğeleri içerir ve SpaceTide, bilgisayarınızda bulduğu öğeleri gösterir. winapp3.ini ise uzmanlar için hazırlanmıştır ve bir uyarı içerir. Hiçbir öğe sizin için işaretlenmemiştir; **Kuralı göster** özelliği, her öğenin nereden geldiğini belirtir ve listeler, SpaceTide'ın yeni bir sürümüne ihtiyaç duymadan güncellenir. [Winapp2](https://github.com/MoscaDotTo/Winapp2)'ye çok teşekkürler.
- Aynı listeler, örneğin son zamanlarda açılmış dosyalar gibi, **kayıt defteri girdilerini** temizleyebilir. Bu da başlı başına bir seçenektir. SpaceTide öncelikle bir yedek oluşturur ve dosyayı açmak her şeyi eski haline getirir.
- **Disk sağlığında kapsamlı bir hız testi** yapın. Hangi testin yapılacağını, dosya boyutunu ve her testin ne sıklıkta çalışacağını seçin. Büyük ve küçük bloklar, tek tek veya aynı anda birden fazla blok, birlikte okuma ve yazma işlemleri ve NVMe SSD’ler için 16 iş parçacığı seçenekleri mevcuttur. Sonuçları MB/s, GB/s, saniyedeki blok sayısı veya yanıt süresi olarak görüntüleyin. SpaceTide, sonuçların bu tür bir sürücü için normal olup olmadığını belirtir ve daha düşük olan değerleri işaretler.
- **Her hız testi kaydedilir.** Bir grafik, bir sürücünün tüm testlerini gösterir, böylece performansının zamanla azalıp azalmadığını hemen görebilirsiniz. Bir teste tıklayarak tüm detaylarını görüntüleyebilir ve **Sonuçları kopyala** seçeneği ile sonuçları bir mesaja ekleyebilirsiniz.
- **Tüm disk boyunca**, bir sabit diski başlangıcından sonuna kadar okur ve her yerde ne kadar hızlı olduğunu gösterir. Okuma işleminde sorun yaşadığı bir yer belirgin şekilde fark edilir.
- **Windows bir diskte ne buldu.** **Disk sağlığı**, Windows'un bir diski en son ne zaman hatalara karşı kontrol ettiğini (chkdsk), bu işlemin nasıl sonuçlandığını ve en son ne zaman bir şeyi onardığını gösterir ve tüm raporu görüntüler. SpaceTide'ın yönetici olarak çalıştırılması gerekir.
- **Sabit disk ne zaman dolacak?** **Disk değişiklikleri**, kullanılan alanın nereye doğru ilerlediğini gösterir ve son haftalardaki hızla devam ederse, sabit diskin ne zaman dolacağını tahmin eder.
- Temizleme işleminde, bir bölümün adının yanındaki kutuyu işaretleyerek veya sağ tıklayarak **tüm bir bölümü işaretleyin** ve yalnızca o bölümü görmek için **Ada göre filtrele** alanına adını yazın.

### Değiştirildi

- **Explore** artık **Disk kullanımı** olarak adlandırılıyor, çünkü amacı tam olarak bu: sürücülerinizin neyle dolduğunu gösteriyor. Grafikleri, listesi, arama özelliği, filtreleri ve işaretleme seçenekleri hala mevcut. En üstte **Genel bakış**, **Disk kullanımı** ve **Dosya yöneticisi** yer alıyor, ardından taramalarınızın diğer görünümleri ve son olarak araçlar geliyor.
- Disk kullanımı başlangıçta beş sütun gösterir. Listeyi genişlettiğinizde artık ek sütunlar görünmez.
- Klasör renklerini kullanılan alana veya dosya sayısına göre ayarlayın. Her dosya türü için ayrı bir renk seçebilir veya tüm klasörlerde aynı rengi kullanabilirsiniz.
- **Disk kullanımı** bölümündeki sağ tıklama menüsü artık daha kısa. **Dosya yöneticisi sayfasında aç** seçeneği en üstte ve menüde bulunmayan öğeler de orada listeleniyor.
- **SpaceTide artık açık kaynaklıdır** ve GNU Genel Kamu Lisansı (GPL-3.0) altında sunulmaktadır. Kullanabilir, inceleyebilir, geliştirebilir, değiştirebilir ve paylaşabilirsiniz. Bu yazılımı başkasına ileten herkes, kaynak kodunu aynı lisans altında sunmakla yükümlüdür. Önceki sürümler, orijinal olarak geldikleri lisansı korur.
- **Disk kullanımı** ve **Dosya yöneticisi** içinde yapıştırdığınız veya sürükleyip bıraktığınız dosyalar artık doğrudan SpaceTide tarafından kopyalanır ve **Görevler** bölümünde görüntülenir; burada bu dosyaları duraklatabilir, durdurabilir ve inceleyebilirsiniz. Dosya Gezgini'nin kopyalama penceresini daha önce olduğu gibi kullanmak için, **Ayarlar → Dosya Gezgini** bölümünde **Bu pencereyi SpaceTide içinde de kullan** seçeneğini etkinleştirin.
- **Disk kullanımı** ve **Dosya yöneticisi** içinde sağ fare tuşuyla bırakılan dosyalar, bunların kopyalanıp kopyalanmayacağı veya taşınıp taşınmayacağı sorusunu sorar.
- **Görünüm → Düzeni Ayarla** seçeneği, fareyi nereye hareket ettirdiğinize göre çalışır: aşağıya doğru hareket ettirmek bir bölümü en alta, yukarıya doğru hareket ettirmek en üste yerleştirir ve başka bir bölümün üzerine hareket ettirmek iki bölümün yerini değiştirir. Sayfa kenarının ötesine hareket ettirmek de işe yarar.
- **Dosya veya dizin ekle…** seçeneği, Yeniden Adlandır, Kopyala/Taşı ve Sil işlemleri için doğrudan dosya seçim aracını açar. Listenin üzerindeki yol üzerinden gezinin ve seçimlerinizi yaparken işaretlemelerinizi koruyun.
- **Disk değişiklikleri**, daha önce "Değişiklikler" olarak adlandırılıyordu, artık dosyaların adını gösteriyor. İki tarama arasında yeni eklenen, büyüyen, küçülen veya silinen her şeyi, en küçük dosyaya kadar ve bulundukları zamanı listeleyerek gösterir. Bu sürümle yapılan ilk tarama, dosya listesini başlatır. Bundan önce yalnızca 1 MB veya daha büyük klasörler biliniyordu. **Son yazılan veriler** de dosyaların adını gösterir.
- **Zamanlanmış taramalar, zaman içindeki tüm değişikliklerinizin kaydını tutar** ve bu, **Ayarlar** bölümündeki sayfanın şimdi başlattığı şeydir. Bu tür bir kaydın nasıl göründüğünü gösterir, bir düğme **Disk değişiklikleri** bölümünü açar ve taramaların kendi kendine çalışması için gerekenler de burada belirtilmiştir: sistem tepsisi ve Windows ile birlikte başlatma. Bir sürücünün ilk taramasından sonra, **Disk değişiklikleri**, bunları ayarlama seçeneği sunar.
- **Yalnızca bir klasörün tam taraması.** **Yenile** düğmesinin yanındaki ok, açık klasördeki her şeyi veya isterseniz tüm sürücüyü yeniden okur. Bu işlem, yalnızca değişenleri okuyan Yenile işleminden daha uzun sürer ve menüde bu belirtilir. **Ctrl+F5**, açık klasör için bu işlemi gerçekleştirir. **Dosya yöneticisi**nde, her panelin kendi oku vardır. Aynı komut artık sayfaların menülerinde bulunmuyor.
- **Geri Dönüşüm Kutusu'nu boşaltmak**, NTFS sürücülerinde çok daha hızlıdır ve işlemin ne kadar ilerlediğini gösterir; ayrıca **Duraklat** ve **Durdur** seçenekleri de mevcuttur. Bir şeyi **Sil** seçeneğiyle Geri Dönüşüm Kutusu'na taşıdıktan sonra, **Geri Dönüşüm Kutusu'nu boşalt…** seçeneği hemen **Geri Al** seçeneğinin yanında bulunur, böylece Temizleme'yi açmadan alanı boşaltabilirsiniz.
- **İşlem günlüğü**, SpaceTide'ın sürücülerinizde yaptığı tüm değişiklikleri, yeni klasörleri, sıkıştırılmış dosyaları ve kaldırılan uygulamaları içerir. Geri Dönüşüm Kutusu'nu boşaltmak, kaç öğenin silindiğini ve ne kadar yer kapladıklarını gösterir. Durdurduğunuz veya bir şey bırakmış olabilecek bir işlem, nelerin yapıldığını ve nelerin yapılmadığını belirtir.
- **Tarama geçmişi** ve tarama süreleri, hangi sürücünün **Hızlı tarama** ile ve hangisinin **Standart tarama** ile okunduğunu ve bunun nedenini gösterir.
- **Disk Kullanımı bölümündeki klasör listesi, yanındaki grafikteki renklere sahiptir**, böylece hangi klasörün grafiğin hangi bölümünü temsil ettiğini hemen görebilirsiniz.
- Neredeyse dolmuş bir sürücüde artık her yerde, **Genel Bakış** bölümünde, **Disk Kullanımı** bölümünde ve listelerde sarı renk görülüyor; sadece bazı yerlerde değil, her yerde.
- **Disk sağlığı**, sıcaklık, aşınma ve diğer ölçümleri ölçekler üzerinde gösterir, böylece hangi değerlerin normal olduğunu ve limitin ne kadar aşıldığını görebilirsiniz. SMART listesi, her bir değer için limiti belirtir ve bir sayacın ne zamandan beri arttığını gösterir. **Neler yardımcı olur** özelliği, yavaşlayan bir diskin ne zaman neredeyse dolmaya başladığını belirtir.
- **Dosya yöneticisi**, her dosya ve klasörün ne kadar yer kapladığını, satırlarının arkasındaki bir çubukla gösterir. **Seçenekler → Boyut çubukları** seçeneği bu özelliği devre dışı bırakır.
- Etkin **Dosya yöneticisi** panelinin ince bir çerçevesi vardır. Diğer panelleri değiştirmeden görünümünü, sütunlarını ve klasörlerdeki gezinmesini değiştirmek için kendi **Seçenekler** menüsünü kullanın.
- **Kopyala / Taşı**, hedef konum çok küçük olduğunda ne kadarının sığmadığını gösterir ve **C sürücüsünün neyle dolduğunu gör** seçeneği, o sürücüyü **Disk kullanımı** bölümünde açar.
- **Yinelenen dosyalar** bölümünden bir dosya kümesi seçin; harita, bu kümedeki tüm kopyaları aynı anda gösterir. Haritada görüntülenmeyen bazı dosyalar bir klasördeyse, harita bunların nerede olduğunu belirtir.
- Sayfa dosyası ve uyku dosyası artık **Disk değişiklikleri** bölümünde haritayı kaplamıyor. Tek bir işlemle bu dosyalar geri getirilebilir ve liste her zaman bu dosyaları içerir.
- **Temizleme** işlemi, temizlenecek bir şey bulunmayan öğeleri listenin sonuna taşıyarak **Zaten temiz** olarak işaretler ve sürücüde şu anda ne kadar boş alan olduğunu ve işlemin ardından ne kadar boş alan olacağını gösterir.
- **Yeniden adlandır** özelliği, listenin en üstünde kaç ismin değiştirildiğini, kaçının aynı kaldığını ve bunun nedenini gösterir.
- Listelerin yanındaki küçük grafikler, dosya türlerinin renklerini gösterir ve daha kolay okunabilir.
- **Sil**, **Dosya türleri** veya **Temizleme** sayfasında fare işaretçisini bir satırın üzerine getirdiğinizde, diğer listelerde olduğu gibi öğenin konumu haritada gösterilir.
- **Genel bakış** bölümünde, daha önce sadece bir çizgi bulunan yerlerde şimdi şu düğmeler yer alıyor: Temizleme aracının ne kadar alan boşaltabileceğini öğrenmek için **Şimdi ölç**, yinelenen dosyaları bulmak için **Şimdi ara** ve son 30 günde neler değiştiğini görmek için **Zamanlanmış taramalar….**
- **Yinelenen dosyalar**, bir dosya kümesinde kaç tane kopyanın bulunduğunu ve bu kopyaların ne tür dosyalar olduğunu gösterir; sadece bir tanesinin adını göstermek yerine. Aşağıdaki kopyaların tam dosya yolları, daha önce olduğu gibi belirtilmiştir.
- **Yinelenen dosyalar** ve **Kurtar** seçenekleri, sonuçları ve dosya işlemleriyle ilgili bilgileri bir arada tutar. Aynı konumları tekrar tarayabilirsiniz. Konumlar arasında geçiş yapmadan önce SpaceTide, sonuçları ve işaretleri silip silmemeniz gerektiğini sorar. Bunları saklamak için **İptal** seçeneğini seçin.
- **Kurtar** sayfasında **Duraklat** düğmesine bastıktan sonra aynı taramaya devam edebilirsiniz. **Durdur** taramayı sonlandırır ve o ana kadar bulunan sonuçları saklar. Tarama sırasında **Aranan sürücüler** bölümünü daraltabilirsiniz.
- **En büyük dosyalar** ve **Dosya türleri** başlıklarının altındaki açıklama, herhangi bir öğe seçilmediğinde listede nelerin görüntülendiğini belirtir.
- Pencerenin altındaki satır daha kısadır. **Günlükler**, en son kullandığınız günlüğü açar ve yeni hataları sayar; bir kalkan ise yönetici haklarını temsil eder.
- **Disk değişiklikleri** bölümündeki harita, yalnızca değişen kısımları gösterir. Kutu ne kadar büyükse, değişiklik de o kadar büyüktür. Listede ilgili değişikliği bulmak için birine tıklayın.
- **En büyük dosyalar** ve **Dosya türleri** için artık kapsamlı bir arama özelliği mevcut; bu özellik, **Disk kullanımı** bölümündekiyle aynı şekilde çalışır: ada, boyuta, türe, son değişiklik tarihine ve daha fazlasına göre arama yapabilirsiniz. Ayrıca, rehber ve son aramalarınız da size yardımcı olur. Yalnızca 1 GB’tan büyük dosyaları görmek için `size:>1gb` yazın veya **Filtreler** bölümü altındaki **1 GB’tan Fazla** seçeneğine tıklayın.
- **Kılavuz**, arama alanının yanında açılır. Yakın zamanda yapılan aramalara ve önerilere geri dönmek için alana tekrar tıklayın; bu işlem, bir sorgu zaten girilmiş olsa bile geçerlidir. **Yeniden adlandırma kılavuzu**, kuralların yanında açılır.
- **Bulunan** etiketi ve büyüteç simgesi arama sonuçlarını gösterir. Mevcut bir listeyi daralttığınızda ise **Filtrelenen** etiketi ve huni simgesi görünür. Arama süresi sağ altta, öğe sayıları ve boyutları solda gösterilir.
- Son arama sonuçlarını ve dosya türleri, boyutlar ve tarihler için kısayolları görmek için arama alanını temizleyin. Bu önerileri gizlemek için bunları kapatın ve **Bir daha gösterme** seçeneğini işaretleyin veya **Ayarlar → Düzen** bölümünde **Arama önerileri** özelliğini devre dışı bırakın.
- **Yinelenen dosyalar**, bulduğu sonuçları çok daha kısa sürede gösterir. Bir sabit diskte, büyük boyutlu dosyaların tüm kümeleri birkaç saniye içinde listelenir; bu, birkaç dakika önceye göre çok daha hızlıdır. Siz bakarken SpaceTide, dosyaları tam olarak karşıtmaya devam eder. **En küçük dosya → Tam içeriği karşılaştır** seçeneği devre dışı bırakıldığında arama işlemi burada sona erer. Silinmeden önce yine de bir kopyanın tam içeriği karşılaştırılır.
- **Yinelenen dosyalar** tüm sürücüyü tararken kaç kopya bulursa bulsun pencere hızlı yanıt verir. Yeni sonuçlar eklendiğinde listede bulunduğunuz yer değişmez.
- En küçük dosyaları da aramaya katmak için Yinelenen dosyalar sayfasındaki **En küçük dosya** menüsünden **Her boyut** seçeneğini seçin.
- Yine aynı dosyaları ararken, değişmemiş dosyalar atlanacak ve bu işlem artık tüm NTFS sürücülerinde geçerli olacak.
- Bir klasörü tamamen silmek, içindeki her şeyin tek bir ana klasörün altında düzenlendiği durumlarda (örneğin, açılmamış bir proje gibi) daha hızlıdır. Her dosya silinmeden önce kontrol edilir.
- **Kurtar**, bir sürücünün boş alanında müzik ve GZIP dosyalarını daha hızlı bulur. Daha önce her bir dosyayı iki kez okuyordu: birincisi dosyanın sonunu bulmak için, ikincisi ise doğruluğunu kontrol etmek için.
- Yönetici olarak yinelenen dosyaları arama işlemi artık daha hızlı. Birçok dosya için, çoğu bilgisayarda daha yavaş olan bir okuma yöntemi kullanılıyordu.
- **SpaceTide daha hızlı açılır** ve daha az belleğe ihtiyaç duyar. Pencere ve son taramanız daha kısa sürede görüntülenir; ayrıca Dosya Gezgini'nden bir klasörü açtığınızda da bu durum geçerlidir.
- **Kopyala / Taşı** sayfası, grafik kartı olmayan ve Uzak Masaüstü üzerinden bağlanan bilgisayarlarda daha hızlı yanıt verir.
- **Kaydedilmiş taramalar ve geri alma kayıtları**, bilgisayarınızda daha az yer kaplar ve eskisi gibi hızlı bir şekilde açılır.
- **Büyük boyutlu taramalar**, bilgisayarınızda daha az yer kaplar. Birkaç öğeyi art arda sildiğinizde, yeniden adlandırdığınızda veya taşıdığınızda, SpaceTide her işlemden sonra değil, işlemi duraklattığınızda taramayı kaydeder. Bu sayede, çok sayıda dosya içeren uzun listeler daha hızlı yanıt verir ve daha az bellek kullanır.
- **Dosya veya dizin ekle…** seçeneğinde ve sürücüleri ve dizinleri seçmenizi sağlayan pencerede yapılan aramalarda artık daha önce kaydedilmiş taramalarınız da kullanılıyor; böylece, SpaceTide’ın daha önce sürücüde tek tek arama yapması gerekirken, eşleşmeler anında bulunuyor.
- **Yeniden Adlandır işleminde tüm sürücüler** son taramanızdan itibaren tek seferde sayılır; bu, milyonlarca dosyayı da içerir. Daha önce SpaceTide, sürücüdeki her klasörü tekrar okuyor ve başka bir sürücüyü seçtiğiniz veya seçimini kaldırdığınız her seferinde baştan başlıyordu. **Ekle** özelliği ise yalnızca taramadan sonra değişenleri okur.
- Bir dosyanın birden çok adı (sabit bağlantısı) varsa dosyayı bu adların her biriyle bulabilirsiniz. Boyutu yine yalnızca bir kez hesaba katılır ve diğer adların yanında **Paylaşılan** yazar.
- Önceden eksik veya teknik terimler içeren mesajlar, artık günlük dilde kullanılan tam cümleler şeklinde ifade ediliyor; örneğin, “Sabit diskin kullandığı alan beklenenden daha fazla değiştiği için kapsamlı bir tarama yapıldı.” Her listede, bir öğenin neden kopyalanmadığı, taşınmadığı, silinmediği veya geri yüklenmediği, ilgili öğenin adının hemen altında belirtiliyor.
- Yeni bir sürüm yayınlandığında, SpaceTide içinde bulunurken ilgili kart otomatik olarak açılır. Şimdiye kadar yalnızca **Güncelle** düğmesi görünüyordu.
- **SpaceTide Free** ile kopyalama, taşıma, temizleme ve sıkıştırma işlemlerinde artık 100 dosya ve 10 GB sınırları yok. Planlanmış taramalar ve disk değişiklik geçmişi de ücretsiz. Öğeleri tek tek yeniden adlandırabilir, Geri Dönüşüm Kutusu'ndaki öğeleri geri yükleyebilir, yinelenen dosyaları bulabilir ve kurtarılabilir dosyaları önizleyebilirsiniz.
- **Ücretli sürüm** öğeleri topluca yeniden adlandırmanıza, kalıcı olarak silindikten sonra kurtarılan dosyaları kaydetmenize ve yinelenen dosya gruplarındaki fazla kopyaları silmenize veya sabit bağlantılarla değiştirmenize olanak tanır. Ayrıca Dosya Gezgini'nde SpaceTide ile yapıştırma, Geri Dönüşüm Kutusu menü komutu, azalan disk alanı uyarıları, dışa aktarma ve komut satırı desteği sunar.
- **SpaceTide Free** sürümünden yükseltirken kurulum programı, Dosya Gezgini'ndeki yapıştırma işlemlerini SpaceTide'ın yönetip yönetmeyeceğini seçmenizi bekler.

### Düzeltmeler

- Çıkarılabilir bir sürücüye yapılan bir kopya işlemi, yalnızca tüm dosyalar sürücüye yüklendiğinde tamamlanır. USB sürücülerdeki küçük dosyalar ve Thunderbolt, eSATA veya FireWire üzerinden harici sürücülere yapılan kopyalar, SpaceTide işlemin bittiğini bildirdiğinde hala aktarımda olabilir. Artık **Ayarlar → Kopyala / Taşı** bölümünde bulunan **her kopya sürücüye yazılana kadar bekle** seçeneği, küçük dosyalar için de geçerlidir.
- Tamamlanmış bir kopyalama işlemi hiç başlatılmamış yeni bir iş gibi görünebiliyordu. **Geçmiş** artık tamamlanan işi sonraki boş listeden ayırıyor.
- **İşlem günlüğü**, öğenin artık Geri Dönüşüm Kutusu'nda olmadığı doğrulandıktan sonra bile **Geri al** seçeneğini gösterebiliyordu. Kullanılamayan işlem artık gizleniyor.
- **Kurtar** sayfasında sürücü değiştirdiğinizde önceki sürücünün sonuçları ekranda kalabiliyor ve **Boş alan ara** kullanılamıyordu. Bu seçenek artık **Kalıcı olarak silinmiş** sekmesinde tamamını seçtiğiniz sürücü için geçerli.
- Geri Dönüşüm Kutusu görünümü artık kalıcı olarak silinen dosyaları tarama seçeneklerini göstermiyor.
- Yalnızca `video:` gibi bir işleçten oluşan sorgular filtre olarak görünebiliyor ve arama süresi gösterilmiyordu. Artık **Bulunan** etiketi ve süre göstergesi görünüyor.
- WSL konumları yanlışlıkla kopyalama hedefi olarak görünebiliyordu. Bu konumlar artık SpaceTide'da salt okunur. Buradaki öğeleri yeniden adlandıramaz, taşıyamaz veya silemezsiniz. Bu kısıtlama yinelenen dosyaları kaldırırken de geçerlidir.
- Ayarlar'da "**Dizin seviyesine göre**" seçeneğini devre dışı bırakmak, sayfanın alt kısmının görünümden kaybolmasına neden olabilir. Artık seviye renkleri kaybolduğunda, kaydırma konumu buna göre ayarlanır.
- **Duraklat** düğmesine bastıktan sonra fazla kopya sayısı bir süre daha artıyordu.
- Yinelenen bir arama yapıldıktan sonra, liste ortadan başlayabilir ve renkli birçok dosya olduğunda, harita altındaki anahtar en yaygın türü dışarıda bırakabilir.
- Kopyalama veya taşıma için yönetici hakları gerektiğinde SpaceTide bu hakları ister ve işlemi kendisi yapar. Eskiden işi Dosya Gezgini'ne devrediyor veya yeniden başlatmayı öneriyordu. Bu değişiklik Dosya Gezgini, **Dosya yöneticisi** ve **Disk kullanımı** sayfalarındaki yapıştırma işlemleri ile **Kopyala / Taşı** sayfasında, yalnızca bazı dosyalar için izin gerektiğinde bile geçerlidir. Yeni bir klasör, yapıştırılan bir resim veya arşivden çıkarılan dosyalar aynı şekilde Program Files gibi bir klasöre eklenebilir. Önceden korumalı bir dosyayı kestiğinizde özgün dosya yerinde kalıyor ve bunun nedeni yanlış açıklanıyordu.
- SpaceTide kendi içinde bir değişiklik yaptıktan sonra, örneğin dosyaları sildi veya Geri Dönüşüm Kutusu’nu boşalttıktan sonra, bir sonraki **Yenileme** işlemi tüm diski tekrar okuyabilir. Büyük bir sabit diskte bu işlem yarım dakika sürüyordu. Şimdi ise sadece değişen kısımları okuyor; diğer zamanlarda olduğu gibi, değişikliği yaptıktan sonra SpaceTide’ı kapatıp yeniden başlattığınızda da aynı şekilde çalışıyor.
- Düzenli bir ifadeyle yapılan bir arama, özellikle Windows klasörlerindeki gibi çok uzun isimler söz konusu olduğunda, “Desen bazı isimlerde çok uzun sürüyor” şeklinde bir sonuçla sonlanabilir. Bu tür isimler artık diğer tüm isimler gibi aranıyor ve bu işlem daha önceye göre birkaç kat daha hızlı gerçekleşiyor.
- Binlerce tek dosyayı aynı sürücünün başka bir klasörüne taşımak dakikalar sürebilirdi. Şimdi ise saniyeler sürüyor ve bu tür bir taşıma işlemini **Geri Al**mak, önceki duruma göre iki kat daha hızlı gerçekleşiyor.
- Bir kopyalama, klasör oluşturma veya kalıcı silme işleminin hemen ardından **Ctrl+Z** tuşlarına basmak, daha önceki bir taşıma gibi eski bir işlemi geri alabiliyordu. Kısayol artık yalnızca son işlemi geri alıyor. Önceki işlem için **Geri al** düğmesi yerinde kalıyor.
- Bir sürücü aynı anda iki kez taranabilir; örneğin, bir tarama işlemi devam ederken **Yenile** seçeneği veya **Genel Bakış** ekranındaki bir düğme kullanılarak bu yapılabilir. Artık her sürücü, tek seferde bir tarama işlemiyle okunuyor. Diğer sürücüler ya bu taramadan çıkarılıyor ya da taramanın bitmesini bekliyor.
- **Disk değişiklikleri**, her yenilemede tespit edilemeyebilir. Artık her tarama ve yenileme işlemi sayılır; bu, bir sürücü, bir klasör veya birden fazla öğenin birlikte taranması olabilir ve herhangi iki tanesini karşılaştırabilirsiniz.
- Planlanan bir disk taraması, diskin bağlı olduğu **Bu bilgisayar** veya başka bir grubu etkilemedi, bu nedenle orada yapılan **Disk değişiklikleri** herhangi bir yeni öğe göstermedi. Şu anda kendiliğinden güncel durumda ve siz bakarken veya yeniden başlatma işleminden sonra da güncel kalmaya devam edecek.
- Açık bir seçim penceresinde uyku modunda olan veya sanal bir sürücü eksik olabilir. Liste artık, Windows bildirimi olmadan görünen sürücü harflerini kontrol ediyor. **Yenile** veya **F5** tuşuna basarak, seçimlerinizi kaybetmeden sürücüleri güncelleyebilirsiniz.
- Programdaki tüm sürücülerle birlikte, SpaceTide, aynı anda taradığınız sürücüleri iki kez okur; örneğin, **Bu Bilgisayar** ile. Her bir sürücü şu anda bir kez okunuyor.
- Şu anda dolmaya başlayan bir sürücüyle ilgili uyarılar, aynı anda taranan sürücüler için de geçerlidir.
- Pencere kapalıyken yapılan planlı taramalar, pencere açıkken yapılanlara göre çok daha uzun sürdü ve işlemciyi sürekli meşgul etti. Şimdi ise birkaç kat daha hızlılar ve yine de yaptığınız işe öncelik veriyorlar.
- **Planlanmış taramalar**, herhangi bir sürücü seçilmediğinde bile sonraki üç zamanı gösteriyordu. Şimdi eksik olan şeyin ne olduğu belirtiliyor.
- **Genel Bakış**, bir grubun tüm sürücülerinin, bunlardan biri taranırken taranacağını belirtti. Artık her birinin kendine özgü bir zamanı var.
- Birden fazla sürücünün taranması, **Tarama geçmişi** bölümünde, bunlardan biri (örneğin, Google Drive) bu şekilde tarandığında **Standart tarama** olarak adlandırılıyordu. Şu anda ise **Hızlı ve standart tarama** olarak belirtiliyor.
- Öncelikle yönetici hakları olmadan taranan bir sürücü, her yenilemede daha yavaş olan Standart tarama modunda kalmaya devam etti; hatta daha sonra SpaceTide yönetici olarak çalıştırıldığında bile durum değişmedi. Bir sonraki yenilemede ise Hızlı tarama moduna geçiliyor ve bu modda kalıyor. **Tarama geçmişi**, bir taramanın neden Standart tarama olarak gerçekleştirildiğini gösteriyor.
- **Temizleme** işlemi bir öğeyi yeniden ölçerken pencerenin boyutu değiştiğinde SpaceTide kendiliğinden kapanabilirdi.
- Windows'tan çıkış yapıldığında veya bir güncelleme yüklendiğinde SpaceTide, kapatıldığında ne yapılacağına dair bir soru sorarken aynı zamanda bir hata mesajı göstererek açık kaldı.
- Dosya Gezgini'nde birkaç kez yapıştırma işlemi yaptığınızda, hızlı bir şekilde gerçekleştirilen bir yapıştırma işlemi, aktarımlar listesinde görünmeyebilir ve kendi penceresine sahip olabilir.
- Arka arkaya yapılan iki güncelleme ve bu güncellemeler arasında Windows'u yeniden başlatmamak, Dosya Gezgini'ndeki eski bir kopyalama özelliğini yeniden başlatma işleminden sonra geri getirebilir. Kurulum işlemi şu anda bunu engelliyor.
- SpaceTide, kurulum sırasında başka bir dil seçmiş olsanız bile başlangıçta İngilizce olarak açılıyordu. Artık seçtiğiniz dilde açılıyor.
- **Dosya türleri** arasında Windows’un sayfalama dosyası ve uyku modu dosyası **Programlar** olarak, tüm sürücüler ise **Sistem** olarak sayılmıştır. Her biri, harita üzerinde gösterildiği gibi, ait olduğu yerde sayılmıştır.
- **Sil** seçeneğindeki harita, listelediğiniz dosyaların bulunduğu klasörü açar, ancak liste tekrar boşaldığında içinde kalır. Şimdi ise her şeyi göstermeye geri döndü.
- **Disk değişiklikleri** bölümünü açtıktan sonra, farklı bir görünüm seçmek, eski görünümün bazı renklerinin diğer sayfalarda kalmasına neden oldu.
- Arapça, Farsça ve Urduca dillerinde **Genel bakış** sayfasındaki sürücü simgesinde su seviyesi çizgisi rakamların üzerinden geçtiğinde doluluk yüzdesini okumak zordu.
- **Disk sağlığı** özelliği artık çoğu USB kasası ve çoklu bölmeli muhafaza (DAS) içinde bulunan sabit diskleri ve SATA SSD’leri de okuyabiliyor; ayrıca bu disklerin sıcaklık ve SMART değerlerini de gösteriyor. Bu diskler için SpaceTide’ın yönetici olarak çalıştırılması gerekiyor.
- Hızlı taramanın ardından SpaceTide, OneDrive, Dropbox ve Box'taki dosya ve klasörleri yanlışlıkla bağlantı sanıyordu. Başka bir sürücüye taşırken bu dosyalar atlanıyor ve klasörler yeniden adlandırılamıyordu.
- Birden çok adı (sabit bağlantısı) olan bir dosyanın adlarından birini sildiğinizde sonraki yenilemede dosya boyutu kayboluyordu. Artık boyut kalan adın yanında gösteriliyor.
- **Yeniden adlandır** özelliği, bir dosyanın adı yalnızca büyük ve küçük harfler arasında değiştiğinde, aynı ada sahip olmak isteyen başka bir dosyanın yeniden adlandırılmasını engelleyebilir.
- Dosya yöneticisinde daraltılmış **Önizleme** bölmesine tıklamak artık etkin paneli değiştirmiyor.
- Dosya yöneticisinde, bir fotoğraf duvarının resimleri, panelin boyutu değiştiğinde basit simgelere dönüşebilir.
- Rusça, Ukraynaca, Lehçe, Çekçe, Slovakça, Sırpça, Hırvatça ve Rumencede sayılardan sonra gelen adlar artık doğru biçimde yazılıyor. Örneğin Rusçada “3 файлов” yerine “3 файла” gösteriliyor.
- **Kurtar** bir sürücüdeki boş alanı tararken artık bozuk bir ZIP dosyasıyla karşılaştığında takılmıyor.
- Aramada, **Son 7 gün**, **Son 30 gün** gibi ifadeler kullanıldığında, gelecekteki bir tarihe sahip dosyalar da listeleniyordu. Bu durum artık düzeltildi ve bu tür dosyalar listeden çıkarıldı.
- İki klasörün içeriğini karşılaştırdığınızda, okunamayan bir dosya **Değişen** olarak listelendi. SpaceTide şimdi bunun neden okunamadığını belirtiyor.
- SpaceTide bir an için hız testi kayıtlarını okuyamazsa, sonraki test yeni bir kayıt başlatır ve önceki sonuçlar kaybolurdu. Ancak şimdi bu sonuçlar saklanıyor.
- Neredeyse dolmuş bir sürücüde ne kadar boş alan kaldığını, her temada görebilirsiniz. Açık temalarda ve yüksek kontrastlı temalarda, seçilen sürücüde karanlık bir arka plan üzerinde karanlık metinler görüntüleniyordu.
- Ayarlar’daki Dosya yöneticisi önizlemesi, Ad sütunu geniş olsa bile artık dar pencerelere sığıyor.

[SpaceTide](../readme/README.tr.md) · [English](../../CHANGELOG.md)
