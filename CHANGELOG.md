# Version history

The major changes and fixes in every version of SpaceTide, newest first. Installed copies of 1.5.0 and later find new
versions by themselves. For older ones, [download the latest version](https://www.spacetide.app/get). It installs over
yours and keeps your settings and scan history.

| Version | Released | In short |
| --- | --- | --- |
| [1.5.4](#154) | 27 December 2026 | Scans of Linux distros work again, and long network paths show their server |
| [1.5.3](#153) | 27 December 2026 | Every chart shows just what your search found |
| [1.5.2](#152) | 26 December 2026 | Choose how Explore sorts each drive and folder you open |
| [1.5.1](#151) | 26 December 2026 | Fixes for paste in File Explorer, lists that go straight to the item you choose, and sizes as percentages |
| [1.5.0](#150) | 26 December 2026 | A new interface, copy and paste in File Explorer, and a look at what can be recovered |
| [1.4.0](#140) | 15 December 2026 | Scheduled scans for each drive, and an interactive 3D pie |
| [1.3.3](#133) | 15 December 2026 | Faster scans with much less memory |
| [1.3.2](#132) | 15 December 2026 | Folders and drives open straight in Explore |
| [1.3.1](#131) | 15 December 2026 | The folder tree above a treemap, and a layout that is remembered |
| [1.3.0](#130) | 14 December 2026 | 24 languages, and NTFS compression |
| [1.2.0](#120) | 14 December 2026 | Copy / Move with every copy checked, and up to four charts side by side |
| [1.1.0](#110) | 5 December 2026 | Rename, Recover, Drive health and search |
| [1.0.0](#100) | 2 December 2026 | The first version |

## 1.5.4

### Fixed

- The scan of a Linux distro (WSL), such as the one of Docker Desktop, no longer stops with "Index was out of range". A network folder whose drive does not tell its size could stop the same way.
- Where a long network or Linux path is shortened, as in **Compression** and **Permissions**, its server and share stay in view.
- The **Columns** menu of **Explore** no longer ticks **Installed app** where the location has no installed apps, and says when that column shows.

## 1.5.3

### New

- Double-click a pinned folder or drive in **Explore** to show only that one, as **Show only this folder** and **Show only this drive** in its menu do. One click still opens it in the list.

### Changed

- While you search in **Explore**, all 15 charts show just what was found, and their sizes add up to it. Before, only the treemap did, and the others went on showing everything.

## 1.5.2

### New

- **Settings → Explore → Default sorting for Explore**: open every drive and folder sorted by **Size**, **Name**, **Files** or **Last change**. The column you choose is always shown.
- **Maintain sorting in Explore** keeps the sorting you chose when you open another drive or folder, and the next time you start SpaceTide.

### Changed

- **Show only this folder**, **Up**, **Back** and every other change of location in **Explore** start with your default sorting. The last sorting you had chosen used to stay.
- The menu says **Show only this drive** for a drive.
- Pinned folders have no size bar behind them.

### Fixed

- In a narrow window, **Drive health** shows the words **Read** and **Write** over the speeds in full.

## 1.5.1

### Fixed

- Pasting in File Explorer while the SpaceTide helper was closed could open the whole app. Only the paste window opens now, and the helper stays for the next paste.
- A pinned folder, **Show in Explore** and every other jump to a file or folder put it at the top of the list. It could end up at the bottom, with its contents out of sight.
- In a small window the **Search guide** covers the whole chart until you close it. It left a strip of the chart that was cut off.
- The percentages on the drives of **Overview** stand in the middle of their tiles.

### Changed

- **Measure → % of location** in **Explore** shows percentages instead of sizes, in the list and on the charts. Point at an item on a chart to see its size.
- **About** shows the email address your copy is licensed to. Installed copies of the full app get it from the website when they are installed or updated.
- The full app counts each installation with its license key, version and a random installation number. Setup no longer asks. [What the app sends](docs/how-it-works.md#checking-for-a-newer-version)
- What drops down under the empty search box has a cross to close it.

## 1.5.0

### The window

- SpaceTide has a new interface. Every page is a tab in the title row, and pages that do not fit wait in **More tools**. **Ctrl+B** puts the pages at the side instead.
- The row under the title shows where you are, with **Back**, **Forward**, **Up** and **Refresh**. Click the name of the place to go to another drive or folder.
- Every list works the same way: a box to filter it by name, patterns such as `*.mp4`, menus for filters, columns and options, and figures and a map beside it. Filters in use stand over the list, and a click takes one off. Lists have no pages anymore.
- Choose from 28 themes, 16 dark and 12 light, besides **Classic** and **Classic dark**. Each can have your own accent color, buttons and corners. **Color-blind mode**, six icon themes and folder colors are new too.
- Every page opens with its parts in balanced sizes. Drag the line between two parts to change them, and SpaceTide remembers it. A double-click on the line brings back the usual size.
- The settings of each chart begin with **Default**, the colors the chart comes with. Colors you change by hand stay with the color mode you changed them in.
- **Settings → Text and size** has five fonts, the sharpness of letters and text colors. **Settings → Motion** says how much moves.
- Use the keyboard for everything. **F1** lists all keys and commands, **Alt** shows a letter on every button, and there are key sets for people used to Commander or Vim.
- Right-click a folder or drive to pin it. Click a pin or press **Ctrl+1** to **Ctrl+9** to expand it in Explore.
- The right-click menu copies names and folders too, opens PowerShell or Windows Terminal in a folder, finds the largest files or duplicates in it, and opens the File Explorer menu with the commands of your other programs.
- **Tasks** shows everything that runs or waits. Change the order, start one now, and choose how many run at once. The list stays open while you work on the page behind it and closes when you go to another page. **Dock at bottom** keeps it open below every page. Progress cards can be put away while you go on. If you close the window with unfinished tasks, SpaceTide asks whether to finish them in the tray.
- **Action log** and **Scan history** open over the page, with filters, a chart of days and the files of each entry. **Undo** there also brings back files from the Recycle Bin.
- **Settings → General → Regional format** writes dates, times and numbers the way of your region. Arabic, Persian and Urdu are laid out from right to left. All 24 translations were reviewed.
- **Settings → General → Updates** has **Check now** and **Check automatically**. Update notices wait until the window is active. You can skip one version or choose **Don’t show again** and still check manually.
- Installed copies can download and install an update. The full version sends its license key and a random installation number with the download. Setup lets you choose whether to send these with the version to count the installation.

### Pages

- **Explore** shows a chart beside the folders from the start. Its search box finds any file in the scan, so Search is no longer a page of its own. The **Search guide** opens beside the results.
- Copy, cut and paste files in **Explore**, or drag them in and out, as in File Explorer. You can also drop files on the window and on the tabs.
- The path at the top sets the location for **Explore**, **Largest files**, **File types** and **Changes**. Right-click a drive or folder in the list, on a chart or in your pins and choose **Show only this folder** to start there.
- In **Explore**, clicking a folder opens or closes it in the list. Zooming in a chart opens folders within the same location. The path below the chart shows where you zoomed.
- **Duplicates** has its own **Choose locations** button. Right-click a folder in Explore and use **Tools** to add it to Rename, Copy / Move, Delete, Duplicates or Recover.
- Inside a drive or folder, a blue button beside the path, such as **Show all of This PC**, takes you back to everything.
- **Hide in Explore** in the right-click menu leaves out a folder, a name or a kind of file.
- Zoom any map with the mouse wheel, and go through charts with the arrow keys.
- **Overview** shows what fills a drive on a map, with what can be cleaned and how much changed.
- **Add files or folders…** has one list to pick from, and shows beside it what will be added.
- **Rename** keeps all names in one list that you can sort and filter. Each folder says whether its own name, its files or its folders are renamed. The rule that writes a whole name is now called **Build whole name**.
- **Rename drive…** in the right-click menu gives a drive another name.
- **Copy / Move** shows the folders of the destination. Start **New transfer** while another one runs. Each item can be paused or taken out, and **Retry** takes only what was not done. **Delete** works the same way.
- **Duplicates** finds whole folders that are alike and compares two of them side by side. You can choose for one set alone which copy stays, and see how much the marked copies free.
- **Cleanup** is one list. **Mark suggested** marks what Windows and your apps make again by themselves, and a map shows what takes the space.
- **Changes** has buttons for both ends of a comparison, such as **7 days ago**, and arrows to the scan before and after.
- **Recover** keeps everything it finds in one list. Double-click a document, picture, video or sound to open it before you restore it. See what is left of a damaged photo, which slides, sheets or pictures of a document are missing, and watch the pictures come back while they are restored. Choose where files go from a list of your drives. It searches exFAT drives of up to 32 TB and goes on after a damaged folder.
- **Drive health** shows the main figures of a drive in large, with its SMART values in a table. It reads the wear of more SATA SSDs.

### Copy and paste in File Explorer

- SpaceTide can do the copying when you paste in File Explorer. This is optional: the installer asks once, and **Copy and move in File Explorer** in **Settings → Copy / Move** turns it on or off. Updates keep your choice. It also works while SpaceTide is closed: File Explorer starts the paste helper again when you paste.
- With each paste, choose SpaceTide, SpaceTide with replacing, or the usual paste of Windows. **Always use SpaceTide** skips the question.
- One window shows all pastes, each with its own **Pause** and **Stop**. **Show activity** has the speed and every file. Pastes that need the same drive wait for each other.
- When a file already exists, compare the two by size and date, then keep both, replace or skip. **Enter** skips, so nothing is replaced by habit.
- **SpaceTide…** in the right-click menu opens files, folders and drives in Explore. If you have two copies of SpaceTide, choose which one File Explorer uses.

### Faster and safer

- Copies and moves are faster, above all with many small files, from hard drives and to USB drives. New copies to a drive in your PC are done as soon as Windows has them, and SpaceTide then makes sure they reach the drive.
- Copies are no longer checked by default, also after an update. Turn on **Auto verify** to have every copy checked by itself once it is done, or **Verify all files after copying** for the one that runs. Moves between drives are still checked before the original goes.
- Undo moves made in SpaceTide or File Explorer from the **Action log**. Renamed and sorted files can also be put back on USB sticks.
- After a start, SpaceTide prepares only what the first clicks need, and uses less memory.
- **F5** in the lists of **Copy / Move** and **Delete** takes a large folder from the scan of its drive and reads only what changed since.
- **Stop** answers at once, even when a drive does not. A scan of several drives keeps the ones that are finished.
- Fixed: where Windows cannot put an item in the Recycle Bin, such as on a USB stick, **Move to Recycle Bin** could delete it for good. SpaceTide now leaves it where it is and asks.
- Fixed: what you deleted in Explore no longer shows up again after you close SpaceTide to the tray and open it again.
- Fixed: a duplicate search could use an outdated result after a file changed.
- Fixed: after an update, the treemap could keep the bright colors of an older version although nobody had chosen them.
- Fixed: a drive chosen at the top of Overview changed the other pages instead of Overview.
- Fixed: names from Linux with characters Windows does not allow no longer stop Rename, Copy / Move, Delete, Changes or Recover.
- Fixed: read-only files can be deleted on USB sticks and network drives.
- Fixed: a file with several names (hard links) shows its true size in a Standard scan and after a refresh.
- Fixed: a slow regular expression in the filters of Explore no longer freezes the window.
- The installer speaks 25 languages. The installer and the portable download need 64-bit (x64-compatible) Windows. If you have an older copy that was installed for one person only, remove it in Windows Settings first.

## 1.4.0

- Choose individual drives for scheduled checks in the full app. Preview the next three checks, start in the tray at Windows sign-in and review scheduled runs in one place.
- Compare points on the Changes line, including checks with no growth. A short highlight follows the readings when motion is enabled.
- Explore adds an interactive 3D pie. Both editions now include 15 linked views.
- Direct scans defer graphics initialization until interaction. Large treemaps and cache saves use less private memory.

## 1.3.3

- NTFS scans read fragmented allocation maps and reuse large index columns. They are faster and use much less memory.
- Opening a drive or folder starts the scan while the window loads. A finished folder opens directly in Explore.
- Simple suffix searches such as `*.mp4` and rename previews with many duplicate names run faster.
- Verified copies to NVMe drives can use more parallel workers on many-core PCs. Each copy still gets read back and checked.

## 1.3.2

- Folders and drives opened from File Explorer go straight to Explore. Overview reads the other drives when you visit it.
- SpaceTide shows the first results while the graphics driver starts up. On PCs with at least four logical processors, spare cores prepare the scan window in parallel.
- A nearly finished NTFS scan avoids making a second large preview just before the final results arrive.
- Background compilation gives Windows and assistive technology regular opportunities to read and interact with the window.

## 1.3.1

- **SpaceTide Free** is the new name for the free edition. Its features and batch limits stay the same.
- **Explore** starts with the folder tree above an extension-colored treemap. Whole drives show free space alongside files. The list shows both size measures, folder counts, file types and bars colored by folder level.
- New installations show the full chart toolbar. Choose **Fewer tools** for the compact view.
- SpaceTide now remembers the tree’s sort column and direction alongside pane positions, sizes and chart choices. Existing saved layouts carry over.

## 1.3.0

- **Display language** follows Windows or a choice in Settings → General after a restart. The 24 preview translations work offline. Some messages remain in English.
- **Rename** releases memory automatically after a large list is cleared. The developer copy can measure that workflow without renaming anything.
- **Copy / Move** offers an optional pair of File Explorer commands, a compact transfer window and a move preview.
- **Explore** can review NTFS compression, decompression and sparse file changes before applying them.
- Adjust the layout of the workspace. The file tools share controls for adding, filtering and clearing items.

## 1.2.0

- New: **Copy / Move** copies or moves files and folders to another folder or drive. Every copy is read back and compared while it is made. A move within one drive copies nothing.
- **Rename** opens with the file list first. Save one rule or an ordered set with **Save preset…**, and use **Fix rule** when one fails. For each folder, choose whether its own name, the files in it or the folders in it are renamed.
- **Add files or folders…** in Rename and Delete is one view: the open folder at the left, what a search finds in it, and the items you picked at the right.
- **Explore** shows up to four charts side by side, each with its own type. Choose and move the columns of the folder tree, filter by name, size or age, and color the size bars by folder level.
- The light and depth of the treemap, its grid and the color of the outline are yours to set.
- The mouse wheel opens a folder for each notch in every chart, and a quick spin draws only the last one.
- Every running job can be paused, not only a scan. A scan can run at lower priority, so games and video stay smooth.
- The window shows how much memory SpaceTide uses, with a graph of the last five minutes.
- **Settings** is in sections, and its search finds a setting by everyday words. New there: animations, zoom, size unit, decimal places and more.
- SpaceTide no longer asks for administrator rights at every start. It offers them for Fast scan.
- The installer puts SpaceTide in Program Files for every user of the PC.
- The light theme starts with Mist, a soft sea gray that does not glare.
- A saved scan takes less memory and less room on the drive. Pages open sooner the first time, and search boxes show results at each key.
- **Delete** and **Duplicates** name files that are in use and go on with the others.
- **Recover** reads the index of a hard disk in order, estimates how long it takes, and goes on after damaged files and folders.
- Fixed: a network drive whose server is off no longer holds up the window.
- Fixed: files Windows compressed itself and OneDrive files can be deleted after a Fast scan.
- Fixed: names with characters that Windows programs never write, and file times beyond the year 9999, no longer stop a list.
- The license is now the Functional Source License (FSL-1.1-MIT) instead of the MIT License. You may read, build, change and use SpaceTide at home and at work, but not sell it or offer it in a competing product. Each version becomes MIT two years after its release.
- The program file is now `SpaceTide.exe`.

## 1.1.0

- The app is now called **SpaceTide**, with the themes Deep tide (dark) and Sand and foam (light). More themes are in Settings.
- New: **Rename** gives many files new names at once, with a preview. Rules replace, add, remove, number and date text, and can use when a photo was taken or the artist and title of a song.
- New: **Recover** finds deleted files, checks each one and says honestly what is still whole.
- New: **Drive health** shows temperature, wear and speed of every drive, with advice in plain words and a speed test.
- **Explore** has twelve charts instead of four. A chart can take the whole window or the whole screen, and can be saved as a picture.
- **Search** finds files by size, date, kind and folder, with words, patterns and regular expressions, and marks what it found.
- An installer, and a portable copy that keeps its data beside it.
- Search and export from the command line with `--find` and `--export`.
- Fast scan reads exFAT, FAT32 and other FAT drives too, such as USB sticks and memory cards.
- Scan several drives and folders as one, and browse results while other locations are still being scanned.
- Look inside Linux distros (WSL), only when you ask for it.
- Scan on a schedule, keep SpaceTide in the notification area, and get a warning when a drive fills up.
- **SpaceTide…** in the right-click menu of File Explorer opens a folder or drive.
- Growth keeps every scan and draws them as a line of days, weeks, months or years. A calendar goes back to any of them.
- Inspect the owner and access rules of files and folders, and export a permission report.
- Review a list of files before they go to the Recycle Bin, are deleted or are overwritten.
- Click a column name in any list to sort by it.
- A simple view shows only the core tools.
- Installed apps include games from Battle.net and the Epic Games Launcher.
- Scans, long lists, duplicate search, cleanup and charts use all cores and are much faster.
- Folders that hold something protected, such as the disk of a Linux distro or of Docker, can no longer be deleted.
- Fixed: a slow scan was sometimes called a fast one, and a closed page could keep a scan in memory.

## 1.0.0

- Fast scan reads the file table of NTFS drives. Standard scan works for everyone and on every file system.
- **Explore** with sunburst, treemap, icicle and bars, colored by folder, file type or activity.
- Installed apps with their real size, and uninstall.
- **Growth** compares two scans and ranks folders by recently written data.
- Duplicates are compared byte for byte, then moved to the Recycle Bin or replaced with hard links.
- **Cleanup** for temporary files, caches, error reports, project build folders and the Recycle Bin, with a list of what goes.
- Largest files and file types.
- Refresh reads only what changed since the last scan, from the record NTFS keeps. Ctrl+F5 scans everything again.
- The last scan is on screen as soon as the app starts.
- Export folders and largest files to CSV, and list the largest files from the command line.
