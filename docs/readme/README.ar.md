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
  <a href="README.tr.md">Türkçe</a> |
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
  <strong>العربية</strong> |
  <a href="README.fa.md">فارسی</a> |
  <a href="README.ur.md">اردو</a>
</p>

<div dir="rtl">

<p align="center"><sub>هذه الصفحة ترجمة لملف <a href="../../README.md">README الإنجليزي</a>. <a href="https://github.com/zitahdev/SpaceTide/issues">أخبرنا إن وجدت خطأ</a>.</sub></p>

<div align="center">

<img src="../../src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### قرصك ممتلئ. اعرف السبب في ثوانٍ.

تطبيق سريع وجميل لأقراص حاسوبك العامل بنظام Windows. يريك ما يملؤها، ويعثر على أي ملف في نحو مللي ثانية، وينظّف ما لا لزوم له، وينسخ الملفات ويعيد تسميتها ويسترجع المحذوف منها أيضًا.

<a href="https://www.spacetide.app/ar/get"><img src="images/ar/button-free.svg" width="250" alt="تنزيل مجاني" /></a>
<a href="https://www.spacetide.app/ar/get"><img src="images/ar/button-full.svg" width="250" alt="احصل على التطبيق الكامل، &lrm;$10 مرة واحدة" /></a>

