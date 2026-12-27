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
  <a href="docs/readme/README.cs.md">Čeština</a> |
  <a href="docs/readme/README.tr.md">Türkçe</a> |
  <a href="docs/readme/README.ru.md">Русский</a> |
  <a href="docs/readme/README.uk.md">Українська</a> |
  <a href="docs/readme/README.zh.md">简体中文</a> |
  <a href="docs/readme/README.ja.md">日本語</a> |
  <a href="docs/readme/README.ko.md">한국어</a> |
  <a href="docs/readme/README.vi.md">Tiếng Việt</a> |
  <a href="docs/readme/README.id.md">Bahasa Indonesia</a> |
  <a href="docs/readme/README.ms.md">Bahasa Melayu</a> |
  <a href="docs/readme/README.th.md">ไทย</a> |
  <a href="docs/readme/README.hi.md">हिन्दी</a> |
  <a href="docs/readme/README.bn.md">বাংলা</a> |
  <a href="docs/readme/README.ar.md">العربية</a> |
  <a href="docs/readme/README.fa.md">فارسی</a> |
  <a href="docs/readme/README.ur.md">اردو</a>
</p>

<div align="center">

<img src="src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### Your drive is full. See why in seconds.

A fast, beautiful app for the drives in your Windows PC. It shows what fills them, finds any file in about a
millisecond, clears the junk, and copies, renames and recovers files too.

<a href="https://www.spacetide.app/get"><img src="docs/screenshots/button-free.svg" width="250" alt="Download free" /></a>
<a href="https://www.spacetide.app/get"><img src="docs/screenshots/button-full.svg" width="250" alt="Get the full app, $10 once" /></a>

