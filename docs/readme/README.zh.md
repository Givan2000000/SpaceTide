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
  <strong>简体中文</strong> |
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

<p align="center"><sub>本页译自<a href="../../README.md">英文版 README</a>。<a href="https://github.com/zitahdev/SpaceTide/issues">发现错误？请告诉我们</a>。</sub></p>

<div align="center">

<img src="../../src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### 磁盘满了？几秒钟看清原因。

一款又快又好看的应用，帮你管好 Windows 电脑里的每块磁盘。空间被什么占满了，一眼就能看清；任何文件，大约一毫秒就能找到；还能清理垃圾，复制、重命名和恢复文件也不在话下。

<a href="https://www.spacetide.app/zh/get"><img src="images/zh/button-free.svg" width="250" alt="免费下载" /></a>
<a href="https://www.spacetide.app/zh/get"><img src="images/zh/button-full.svg" width="250" alt="获取完整版，$10 一次买断" /></a>

[官网](https://www.spacetide.app/zh/) &nbsp;·&nbsp; [功能一览](#tour) &nbsp;·&nbsp; [速度有多快](#speed) &nbsp;·&nbsp; [免费版与完整版](#free) &nbsp;·&nbsp; [自己动手构建](#build) &nbsp;·&nbsp; [用户指南](../user-guide.md)

<sub>Windows 7 SP1 至 11，64 位 &nbsp;·&nbsp; [FSL-1.1-MIT 许可证](../../LICENSE.md) &nbsp;·&nbsp; [通过 PayPal 捐赠](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD)</sub>

</div>

![SpaceTide 把一块装满的磁盘画成地图，打开最大的文件夹，再把地图换成其他图表](../screenshots/tour.webp)

<p align="center"><strong>没有广告。无需账户。扫描结果留在你自己的电脑上。</strong></p>

<a id="speed"></a>

## 快，而且有实测为证

<img src="images/zh/speed-small-files.svg" alt="复制 10,000 个小文件：SpaceTide 0.57 s，Robocopy 1.07 s，FastCopy 1.85 s，TeraCopy 2.79 s，Windows 11.17 s" width="100%" />

<img src="images/zh/speed-large-file.svg" alt="复制一个 5 GB 的文件：SpaceTide 1.31 s，FastCopy 1.46 s，Robocopy 1.51 s，Windows 2.21 s，TeraCopy 3.43 s" width="100%" />

<img src="images/zh/speed-scan.svg" alt="扫描一块 3.3 TB 的磁盘：SpaceTide 1.41 s，WizTree 6.56 s，WinDirStat 7.29 s，TreeSize Free 23.72 s" width="100%" />

**大约一毫秒，找到任何文件。** 你每敲一个字，SpaceTide 就把 300 万个文件的名称过一遍，只要 1.7 ms。

**12 项复制测试，10 项最快**，对手是 Windows、Robocopy、TeraCopy 和 FastCopy。重命名 20,000 个文件也只要 0.43 s。

以上都是在同一台电脑上测得的中位数：Windows 11、Ryzen 9 9950X3D、Samsung 990 PRO 和 Crucial T705 SSD。扫描时间用 SpaceTide Free 1.4.0 测得。复制要等每个文件都写到磁盘上才算完成。“Windows”指文件资源管理器自带的复制，运行时不显示窗口；Robocopy 用的是四种设置中最快的一种。换成你的磁盘和文件，用时会有所不同。

[全部复制结果，没赢的也在里面](../copy-benchmarks.md) &nbsp;·&nbsp; [全部扫描结果](../benchmarks.md) &nbsp;·&nbsp; [官网上的图表](https://www.spacetide.app/zh/benchmarks)

<a id="uses"></a>

## 你会用它来做什么？

- **新游戏今晚就要 80 GB。** 打开 **最大文件**，那些被遗忘的录像和旧安装包就会从大到小排好队。**应用和游戏** 告诉你每个游戏到底占了多少空间，通关了的直接卸载。
- **“这块盘上个月还空着一半呢。”** **变化** 会比较两次扫描，告诉你哪些文件夹变大了，又大了多少。
- **400 GB 要搬到新 SSD 上。** 在文件资源管理器里粘贴，SpaceTide 随即接手：全速传输，可暂停、可继续，每个文件都先回读确认，再删除原件。
- **要从两百万个文件里找出那一个。** 输入 `*.mp4 size:>1gb`，这一行还没敲完，它就已经出来了。
- **4,000 张度假照片，名字全是 IMG_0001 这种。** **重命名** 给它们加上日期、地点和编号。每个新名称都先让你过目，事后还能整批撤销。
- **同一批照片备份了三份。** **重复文件** 比的是文件里的内容，不只是文件名，还会告诉你能腾出多少空间。
- **删错了文件夹。** **恢复** 会帮你去找，并告诉你哪些文件还完好无损。
- **这块 SSD 是不是快不行了？** **驱动器健康** 用大白话给你答案，不到半分钟还能测完速度。

<a id="tour"></a>

## 功能导览

### 看清磁盘的十五种方式

色块越大，占的空间越多。鼠标指过去，滚轮滚进去，点一下就打开。可以只看一个图表，也可以四个一起看，它们始终跟着你当前所在的文件夹。

![同一块磁盘的树图、旭日图、气泡图、流动图、3D 饼图和冰柱图，依次出现](../screenshots/charts.webp)

### 大约一毫秒，找到任何文件

磁盘扫描过之后，敲名称里的几个字，手指还没离开按键，列表就出来了。还能加上大小、日期或种类，再把找到的文件发送到“重命名”、“复制 / 移动”或“删除”。

![每多敲一个字，搜索结果就少一些，地图上也会亮起它们所在的位置](../screenshots/search-typing.webp)

### 清掉垃圾，看着空间一点点回来

**清理** 会找出缓存、旧的更新文件和各种残留，告诉你每一项是什么，而且只删除你勾选的。

![“清理”逐个删除缓存，磁盘的可用空间随之变多](../screenshots/cleaning.webp)

### 一次重命名成千上万个文件

日期、编号、照片信息、歌曲标签，各种规则随意叠加。真正改名之前，每个新名称都已经摆在屏幕上；改完之后，也能全部撤回。

![输入规则的同时，相机起的名称变成带日期和编号的名称](../screenshots/renaming.webp)

### 全速复制和移动

在应用里操作，或在文件资源管理器中按 Ctrl+V。想排多少任务就排多少，哪个都能暂停，每份副本都能校验。

![“复制 / 移动”页面：要传什么、占多少空间，以及另一块磁盘还剩多少](../screenshots/copying.webp)

### 其他的事，也都有工具

<table>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/largest-files.png" alt="一块磁盘上的最大文件，已筛选为旧视频，并标出它们的位置" width="100%"><br>
    <strong>最大文件。</strong>磁盘上最大的那些文件，可以按种类、时间或名称查看。扫一眼，就知道什么可以删。
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/changes.png" alt="八周里的已用空间，以及变大的文件夹" width="100%"><br>
    <strong>变化。</strong>看看哪些文件夹变大了，又是什么时候变大的。设好定时扫描，赶在磁盘装满之前提醒你。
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
    <strong>驱动器健康。</strong>温度、磨损和速度，它们说明了什么，你又该怎么做。
  </td>
</tr>
</table>

### 28 款主题，也可以自己做

深色、浅色、张扬或沉静。图表颜色、字体、图标和进度条随你挑，页面随你排，还有 25 种语言可用。

![同一个窗口，依次换上十一款主题](../screenshots/themes.webp)

<details>
<summary><strong>应用里的其他功能</strong></summary>

- **删除**：移入回收站、永久删除，或者先覆写再删除。Windows 本身，它不会碰。
- **已固定的文件夹**：点一下就到，也可以按 Ctrl+1 到 Ctrl+9。
- **任务**：显示所有正在运行或等待的任务，可以暂停、停止或调整顺序。
- **操作日志**：记下每次复制、移动、重命名和删除，能撤销的都可以撤销。**扫描历史**：保存你的历次扫描。
- **压缩**：给游戏和文件夹瘦身，什么都不删也能腾出空间。
- **权限**：查看单个文件或整个文件夹的权限，并导出为 CSV、Excel、HTML 或文本。
- **全键盘操作**：有功能键，有在图表里移动的方向键，还有三套快捷键。按 F1 查看全部。
- **Linux (WSL)**、**exFAT** 和 **FAT** 磁盘，以及网络文件夹。
- **导出**：把扫描、搜索结果和图表导出为 CSV 和 PNG。
- **色盲友好的配色**、高对比度主题、更大的文字，阿拉伯语、波斯语和乌尔都语则从右到左显示。
- **命令行**，供脚本使用：

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

[用户指南](../user-guide.md)配有示例，讲解每一个页面。哪里翻译得不对劲？[告诉我们](https://github.com/zitahdev/SpaceTide/issues)。

</details>

<a id="suite"></a>

## 您的驱动器只需要这一款应用

| 想做的事 | 很多人会装 | SpaceTide 里的功能 |
| --- | --- | --- |
| 看清是什么占满了磁盘 | WinDirStat、WizTree 或 TreeSize | **探索**，一次扫描即可呈现十五种图表 |
| 全速复制和移动 | TeraCopy 或 FastCopy | **复制 / 移动**，在文件资源管理器中按 Ctrl+V 也能用 |
| 边输入边找到任何文件 | Everything | **探索** 中的搜索框 |
| 重命名成千上万个文件 | Bulk Rename Utility | **重命名**，带预览，可撤销 |
| 找回已删除的文件 | Recuva | **恢复** |
| 检查磁盘健康状况 | CrystalDiskInfo | **驱动器健康** |

所有这些，都在一个 6.4 MB 的下载包里。

<a id="free"></a>

## 先免费用。想要全部，付一次就好。

| | SpaceTide Free | SpaceTide |
| --- | :---: | :---: |
| 扫描所有磁盘，全部十五种图表，全部 28 款主题 | ✅ | ✅ |
| 搜索、最大文件、重复文件、变化、驱动器健康 | ✅ | ✅ |
| 重命名和恢复 | 每次最多 100 个文件 | ✅ 无限制 |
| 复制和移动 | 每次最多 100 个文件、10 GB | ✅ 无限制 |
| 清理、压缩和删除重复文件 | 每次最多 10 GB | ✅ 无限制 |
| 删除、卸载和撤销 | ✅ | ✅ |
| 在文件资源管理器中复制、移动和粘贴 | | ✅ |
| 定时扫描、导出、命令行 | | ✅ |
| 价格 | $0 | $10 一次买断，更新免费 |

<div align="center">

<a href="https://www.spacetide.app/zh/get"><img src="images/zh/button-free.svg" width="250" alt="免费下载" /></a>
<a href="https://www.spacetide.app/zh/get"><img src="images/zh/button-full.svg" width="250" alt="获取完整版，$10 一次买断" /></a>

</div>

你自己的电脑，想装几台就装几台；用着不合适，30 天内可以退款。源代码是公开的，所以你也可以免费[自己构建完整版](#build)。

## 你的文件，我们小心对待

- **扫描结果留在你自己的电脑上。** 没有账户，没有广告。应用会向 spacetide.app 询问有没有新版本，这项检查可以关掉。[检查时会发送什么](https://www.spacetide.app/zh/privacy)
- **动手之前，先让你看到。** 每次删除、重命名和清理都会列出将要改动的内容；删除的文件会进回收站，除非你另有选择。“清理”会永久删除你确认的项目。
- **原件最后才删。** 移动到另一块磁盘时，每个新文件都先回读确认，再删除旧文件。
- **改主意了？** 重命名和移动都可以在操作日志里撤销。
- **带签名的下载。** Zitah LLC 为每个版本签名，每个下载都标明其 SHA-256。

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
| [CCleaner](https://www.spacetide.app/zh/ccleaner-alternative) | 每一项在删除前都有说明；没有注册表清理器，没有后台服务，没有订阅。 |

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

- [用户指南](../user-guide.md)：应用的每一个页面，配有示例
- [SpaceTide 的工作原理](../how-it-works.md)：快速扫描、更改日志、复制校验、恢复和驱动器健康
- [基准测试](../benchmarks.md)和[复制基准测试](../copy-benchmarks.md)：结果与所用配置
- [更新日志](../../CHANGELOG.md)：每个版本的变化
- [参与贡献](../../CONTRIBUTING.md)：源代码导览、构建、测试和截图
- [安全与隐私报告](../../SECURITY.md)：如何私下报告问题

## 支持 SpaceTide

如果 SpaceTide 为你节省了时间，欢迎[通过 PayPal 捐赠你认为它值得的金额](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD)。金额由你决定。[反馈和错误报告](https://github.com/zitahdev/SpaceTide/issues)同样有帮助。

## 代码签名政策

Zitah LLC 为 SpaceTide 的 Windows 下载版签名，包括 SpaceTide Free。[发布政策](../RELEASING.md)说明了由谁审查源代码、下载版如何构建，以及如何验证签名。

## 许可证

SpaceTide 的源代码依据 [Functional Source License (FSL-1.1-MIT)](../../LICENSE.md) 公开。你可以在家中或工作中阅读、构建、修改和使用它，但不得出售，也不得在与之竞争的商业产品中提供。每个版本发布两年后，还会转为 MIT 许可。图标、xxHash 和 ChainHash 的许可证见[第三方声明](../../THIRD-PARTY-NOTICES.txt)。
