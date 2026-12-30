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
  <strong>简体中文</strong> |
  <a href="README.zh-Hant.md">繁體中文</a> |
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

<p align="center"><sub>本页译自<a href="../../README.md">英文版 README</a>。<a href="https://github.com/zitahdev/SpaceTide/issues">发现错误？请告诉我们</a>。</sub></p>

<div align="center">

<img src="../../src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### 磁盘满了？几秒钟看清原因。

一款又快又好看的 Windows 电脑应用。磁盘被什么占满了，一眼就能看清；多个文件夹可以并排打开；任何文件，大约一毫秒就能找到；还能清理垃圾，复制、重命名和恢复文件也不在话下。

<a href="https://github.com/zitahdev/SpaceTide/releases/latest"><img src="https://img.shields.io/github/v/release/zitahdev/SpaceTide?style=flat&amp;label=latest%20release&amp;color=2468a6" alt="Latest release" /></a>
<a href="https://github.com/zitahdev/SpaceTide/stargazers"><img src="https://img.shields.io/github/stars/zitahdev/SpaceTide?style=flat&amp;label=stars&amp;color=2468a6" alt="Stars on GitHub" /></a>
<img src="https://img.shields.io/badge/Windows-7%20SP1%20to%2011-2468a6" alt="Windows 7 SP1 to 11, 64-bit" />
<a href="../RELEASING.md#verify-a-download"><img src="https://img.shields.io/badge/signed%20by-Zitah%20LLC-2468a6" alt="Signed by Zitah LLC" /></a>
<a href="../../LICENSE.md"><img src="https://img.shields.io/badge/open%20source-GPL--3.0-2468a6" alt="Open source, GPL-3.0" /></a>