[الموقع](https://www.spacetide.app/ar/) &nbsp;·&nbsp; [ماذا يفعل](#tour) &nbsp;·&nbsp; [ما مدى سرعته](#speed) &nbsp;·&nbsp; [المجاني أم الكامل](#free) &nbsp;·&nbsp; [ابنِه بنفسك](#build) &nbsp;·&nbsp; [دليل المستخدم](../user-guide.md)

<sub>من Windows 7 SP1 إلى 11، 64 بت &nbsp;·&nbsp; [رخصة FSL-1.1-MIT](../../LICENSE.md) &nbsp;·&nbsp; [تبرّع عبر PayPal](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD)</sub>

</div>

![يعرض SpaceTide قرصًا ممتلئًا كخريطة، ويفتح أكبر مجلد، ثم يحوّل الخريطة إلى مخططات أخرى](../screenshots/tour.webp)

<p align="center"><strong>بلا إعلانات. بلا حساب. نتائج الفحص تبقى على حاسوبك.</strong></p>

<a id="speed"></a>

## سريع، وقد قسنا ذلك

<img src="images/ar/speed-small-files.svg" alt="نسخ 10,000 ملف صغير: SpaceTide &lrm;0.57 s، Robocopy &lrm;1.07 s، FastCopy &lrm;1.85 s، TeraCopy &lrm;2.79 s، Windows &lrm;11.17 s" width="100%" />

<img src="images/ar/speed-large-file.svg" alt="نسخ ملف واحد حجمه &lrm;5 GB: SpaceTide &lrm;1.31 s، FastCopy &lrm;1.46 s، Robocopy &lrm;1.51 s، Windows &lrm;2.21 s، TeraCopy &lrm;3.43 s" width="100%" />

<img src="images/ar/speed-scan.svg" alt="رسم خريطة قرص سعته &lrm;3.3 TB: SpaceTide &lrm;1.41 s، WizTree &lrm;6.56 s، WinDirStat &lrm;7.29 s، TreeSize Free &lrm;23.72 s" width="100%" />

**أي ملف في نحو مللي ثانية.** مع كل حرف تكتبه، يمرّ SpaceTide على أسماء 3 ملايين ملف في &lrm;1.7 ms.

**الأسرع في 10 من أصل 12 اختبارًا للنسخ** أمام Windows وRobocopy وTeraCopy وFastCopy. ويعيد أيضًا تسمية 20,000 ملف في &lrm;0.43 s.

أزمنة وسيطة على حاسوب واحد: Windows 11، وRyzen 9 9950X3D، وقرصا SSD من طراز Samsung 990 PRO وCrucial T705. يُحسب زمن النسخ حتى يصبح كل ملف على القرص. Windows هنا هو نسخ مستكشف الملفات نفسه بدون نافذته، أما Robocopy فشُغّل بأسرع إعداد من أربعة. ومع أقراصك وملفاتك ستكون الأزمنة مختلفة.

[كل نتائج النسخ، حتى التي لم نفز فيها](../copy-benchmarks.md) &nbsp;·&nbsp; [كل نتائج الفحص](../benchmarks.md) &nbsp;·&nbsp; [المخططات على الموقع](https://www.spacetide.app/ar/benchmarks)

<a id="uses"></a>

## ماذا ستفعل به؟

- **اللعبة الجديدة تحتاج إلى &lrm;80 GB الليلة.** افتح **أكبر الملفات**، فتصطف أمامك التسجيلات المنسية والمثبّتات القديمة، الأكبر أولًا. وصفحة **التطبيقات والألعاب** تريك كم تشغل كل لعبة فعلًا، ومنها تزيل الألعاب التي أنهيتها.
- **«كان هذا القرص نصف فارغ الشهر الماضي.»** صفحة **التغييرات** تقارن بين فحصين وتريك أي المجلدات كبرت، وبكم.
- **&lrm;400 GB يجب أن تنتقل إلى قرص SSD الجديد.** الصق في مستكشف الملفات فيتولى SpaceTide الباقي: سرعة قصوى، وإيقاف مؤقت ومتابعة، وإعادة قراءة كل ملف قبل إزالة الأصل.
- **تحتاج إلى ملف واحد من بين مليوني ملف.** اكتب `*.mp4 size:>1gb` فيظهر قبل أن تنهي السطر.
- **4,000 صورة من العطلة بأسماء مثل IMG_0001.** صفحة **إعادة تسمية** تعطيها تواريخ وأماكن وأرقامًا. ترى كل اسم جديد أولًا، ويمكنك التراجع عنها كلها.
- **ثلاث نسخ احتياطية من الصور نفسها.** صفحة **الملفات المكررة** تقارن ما بداخل الملفات، لا أسماءها فقط، وتريك كم من المساحة سيعود إليك.
- **حذفتَ المجلد الخطأ.** صفحة **استعادة** تبحث عنه وتخبرك أي الملفات ما زال سليمًا.
- **هل يتآكل قرص SSD هذا؟** صفحة **صحة القرص** تجيبك بكلمات واضحة، وتختبر سرعته في أقل من نصف دقيقة.

<a id="tour"></a>

## خذ جولة

### خمس عشرة طريقة لترى قرصك

كلما كبرت الكتلة، زادت المساحة التي تشغلها. أشر إليها، أو ادخلها بعجلة الفأرة، أو انقر لفتحها. اعرض مخططًا واحدًا أو أربعة معًا؛ كلها تتبع المجلد الذي أنت فيه.

![خريطة شجرية ومخطط أشعة الشمس وفقاعات ومخطط تدفق ومخطط دائري ثلاثي الأبعاد وكتل جليدية للقرص نفسه، واحدًا تلو الآخر](../screenshots/charts.webp)

### اعثر على أي ملف في نحو مللي ثانية

بعد أن تفحص القرص مرة واحدة، اكتب بضعة أحرف من الاسم، فتظهر القائمة قبل أن يرتفع إصبعك عن المفتاح. أضف حجمًا أو تاريخًا أو نوعًا، ثم أرسل ما وجدته إلى «إعادة تسمية» أو «نسخ / نقل» أو «حذف».

![تقلّ نتائج البحث مع كل حرف يُكتب، وتضيء أماكنها على الخريطة](../screenshots/search-typing.webp)

### نظّف ما لا لزوم له وشاهد المساحة تعود

صفحة **تنظيف** تعثر على ملفات التخزين المؤقت وملفات التحديث القديمة والبقايا، وتشرح لك كلًّا منها، ولا تحذف إلا ما تحدده.

![صفحة التنظيف تزيل ملفات التخزين المؤقت واحدًا تلو الآخر بينما تكبر المساحة الفارغة على القرص](../screenshots/cleaning.webp)

### أعد تسمية آلاف الملفات دفعة واحدة

ركّب قواعد للتواريخ والأرقام وبيانات الصور ووسوم الأغاني بعضها فوق بعض. ترى كل اسم جديد على الشاشة قبل أن يحدث أي شيء، ويمكنك التراجع عن كل ذلك لاحقًا.

![أسماء الكاميرا تتحول إلى أسماء بتواريخ وأرقام أثناء كتابة قاعدة](../screenshots/renaming.webp)

### النسخ والنقل بأقصى سرعة

من داخل التطبيق أو بضغط Ctrl+V في مستكشف الملفات. ضع في قائمة الانتظار ما شئت، وأوقف أي مهمة مؤقتًا، واطلب التحقق من كل نسخة.

![صفحة «نسخ / نقل»: ما الذي سيُنسخ أو يُنقل، وكم يشغل من مساحة، وكم يتبقى على القرص الآخر](../screenshots/copying.webp)

### وأدوات لكل ما تبقّى

<table>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/largest-files.png" alt="أكبر الملفات على قرص، بعد تصفيتها لعرض الفيديوهات القديمة، ومكان وجودها" width="100%"><br>
    <strong>أكبر الملفات.</strong> أضخم الملفات على القرص، حسب النوع أو العمر أو الاسم. نظرة واحدة وتعرف ما يمكن الاستغناء عنه.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/changes.png" alt="المساحة المستخدمة خلال ثمانية أسابيع، والمجلدات التي كبرت" width="100%"><br>
    <strong>التغييرات.</strong> اعرف أي المجلدات كبرت ومتى. وعمليات الفحص المجدولة تحذّرك قبل أن يمتلئ القرص.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/duplicates.png" alt="ملفات لها نسخ على قرصين، ومكان تلك النسخ" width="100%"><br>
    <strong>الملفات المكررة.</strong> ملفات موجودة لديك مرتين، ومجلدات كاملة متشابهة. وتبقى دائمًا نسخة واحدة من كل منها.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/apps-and-games.png" alt="التطبيقات والألعاب حسب المساحة التي تشغلها، مع زر إلغاء التثبيت لكل منها" width="100%"><br>
    <strong>التطبيقات والألعاب.</strong> الحجم الحقيقي لألعابك على Steam وEpic وBattle.net ولكل تطبيق، مع زر لإلغاء تثبيتها.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/recover.png" alt="ملفات محذوفة عُثر عليها على قرص، مع حالة كل منها" width="100%"><br>
    <strong>استعادة.</strong> يعثر على الملفات المحذوفة في سلة المحذوفات والقرص نفسه ونقاط استعادة Windows، ويفحص كل ملف أولًا.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/drive-health.png" alt="حرارة ثلاثة أقراص وتآكلها وسرعتها، مع حكم على كل منها" width="100%"><br>
    <strong>صحة القرص.</strong> الحرارة والتآكل والسرعة، وماذا تعني، وما الذي عليك فعله.
  </td>
</tr>
</table>

### 28 سمة، أو اصنع سمتك بنفسك

داكنة أو فاتحة، صارخة أو هادئة. اختر ألوان المخططات والخطوط والأيقونات وأشرطة التقدم، ورتّب الصفحات، واستخدم التطبيق بأي لغة من بين 25 لغة.

![النافذة نفسها بإحدى عشرة سمة، واحدة تلو الأخرى](../screenshots/themes.webp)

<details>
<summary><strong>كل ما تبقّى في التطبيق</strong></summary>

- **حذف** ينقل الملفات إلى سلة المحذوفات، أو يحذفها نهائيًا، أو يكتب فوقها قبل حذفها. ولا يمسّ Windows نفسه.
- **المجلدات المثبتة** على بُعد نقرة، أو عبر Ctrl+1 إلى Ctrl+9.
- **المهام** تعرض كل ما يعمل أو ينتظر. أوقف مهمة مؤقتًا، أو أنهِها، أو غيّر الترتيب.
- **سجل الإجراءات** يحتفظ بكل نسخ ونقل وإعادة تسمية وحذف، ويتراجع عمّا يمكن التراجع عنه. **سجل المسح** يحتفظ بعمليات الفحص.
- **الضغط** للألعاب والمجلدات، فتستعيد المساحة دون أن تحذف شيئًا.
- **الأذونات** لملف واحد أو لمجلد كامل، مع التصدير إلى CSV أو Excel أو HTML أو نص.
- **لوحة المفاتيح لكل شيء**: مفاتيح الوظائف، والأسهم للتنقل في المخططات، وثلاث مجموعات من الاختصارات. وF1 يعرضها كلها.
- أقراص **Linux (WSL)** و**exFAT** و**FAT**، ومجلدات الشبكة.
- **تصدير** عمليات الفحص ونتائج البحث والمخططات إلى CSV وPNG.
- **ألوان تناسب عمى الألوان**، وسمة عالية التباين، ونص أكبر، والعربية والفارسية والأردية من اليمين إلى اليسار.
- **سطر أوامر** للسكربتات:

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

[دليل المستخدم](../user-guide.md) يعرض كل صفحة مع أمثلة. وجدت ترجمة ركيكة؟ [أخبرنا](https://github.com/zitahdev/SpaceTide/issues).

</details>

<a id="suite"></a>

## التطبيق الوحيد الذي ستحتاج إليه أقراصك

| المهمة | ما يثبّته كثيرون | ما يقدّمه SpaceTide |
| --- | --- | --- |
| معرفة ما يملأ القرص | WinDirStat أو WizTree أو TreeSize | **استكشاف**، خمسة عشر مخططًا من فحص واحد |
| النسخ والنقل بأقصى سرعة | TeraCopy أو FastCopy | **نسخ / نقل**، وعبر Ctrl+V في مستكشف الملفات أيضًا |
| العثور على أي ملف وأنت تكتب | Everything | مربع البحث في **استكشاف** |
| إعادة تسمية آلاف الملفات | Bulk Rename Utility | **إعادة تسمية**، مع معاينة وتراجع |
| استرجاع الملفات المحذوفة | Recuva | **استعادة** |
| فحص صحة القرص | CrystalDiskInfo | **صحة القرص** |

كل ذلك في تنزيل واحد حجمه &lrm;6.4 MB.

<a id="free"></a>

## ابدأ مجانًا. وادفع مرة واحدة إن أردت كل شيء.

| | SpaceTide Free | SpaceTide |
| --- | :---: | :---: |
| فحص كل الأقراص، وكل المخططات الخمسة عشر، وكل السمات الـ 28 | ✅ | ✅ |
| بحث، أكبر الملفات، الملفات المكررة، التغييرات، صحة القرص | ✅ | ✅ |
| إعادة التسمية والاستعادة | 100 ملف في كل مرة | ✅ بلا حدود |
| النسخ والنقل | 100 ملف، &lrm;10 GB في كل مرة | ✅ بلا حدود |
| التنظيف والضغط وإزالة الملفات المكررة | &lrm;10 GB في كل مرة | ✅ بلا حدود |
| الحذف وإلغاء التثبيت والتراجع | ✅ | ✅ |
| النسخ والنقل واللصق في مستكشف الملفات | | ✅ |
| عمليات الفحص المجدولة، التصدير، سطر الأوامر | | ✅ |
| السعر | $0 | &lrm;$10 مرة واحدة، مع تحديثات مجانية |

<div align="center">

<a href="https://www.spacetide.app/ar/get"><img src="images/ar/button-free.svg" width="250" alt="تنزيل مجاني" /></a>
<a href="https://www.spacetide.app/ar/get"><img src="images/ar/button-full.svg" width="250" alt="احصل على التطبيق الكامل، &lrm;$10 مرة واحدة" /></a>

</div>

استخدمه على أي عدد تريده من حواسيبك، واسترد مالك خلال 30 يومًا إن لم يناسبك. المصدر متاح للعموم، لذا يمكنك أيضًا [بناء التطبيق الكامل بنفسك](#build) مجانًا.

## حريص على ملفاتك

- **نتائج الفحص تبقى على حاسوبك.** بلا حساب وبلا إعلانات. يسأل التطبيق spacetide.app إن كان هناك إصدار أحدث، ويمكنك إيقاف ذلك. [ما الذي يرسله عندها](https://www.spacetide.app/ar/privacy)
- **ترى الأمر قبل أن يحدث.** كل حذف وإعادة تسمية وتنظيف يريك ما سيمسّه، والملفات المحذوفة تذهب إلى سلة المحذوفات ما لم تختر غير ذلك.
- **الأصل آخر ما يُزال.** عند النقل إلى قرص آخر، يُقرأ كل ملف جديد من القرص مرة أخرى قبل إزالة القديم.
- **غيّرت رأيك؟** يمكنك التراجع عن إعادة التسمية والنقل من سجل الإجراءات.
- **تنزيلات موقَّعة.** توقّع Zitah LLC كل إصدار، ويُعرض مع كل تنزيل SHA-256 الخاص به.

## قادم من أداة أخرى؟

<details>
<summary>ما يضيفه SpaceTide إلى WizTree وWinDirStat وTreeSize وEverything وغيرها</summary>

| إذا كنت تستخدم | يضيف SpaceTide |
| --- | --- |
| [WizTree](https://www.spacetide.app/ar/wiztree-alternative) | المقارنة بين فحصين، والعثور على الملفات المكررة من محتواها، ورؤية القرص في خمسة عشر مخططًا. |
| [WinDirStat](https://www.spacetide.app/ar/windirstat-alternative) | معرفة المجلدات التي كبرت بين فحصين، ثم نقل ما وجدته أو إعادة تسميته دفعة واحدة. |
| [TreeSize](https://www.spacetide.app/ar/treesize-alternative) | سجل المسح والملفات المكررة والأذونات والفحص المجدول وسطر الأوامر في تطبيق واحد بسعر &lrm;$10، في البيت وفي العمل. |
| [SpaceSniffer](https://www.spacetide.app/ar/spacesniffer-alternative) | أربعة عشر مخططًا آخر إلى جانب الخريطة الشجرية، وقائمة مرتّبة بجوارها، وعمليات فحص يمكنك مقارنتها لاحقًا. |
| [Everything](https://www.spacetide.app/ar/everything-search-alternative) | الحجم بجانب كل نتيجة، ومكانها على القرص، وإعادة تسمية كل النتائج أو نقلها دفعة واحدة، مع إمكانية التراجع. |
| [Bulk Rename Utility](https://www.spacetide.app/ar/bulk-rename-utility-alternative) | قواعد بالترتيب الذي تريده مع معاينة لكل خطوة، وإعادة تسمية ما يجده البحث في القرص كله، والتراجع لاحقًا. |
| [Recuva](https://www.spacetide.app/ar/recuva-alternative) | فحص كل ملف قبل أن يُعدّ مكتملًا، ونقاط استعادة Windows كمكان آخر للبحث. |
| [CrystalDiskInfo](https://www.spacetide.app/ar/crystaldiskinfo-alternative) | حكم مع سببه، ونصيحة بما عليك فعله، واختبار سرعة، دون صلاحيات المسؤول. |
| [CCleaner](https://www.spacetide.app/ar/ccleaner-alternative) | شرح كل عنصر قبل إزالته، بلا منظّف لسجل Windows، بلا خدمة في الخلفية، بلا اشتراك. |

ما نقوله عن الأدوات الأخرى مأخوذ من مواقعها نفسها. [صفحات المقارنة](https://www.spacetide.app/ar/compare) تذكر المصادر وتقول أين تكون كل أداة هي الخيار الأفضل. وجدت خطأ؟ [أخبرنا](https://github.com/zitahdev/SpaceTide/issues).

</details>

## المتطلبات

من Windows 7 SP1 حتى Windows 11، بمعمارية x64، مع [&lrm;.NET Framework 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements). النسخ باستخدام SpaceTide في مستكشف الملفات يتطلب Windows 10 (البنية 19041 أو أحدث) أو Windows 11. يبدأ SpaceTide دون صلاحيات المسؤول، ويعرض عليك إعادة تشغيله بها للحصول على أسرع فحص لقرص كامل.

<a id="build"></a>

## ابنِه بنفسك

**بهذا تبني التطبيق الكامل مجانًا.** كل ما تحتاج إليه هو Windows وأدوات البناء من Microsoft.

1. ثبّت [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/) مع تحديد **&lrm;.NET desktop development**.
2. اختر **Code → Download ZIP** في الأعلى. استخرج الملف وافتح **Spacetide.sln**.
3. حدّد **Release** في شريط الأدوات. ثم اختر **Build → Build Solution** (Ctrl+Shift+B).
4. افتح `src\Spacetide\bin\Release\SpaceTide.exe` في المجلد المستخرج.

طرق أخرى للبناء، وبنية المشروع والتحزيم، تجدها في [README الإنجليزي](../../README.md#build).

## اعرف المزيد

- [دليل المستخدم](../user-guide.md): كل صفحة في التطبيق، مع أمثلة
- [كيف يعمل SpaceTide](../how-it-works.md): الفحص السريع، ويومية التغييرات، والتحقق من النسخ، والاستعادة، وصحة القرص
- [اختبارات الأداء](../benchmarks.md) و[اختبارات أداء النسخ](../copy-benchmarks.md): النتائج وما استُخدم
- [سجل التغييرات](../../CHANGELOG.md): ما تغيّر في كل إصدار
- [المساهمة](../../CONTRIBUTING.md): خريطة المصدر، والبناء، والاختبار، ولقطات الشاشة
- [بلاغات الأمان والخصوصية](../../SECURITY.md): كيف تبلّغ عن مشكلة بسرّية

## ادعم SpaceTide

إذا كان SpaceTide يوفّر عليك الوقت، [فتبرّع عبر PayPal بما تراه يستحقه](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD). أنت من يختار المبلغ. [الملاحظات وبلاغات الأخطاء](https://github.com/zitahdev/SpaceTide/issues) تساعد أيضًا.

## سياسة توقيع الشيفرة

توقّع Zitah LLC تنزيلات SpaceTide لنظام Windows، ومنها SpaceTide Free. [سياسة الإصدار](../RELEASING.md) تشرح من يراجع المصدر، وكيف تُبنى التنزيلات، وكيف تتحقق من التوقيع.

## الرخصة

شيفرة SpaceTide المصدرية متاحة للعموم بموجب [Functional Source License (FSL-1.1-MIT)](../../LICENSE.md). يمكنك قراءتها وبناؤها وتعديلها واستخدامها في البيت أو في العمل، لكن لا يمكنك بيعها أو تقديمها ضمن منتج تجاري منافس. ويصبح كل إصدار مرخّصًا أيضًا برخصة MIT بعد عامين من صدوره. تراخيص الأيقونة وxxHash وChainHash موجودة في [إشعارات الأطراف الثالثة](../../THIRD-PARTY-NOTICES.txt).

</div>