[Website](https://www.spacetide.app) &nbsp;·&nbsp; [What it does](#tour) &nbsp;·&nbsp; [How fast](#speed) &nbsp;·&nbsp; [Free or full](#free) &nbsp;·&nbsp; [Build it yourself](#build) &nbsp;·&nbsp; [User guide](docs/user-guide.md)

<sub>Windows 7 SP1 to 11, 64-bit &nbsp;·&nbsp; [FSL-1.1-MIT license](LICENSE.md) &nbsp;·&nbsp; [Donate with PayPal](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD)</sub>

</div>

![SpaceTide shows a full drive as a map, opens the largest folder and turns the map into other charts](docs/screenshots/tour.webp)

<p align="center"><strong>No ads. No account. Your scans stay on your PC.</strong></p>

<a id="speed"></a>

## Fast, and measured

<img src="docs/screenshots/speed-small-files.svg" alt="Copy 10,000 small files: SpaceTide 0.57 s, Robocopy 1.07 s, FastCopy 1.85 s, TeraCopy 2.79 s, Windows 11.17 s" width="100%" />

<img src="docs/screenshots/speed-large-file.svg" alt="Copy one 5 GB file: SpaceTide 1.31 s, FastCopy 1.46 s, Robocopy 1.51 s, Windows 2.21 s, TeraCopy 3.43 s" width="100%" />

<img src="docs/screenshots/speed-scan.svg" alt="Map a 3.3 TB drive: SpaceTide 1.41 s, WizTree 6.56 s, WinDirStat 7.29 s, TreeSize Free 23.72 s" width="100%" />

**Any file in about a millisecond.** SpaceTide goes through the names of 3 million files in 1.7 ms, with every letter you type.

**Fastest in 10 of 12 copy tests** against Windows, Robocopy, TeraCopy and FastCopy. It also renames 20,000 files in 0.43 s.

Median times on one PC: Windows 11, Ryzen 9 9950X3D, Samsung 990 PRO and Crucial T705 SSDs. The scan was timed with
SpaceTide Free 1.4.0. Copies count until every file is on the drive. Windows is File Explorer's own copy without its
window, and Robocopy ran with the fastest of four settings. Your drives and files will give other times.

[All copy results, also the ones we did not win](docs/copy-benchmarks.md) &nbsp;·&nbsp; [All scan results](docs/benchmarks.md) &nbsp;·&nbsp; [Charts on the website](https://www.spacetide.app/benchmarks)

<a id="uses"></a>

## What will you do with it?

- **The new game needs 80 GB tonight.** Open **Largest files**, and forgotten recordings and old installers line up,
  biggest first. **Apps & games** shows what each game really takes and lets you remove the ones you finished.
- **“This drive was half empty last month.”** **Changes** compares two scans and shows which folders grew, and by how much.
- **400 GB have to move to the new SSD.** Paste in File Explorer and SpaceTide takes over: full speed, pause and resume,
  and every file read back before an original is removed.
- **You need one file out of two million.** Type `*.mp4 size:>1gb` and it is there before you finish the line.
- **4,000 holiday photos called IMG_0001.** **Rename** gives them dates, places and numbers. You see every new name first,
  and you can undo the lot.
- **Three backups of the same photos.** **Duplicates** compares what is in the files, not only their names, and shows how
  much space you get back.
- **You deleted the wrong folder.** **Recover** looks for it and tells you which files are still whole.
- **Is this SSD wearing out?** **Drive health** answers in plain words and tests its speed in under half a minute.

<a id="tour"></a>

## Take the tour

### Fifteen ways to see your drive

The bigger the block, the more space it takes. Zoom into a folder in one chart or four at once. The folder opens in
the list and the path at the top stays put. Right-click and choose **Show only this folder** to change the location
for Explore, Largest files, File types and Changes.

![A treemap, a sunburst, bubbles, a flow chart, a 3D pie and an icicle of the same drive, one after the other](docs/screenshots/charts.webp)

### Find any file in about a millisecond

Once a drive is scanned, type a few letters of a name, and the list is there before your finger leaves the key. Add a
size, a date or a kind, then send what you found to Rename, Copy / Move or Delete.

![Search results get fewer with each letter typed, and the map lights up where they are](docs/screenshots/search-typing.webp)

### Clear the junk and watch the space come back

**Cleanup** finds caches, old update files and leftovers, says what each one is, and deletes only what you mark.

![Cleanup removes caches one by one while the free space on the drive grows](docs/screenshots/cleaning.webp)

### Rename thousands of files at once

Stack rules for dates, numbers, photo details and song tags. Every new name is on screen before anything happens, and you can
take it all back later.

![Camera names turn into dated, numbered names while a rule is typed](docs/screenshots/renaming.webp)

### Copy and move at full speed

Copy in the app, or turn on **Copy and move in File Explorer** and just press Ctrl+V there. Queue as much as you like,
pause any of it, and have every copy checked.

![The Copy / Move page: what goes, how much space it takes and what is left on the other drive](docs/screenshots/copying.webp)

### And the tools for everything else

<table>
<tr>
  <td width="50%" valign="top">
    <img src="docs/screenshots/largest-files.png" alt="The largest files on a drive, filtered to old videos, and where they are" width="100%"><br>
    <strong>Largest files.</strong> The biggest files on the drive, by kind, age or name. One look and you know what can go.
  </td>
  <td width="50%" valign="top">
    <img src="docs/screenshots/changes.png" alt="Used space over eight weeks, and the folders that grew" width="100%"><br>
    <strong>Changes.</strong> See which folders grew and when. Scans on a schedule warn you before the drive is full.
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
    <strong>Drive health.</strong> Temperature, wear and speed, what they mean, and what to do about it.
  </td>
</tr>
</table>

### 28 themes, or make your own

Dark, light, loud or calm. Pick chart colors, fonts, icons and progress bars, arrange the pages, and use it in
25 languages.

![The same window in eleven themes, one after the other](docs/screenshots/themes.webp)

<details>
<summary><strong>Everything else in the app</strong></summary>

- **Delete** moves files to the Recycle Bin, deletes them for good or overwrites them first. It will not touch Windows itself.
- **Pinned folders** open in the list with a click or Ctrl+1 to Ctrl+9.
- **Tasks** shows everything that runs or waits. Pause, stop or change the order.
- **Action log** keeps every copy, move, rename and deletion, and undoes what can be undone. **Scan history** keeps your scans.
- **Compress** games and folders to get space back without deleting anything.
- **Permissions** of a file or a whole folder, exported to CSV, Excel, HTML or text.
- **Keyboard for everything**: function keys, arrows through the charts, and three sets of shortcuts. F1 lists them all.
- **Linux (WSL)**, **exFAT** and **FAT** drives, and network folders.
- **Exports** of scans, search results and charts to CSV and PNG.
- **Colors for color blindness**, a high-contrast theme, larger text, and Arabic, Persian and Urdu from right to left.
- **A command line** for scripts:

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

The [user guide](docs/user-guide.md) shows every page with examples. A translation reads wrong?
[Tell us](https://github.com/zitahdev/SpaceTide/issues).

</details>

<a id="suite"></a>

## The only app your drives will ever need

| To do this | Many people install | SpaceTide has |
| --- | --- | --- |
| See what fills a drive | WinDirStat, WizTree or TreeSize | **Explore**, fifteen charts of one scan |
| Copy and move at full speed | TeraCopy or FastCopy | **Copy / Move**, also on Ctrl+V in File Explorer |
| Find any file as you type | Everything | The search box in **Explore** |
| Rename thousands of files | Bulk Rename Utility | **Rename**, with a preview and undo |
| Get deleted files back | Recuva | **Recover** |
| Check a drive's health | CrystalDiskInfo | **Drive health** |

All of it is one 6.4 MB download.

<a id="free"></a>

## Start free. Pay once if you want it all.

| | SpaceTide Free | SpaceTide |
| --- | :---: | :---: |
| Scan every drive, all fifteen charts, all 28 themes | ✅ | ✅ |
| Search, Largest files, Duplicates, Changes, Drive health | ✅ | ✅ |
| Rename and restore | 100 files at a time | ✅ No limits |
| Copy and move | 100 files, 10 GB at a time | ✅ No limits |
| Clean up, compress and remove duplicates | 10 GB at a time | ✅ No limits |
| Delete, uninstall and undo | ✅ | ✅ |
| Copy, move and paste in File Explorer | | ✅ |
| Scans on a schedule, exports, command line | | ✅ |
| Price | $0 | $10 once, with free updates |

<div align="center">

<a href="https://www.spacetide.app/get"><img src="docs/screenshots/button-free.svg" width="250" alt="Download free" /></a>
<a href="https://www.spacetide.app/get"><img src="docs/screenshots/button-full.svg" width="250" alt="Get the full app, $10 once" /></a>

</div>

Use it on as many of your own PCs as you like. If it is not for you, you have 30 days to get your money back. The
source is public, so you can also [build the full app yourself](#build) for free.

## Careful with your files

- **Your scans stay on your PC.** No account and no ads. The app asks spacetide.app whether a newer version is out, and you can turn that check off. [What it sends when it does](https://www.spacetide.app/privacy)
- **You see it before it happens.** Every delete, rename and cleanup shows what it will touch, and deleted files go to the
  Recycle Bin unless you say otherwise. Cleanup permanently removes the items you approve.
- **An original goes last.** Moving to another drive reads each new file back before the old one is removed.
- **Changed your mind?** Renames and moves can be undone from the action log.
- **Signed downloads.** Zitah LLC signs every release, and each download shows its SHA-256.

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
| [CCleaner](https://www.spacetide.app/ccleaner-alternative) | Every item explained before it goes, no registry cleaner, no background service, no subscription. |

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

- [User guide](docs/user-guide.md): every page of the app, with examples
- [How SpaceTide works](docs/how-it-works.md): Fast scan, the change journal, copy verification, recovery and drive health
- [Benchmarks](docs/benchmarks.md) and [copy benchmarks](docs/copy-benchmarks.md): results and what was used
- [Version history](CHANGELOG.md): the major changes and fixes in every release
- [Contributing](CONTRIBUTING.md): the source map, building, testing and screenshots
- [Security and privacy reports](SECURITY.md): how to report a problem privately

## Support SpaceTide

If SpaceTide saves you time, [donate what it’s worth to you with PayPal](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD).
You choose the amount. [Feedback and bug reports](https://github.com/zitahdev/SpaceTide/issues) help too.

## Code signing policy

Zitah LLC signs SpaceTide's Windows downloads, including SpaceTide Free. The [release policy](docs/RELEASING.md) explains
who reviews the source, how downloads are built and how to check a signature.

## License

SpaceTide's source code is public under the [Functional Source License (FSL-1.1-MIT)](LICENSE.md). You may read,
build, change and use it at home or at work, but not sell it or offer it in a competing commercial product. Each
release also becomes MIT-licensed two years after it comes out. The icon, xxHash and ChainHash licenses are in the
[third-party notices](THIRD-PARTY-NOTICES.txt).