[![Listed on Are We Clean Yet?](https://arewecleanyet.org/badges/listed.svg)](https://arewecleanyet.org/apps/spacetide/)

<a href="https://www.spacetide.app/zh/get"><img src="images/zh/button-free.svg" width="250" alt="免费下载" /></a>
<a href="https://www.spacetide.app/zh/get"><img src="images/zh/button-full.svg" width="250" alt="购买 SpaceTide，$10 一次买断" /></a><br>
<a href="https://www.spacetide.app/zh/support"><img src="images/zh/button-tip.svg" alt="支持 SpaceTide" /></a>

[验证你下载的文件](../RELEASING.md#verify-a-download) &nbsp;·&nbsp; [发布检查与校验和](https://github.com/zitahdev/SpaceTide/releases/latest) &nbsp;·&nbsp; [私下报告安全问题](../../SECURITY.md)

[官网](https://www.spacetide.app/zh/) &nbsp;·&nbsp; [功能一览](#tour) &nbsp;·&nbsp; [速度有多快](#speed) &nbsp;·&nbsp; [付费版与免费版对比](#free) &nbsp;·&nbsp; [自己动手构建](#build) &nbsp;·&nbsp; [用户指南](https://www.spacetide.app/zh/guide)

</div>

![SpaceTide 把一块装满的磁盘画成地图，打开最大的文件夹，再把地图换成其他图表](images/zh/tour.webp)

<p align="center"><strong>开源。没有广告。无需账户。扫描结果留在你自己的电脑上。</strong></p>

## 你的文件，我们小心对待

- **核对发布者。** 只从 [spacetide.app](https://www.spacetide.app/zh/get) 或 [SourceForge](https://sourceforge.net/projects/spacetide/) 下载 SpaceTide。右键点击安装程序，选择**属性 → 数字签名**，选中 **Zitah LLC**，再查看**详细信息**。[212 KB 的下载器](../RELEASING.md#verify-a-download)不随版本更新而改变。打开最新的安装程序之前，它会先检查安装程序的 SHA-256、签名、发布者和版本类型。
- **启动时无需管理员权限。** 标准扫描读取你的 Windows 账户能访问的内容。[快速扫描](../how-it-works.md#two-scanners)会先征得许可，再读取磁盘的文件系统记录。
- **看清有什么离开你的电脑。** 你可以关闭自动检查更新。[应用为更新和付费安装发送什么](../how-it-works.md#checking-for-a-newer-version) · [隐私政策](https://www.spacetide.app/zh/privacy)
- **先看清会改什么。** 删除、重命名和清理都会显示将要更改的内容。删除默认使用[回收站](../how-it-works.md#moving-items-to-the-recycle-bin)。清理会永久移除你确认的项目。在支持的 NTFS 磁盘上，你可以[清空回收站](../how-it-works.md#emptying-the-recycle-bin)，实时查看进度，还能暂停或停止。
- **复制失败，原件还在。** 移动到另一块磁盘时，默认会先把[副本读回来](../how-it-works.md#move-checks-before-removing-originals)，再移除原件。移动和重命名都可以在操作日志里撤销。

[查看文件安全测试](../../src/Spacetide/Cli/Tests/DataSafetyFixtures.cs) · [自己运行这些测试](../../CONTRIBUTING.md#testing-a-change)

<a id="speed"></a>

## 快，而且有实测为证

<img src="images/zh/speed-small-files.svg" alt="复制 10,000 个小文件：SpaceTide 0.94 s，Robocopy 1.56 s，FastCopy 1.65 s，TeraCopy 2.69 s，Windows 12.36 s" width="100%" />

<img src="images/zh/speed-large-file.svg" alt="复制一个 5 GB 的文件：SpaceTide 1.30 s，FastCopy 1.48 s，Robocopy 1.52 s，Windows 2.22 s，TeraCopy 3.57 s" width="100%" />

<img src="images/zh/speed-scan.svg" alt="扫描一块 3.3 TB 的磁盘：SpaceTide 1.41 s，WizTree 6.56 s，WinDirStat 7.29 s，TreeSize Free 23.72 s" width="100%" />

**大约一毫秒，找到任何文件。** 你每敲一个字，SpaceTide 就把 300 万个文件的名称过一遍，只要 1.7 ms。

**12 项复制测试，10 项最快**，对手是 Windows、Robocopy、TeraCopy 和 FastCopy。重命名 20,000 个文件也只要 0.43 s。回收站里有 10,000 个小文件时，SpaceTide 只需 0.14 s 就能清空，Windows 则要 1.30 s。

以上都是在同一台电脑上测得的中位数：Windows 11、Ryzen 9 9950X3D、Samsung 990 PRO 和 Crucial T705 SSD。扫描时间用 SpaceTide Free 1.4.0 测得。复制要等每个文件都写到磁盘上才算完成。“Windows”指文件资源管理器自带的复制，运行时不显示窗口；Robocopy 用的是四种设置中最快的一种。换成你的磁盘和文件，用时会有所不同。

[全部复制结果，没赢的也在里面](../copy-benchmarks.md) &nbsp;·&nbsp; [全部扫描结果](../benchmarks.md) &nbsp;·&nbsp; [官网上的图表](https://www.spacetide.app/zh/benchmarks)

<a id="uses"></a>

## 你会用它来做什么？

- **新游戏今晚就要 80 GB。** 打开 **最大文件**，那些被遗忘的录像和旧安装包就会从大到小排好队。**应用和游戏** 告诉你每个游戏到底占了多少空间，通关了的直接卸载。
- **“这块盘上个月还空着一半呢。”** **空间变化** 会比较两次扫描，列出每个变大的文件和文件夹，以及各自大了多少。
- **照片存在存储卡、电脑和备份盘三个地方。** **文件管理器** 把三处并排打开。像照片墙一样浏览，看看备份里少了哪些，再复制过去。
- **400 GB 要搬到新 SSD 上。** 在文件资源管理器里粘贴，SpaceTide 随即接手：全速传输，可暂停、可继续，每个文件都先回读确认，再删除原件。
- **要从两百万个文件里找出那一个。** 输入 `*.mp4 size:>1gb`，这一行还没敲完，它就已经出来了。
- **4,000 张度假照片，名字全是 IMG_0001 这种。** **重命名** 给它们加上日期、地点和编号。每个新名称都先让你过目，事后还能整批撤销。
- **同一批照片备份了三份。** **重复文件** 比的是文件里的内容，不只是文件名，还会告诉你能腾出多少空间。在 Google Drive 里，什么都不用下载就能比。
- **删错了文件夹。** **恢复** 会帮你去找，并告诉你哪些文件还完好无损。
- **这块 SSD 是不是快不行了？** **驱动器健康** 用大白话给你答案，不到半分钟还能测完速度。

<a id="tour"></a>

## 功能导览

### 看清磁盘的十五种方式

色块越大，占的空间越多。你可以在一个图表里放大某个文件夹，也可以四个图表一起看。文件夹会在列表中打开，顶部的路径保持不变。点击右键并选择**仅显示此文件夹**，就能更改“空间占用”“最大文件”“文件类型”和“空间变化”的位置。

![同一块磁盘的树图、旭日图、气泡图、流动图、3D 饼图和冰柱图，依次出现](images/zh/charts.webp)

### 大约一毫秒，找到任何文件

磁盘扫描过之后，敲名称里的几个字，手指还没离开按键，列表就出来了。还能加上大小、日期或种类，再把找到的文件发送到“重命名”、“复制 / 移动”或“删除”。

![每多敲一个字，搜索结果就少一些，地图上也会亮起它们所在的位置](images/zh/search-typing.webp)

### 清掉垃圾，看着空间一点点回来

**清理** 会找出缓存、旧的更新文件和各种残留，告诉你每一项是什么，而且只删除你勾选的。开启 [winapp2.ini](https://github.com/MoscaDotTo/Winapp2)，还能找出另外 2,000 多个程序的残留。

![“清理”逐个删除缓存，磁盘的可用空间随之变多](images/zh/cleaning.webp)

### 一次重命名成千上万个文件

把文件、文件夹或整个驱动器加进来，日期、编号、照片信息、歌曲标签，各种规则随意叠加。真正改名之前，每个新名称都已经摆在屏幕上；改完之后，也能全部撤回。

![输入规则的同时，相机起的名称变成带日期和编号的名称](images/zh/renaming.webp)

### 全速复制和移动

在应用里操作，或在文件资源管理器中按 Ctrl+V。安装付费版时会询问是否要在文件资源管理器中使用，之后随时可以在设置中更改。想排多少任务就排多少，哪个都能暂停，每份副本都能校验。

![“复制 / 移动”页面：要传什么、占多少空间，以及另一块磁盘还剩多少](images/zh/copying.webp)

### 所有文件夹并排打开

**文件管理器** 页面可以同时打开任意多个文件夹，不论在哪个驱动器上，每个都有自己的标签页。把文件拖过去，或按一个键，就以同样的全速传输。在面板里就能直接搜索文件夹、驱动器或整台电脑；面板怎么摆，由你的工作习惯决定。它是一款双面板文件管理器，却不止两个面板。

复制、移动和粘贴都由 SpaceTide 自己的引擎完成。在我们的 12 项复制测试中，它全部快于文件资源管理器，其中 10 项快于 Robocopy。右键单击即可把文件送到“**重命名**”“**重复文件**”等工具，或当场删除。

照片显示为缩略图，影片直接在预览中播放；不管用哪种视图，点一下右键就能按名称、大小、日期或类型排序。用颜色和备注标记文件，像打开文件夹一样打开 ZIP、7z 和 RAR 文件，连接 SFTP 或 FTP 服务器，或者比较两个文件夹，只复制缺少的内容。按空格键查看大图预览，还能把布局连同其中的文件夹一起命名保存。

![在文件管理器中，将四张选定的照片从一个文件夹复制到另一个文件夹。预览窗口会显示它们的大小对比。](images/zh/files-side-by-side.webp)

### 其他的事，也都有工具

<table>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/largest-files.png" alt="一块磁盘上的最大文件，已筛选为旧视频，并标出它们的位置" width="100%"><br>
    <strong>最大文件。</strong>磁盘上最大的那些文件，可以按种类、时间或名称查看。扫一眼，就知道什么可以删。
  </td>
  <td width="50%" valign="top">
<img src="../screenshots/changes.png" alt="八周里的已用空间，以及发生变化的文件和文件夹" width="100%"><br>
<strong>空间变化。</strong>查看存储空间随时间的变化：每小时、每天或每周增加了什么、释放了什么，用文件夹的颜色显示，还有每个新增、变大或消失的文件。让扫描自动进行，最快每小时一次，全程留下记录。它还会告诉你驱动器大约什么时候会满。
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/duplicates.png" alt="在两块磁盘上有副本的文件，以及副本的位置" width="100%"><br>
    <strong>重复文件。</strong>存了两份的文件，还有内容相似的整个文件夹。每样总会留下一份。
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/apps-and-games.png" alt="按占用空间排列的应用和游戏，每一项都带卸载按钮" width="100%"><br>
    <strong>应用和游戏。</strong>你的 Steam、Epic 和 Battle.net 游戏，以及每个应用的真实大小，外加一个卸载按钮。
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/recover.png" alt="在一块磁盘上找到的已删除文件，每个都标明状态" width="100%"><br>
    <strong>恢复。</strong>已删除的文件，从回收站、磁盘本身和 Windows 还原点里找回来，每一个都先检查过。
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/drive-health.png" alt="三块磁盘的温度、磨损和速度，每块都附有结论" width="100%"><br>
<strong>驱动器健康。</strong>温度、磨损和速度，它们说明了什么，你又该怎么做。每次速度测试都会保留，驱动器有没有变慢一看便知。
  </td>
</tr>
</table>

### 28 款主题，也可以自己做

深色、浅色、张扬或沉静。图表颜色、字体、图标和进度条随你挑，页面随你排，还有 37 种语言可用。

![同一个窗口，依次换上十一款主题](images/zh/themes.webp)

<details>
<summary><strong>应用里的其他功能</strong></summary>

- **删除**：移入回收站、永久删除，或者先覆写再删除。Windows 本身，它不会碰。
- 在任意页面**拖入或粘贴**文件、文件夹和复制的路径，页面会做相应的处理。
- **已固定的文件夹**和磁盘：点一下就打开，也可以按 Ctrl+1 到 Ctrl+9，在“空间占用”和“文件管理器”里都能用。
- **任务**：显示所有正在运行或等待的任务，可以暂停、停止或调整顺序。
- **操作日志**：记下每次复制、移动、重命名和删除，能撤销的都可以撤销，哪怕之后你又重命名或移动过同一批文件。**错误日志**：告诉你哪些操作没成功，原因是什么。**扫描历史**：保存你的历次扫描。
- **磁盘空间警报**：赶在驱动器装满之前，时钟旁就会出现提醒，点一下就能看清是什么占了空间。
- **压缩**：给游戏和文件夹瘦身，什么都不删也能腾出空间。
- **权限**：查看单个文件或整个文件夹的权限，并导出为 CSV、Excel、HTML 或文本。
- **全键盘操作**：有功能键，有在图表里移动的方向键，还有三套快捷键。按 F1 查看全部。
- **Linux (WSL)** 位置为只读。你可以扫描这些位置、从中复制文件和查找重复文件。
- **exFAT** 和 **FAT** 磁盘，以及网络文件夹。
- **导出**：把扫描、搜索结果和图表导出为 CSV 和 PNG。
- **色盲友好的配色**、高对比度主题、更大的文字，阿拉伯语、希伯来语、波斯语和乌尔都语则从右到左显示。
- **命令行**，供脚本使用：

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

[用户指南](https://www.spacetide.app/zh/guide)配有示例，讲解每一个页面。哪里翻译得不对劲？[告诉我们](https://github.com/zitahdev/SpaceTide/issues)。

</details>

<a id="suite"></a>

## 您的驱动器只需要这一款应用

| 想做的事 | 很多人会装 | SpaceTide 里的功能 |
| --- | --- | --- |
| 看清是什么占满了磁盘 | WinDirStat、WizTree 或 TreeSize | **空间占用**，一次扫描即可呈现十五种图表 |
| 全速复制和移动 | TeraCopy 或 FastCopy | **复制 / 移动**，在文件资源管理器中按 Ctrl+V 也能用 |
| 在多个文件夹中并排工作 | OneCommander 或 Total Commander | **文件管理器** |
| 边输入边找到任何文件 | Everything | **空间占用** 和 **文件管理器** 中的搜索框 |
| 重命名成千上万个文件 | Bulk Rename Utility | **重命名**，带预览，可撤销 |
| 找回已删除的文件 | Recuva | **恢复** |
| 检查磁盘健康状况 | CrystalDiskInfo | **驱动器健康** |

所有这些，都在一个 7.3 MB 的下载包里。

<a id="free"></a>

## 付费版与免费版对比

SpaceTide Free 没有使用期限，文件数量和 GB 数也都不设上限。扫描、搜索、复制、移动、清理，想用多少就用多少。

| | 付费版 | 免费版 |
| --- | :---: | :---: |
| 扫描所有磁盘，全部十五种图表，全部 28 款主题 | ✅ | ✅ |
| 搜索、最大文件、重复文件、空间变化、驱动器健康 | ✅ | ✅ |
| **文件管理器**：想并排打开多少文件夹都行，还支持压缩包和服务器 | ✅ | ✅ |
| 在 SpaceTide 中复制和移动 | ✅ 无限制 | ✅ 无限制 |
| 清理和压缩 | ✅ 无限制 | ✅ 无限制 |
| 删除、卸载、重命名单个文件或文件夹，以及撤销 | ✅ | ✅ |
| [从右键菜单打开文件和文件夹](https://www.spacetide.app/zh/guide#scan-from-file-explorer) | ✅ | ✅ |
| 清空回收站，或从中还原文件 | ✅ | ✅ |
| 定时扫描，最快每小时一次，记录你的所有变化 | ✅ | ✅ |
| 批量重命名文件、将恢复的文件保存到其他驱动器、删除已标记的重复文件或将其替换为硬链接 | ✅ | 预览 |
| 在文件资源管理器中复制、移动和粘贴 | ✅ | |
| [Windows 回收站上的“使用 SpaceTide 清空回收站…”](../how-it-works.md#emptying-the-recycle-bin) | ✅ | |
| [磁盘空间警报](https://www.spacetide.app/zh/guide#disk-space-alerts)，磁盘和阈值由你选择 | ✅ | |
| 导出、命令行 | ✅ | |
| 价格 | $10 一次买断，更新免费 | $0 |

<div align="center">

<a href="https://www.spacetide.app/zh/get"><img src="images/zh/button-free.svg" width="250" alt="免费下载" /></a>
<a href="https://www.spacetide.app/zh/get"><img src="images/zh/button-full.svg" width="250" alt="购买 SpaceTide，$10 一次买断" /></a>

</div>

你自己的电脑，想装几台就装几台；用着不合适，30 天内可以退款。源代码是公开的，所以你也可以免费[自己构建完整版](#build)。

## 之前用的是别的工具？

<details>
<summary>相比 WizTree、WinDirStat、TreeSize、Everything 等工具，SpaceTide 多了什么</summary>

| 如果你在用 | SpaceTide 多出的功能 |
| --- | --- |
| [WizTree](https://www.spacetide.app/zh/wiztree-alternative) | 比较两次扫描，按内容查找重复文件，用十五种图表查看磁盘。 |
| [WinDirStat](https://www.spacetide.app/zh/windirstat-alternative) | 看清两次扫描之间哪些文件夹变大了，再把找到的文件一次性移动或重命名。 |
| [TreeSize](https://www.spacetide.app/zh/treesize-alternative) | 扫描历史、重复文件、权限、定时扫描和命令行，全在一个 $10 的应用里，家用和办公都可以。 |
| [SpaceSniffer](https://www.spacetide.app/zh/spacesniffer-alternative) | 树图之外还有十四种图表，旁边就是排好序的列表，扫描结果留着以后还能比较。 |
| [Everything](https://www.spacetide.app/zh/everything-search-alternative) | 每条结果旁都有大小，还能看到它在磁盘上的位置；全部结果可以一次性重命名或移动，并支持撤销。 |
| [Bulk Rename Utility](https://www.spacetide.app/zh/bulk-rename-utility-alternative) | 规则的顺序由你定，每一步都有预览；整块磁盘的搜索结果都能拿来重命名，事后还能撤销。 |
| [Recuva](https://www.spacetide.app/zh/recuva-alternative) | 每个文件都先检查，然后才判定为完整；Windows 还原点里也能找。 |
| [CrystalDiskInfo](https://www.spacetide.app/zh/crystaldiskinfo-alternative) | 结论附带理由，告诉你该怎么做，还能测速，而且无需管理员权限。 |
| [CCleaner](https://www.spacetide.app/zh/ccleaner-alternative) | 每一项在删除前都有说明；未经你同意不动注册表，没有后台服务，没有订阅。 |

我们对其他工具的描述，均来自它们各自的官网。[对比页面](https://www.spacetide.app/zh/compare)列出了来源，并说明各工具在哪些方面是更好的选择。发现错误？[告诉我们](https://github.com/zitahdev/SpaceTide/issues)。

</details>

## 系统要求

Windows 7 SP1 至 Windows 11，x64，并安装 [.NET Framework 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements)。在文件资源管理器中用 SpaceTide 复制，需要 Windows 10 (内部版本 19041 或更高) 或 Windows 11。SpaceTide 启动时无需管理员权限，但会提议以管理员身份重新启动，以便用最快的速度扫描整块磁盘。

<a id="build"></a>

## 自己动手构建

**这样构建出的就是完整版，而且免费。** 你只需要 Windows 和 Microsoft 的生成工具。

1. 安装 [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/)，并勾选 **.NET desktop development**。
2. 在页面上方选择 **Code → Download ZIP**。解压后打开 **Spacetide.sln**。
3. 在工具栏中选择 **Release**。然后选择 **Build → Build Solution** (Ctrl+Shift+B)。
4. 打开解压文件夹中的 `src\Spacetide\bin\Release\SpaceTide.exe`。

更多构建方式、项目结构和打包说明，见[英文版 README](../../README.md#build)。

## 了解更多

- [用户指南](https://www.spacetide.app/zh/guide)：应用的每一个页面，配有示例
- [SpaceTide 的工作原理](../how-it-works.md)：快速扫描、更改日志、复制校验、恢复和驱动器健康
- [基准测试](../benchmarks.md)和[复制基准测试](../copy-benchmarks.md)：结果与所用配置
- [更新内容 · 1.6.0](../changelog/CHANGELOG.zh.md#160) · [English](../../CHANGELOG.md#160)
- [参与贡献](../../CONTRIBUTING.md)：源代码导览、构建、测试和截图
- [安全与隐私报告](../../SECURITY.md)：如何私下报告问题

## 支持 SpaceTide

如果 SpaceTide 为你节省了时间，欢迎[打赏你认为它值得的金额](https://www.spacetide.app/zh/support)。金额由你决定。[反馈和错误报告](https://github.com/zitahdev/SpaceTide/issues)同样有帮助。

## 代码签名政策

Zitah LLC 为 SpaceTide 的 Windows 下载版签名，包括 SpaceTide Free。[发布政策](../RELEASING.md)说明了由谁审查源代码、下载版如何构建，以及如何验证签名。

## 许可证

SpaceTide 依据 [GNU General Public License (GPL-3.0)](../../LICENSE.md) 开源。你可以使用、阅读、构建、修改和分享它。无论是否修改，向他人提供它时，都必须以同一许可证提供其源代码。以前的版本沿用发布时的许可证。图标、xxHash 和 ChainHash 的许可证见[第三方声明](../../THIRD-PARTY-NOTICES.txt)。

你可以在“清理”中开启的清理列表 winapp2.ini 和 winapp3.ini 是 [Winapp2 项目](https://github.com/MoscaDotTo/Winapp2)的成果，以 [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/) 许可共享。它们不随 SpaceTide 一起提供。只有在你需要时，SpaceTide 才会从该项目下载它们。
