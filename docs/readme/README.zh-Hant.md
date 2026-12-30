<p align="center">
  <a href="../../README.md">English</a> |
  <a href="README.de.md">Deutsch</a> |
  <a href="README.es.md">Español</a> |
  <a href="README.fr.md">Français</a> |
  <a href="README.it.md">Italiano</a> |
  <a href="README.nl.md">Nederlands</a> |
  <a href="README.pl.md">Polski</a> |
  <a href="README.pt.md">Português (Brasil)</a> |
  <a href="README.ro.md">Română</a> |
  <a href="README.sv.md">Svenska</a> |
  <a href="README.da.md">Dansk</a> |
  <a href="README.nb.md">Norsk bokmål</a> |
  <a href="README.fi.md">Suomi</a> |
  <a href="README.cs.md">Čeština</a> |
  <a href="README.sk.md">Slovenčina</a> |
  <a href="README.hu.md">Magyar</a> |
  <a href="README.hr.md">Hrvatski</a> |
  <a href="README.sr.md">Srpski</a> |
  <a href="README.bg.md">Български</a> |
  <a href="README.el.md">Ελληνικά</a> |
  <a href="README.tr.md">Türkçe</a> |
  <a href="README.ru.md">Русский</a> |
  <a href="README.uk.md">Українська</a> |
  <a href="README.zh.md">简体中文</a> |
  <strong>繁體中文</strong> |
  <a href="README.ja.md">日本語</a> |
  <a href="README.ko.md">한국어</a> |
  <a href="README.vi.md">Tiếng Việt</a> |
  <a href="README.id.md">Bahasa Indonesia</a> |
  <a href="README.ms.md">Bahasa Melayu</a> |
  <a href="README.th.md">ไทย</a> |
  <a href="README.hi.md">हिन्दी</a> |
  <a href="README.bn.md">বাংলা</a> |
  <a href="README.ar.md">العربية</a> |
  <a href="README.he.md">עברית</a> |
  <a href="README.fa.md">فارسی</a> |
  <a href="README.ur.md">اردو</a>
</p>

<p align="center"><sub>本頁是<a href="../../README.md">英文版 README</a> 的翻譯。<a href="https://github.com/zitahdev/SpaceTide/issues">發現錯誤？請告訴我們</a>。</sub></p>

<div align="center">

<img src="../../src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### 磁碟機滿了。幾秒就知道原因。

為您的 Windows 電腦打造的應用程式，又快又美。它會告訴您是什麼佔滿磁碟機，將資料夾並排開啟，約一毫秒就找到任何檔案，清掉垃圾，還能複製、重新命名和救援檔案。

<a href="https://github.com/zitahdev/SpaceTide/releases/latest"><img src="https://img.shields.io/github/v/release/zitahdev/SpaceTide?style=flat&amp;label=latest%20release&amp;color=2468a6" alt="Latest release" /></a>
<a href="https://github.com/zitahdev/SpaceTide/stargazers"><img src="https://img.shields.io/github/stars/zitahdev/SpaceTide?style=flat&amp;label=stars&amp;color=2468a6" alt="Stars on GitHub" /></a>
<img src="https://img.shields.io/badge/Windows-7%20SP1%20to%2011-2468a6" alt="Windows 7 SP1 to 11, 64-bit" />
<a href="../RELEASING.md#verify-a-download"><img src="https://img.shields.io/badge/signed%20by-Zitah%20LLC-2468a6" alt="Signed by Zitah LLC" /></a>
<a href="../../LICENSE.md"><img src="https://img.shields.io/badge/open%20source-GPL--3.0-2468a6" alt="Open source, GPL-3.0" /></a>

