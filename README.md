<p align="center">
  <strong>English</strong> |
  <a href="docs/readme/README.de.md">Deutsch</a> |
  <a href="docs/readme/README.es.md">Español</a> |
  <a href="docs/readme/README.fr.md">Français</a> |
  <a href="docs/readme/README.it.md">Italiano</a> |
  <a href="docs/readme/README.nl.md">Nederlands</a> |
  <a href="docs/readme/README.pl.md">Polski</a> |
  <a href="docs/readme/README.pt.md">Português (Brasil)</a> |
  <a href="docs/readme/README.sv.md">Svenska</a> |
  <a href="docs/readme/README.da.md">Dansk</a> |
  <a href="docs/readme/README.nb.md">Norsk</a> |
  <a href="docs/readme/README.fi.md">Suomi</a> |
  <a href="docs/readme/README.cs.md">Čeština</a> |
  <a href="docs/readme/README.sk.md">Slovenčina</a> |
  <a href="docs/readme/README.hu.md">Magyar</a> |
  <a href="docs/readme/README.ro.md">Română</a> |
  <a href="docs/readme/README.hr.md">Hrvatski</a> |
  <a href="docs/readme/README.sr.md">Srpski</a> |
  <a href="docs/readme/README.tr.md">Türkçe</a> |
  <a href="docs/readme/README.el.md">Ελληνικά</a> |
  <a href="docs/readme/README.bg.md">Български</a> |
  <a href="docs/readme/README.ru.md">Русский</a> |
  <a href="docs/readme/README.uk.md">Українська</a> |
  <a href="docs/readme/README.zh.md">简体中文</a> |
  <a href="docs/readme/README.zh-Hant.md">繁體中文</a> |
  <a href="docs/readme/README.ja.md">日本語</a> |
  <a href="docs/readme/README.ko.md">한국어</a> |
  <a href="docs/readme/README.vi.md">Tiếng Việt</a> |
  <a href="docs/readme/README.id.md">Bahasa Indonesia</a> |
  <a href="docs/readme/README.ms.md">Bahasa Melayu</a> |
  <a href="docs/readme/README.th.md">ไทย</a> |
  <a href="docs/readme/README.hi.md">हिन्दी</a> |
  <a href="docs/readme/README.bn.md">বাংলা</a> |
  <a href="docs/readme/README.ar.md">العربية</a> |
  <a href="docs/readme/README.he.md">עברית</a> |
  <a href="docs/readme/README.fa.md">فارسی</a> |
  <a href="docs/readme/README.ur.md">اردو</a>
</p>

<div align="center">

<img src="src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### Your drive is full. See why in seconds.

A fast, beautiful app for your Windows PC. It shows what fills your drives, opens your folders side by side, finds any
file in about a millisecond, clears the junk, and copies, renames and recovers files too.

<a href="https://github.com/zitahdev/SpaceTide/releases/latest"><img src="https://img.shields.io/github/v/release/zitahdev/SpaceTide?style=flat&amp;label=latest%20release&amp;color=2468a6" alt="Latest release" /></a>
<a href="https://github.com/zitahdev/SpaceTide/stargazers"><img src="https://img.shields.io/github/stars/zitahdev/SpaceTide?style=flat&amp;label=stars&amp;color=2468a6" alt="Stars on GitHub" /></a>
<img src="https://img.shields.io/badge/Windows-7%20SP1%20to%2011-2468a6" alt="Windows 7 SP1 to 11, 64-bit" />
<a href="docs/RELEASING.md#verify-a-download"><img src="https://img.shields.io/badge/signed%20by-Zitah%20LLC-2468a6" alt="Signed by Zitah LLC" /></a>
<a href="LICENSE.md"><img src="https://img.shields.io/badge/open%20source-GPL--3.0-2468a6" alt="Open source, GPL-3.0" /></a>