[![Listed on Are We Clean Yet?](https://arewecleanyet.org/badges/listed.svg)](https://arewecleanyet.org/apps/spacetide/)

<a href="https://www.spacetide.app/zh-hant/get"><img src="images/zh-Hant/button-free.svg" width="250" alt="免費下載" /></a>
<a href="https://www.spacetide.app/zh-hant/get"><img src="images/zh-Hant/button-full.svg" width="250" alt="購買 SpaceTide，$10，一次付清" /></a><br>
<a href="https://www.spacetide.app/zh-hant/support"><img src="images/zh-Hant/button-tip.svg" alt="支持 SpaceTide" /></a>

[驗證您下載的檔案](../RELEASING.md#verify-a-download) &nbsp;·&nbsp; [發行檢查與總和檢查碼](https://github.com/zitahdev/SpaceTide/releases/latest) &nbsp;·&nbsp; [私下回報安全性問題](../../SECURITY.md)

[網站](https://www.spacetide.app/zh-hant/) &nbsp;·&nbsp; [功能介紹](#tour) &nbsp;·&nbsp; [有多快](#speed) &nbsp;·&nbsp; [付費版與免費版比較](#free) &nbsp;·&nbsp; [自行建置](#build) &nbsp;·&nbsp; [使用指南](https://www.spacetide.app/zh-hant/guide)

</div>

![SpaceTide 將滿載的磁碟機畫成分布圖，開啟最大的資料夾，再把分布圖變成其他圖表](images/zh-Hant/tour.webp)

<p align="center"><strong>開放原始碼。沒有廣告。不需帳號。掃描結果只留在您的電腦上。</strong></p>

## 小心對待您的檔案

- **確認發行者。** 請只從 [spacetide.app](https://www.spacetide.app/zh-hant/get) 或 [SourceForge](https://sourceforge.net/projects/spacetide/) 下載 SpaceTide。在安裝程式上按一下滑鼠右鍵，選擇**內容 → 數位簽章**。選取 **Zitah LLC**，再查看**詳細資料**。[212 KB 的下載程式](../RELEASING.md#verify-a-download)在每次發行時都維持不變。它會先檢查最新安裝程式的 SHA-256、簽章、發行者和版別，然後才開啟。
- **不需系統管理員權限就能開始。** 標準掃描會讀取您的 Windows 帳戶可以存取的內容。[快速掃描](../how-it-works.md#two-scanners)則會請求權限，以讀取磁碟機的檔案系統記錄。
- **清楚知道哪些資料會離開您的電腦。** 您可以關閉自動檢查更新。[應用程式為了更新和付費安裝會傳送什麼](../how-it-works.md#checking-for-a-newer-version) · [隱私權政策](https://www.spacetide.app/zh-hant/privacy)
- **變更前先看清楚。** 「刪除」、「重新命名」和「清理」都會先顯示將要變更的內容。「刪除」預設使用[資源回收筒](../how-it-works.md#moving-items-to-the-recycle-bin)。「清理」會永久移除您同意的項目。在支援的 NTFS 磁碟機上[清空資源回收筒](../how-it-works.md#emptying-the-recycle-bin)時，可以即時看到進度，也能暫停和停止。
- **複製失敗時，原始檔案仍在。** 移動到另一個磁碟機時，SpaceTide 預設會先[重新讀取複本](../how-it-works.md#move-checks-before-removing-originals)，再移除原始檔案。您可以從操作記錄復原移動和重新命名。

[閱讀檔案安全測試](../../src/Spacetide/Cli/Tests/DataSafetyFixtures.cs) · [自己執行測試](../../CONTRIBUTING.md#testing-a-change)

<a id="speed"></a>

## 很快，而且有數據為證

<img src="images/zh-Hant/speed-small-files.svg" alt="複製 10,000 個小檔案：SpaceTide 0.94 s，Robocopy 1.56 s，FastCopy 1.65 s，TeraCopy 2.69 s，Windows 12.36 s" width="100%" />

<img src="images/zh-Hant/speed-large-file.svg" alt="複製一個 5 GB 檔案：SpaceTide 1.30 s，FastCopy 1.48 s，Robocopy 1.52 s，Windows 2.22 s，TeraCopy 3.57 s" width="100%" />

<img src="images/zh-Hant/speed-scan.svg" alt="繪製 3.3 TB 磁碟機的分布圖：SpaceTide 1.41 s，WizTree 6.56 s，WinDirStat 7.29 s，TreeSize Free 23.72 s" width="100%" />

**約一毫秒找到任何檔案。** 您每輸入一個字母，SpaceTide 就在 1.7 ms 內查遍 300 萬個檔案的名稱。

**12 項複製測試中有 10 項最快**，對手是 Windows、Robocopy、TeraCopy 和 FastCopy。重新命名 20,000 個檔案也只要 0.43 s。資源回收筒裡有 10,000 個小檔案時，SpaceTide 只要 0.14 s 就能清空，Windows 則要 1.30 s。

以下為同一台電腦上的時間中位數：Windows 11、Ryzen 9 9950X3D，以及 Samsung 990 PRO 和 Crucial T705 SSD。掃描時間以 SpaceTide Free 1.4.0 測得。複製時間會一直計算到每個檔案都寫入磁碟機為止。Windows 指的是檔案總管本身的複製功能，不含視窗；Robocopy 則採用四種設定中最快的一種。換成您的磁碟機和檔案，時間會有所不同。

[所有複製結果，包括我們沒贏的](../copy-benchmarks.md) &nbsp;·&nbsp; [所有掃描結果](../benchmarks.md) &nbsp;·&nbsp; [網站上的圖表](https://www.spacetide.app/zh-hant/benchmarks)

<a id="uses"></a>

## 您會用它來做什麼？

- **新遊戲今晚就要 80 GB。** 開啟**最大檔案**，被遺忘的錄影和舊安裝程式就會由大到小排好。**應用程式和遊戲**會顯示每款遊戲實際佔用多少空間，破關的可以直接移除。
- **「上個月這個磁碟機明明還有一半是空的。」** **磁碟變化**會比較兩次掃描，列出每個變大的檔案和資料夾，以及大了多少。
- **相片分散在記憶卡、電腦和備份磁碟機裡。** **檔案管理員** 將三處並排開啟。像相片牆一樣瀏覽，看看備份裡少了哪些，再複製過去。
- **400 GB 要搬到新的 SSD。** 在檔案總管中貼上，剩下的交給 SpaceTide：全速傳輸，可暫停和繼續，而且每個檔案都會重新讀取確認，才移除原始檔案。
- **您要從兩百萬個檔案裡找出一個。** 輸入 `*.mp4 size:>1gb`，還沒打完它就出現了。
- **4,000 張度假相片都叫 IMG_0001 之類的名稱。** **重新命名**會為它們加上日期、地點和編號。每個新名稱都能先看到，也能全部復原。
- **同一批相片備份了三份。** **重複檔案**比對的是檔案內容，而不只是名稱，並顯示您能拿回多少空間。在 Google 雲端硬碟中，不必下載任何東西就能完成比對。
- **您刪錯了資料夾。** **檔案救援**會把它找出來，並告訴您哪些檔案還是完整的。
- **這個 SSD 快不行了嗎？** **磁碟機健康狀態**會用淺顯的話回答，還能在半分鐘內測出它的速度。

<a id="tour"></a>

## 四處看看

### 用十五種方式看您的磁碟機

區塊越大，佔用的空間就越多。在一個圖表中放大某個資料夾，或四個圖表一起放大。資料夾會在清單中開啟，上方的路徑則維持不變。若要變更「磁碟用量」、「最大檔案」、「檔案類型」和「磁碟變化」的位置，請按一下滑鼠右鍵，然後選擇**僅顯示這個資料夾**。

![同一個磁碟機依序以樹狀圖、放射環狀圖、泡泡圖、流向圖、立體圓餅圖和冰柱圖呈現](images/zh-Hant/charts.webp)

### 約一毫秒找到任何檔案

磁碟機掃描過後，只要輸入名稱中的幾個字母，手指還沒離開按鍵，清單就出現了。再加上大小、日期或類型，然後把找到的檔案送到「重新命名」、「複製 / 移動」或「刪除」。

![每輸入一個字母，搜尋結果就更少，分布圖也會亮起它們的位置](images/zh-Hant/search-typing.webp)

### 清掉垃圾，看著空間回來

**清理**會找出快取、舊的更新檔案和殘留檔案，告訴您每一項是什麼，而且只刪除您勾選的項目。開啟 [winapp2.ini](https://github.com/MoscaDotTo/Winapp2)，還能找出另外 2,000 多種程式的殘留檔案。

![「清理」逐一移除快取，磁碟機的可用空間隨之增加](images/zh-Hant/cleaning.webp)

### 一次重新命名數千個檔案

加入檔案、資料夾或整個磁碟機，再疊加日期、編號、相片資訊和音樂標籤的規則。什麼都還沒改之前，每個新名稱就已經顯示在螢幕上，之後也能全部還原。

![輸入規則的同時，相機檔名變成帶有日期和編號的名稱](images/zh-Hant/renaming.webp)

### 全速複製和移動

在應用程式中複製，或開啟**在檔案總管中複製和移動**，然後在檔案總管中直接按 Ctrl+V。安裝付費版時，安裝程式會詢問您是否需要這項功能，之後也能隨時在**設定**中變更。想排多少就排多少，任何一項都能暫停，每個複本也都能檢查。

![「複製 / 移動」頁面：要傳送什麼、佔用多少空間，以及另一個磁碟機還剩多少](images/zh-Hant/copying.webp)

### 所有資料夾，並排在眼前

需要多少資料夾，**檔案管理員**就同時開啟多少，不限哪個磁碟機，各有自己的索引標籤。拖曳檔案或按一個鍵，就能以同樣的全速傳送。直接在面板中搜尋資料夾、磁碟機或整台電腦，還能移動面板，排成最順手的樣子。它是一款雙面板檔案管理員，卻不只兩個面板。

複製、移動和貼上都由 SpaceTide 自己的引擎完成。在我們的 12 項複製測試中，它全部快於檔案總管，其中 10 項快於 Robocopy。按一下右鍵即可把檔案送到「**重新命名**」「**重複檔案**」等工具，或當場刪除。

以縮圖瀏覽相片，在預覽中播放影片，不論哪種檢視，按一下滑鼠右鍵就能依名稱、大小、日期或類型排序。用顏色和備註標記檔案，像開啟資料夾一樣開啟 ZIP、7z 和 RAR 檔案，連線到 SFTP 或 FTP 伺服器，或比較兩個資料夾，只複製缺少的檔案。按空白鍵查看大型預覽，還能把版面配置連同其中的資料夾一起命名儲存。

![在檔案管理員中，將選取的四張照片複製到不同的資料夾。預覽畫面會顯示它們的相對大小。](images/zh-Hant/files-side-by-side.webp)

### 其他一切，也都有工具

<table>
<tr>
  <td width="50%" valign="top">
<img src="../screenshots/largest-files.png" alt="磁碟機上最大的檔案，篩選出舊影片，以及它們的位置" width="100%"><br>
<strong>最大檔案。</strong>依類型、新舊或名稱，列出磁碟機上最大的檔案。看一眼就知道哪些可以丟。
  </td>
  <td width="50%" valign="top">
<img src="../screenshots/changes.png" alt="八週以來的已用空間，以及有變化的檔案和資料夾" width="100%"><br>
<strong>磁碟變化。</strong>看看儲存空間隨時間的變化：每小時、每天或每週新增和釋放了什麼，以您資料夾的顏色顯示，還有每個新增、變大或消失的檔案。讓掃描自動執行，最頻繁可每小時一次，持續留下記錄。它還會告訴您磁碟機大約什麼時候會滿。
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
<img src="../screenshots/duplicates.png" alt="在兩個磁碟機上都有複本的檔案，以及複本的位置" width="100%"><br>
<strong>重複檔案。</strong>您存了兩份的檔案，以及整個都一樣的資料夾。每一種都一定會留下一份。
  </td>
  <td width="50%" valign="top">
<img src="../screenshots/apps-and-games.png" alt="依佔用空間排列的應用程式和遊戲，每一項都有「解除安裝」按鈕" width="100%"><br>
<strong>應用程式和遊戲。</strong>Steam、Epic 和 Battle.net 遊戲以及每個應用程式的實際大小，還有一個按鈕可以解除安裝。
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
<img src="../screenshots/recover.png" alt="在磁碟機上找到的已刪除檔案，各自標示狀態，還有一張損壞的相片，顯示還剩下哪些部分" width="100%"><br>
<strong>檔案救援。</strong>從資源回收筒、磁碟機本身和 Windows 還原點找回已刪除的檔案，每個都先檢查過。
  </td>
  <td width="50%" valign="top">
<img src="../screenshots/drive-health.png" alt="三個磁碟機的溫度、磨損和速度，並各有評語" width="100%"><br>
<strong>磁碟機健康狀態。</strong>溫度、磨損和速度，代表什麼意思，以及該怎麼做。每次速度測試都會保留，磁碟機有沒有變慢一看就知道。
  </td>
</tr>
</table>

### 28 種佈景主題，也能自己做一個

深色、淺色、鮮豔或沉穩。挑選圖表顏色、字型、圖示和進度列，排列頁面，還有 37 種語言可用。

![同一個視窗，依序換上十一種佈景主題](images/zh-Hant/themes.webp)

<details>
<summary><strong>應用程式裡的其他功能</strong></summary>

- **刪除**可將檔案移到資源回收筒、永久刪除，或先覆寫再刪除。它不會動到 Windows 本身。
- 在任何頁面**拖入或貼上**檔案、資料夾和複製的路徑，頁面就會做相應的處理。
- **已釘選的資料夾**和磁碟機，按一下或按 Ctrl+1 到 Ctrl+9 就能開啟，在「磁碟用量」和「檔案管理員」中都可以。
- **工作**會顯示所有正在執行或等待的項目。可以暫停、停止或變更順序。
- **操作記錄**會保留每次複製、移動、重新命名和刪除，能復原的都可以復原，即使您之後又重新命名或移動過同一批檔案也沒問題。**錯誤記錄**會說明哪些操作沒有成功、原因是什麼，**掃描歷程記錄**則會保留您的掃描。
- **磁碟空間警示**會趕在磁碟機裝滿之前出現在時鐘旁，按一下就知道是什麼佔了空間。
- **壓縮**遊戲和資料夾，不必刪除任何東西就能拿回空間。
- 單一檔案或整個資料夾的**權限**，可匯出為 CSV、Excel、HTML 或文字檔。
- **什麼都能用鍵盤操作**：功能鍵、用方向鍵瀏覽圖表，還有三組快速鍵。按 F1 就會全部列出。
- **Linux (WSL)** 位置僅供讀取。您可以掃描這些位置、從中複製檔案及尋找重複檔案。
- **exFAT** 和 **FAT** 磁碟機，以及網路資料夾。
- 將掃描、搜尋結果和圖表**匯出**為 CSV 和 PNG。
- **色盲友善的顏色**、高對比佈景主題、更大的文字，以及由右至左顯示的阿拉伯文、希伯來文、波斯文和烏都文。
- 可用於指令碼的**命令列**：

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

每個頁面的說明和範例，都在[使用指南](https://www.spacetide.app/zh-hant/guide)裡。有哪句翻譯讀起來怪怪的？[請告訴我們](https://github.com/zitahdev/SpaceTide/issues)。

</details>

<a id="suite"></a>

## 您的磁碟機，只需要這一個應用程式

| 想做的事 | 很多人會安裝 | SpaceTide 提供 |
| --- | --- | --- |
| 看看磁碟機被什麼佔滿 | WinDirStat、WizTree 或 TreeSize | **磁碟用量**，一次掃描，十五種圖表 |
| 全速複製和移動 | TeraCopy 或 FastCopy | **複製 / 移動**，在檔案總管中按 Ctrl+V 也行 |
| 並排處理多個資料夾 | OneCommander 或 Total Commander | **檔案管理員** |
| 邊輸入邊找到任何檔案 | Everything | **磁碟用量**和**檔案管理員**中的搜尋方塊 |
| 重新命名數千個檔案 | Bulk Rename Utility | **重新命名**，可預覽和復原 |
| 找回已刪除的檔案 | Recuva | **檔案救援** |
| 檢查磁碟機的健康狀態 | CrystalDiskInfo | **磁碟機健康狀態** |

全部功能都在一個 7.3 MB 的下載檔案中。

<a id="free"></a>

## 付費版與免費版比較

SpaceTide Free 沒有使用期限，檔案數量和 GB 數也都沒有上限。掃描、搜尋、複製、移動、清理，想用多少就用多少。

| | 付費版 | 免費版 |
| --- | :---: | :---: |
| 掃描每個磁碟機、全部十五種圖表、全部 28 種佈景主題 | ✅ | ✅ |
| 搜尋、最大檔案、重複檔案、磁碟變化、磁碟機健康狀態 | ✅ | ✅ |
| **檔案管理員**：想並排開啟多少資料夾都可以，還支援壓縮檔和伺服器 | ✅ | ✅ |
| 在 SpaceTide 內複製和移動 | ✅ 沒有限制 | ✅ 沒有限制 |
| 清理和壓縮 | ✅ 沒有限制 | ✅ 沒有限制 |
| 刪除、解除安裝、重新命名單一檔案或資料夾，以及復原 | ✅ | ✅ |
| [從右鍵功能表開啟檔案和資料夾](https://www.spacetide.app/zh-hant/guide#scan-from-file-explorer) | ✅ | ✅ |
| 清空資源回收筒，或從中還原檔案 | ✅ | ✅ |
| 排程掃描，最頻繁可每小時一次，並記錄您的變化 | ✅ | ✅ |
| 批次重新命名檔案、將救援的檔案儲存到其他磁碟機、刪除已標記的重複檔案或以硬連結取代 | ✅ | 預覽 |
| 在檔案總管中複製、移動和貼上 | ✅ | |
| [Windows 資源回收筒上的「使用 SpaceTide 清空…」](../how-it-works.md#emptying-the-recycle-bin) | ✅ | |
| [磁碟空間警示](https://www.spacetide.app/zh-hant/guide#disk-space-alerts)，磁碟機和界限由您選擇 | ✅ | |
| 匯出、命令列 | ✅ | |
| 價格 | $10，一次付清，免費更新 | $0 |

<div align="center">

<a href="https://www.spacetide.app/zh-hant/get"><img src="images/zh-Hant/button-free.svg" width="250" alt="免費下載" /></a>
<a href="https://www.spacetide.app/zh-hant/get"><img src="images/zh-Hant/button-full.svg" width="250" alt="購買 SpaceTide，$10，一次付清" /></a>

</div>

您自己的電腦，想裝幾台就裝幾台。如果不適合您，30 天內都可以退款。原始碼是公開的，所以您也可以免費[自行建置完整版](#build)。

## 從其他工具換過來？

<details>
<summary>與 WizTree、WinDirStat、TreeSize、Everything 等工具相比，SpaceTide 多了什麼</summary>

| 如果您使用 | SpaceTide 還能給您 |
| --- | --- |
| [WizTree](https://www.spacetide.app/zh-hant/wiztree-alternative) | 比較兩次掃描、依內容找出重複檔案，並以十五種圖表檢視磁碟機。 |
| [WinDirStat](https://www.spacetide.app/zh-hant/windirstat-alternative) | 看出兩次掃描之間哪些資料夾變大，再把找到的項目一次移動或重新命名。 |
| [TreeSize](https://www.spacetide.app/zh-hant/treesize-alternative) | 掃描歷程記錄、重複檔案、權限、排程和命令列，全在一個 $10 的應用程式中，在家或工作都能用。 |
| [SpaceSniffer](https://www.spacetide.app/zh-hant/spacesniffer-alternative) | 除了樹狀圖，還有另外十四種圖表、旁邊排序好的清單，以及日後可以比較的掃描。 |
| [Everything](https://www.spacetide.app/zh-hant/everything-search-alternative) | 每個結果旁都有大小和它在磁碟機上的位置，還能一次重新命名或移動所有結果，並可復原。 |
| [Bulk Rename Utility](https://www.spacetide.app/zh-hant/bulk-rename-utility-alternative) | 規則順序隨您安排，每一步都有預覽，檔案可直接取自整個磁碟機的搜尋結果，之後也能復原。 |
| [Recuva](https://www.spacetide.app/zh-hant/recuva-alternative) | 每個檔案都先檢查，才會標示為完整，還能到 Windows 還原點中尋找。 |
| [CrystalDiskInfo](https://www.spacetide.app/zh-hant/crystaldiskinfo-alternative) | 附上理由的評語、該怎麼做的建議，以及速度測試，都不需要系統管理員權限。 |
| [CCleaner](https://www.spacetide.app/zh-hant/ccleaner-alternative) | 每個項目刪除前都有說明，除非您要求，否則不動登錄檔，沒有背景服務，沒有訂閱。 |

我們對其他工具的描述都來自它們自己的網站。[比較頁面](https://www.spacetide.app/zh-hant/compare)會列出來源，並說明各個工具更適合的情況。發現錯誤？[請告訴我們](https://github.com/zitahdev/SpaceTide/issues)。

</details>

## 系統需求

Windows 7 SP1 到 Windows 11，x64，並需要 [.NET Framework 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements)。要在檔案總管中使用 SpaceTide 複製，需要 Windows 10 (組建 19041 或更新版本) 或 Windows 11。SpaceTide 啟動時不需要系統管理員權限；如果要以最快的方式掃描整個磁碟機，它會提議以系統管理員身分重新啟動。

<a id="build"></a>

## 自行建置

**這樣就能免費建置完整版。** 您只需要 Windows 和 Microsoft 的建置工具。

1. 安裝 [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/)，並勾選 **.NET desktop development**。
2. 在本頁上方選擇 **Code → Download ZIP**。解壓縮後開啟 **Spacetide.sln**。
3. 在工具列選取 **Release**。選擇 **Build → Build Solution** (Ctrl+Shift+B)。
4. 在解壓縮的資料夾中開啟 `src\Spacetide\bin\Release\SpaceTide.exe`。

其他建置方式、專案結構和封裝，請參閱[英文版 README](../../README.md#build)。

## 深入了解

- [使用指南](https://www.spacetide.app/zh-hant/guide)：應用程式的每個頁面，附範例
- [SpaceTide 的運作方式](../how-it-works.md)：快速掃描、變更日誌、複本驗證、檔案救援和磁碟機健康狀態
- [效能測試](../benchmarks.md)和[複製效能測試](../copy-benchmarks.md)：測試結果和所用的環境
- [更新內容 · 1.6.0](../changelog/CHANGELOG.zh-Hant.md#160) · [English](../../CHANGELOG.md#160)
- [參與貢獻](../../CONTRIBUTING.md)：原始碼導覽、建置、測試和螢幕擷取畫面
- [安全性與隱私權回報](../../SECURITY.md)：如何私下回報問題

## 支持 SpaceTide

如果 SpaceTide 幫您省下時間，歡迎[打賞您認為值得的金額](https://www.spacetide.app/zh-hant/support)。金額由您決定。[意見回饋和錯誤回報](https://github.com/zitahdev/SpaceTide/issues)也很有幫助。

## 程式碼簽署政策

Zitah LLC 會簽署 SpaceTide 的 Windows 下載檔案，包括 SpaceTide Free。[發行政策](../RELEASING.md)說明由誰審查原始碼、下載檔案如何建置，以及如何檢查簽章。

## 授權

SpaceTide 是開放原始碼軟體，採用 [GNU General Public License (GPL-3.0)](../../LICENSE.md)。您可以使用、閱讀、建置、修改和分享它。無論是否修改過，只要再散布給他人，就必須以相同的授權提供原始碼。先前的版本仍適用當時隨附的授權。圖示、xxHash 和 ChainHash 的授權列於[第三方聲明](../../THIRD-PARTY-NOTICES.txt)。

可在「清理」中開啟的清理清單 winapp2.ini 和 winapp3.ini，是 [Winapp2 專案](https://github.com/MoscaDotTo/Winapp2)的成果，以 [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/) 授權分享。它們並未隨附於 SpaceTide，而是在您需要時，才由 SpaceTide 從該專案下載。