[![Listed on Are We Clean Yet?](https://arewecleanyet.org/badges/listed.svg)](https://arewecleanyet.org/apps/spacetide/)

<a href="https://www.spacetide.app/get"><img src="docs/screenshots/button-free.svg" width="250" alt="Download free" /></a>
<a href="https://www.spacetide.app/get"><img src="docs/screenshots/button-full.svg" width="250" alt="Buy SpaceTide, $10 once" /></a><br>
<a href="https://www.spacetide.app/support"><img src="docs/screenshots/button-tip.svg" alt="Support SpaceTide" /></a>

[Verify your download](docs/RELEASING.md#verify-a-download) &nbsp;·&nbsp; [Release checks and checksums](https://github.com/zitahdev/SpaceTide/releases/latest) &nbsp;·&nbsp; [Report a security issue privately](SECURITY.md)

[Website](https://www.spacetide.app) &nbsp;·&nbsp; [What it does](#tour) &nbsp;·&nbsp; [How fast](#speed) &nbsp;·&nbsp; [Paid vs Free](#free) &nbsp;·&nbsp; [Build it yourself](#build) &nbsp;·&nbsp; [User guide](https://www.spacetide.app/guide?lang=en)

</div>

![SpaceTide shows a full drive as a map, opens the largest folder and turns the map into other charts](docs/screenshots/tour.webp)

<p align="center"><strong>Open source. No ads. No account. Your scans stay on your PC.</strong></p>

## Careful with your files

- **Check the publisher.** Download SpaceTide from [spacetide.app](https://www.spacetide.app/get)
  or the [official SourceForge project](https://sourceforge.net/projects/spacetide/).
  Right-click the installer and choose **Properties → Digital Signatures**.
  Select **Zitah LLC** and check **Details**. The [212 KB downloader](docs/RELEASING.md#verify-a-download)
  stays the same across releases. It checks the latest installer’s SHA-256, signature, publisher and edition before opening it.
- **Start without administrator rights.** Standard scan reads what your Windows account can access.
  [Fast scan](docs/how-it-works.md#two-scanners) asks for permission to read the drive's filesystem records.
- **See what leaves your PC.** You can turn off automatic update checks.
  [What the app sends for updates and paid installations](docs/how-it-works.md#checking-for-a-newer-version) · [Privacy policy](https://www.spacetide.app/privacy)
- **Review changes first.** Delete, Rename and Cleanup show what they will change. Delete defaults to the
  [Recycle Bin](docs/how-it-works.md#moving-items-to-the-recycle-bin). Cleanup permanently removes the items you approve.
  You can [empty the Recycle Bin](docs/how-it-works.md#emptying-the-recycle-bin) with live progress, Pause and Stop on supported NTFS drives.
- **Keep the original if a copy fails.** By default, a move to another drive [reads the copy back](docs/how-it-works.md#move-checks-before-removing-originals)
  before removing the original. You can undo moves and renames from the action log.

[Read the file safety tests](src/Spacetide/Cli/Tests/DataSafetyFixtures.cs) · [Run the tests yourself](CONTRIBUTING.md#testing-a-change)

<a id="speed"></a>

## Fast, and measured

<img src="docs/screenshots/speed-small-files.svg" alt="Copy 10,000 small files: SpaceTide 0.94 s, Robocopy 1.56 s, FastCopy 1.65 s, TeraCopy 2.69 s, Windows 12.36 s" width="100%" />

<img src="docs/screenshots/speed-large-file.svg" alt="Copy one 5 GB file: SpaceTide 1.30 s, FastCopy 1.48 s, Robocopy 1.52 s, Windows 2.22 s, TeraCopy 3.57 s" width="100%" />

<img src="docs/screenshots/speed-scan.svg" alt="Map a 3.3 TB drive: SpaceTide 1.41 s, WizTree 6.56 s, WinDirStat 7.29 s, TreeSize Free 23.72 s" width="100%" />

**Any file in about a millisecond.** SpaceTide goes through the names of 3 million files in 1.7 ms, with every letter you type.

**Fastest in 10 of 12 copy tests** against Windows, Robocopy, TeraCopy and FastCopy. It also renames 20,000 files in 0.43 s. SpaceTide empties a Recycle Bin with 10,000 small files in 0.14 s. Windows takes 1.30 s.

Median times on one PC: Windows 11, Ryzen 9 9950X3D, Samsung 990 PRO and Crucial T705 SSDs. The scan was timed with
SpaceTide Free 1.4.0. Copies count until every file is on the drive. Windows is File Explorer's own copy without its
window, and Robocopy ran with the fastest of four settings. Your drives and files will give other times.

[All copy results, also the ones we did not win](docs/copy-benchmarks.md) &nbsp;·&nbsp; [All scan results](docs/benchmarks.md) &nbsp;·&nbsp; [Charts on the website](https://www.spacetide.app/benchmarks)

<a id="uses"></a>

## What will you do with it?

- **The new game needs 80 GB tonight.** Open **Largest files**, and forgotten recordings and old installers line up,
  biggest first. **Apps & games** shows what each game really takes and lets you remove the ones you finished.
- **“This drive was half empty last month.”** **Disk changes** compares two scans and names every file and folder that
  grew, and by how much.
- **The photos are on the card, the PC and the backup drive.** **File manager** opens all three side by side. Look through
  them as a wall of pictures, see what the backup is missing, and copy it over.
- **400 GB have to move to the new SSD.** Paste in File Explorer and SpaceTide takes over: full speed, pause and resume,
  and every file read back before an original is removed.
- **You need one file out of two million.** Type `*.mp4 size:>1gb` and it is there before you finish the line.
- **4,000 holiday photos called IMG_0001.** **Rename** gives them dates, places and numbers. You see every new name first,
  and you can undo the lot.
- **Three backups of the same photos.** **Duplicates** compares what is in the files, not only their names, and shows how
  much space you get back. In Google Drive it does so without downloading anything.
- **You deleted the wrong folder.** **Recover** looks for it and tells you which files are still whole.
- **Is this SSD wearing out?** **Drive health** answers in plain words and tests its speed in under half a minute.

<a id="tour"></a>

## Take the tour

### Fifteen ways to see your drive

The bigger the block, the more space it takes. Zoom into a folder in one chart or four at once. The folder opens in
the list and the path at the top stays put. Right-click and choose **Show only this folder** to change the location
for Disk usage, Largest files, File types and Disk changes.

![A treemap, a sunburst, bubbles, a flow chart, a 3D pie and an icicle of the same drive, one after the other](docs/screenshots/charts.webp)

### Find any file in about a millisecond

Once a drive is scanned, type a few letters of a name, and the list is there before your finger leaves the key. Add a
size, a date or a kind, then send what you found to Rename, Copy / Move or Delete.

![Search results get fewer with each letter typed, and the map lights up where they are](docs/screenshots/search-typing.webp)

### Clear the junk and watch the space come back

**Cleanup** finds caches, old update files and leftovers, says what each one is, and deletes only what you mark. Turn on
[winapp2.ini](https://github.com/MoscaDotTo/Winapp2) to look for the leftovers of more than 2,000 other programs.

![Cleanup removes caches one by one while the free space on the drive grows](docs/screenshots/cleaning.webp)

### Rename thousands of files at once

Add files, folders or a whole drive, and stack rules for dates, numbers, photo details and song tags. Every new name is on
screen before anything happens, and you can take it all back later.

![Camera names turn into dated, numbered names while a rule is typed](docs/screenshots/renaming.webp)

### Copy and move at full speed

Copy in the app, or turn on **Copy and move in File Explorer** and just press Ctrl+V there. When you install the paid
version, Setup asks if you want this, and you can change it in **Settings** at any time. Queue as much as you like, pause
any of it, and have every copy checked.

![The Copy / Move page: what goes, how much space it takes and what is left on the other drive](docs/screenshots/copying.webp)

### Keep all your folders side by side

**File manager** opens as many folders as you need at once, on any drive, each with its own tabs. Drag files across or press
a key, and they go at the same full speed. Search a folder, a drive or the whole PC right in a panel, and move the panels
around until they fit the way you work. Each panel has its own view and filters. **Export all…** saves the visible
lists in one CSV, with the panel and location beside each item.

Copy, move and paste run on SpaceTide’s own engine. It beat File Explorer in all 12 of our copy tests, and Robocopy in 10. Right-click to send files on to **Rename**, **Duplicates** and the other tools, or delete them on the spot.

See your photos as thumbnails, play a film in the preview, and sort any view by name, size, date or type with a right-click.
Mark files with colors and notes, filter by color, or right-click to create a Windows shortcut.
Open ZIP, 7z and RAR files like folders, connect to an SFTP or FTP server, or compare two
folders and copy over just what is missing. Press Space for a large preview, and save your layout with its folders under a name.

![Copying four selected photos between folders in File manager. The preview shows their relative sizes.](docs/screenshots/files-side-by-side.webp)

### And the tools for everything else

<table>
<tr>
  <td width="50%" valign="top">
    <img src="docs/screenshots/largest-files.png" alt="The largest files on a drive, filtered to old videos, and where they are" width="100%"><br>
    <strong>Largest files.</strong> The biggest files on the drive, by kind, age or name. One look and you know what can go.
  </td>
  <td width="50%" valign="top">
    <img src="docs/screenshots/changes.png" alt="Used space over eight weeks, and the files and folders that changed" width="100%"><br>
    <strong>Disk changes.</strong> See your storage over time: what was added and freed each hour, day or week, in the colors of your folders, and every file that is new, grew or is gone. Let scans run by themselves, as often as every hour, to keep the record. It also says around when the drive will be full.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="docs/screenshots/duplicates.png" alt="Files with copies on two drives, and where the copies are" width="100%"><br>
    <strong>Duplicates.</strong> Files you have twice, and whole folders that are alike. One copy of each always stays.
  </td>
  <td width="50%" valign="top">
    <img src="docs/screenshots/apps-and-games.png" alt="Apps and games by the space they take, with an Uninstall button for each" width="100%"><br>
    <strong>Apps &amp; games.</strong> The real size of your Steam, Epic and Battle.net games and every app, and a button to uninstall them.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="docs/screenshots/recover.png" alt="Deleted files found on a drive, each with its state, and a damaged photo that shows what is left of it" width="100%"><br>
    <strong>Recover.</strong> Deleted files from the Recycle Bin, the drive itself and Windows restore points, each one checked first.
  </td>
  <td width="50%" valign="top">
    <img src="docs/screenshots/drive-health.png" alt="Temperature, wear and speed of three drives, with a verdict for each" width="100%"><br>
    <strong>Drive health.</strong> Temperature, wear and speed, what they mean, and what to do about it. Every speed test is kept, so you see if a drive gets slower.
  </td>
</tr>
</table>

### 28 themes, or make your own

Dark, light, loud or calm. Pick chart colors, fonts, icons and progress bars, arrange the pages, and use it in
37 languages.

![The same window in eleven themes, one after the other](docs/screenshots/themes.webp)

<details>
<summary><strong>Everything else in the app</strong></summary>

- **Delete** moves files to the Recycle Bin, deletes them for good or overwrites them first. It will not touch Windows itself.
- **Drop or paste** files, folders and copied paths on any page, and it does what fits there.
- **Pinned folders** and drives open with a click or Ctrl+1 to Ctrl+9, in Disk usage and in File manager.
- **Tasks** shows everything that runs or waits. Pause, stop or change the order.
- **Action log** keeps every copy, move, rename and deletion, and undoes what can be undone, even if you renamed or moved the
  same files again since. **Error log** says what did not work and why, and **Scan history** keeps your scans.
- **Disk space alerts** come up by the clock before a drive is full, and one click shows what fills it.
- **Compress** games and folders to get space back without deleting anything.
- **Permissions** of a file or a whole folder, exported to CSV, Excel, HTML or text.
- **Keyboard for everything**: function keys, arrows through the charts, and three sets of shortcuts. F1 lists them all.
- **Linux (WSL)** locations for read-only scans, copying files out and finding duplicates.
- **exFAT** and **FAT** drives, and network folders.
- **Exports** of scans, search results and charts to CSV and PNG.
- **Colors for color blindness**, a high-contrast theme, larger text, and Arabic, Hebrew, Persian and Urdu from right to left.
- **A command line** for scripts:

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

The [user guide](https://www.spacetide.app/guide?lang=en) has step-by-step instructions with screenshots. A translation reads wrong?
[Tell us](https://github.com/zitahdev/SpaceTide/issues).

</details>

<a id="suite"></a>

## The only app your drives will ever need

| To do this | Many people install | SpaceTide has |
| --- | --- | --- |
| See what fills a drive | WinDirStat, WizTree or TreeSize | **Disk usage**, fifteen charts of one scan |
| Copy and move at full speed | TeraCopy or FastCopy | **Copy / Move**, also on Ctrl+V in File Explorer |
| Work in many folders side by side | OneCommander or Total Commander | **File manager** |
| Find any file as you type | Everything | The search box in **Disk usage** and **File manager** |
| Rename thousands of files | Bulk Rename Utility | **Rename**, with a preview and undo |
| Get deleted files back | Recuva | **Recover** |
| Check a drive's health | CrystalDiskInfo | **Drive health** |

All of it is one 7.3 MB download.

<a id="free"></a>

## Paid vs Free

SpaceTide Free has no time limit or cap on the number of files or gigabytes. Scan, search, copy, move and clean up
as much as you like inside the app.

| | Paid | Free |
| --- | :---: | :---: |
| Scan every drive, all fifteen charts, all 28 themes | ✅ | ✅ |
| Search, Largest files, Duplicates, Disk changes, Drive health | ✅ | ✅ |
| **File manager**, with as many folders side by side as you like, archives and servers | ✅ | ✅ |
| Copy and move in SpaceTide | ✅ No limits | ✅ No limits |
| Clean up and compress | ✅ No limits | ✅ No limits |
| Delete, uninstall, rename a file or folder, and undo | ✅ | ✅ |
| [Open files and folders from the right-click menu](https://www.spacetide.app/guide?lang=en#scan-from-file-explorer) | ✅ | ✅ |
| Empty the Recycle Bin, or put files back from it | ✅ | ✅ |
| Scheduled scans, as often as every hour, that keep a record of your changes | ✅ | ✅ |
| Rename files in bulk, save recovered files to another drive, delete marked duplicates or replace them with hard links | ✅ | Preview |
| Copy, move and paste in File Explorer | ✅ | |
| [Empty with SpaceTide… on the Windows Recycle Bin](docs/how-it-works.md#emptying-the-recycle-bin) | ✅ | |
| [Disk space alerts](https://www.spacetide.app/guide?lang=en#disk-space-alerts), for the drives and the limit you choose | ✅ | |
| Exports, command line | ✅ | |
| Price | $10 once, with free updates | $0 |

<div align="center">

<a href="https://www.spacetide.app/get"><img src="docs/screenshots/button-free.svg" width="250" alt="Download free" /></a>
<a href="https://www.spacetide.app/get"><img src="docs/screenshots/button-full.svg" width="250" alt="Buy SpaceTide, $10 once" /></a>

</div>

Use it on as many of your own PCs as you like. If it is not for you, you have 30 days to get your money back. The
source is public, so you can also [build the full app yourself](#build) for free.

## Coming from another tool?

<details>
<summary>What SpaceTide adds to WizTree, WinDirStat, TreeSize, Everything and others</summary>

| If you use | SpaceTide adds |
| --- | --- |
| [WizTree](https://www.spacetide.app/wiztree-alternative) | Compare two scans, find duplicates by content, and see the drive in fifteen charts. |
| [WinDirStat](https://www.spacetide.app/windirstat-alternative) | See which folders grew between two scans, then move or rename what you found in one go. |
| [TreeSize](https://www.spacetide.app/treesize-alternative) | Scan history, duplicates, permissions, schedules and a command line in one $10 app, at home and at work. |
| [SpaceSniffer](https://www.spacetide.app/spacesniffer-alternative) | Fourteen more charts beside the treemap, a sorted list next to it, and scans you can compare later. |
| [Everything](https://www.spacetide.app/everything-search-alternative) | A size beside every result, where it lies on the drive, and rename or move for all results at once, with undo. |
| [Bulk Rename Utility](https://www.spacetide.app/bulk-rename-utility-alternative) | Rules in the order you want with a preview of each step, files straight from a search of the whole drive, and undo later. |
| [Recuva](https://www.spacetide.app/recuva-alternative) | Each file checked before it is called complete, and Windows restore points as another place to look. |
| [CrystalDiskInfo](https://www.spacetide.app/crystaldiskinfo-alternative) | A verdict with its reason, advice on what to do, and a speed test, without administrator rights. |
| [CCleaner](https://www.spacetide.app/ccleaner-alternative) | Every item explained before it goes, the registry left alone unless you say so, no background service, no subscription. |

What we say about other tools comes from their own websites. The [comparison pages](https://www.spacetide.app/compare) name the
sources and say where each tool is the better choice. Found a mistake? [Tell us](https://github.com/zitahdev/SpaceTide/issues).

</details>

## Requirements

Windows 7 SP1 through Windows 11, x64, with [.NET Framework 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements).
Copying with SpaceTide in File Explorer needs Windows 10 (build 19041 or newer) or Windows 11. SpaceTide starts without
administrator rights and offers to restart with them for the fastest scan of a whole drive.

<a id="build"></a>

## Build it yourself

**This builds the full app for free.** You only need Windows and Microsoft’s build tools.

1. Install [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/) with **.NET desktop development** selected.
2. Choose **Code → Download ZIP** above. Extract it and open **Spacetide.sln**.
3. Select **Release** in the toolbar. Choose **Build → Build Solution** (Ctrl+Shift+B).
4. Open `src\Spacetide\bin\Release\SpaceTide.exe` in the extracted folder.

<details>
<summary><strong>Prefer PowerShell?</strong> Build with Git and one script</summary>

Install [Git](https://gitforwindows.org/) and [Build Tools for Visual Studio](https://visualstudio.microsoft.com/downloads/)
with **.NET desktop build tools**, or use the Visual Studio installation above.

```powershell
git clone https://github.com/zitahdev/SpaceTide.git
cd SpaceTide
.\build.ps1
.\src\Spacetide\bin\Release\SpaceTide.exe --no-elevate
```

The desktop project targets .NET Framework 4.8 and builds offline without NuGet.
With Visual Studio 2022 17.1 or later, the x64 C++ tools and the Windows SDK installed, the script also builds
`SpaceTide.Hash.dll`. Keep it beside the matching desktop executable for
[faster Search, Largest files, NTFS scans, hashing and byte comparisons](docs/how-it-works.md#native-search-and-ntfs-reads).
The desktop executable runs on its own with XXH64, including when built directly from the solution.
The [packaged x64 build](src/Launcher) adds native Explorer transfers and needs the
.NET Framework 4.8 SDK, .NET 10 SDK, Visual Studio x64 C++ tools and Windows SDK.
Its first build may download Native AOT packages. Run `SpaceTide.exe` and keep the four DLLs
and configuration file in the same directory.

</details>

<details>
<summary>Project layout, test builds and packaging</summary>

The website, checkout and signing tools are separate from the app.

| Folder | Where to start |
| --- | --- |
| [NativeHash](src/NativeHash) | Optional x64 desktop acceleration and hashing shared with Explorer Paste |
| [Launcher](src/Launcher) | Windows x64 entry point for the desktop and Explorer Paste |
| [Setup downloader](src/Starter) | Source and build instructions for the small Windows downloader |
| [NativePaste](src/NativePaste) | Native transfer engine and Explorer Paste window |
| [Core](src/Spacetide/Core) | Drive scanning, file trees, search, [copy engine](src/Spacetide/Core/Copy) and file operations |
| [UI](src/Spacetide/UI) | WPF [pages](src/Spacetide/UI/Views), shared controls and themes |
| [Cli](src/Spacetide/Cli) | Command-line tools, [tests](src/Spacetide/Cli/Tests) and benchmarks |
| [docs](docs) | User guide, how SpaceTide works, benchmarks and screenshots |

| Command | What it makes |
| --- | --- |
| `.\build.ps1 -Configuration Debug` | A debug build in `src\Spacetide\bin\Debug\` |
| `.\build.ps1 -Tests` | A developer copy in `src\Spacetide\bin\Tests\` that includes the automated tests. [Run the tests](CONTRIBUTING.md#testing-a-change). |
| `.\src\Launcher\build.ps1 -Tests` | [Windows x64 launcher](src/Launcher) in `src\Launcher\bin\`. Requires the [helper build tools](src/NativePaste/README.md) and .NET Framework 4.8 SDK. Does not create an installer. |
| `.\build.ps1 -Package` | Builds the x64 app, installer, portable ZIP and SHA-256 checksums in `dist\`. Also needs [Inno Setup](https://jrsoftware.org/isdl.php) 6.7 or newer. |
| `.\build.ps1 -Package -PasteExecutable .\src\NativePaste\bin\Release\publish\SpaceTideHelper.exe` | Package the AnyCPU desktop with a separate x64 [helper](src/NativePaste/README.md) for compatibility. |

Copies you build yourself are unsigned. To keep a development build's settings and scans apart from an installed copy,
set `SPACETIDE_DATA` to a separate folder first. The [contributor guide](CONTRIBUTING.md#build-and-run) covers the rest.

</details>

## Learn more

- [Illustrated user guide](https://www.spacetide.app/guide?lang=en) and [command reference](docs/user-guide.md#command-line)
- [How SpaceTide works](docs/how-it-works.md): Fast scan, the change journal, copy verification, recovery and drive health
- [Benchmarks](docs/benchmarks.md) and [copy benchmarks](docs/copy-benchmarks.md): results and what was used
- [What’s new in 1.6.0](CHANGELOG.md#160) and [all previous releases](CHANGELOG.md)
- [Contributing](CONTRIBUTING.md): the source map, building, testing and screenshots
- [Security and privacy reports](SECURITY.md): how to report a problem privately

## Support SpaceTide

If SpaceTide saves you time, [leave a tip of what it’s worth to you](https://www.spacetide.app/support).
You choose the amount. [Feedback and bug reports](https://github.com/zitahdev/SpaceTide/issues) help too.

## Code signing policy

Zitah LLC signs SpaceTide's Windows downloads, including SpaceTide Free. The [release policy](docs/RELEASING.md) explains
who reviews the source, how downloads are built and how to check a signature.

## License

SpaceTide is open source under the [GNU General Public License (GPL-3.0)](LICENSE.md). You may use, read, build, change
and share it. Whoever passes it on, changed or not, has to offer its source code under the same license. Earlier
versions keep the license they came with. The icon, xxHash and ChainHash licenses are in the
[third-party notices](THIRD-PARTY-NOTICES.txt).

The cleaning lists that you can turn on in Cleanup, winapp2.ini and winapp3.ini, are the work of the
[Winapp2 project](https://github.com/MoscaDotTo/Winapp2), shared under
[CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/). They do not come with SpaceTide. It downloads them from
the project when you ask for them.
