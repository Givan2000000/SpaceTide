# Version history

<p align="center">
  <strong>English</strong> |
  <a href="docs/changelog/CHANGELOG.de.md">Deutsch</a> |
  <a href="docs/changelog/CHANGELOG.es.md">Español</a> |
  <a href="docs/changelog/CHANGELOG.fr.md">Français</a> |
  <a href="docs/changelog/CHANGELOG.it.md">Italiano</a> |
  <a href="docs/changelog/CHANGELOG.nl.md">Nederlands</a> |
  <a href="docs/changelog/CHANGELOG.pl.md">Polski</a> |
  <a href="docs/changelog/CHANGELOG.pt.md">Português (Brasil)</a> |
  <a href="docs/changelog/CHANGELOG.sv.md">Svenska</a> |
  <a href="docs/changelog/CHANGELOG.da.md">Dansk</a> |
  <a href="docs/changelog/CHANGELOG.nb.md">Norsk</a> |
  <a href="docs/changelog/CHANGELOG.fi.md">Suomi</a> |
  <a href="docs/changelog/CHANGELOG.cs.md">Čeština</a> |
  <a href="docs/changelog/CHANGELOG.sk.md">Slovenčina</a> |
  <a href="docs/changelog/CHANGELOG.hu.md">Magyar</a> |
  <a href="docs/changelog/CHANGELOG.ro.md">Română</a> |
  <a href="docs/changelog/CHANGELOG.hr.md">Hrvatski</a> |
  <a href="docs/changelog/CHANGELOG.sr.md">Srpski</a> |
  <a href="docs/changelog/CHANGELOG.tr.md">Türkçe</a> |
  <a href="docs/changelog/CHANGELOG.el.md">Ελληνικά</a> |
  <a href="docs/changelog/CHANGELOG.bg.md">Български</a> |
  <a href="docs/changelog/CHANGELOG.ru.md">Русский</a> |
  <a href="docs/changelog/CHANGELOG.uk.md">Українська</a> |
  <a href="docs/changelog/CHANGELOG.zh.md">简体中文</a> |
  <a href="docs/changelog/CHANGELOG.zh-Hant.md">繁體中文</a> |
  <a href="docs/changelog/CHANGELOG.ja.md">日本語</a> |
  <a href="docs/changelog/CHANGELOG.ko.md">한국어</a> |
  <a href="docs/changelog/CHANGELOG.vi.md">Tiếng Việt</a> |
  <a href="docs/changelog/CHANGELOG.id.md">Bahasa Indonesia</a> |
  <a href="docs/changelog/CHANGELOG.ms.md">Bahasa Melayu</a> |
  <a href="docs/changelog/CHANGELOG.th.md">ไทย</a> |
  <a href="docs/changelog/CHANGELOG.hi.md">हिन्दी</a> |
  <a href="docs/changelog/CHANGELOG.bn.md">বাংলা</a> |
  <a href="docs/changelog/CHANGELOG.ar.md">العربية</a> |
  <a href="docs/changelog/CHANGELOG.he.md">עברית</a> |
  <a href="docs/changelog/CHANGELOG.fa.md">فارسی</a> |
  <a href="docs/changelog/CHANGELOG.ur.md">اردو</a>
</p>

The major changes and fixes in every version of SpaceTide, newest first. Installed copies of 1.5.0 and later find new
versions by themselves. For older ones, [download the latest version](https://www.spacetide.app/get). It installs over
yours and keeps your settings and scan history.

| Version | Released | In short |
| --- | --- | --- |
| [1.6.0](#160) | 30 December 2026 | Manage files side by side, track disk changes over time and schedule scans in SpaceTide Free |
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

## 1.6.0

### New

- **Logs → Notifications**. The last 200 messages are kept until you close SpaceTide.
- **Your storage over time.** **Disk changes** draws what was added and what was freed in each hour, day, week or month, in the colors of the folders where it happened. **Layers** shows how every folder grew or shrank, and **Line** shows the used space alone. Beside the chart, the folders that changed the most have a small line each. Zoom with the mouse wheel, drag the markers, and the list and the map show the files behind it.
- **Hourly scans.** In **Disk changes**, use **Scan automatically** to choose a schedule and see when the next scan is due. On drives that support it, SpaceTide reads only what changed since the last scan.
- **Choose what is scanned on schedule**, in **Settings → Scheduled scans**: check off drives, add folders, and put several of them into groups with a name. Each says when its next scan is. Scans of different drives run at the same time, and only those on the same drive wait for each other.
- **The icon shows that a scan is running.** By the clock, a green ring turns in it, and the taskbar button has a green dot. **Settings → General** turns it off.
- **Disk space alerts** are a card by the clock now. It comes up when a drive is almost full, as long as SpaceTide runs, and not only after a scheduled scan. One click shows what fills the drive, and **Don’t show again for D:** ends the alerts for it. Choose the limit, as a share or in GB, and the drives to watch in **Settings → General**, or turn the alerts off.
- **A small window for the Recycle Bin.** **Empty with SpaceTide…** in the menu of the Recycle Bin asks and shows its progress in a window of its own, with **Pause** and **Stop**. SpaceTide itself no longer opens for it.
- **The icon by the clock stays** as long as SpaceTide runs, also while its window is open. Click it to get back to the window. **Settings → General → Show tray icon** hides it.
- **Colors for every chart.** **Settings → Charts** has the charts of all pages in one place now, also those of Disk changes, Copy / Move, Rename, Recover, Cleanup and Drive health. They follow your theme, and each can have colors of its own. A picture shows exactly what you change, and your presets work for all of them.
- **File manager**, a new page to work with your folders: open as many as you like side by side, each with tabs of its own, and copy or move files between them with a button, a key, the mouse or the right-click menu.
- **New panel defaults.** In **Settings → File manager**, choose separate views and sorting for folders and **This PC**. Set column order and widths, folder navigation, hidden items, size bars and more. The preview follows your choices. Open panels keep their settings.
- **Search in File manager.** The magnifier in a panel or **Ctrl+F** finds a name in the folder with everything inside, on the whole drive or on the whole PC, as you type. It has all that the search in **Disk usage** has: the guide, your recent searches, and filters by kind, size and last change. Copy, rename or delete right in the results. A drive that was never scanned is scanned meanwhile, so the next search is instant.
- **Scan suggestions.** A card in the corner offers a scan when a drive has none yet, so your searches are fast from the start. Scan the whole PC with one click, choose drives, or go on working. When you close it, it asks whether to show it again.
- **Interrupted scans are noticed.** If SpaceTide was closed during a scan, it says so at the next start, names the drives that are still missing and offers to finish the scan.
- Lay the panels out as you want. Drag one beside, above or below another and see right away how all of them will stand, pull a tab out into a panel of its own, or pick a ready layout. SpaceTide remembers the panels, their tabs and their sizes.
- Drag files from one panel to another and SpaceTide asks whether to copy or move them. **Remember my choice** settles it for good, and **Settings → File manager** has it again.
- **Double-click or single click.** Choose in **Settings → File manager** how folders open in File manager.
- **View** shows a folder as details, a plain list, tiles, thumbnails in two sizes or a wall of photos, and puts a **Folder tree** beside it. Press **Space** for a large preview, and go through the folder with the arrow keys.
- In File manager, choose **Options** → **Sort by** or right-click to sort by name, size, last change or type in any view. Only **Details** shows column headings.
- **Label** files and folders with colors, give them a note, and choose an icon for a folder. They stay with the item when you rename or move it.
- **ZIP, 7z, RAR and TAR files** open like folders. Look inside, copy out just what you need, extract everything to a new folder, or make a ZIP file of what you selected. Extracting uses all the cores of your PC. An **ISO file** opens as a drive. Formats other than ZIP need Windows 11 or an updated Windows 10.
- **Pin** the folder of a panel with the button at the end of its path. Your pinned folders and drives are on one line above the panels, each one click away. Drag pins to reorder them. The keyboard shortcuts follow the new order.
- Click a **pin** whose drive is unplugged or whose folder no longer exists, and SpaceTide tells you what happened. In File manager the folder opens by itself when you connect the drive again.
- **Drop or paste files, folders and drives on any page**, and it does what fits: Rename, Copy / Move and Delete add them to the list, Duplicates and Recover search there, Largest files, File types and Disk changes show that folder, Apps & games finds the app a file belongs to. A folder dropped on **Destination** in Copy / Move becomes the destination.
- **Copied paths work like the files themselves.** Copy a path in File Explorer, a message or a text, and press **Ctrl+V**: Disk usage and File manager go there, and the other pages use it. **Ctrl+Shift+C** copies the path of the open folder when nothing is selected.
- Type a command such as `cmd` or `code .` where the path is, and it starts in the open folder.
- **SFTP and FTP** connections open in File manager. Browse files and copy them in either direction. SFTP accepts a password or a key file. If the connection drops, SpaceTide reconnects and continues the copy. To use other tools on server files, copy them to a local folder first.
- **Undo works back through later changes.** If you renamed or moved the same files again since then, **Undo…** shows which later runs have to go back first, and undoes them in the right order. It checks everything beforehand and says what cannot go back and why, such as a file that changed or a drive that is not connected. Nothing is overwritten.
- **History** in **Copy / Move** and **Delete** lets you return to a job in the same window. Minimize a running job to start another list, then reopen it from History. The **Action log** also records jobs started elsewhere.
- **Undo history** in **Settings → History and data** keeps as much as you like: every run, as many runs as you choose, or as much as fits in the space you give it.
- **Compare** marks what differs between two folders. **Compare both folders…** lists every file of both side by side, with all the folders inside, in a window of its own.
- **Error log**, beside **Action log** and **Scan history**: what did not work, with the files and the reasons. You can search it and save it as a CSV file.
- **Paths on hover:** files and folders say their full path when you point at them. **Settings → Sizes and dates** can show it from the open folder instead.
- Drop pictures from a browser and attachments from a mail straight into a folder.
- **Preview** in File manager shows the selected file, its size, dates and attributes. You can play music and videos or select a folder to see a map of its contents. **Folder columns** shows the path above the file list. Pick a folder to open the next column, or a file to select it below.
- **Layout → Save preset…** in File manager keeps the panels with their folders and tabs under a name, and one click opens them again. **Ctrl+Shift+T** brings back the tabs and panels you closed.
- **Options** in each panel lets you color file names by type, count folder sizes, open a new window, print the list or export it to CSV. **Export all…** exports all panels together. Each list follows the panel’s search, sort order and visible columns.
- **Folder levels** in Disk usage and every folder tree: fine lines show which folder each item belongs to. Colored lines, shades or colored names do the same, whichever you find easiest to read, in **Settings → Disk usage**.
- The strip under **Disk usage** shows what kinds of files fill the selected folder, and the size bars start where each folder's name does.
- **Disk usage** breaks down search results by file type and share of the location. The bottom strip shows the largest match and, for files alone, the average size.
- **Open in File manager** and **Show in Disk usage** are in the right-click menus, so you can go on with a file or folder on the other page. **Tools** in the same menu sends one or many of them on to Rename, Duplicates, Copy / Move, Delete and Recover.
- **Copy, move and paste in File manager** run on SpaceTide’s own engine, the same one as in Copy / Move.
- **New** in File manager makes a folder, a text file, or a file of any kind your programs offer in Windows, such as a Word document.
- **Paste a screenshot** with **Ctrl+V** and File manager makes a picture of it. **Paste** is in the right-click menus, and what you pasted is selected.
- **Delete** asks once, right where you are: **Recycle Bin** or **Delete permanently**. Under **Method** you can have the files overwritten first.
- In File manager, the outline shows the active panel. With three or more panels, check the boxes beside their tabs or **Ctrl+click** their headers to choose panels for **Swap**, **Same folder** and **Compare**.
- Each tab remembers its own **This PC** view. Search just the current folder, filter by one or more label colors, or right-click a file to create a Windows shortcut.
- **One color alone.** Point at a color in the legend of a chart or a map, and only the files of that color stay lit. Click it to keep it that way, and click again to see everything.
- Put the pages in your own order: drag their names at the top, or right-click one.
- **View → Reset all layouts…** restores the order, sizes and visibility of sections across the app. Open tabs and their folders stay in place.
- **Settings** has four groups now, with two new pages. **Keyboard** shows the everyday keys on a picture of a keyboard, and **File Explorer** has everything SpaceTide does there.
- In **About**, **What’s new** opens the release notes in your app language. **Share with a friend** copies a short message with a link to SpaceTide. You can also leave a tip.
- Setup can add **SpaceTide…** to the right-click menu of File Explorer. The box is not checked at first.
- **12 more languages**, 37 in all: Bulgarian, Chinese (Traditional), Croatian, Danish, Finnish, Greek, Hebrew, Hungarian, Norwegian, Romanian, Serbian and Slovak. English from Britain and Canada, French from Canada and Portuguese from Portugal have their own words where people there say it differently. SpaceTide starts in the language of your Windows, and **Settings → General** has them all.
- **Linux (WSL)** has its own group in the location picker. You can scan running distributions and mounted partitions, find duplicates and copy files out. File manager lists running Linux locations separately. Scanning **This PC** covers only Windows drives.
- In **Overview**, start a Linux distribution when you need it. SpaceTide keeps it available after scanning and asks before stopping a distribution it started when you exit. You can also unmount a verified partition under /mnt/wsl/ without detaching the disk.
- **Duplicates in Google Drive** are found without downloading your files. SpaceTide compares the checksums that Google Drive for desktop already has on your PC, and asks for no password. You can search it together with your other drives.
- **Duplicates in OneDrive, Dropbox and Box:** files on your PC are compared like any others. Files that are only in the cloud are never downloaded for it, and SpaceTide says how many it left out. It also tells you when the copies you remove go from the cloud too.
- **Cleaning lists** in Cleanup: turn on winapp2.ini, a list of what more than 2,000 programs leave behind, and SpaceTide shows what it finds on your PC. winapp3.ini is there for experts, with a warning. Nothing is marked for you, **Show the rule** tells where each item comes from, and the lists update without a new version of SpaceTide. Many thanks to the [Winapp2 project](https://github.com/MoscaDotTo/Winapp2).
- The same lists can clear **registry entries**, such as recently opened files. That is a choice of its own. SpaceTide saves a backup first, and opening the file puts everything back.
- **A thorough speed test** in **Drive health**. Choose what to test, how large the file is and how often each test runs. It has large and small blocks, one at a time or many at once, reading and writing together, and 16 threads for NVMe SSDs. See the results as MB/s, GB/s, blocks a second or response time. SpaceTide says whether they are usual for such a drive and marks those that are lower.
- **Every speed test is kept.** A chart shows all tests of a drive, so you see at once if it got slower. Click one to see all of it, and **Copy results** puts it into a message.
- **Across the whole disk** reads a hard disk from its start to its end and draws how fast it is everywhere. A place it has trouble reading stands out.
- **What Windows found on a drive.** **Drive health** says when Windows last checked a drive for errors (chkdsk), how that ended and when it last repaired something, and shows the whole report. SpaceTide has to run as administrator for it.
- **When will the drive be full?** **Disk changes** draws where the used space is heading and says around when the drive is full, if it goes on at the pace of the last weeks.
- **Mark a whole section** in Cleanup with the box beside its name or a right-click, and type its name in **Filter by name** to see only that one.

### Changed

- **Explore is called Disk usage now**, because that is what it is for: it shows what fills your drives. Its charts, list, search, filters and pins are all still there. At the top, **Overview**, **Disk usage** and **File manager** come first, then the other views of your scans, and then the tools.
- Disk usage starts with five columns. Widening the list no longer reveals extra columns.
- Set folder colors by space used or file count. Choose a color for each file type or use one for all folders.
- The right-click menu in **Disk usage** is short now. **Open in File manager** is at the top, and what it no longer has is in the menu there.
- **SpaceTide is open source now**, under the GNU General Public License (GPL-3.0). You may use, read, build, change and share it. Whoever passes it on has to offer its source code under the same license. Earlier versions keep the license they came with.
- Files you paste or drop in **Disk usage** and **File manager** are now copied by SpaceTide itself and shown in **Tasks**, where you can pause, stop and check them. For the copy window of File Explorer as before, turn on **Use this window in SpaceTide too** in **Settings → File Explorer**.
- Files dropped with the right mouse button in **Disk usage** and **File manager** ask whether to copy or move them.
- **View → Arrange layout** goes by where you move the mouse: down puts a part at the bottom, up at the top, and onto another part the two change places. Past the edge of the page works too.
- **Add files or folders…** opens directly in the file picker for Rename, Copy / Move and Delete. Navigate with the path above the list and keep your checks as you go.
- **Disk changes**, called Changes before, now names the files. It lists everything that is new, grew, shrank or was deleted between two scans, down to the smallest file, and when it was found. The first scan with this version starts the list of files. Before that, only folders of 1 MB or more are known. **Recently written data** names files too.
- **Scheduled scans keep a record of all your changes over time**, and that is what their page in **Settings** begins with now. It shows what such a record looks like, a button opens **Disk changes**, and what the scans need to run by themselves is right there: the system tray and the start with Windows. After the first scan of a drive, **Disk changes** offers to set them up.
- **Full scan of just one folder.** The arrow beside **Refresh** reads everything in the open folder again, or the whole drive if you want that. It takes longer than Refresh, which reads only what changed, and the menu says so. **Ctrl+F5** does it for the open folder. In **File manager**, each panel has its own arrow. The same command is no longer in the menus of the pages.
- **Emptying the Recycle Bin** is much faster on NTFS drives and shows how far it is, with **Pause** and **Stop**. After you move something to the bin in **Delete**, **Empty Recycle Bin…** is right beside **Undo**, so you can free the space without opening Cleanup.
- **Action log** has everything SpaceTide changes on your drives now, also new folders, compressed files and uninstalled apps. Emptying the Recycle Bin says how many items went and how much space they took. A run that you stopped, or that left something behind, says what was done and what was not.
- **Scan history** and the scan times say which drive was read with **Fast scan** and which with **Standard scan**, and why.
- **The folder list in Disk usage has the colors of the chart beside it**, so you see at once which folder is which part of the chart.
- A drive that is almost full is amber everywhere now, on **Overview**, in **Disk usage** and in the lists, and not only in some places.
- **Drive health** draws temperature, wear and the other readings on scales, so you see what is good and how far off the limit is. The SMART list has the limit of each value, and says since when a count has grown. **What would help** says when a slow drive is a nearly full one.
- **File manager** shows how much each file and folder takes with a bar behind its row. **Options → Size bars** turns them off.
- The active **File manager** panel has a thin outline. Use its own **Options** menu to change its view, columns and folder navigation without changing the other panels.
- **Copy / Move** draws how much does not fit when the destination is too small, and **See what fills C:** opens that drive in **Disk usage**.
- Choose a set in **Duplicates**, and the map outlines all of its copies at once. If some are in a folder the map does not show, it says where.
- The page file and the hibernation file no longer cover the map in **Disk changes**. One box brings them back, and the list always has them.
- **Cleanup** moves what has nothing to clean to **Already clean** at the end of the list, and shows how much of the drive is free now and after.
- **Rename** counts at the top how many names change, how many stay and why.
- The small charts beside the lists have the colors of the file types, and are easier to read.
- Point at a row in **Delete**, **File types** or **Cleanup**, and the map shows where it is, as in the other lists.
- **Overview** has buttons where it had only a dash: **Measure now** for what Cleanup can free, **Search now** for duplicates, and **Scheduled scans…** for what changed in the last 30 days.
- **Duplicates** shows how many copies a set has and what kind of file it is, instead of the name of just one of them. The copies below say their full paths, as before.
- **Duplicates** and **Recover** keep the results and file actions together. You can rescan the same locations. Before switching locations, SpaceTide asks whether to clear the results and marks. Choose **Cancel** to keep them.
- In **Recover**, **Pause** lets you resume the same scan. **Stop** finishes it and keeps what was found so far. You can fold **Drives searched** while it works.
- The strip under **Largest files** and **File types** says what is listed while nothing is selected.
- The line at the bottom of the window is shorter. **Logs** opens the log you used last and counts new errors, and a shield stands for administrator rights.
- The map in **Disk changes** draws just what changed. The larger the box, the bigger the change. Click one to find it in the list.
- **Largest files** and **File types** have the full search now, the same as in **Disk usage**: by name, size, kind, last change and more, with the guide and your recent searches. Type `size:>1gb` or click **More than 1 GB** under **Filters** to see only files over 1 GB.
- **Guide** opens beside the search field. Click back in the field to return to recent searches and suggestions, even with a query already entered. The **Rename guide** opens beside the rules.
- **Found** and a magnifying glass identify search results. **Filtered** and a funnel show when you narrowed an existing list. Searches show the elapsed time at the bottom right, with counts and sizes on the left.
- Clear the search field to see recent searches and shortcuts for file types, sizes and dates. To hide these suggestions, close them and choose **Don’t show again**, or turn off **Search suggestions** in **Settings → Layout**.
- **Duplicates** shows what it finds much sooner. On a hard disk, all sets of large files are listed after a few seconds instead of several minutes, and SpaceTide goes on comparing them in full while you look. **Smallest file → Compare full contents** turned off ends the search there. A copy is still compared in full before it is deleted.
- The window stays quick while **Duplicates** searches a full drive, however many copies it finds, and the list stays where you are in it as more come in.
- **Smallest file** in Duplicates has **Any size**, for the smallest files too.
- Searching for duplicates again skips files that have not changed, now on every NTFS drive.
- Deleting a folder for good is faster when everything in it is below one single folder, such as an unpacked project. Every file is still checked before it goes.
- **Recover** finds music and GZIP files in the free space of a drive faster. It read each one twice before, once to find its end and once to check it.
- Searching for duplicates as administrator is now as fast as without. For many files it used a way of reading that was slower on most PCs.
- **SpaceTide opens faster** and needs less memory. The window and your last scan are there sooner, also when you open a folder with it from File Explorer.
- The **Copy / Move** page responds faster on PCs without a graphics card and over Remote Desktop.
- **Saved scans and Undo records** take less space on your PC, and open as fast as before.
- **Large scans** are lighter on your PC. When you delete, rename or move several things one after another, SpaceTide saves the scan once you pause instead of after each one, and long lists with many files selected react faster and need less memory.
- Searching in **Add files or folders…** and in the windows that choose drives and folders now uses your saved scans too, so matches come at once where SpaceTide had to go through the drive before.
- **Whole drives in Rename** are counted at once from your last scan, also with millions of files. Before, SpaceTide read every folder on the drive again, and started over whenever you checked or unchecked another drive. **Add** reads only what has changed since the scan.
- A search finds a file that has several names (hard links) under each of them. Its size still counts once, and its other names say **Shared**.
- Messages that were cut short or technical are whole sentences in everyday words now, such as “A full scan was performed because the drive's used space changed more than expected.” In every list, the reason why something was not copied, moved, deleted or restored is right under its name.
- When a new version is out, its card opens by itself while you are in SpaceTide. Until now only the **Update** button appeared.
- **SpaceTide Free** removes the limits of 100 files and 10 GB. Copy, move, clean up and compress without those caps. Scheduled scans and disk change history are free too. You can rename individual items, restore Recycle Bin items, find duplicates and preview recoverable files.
- The **paid version** adds batch renaming, saving permanently deleted files, removing duplicate sets’ extra copies or replacing them with hard links, File Explorer paste integration, the Recycle Bin menu command, low space alerts, exports and the command line.
- When you upgrade from **SpaceTide Free**, Setup waits for you to choose whether SpaceTide should handle pastes in File Explorer.

### Fixed

- A copy to a drive you can unplug is done only when every file is on it. Small files on USB drives, and copies to external drives on Thunderbolt, eSATA or FireWire, could still be on their way when SpaceTide said it was done. **Wait until each copy is on the drive** in **Settings → Copy / Move** now waits for small files too.
- A finished copy could appear as a new job that had never started. **History** now distinguishes the finished job from the next empty list.
- The **Action log** could offer **Undo** after confirming that the item was gone from the Recycle Bin. The unavailable action now disappears.
- Switching drives in **Recover** could leave the previous drive’s results on screen and keep **Search free space** unavailable. The option now follows the selected whole drive in **Permanently deleted**.
- The Recycle Bin view no longer shows the controls for scanning permanently deleted files.
- A query made up of an operator such as `video:` could appear as a filter and lose its search time. It now shows **Found** and the timer.
- WSL locations could appear as copy destinations. SpaceTide now treats them as read-only, including in Rename, Delete, Move and duplicate removal.
- Switching away from **By folder level** in Settings could leave the bottom of the page out of view. The scroll position now adjusts when the level colors disappear.
- After **Pause**, the number of extra copies went on growing for a while.
- After a duplicate search, the list could start in the middle, and with many files in color, the key under the map could leave out the most common kind.
- When a copy or a move needs administrator rights, SpaceTide asks for them and then does it itself. It used to hand it to File Explorer or offer to restart. This is so when you paste in File Explorer, in **File manager** and **Disk usage**, and on **Copy / Move**, also when only some of the files need it. A new folder, a pasted picture and files taken out of an archive can go into a folder such as Program Files the same way. Cutting a protected file used to leave the original behind with the wrong reason.
- After SpaceTide had changed something itself, such as deleted files or an emptied Recycle Bin, the next **Refresh** could read a whole drive again. On a large hard disk that took half a minute. Now it reads only what changed, as it does at other times, also when you closed SpaceTide after the change and start it again.
- A search with a regular expression could end with "The pattern takes too long on some names" where names are very long, as in the folders of Windows. Such names are searched like any others now, and several times faster.
- Moving thousands of single files to another folder of the same drive could take minutes. It takes seconds now, and **Undo** of such a move is twice as fast.
- **Ctrl+Z** right after a copy, a new folder or a permanent deletion took back something older, such as a move from before. It only undoes what you did last now. The **Undo** button for the older step stays.
- A drive could be scanned twice at the same time, such as with **Refresh** or a button on **Overview** while a scan was running. Now each drive is read by one scan at a time. The others leave it out or wait for it.
- **Disk changes** did not notice every refresh. Now each scan and refresh counts, of a drive, a folder or several together, and you can compare any two of them.
- A scheduled scan of one drive did not reach **This PC** or another group the drive is in, so **Disk changes** there showed nothing new. It is up to date by itself now, also while you look at it and after a restart.
- A sleeping drive or a virtual drive could be missing from an open picker. The list now checks for drive letters that appear without a Windows notification. **Refresh** or **F5** updates the drives without losing your picks.
- With all drives on the schedule, SpaceTide read drives twice that you also scan together, such as with **This PC**. Each is read once now.
- The warnings about a drive that fills up now also come for drives that are scanned together.
- Scheduled scans with the window closed took much longer than with it open, and kept the processor busy. They are several times faster now and still give way to what you are doing.
- **Scheduled scans** showed the next three times even when no drive was chosen. It says now what is missing.
- **Overview** said that all drives of a group were scanned when one of them was. Each has a time of its own now.
- A scan of several drives was called **Standard scan** in **Scan history** as soon as one of them was read that way, such as Google Drive. It says **Fast and standard scan** now.
- A drive first scanned without administrator rights stayed with the slower Standard scan at every refresh, even when SpaceTide ran as administrator later. The next refresh now goes over to Fast scan and stays with it. **Scan history** says why a scan was a Standard scan.
- SpaceTide could close by itself when the window changed its size while **Cleanup** was measuring an item again.
- SpaceTide stayed open with an error when Windows signed out, or an update was installed, while it was asking what to do when you close it.
- When you pasted several times in File Explorer, a paste that was quickly done could be missing from the list of transfers and had a window of its own.
- Two updates without restarting Windows in between could bring an older part of copying in File Explorer back at the restart. Setup prevents that now.
- SpaceTide started in English even if you had picked another language when you installed it. Now it opens in the language you picked.
- **File types** counted the page file and the hibernation file of Windows as **Programs**, or all drivers as **System**. Each is counted where it belongs now, as on the map beside it.
- The map in **Delete** opens the folder of the files you list, but stayed in it when the list was empty again. It goes back to showing everything now.
- After you had opened **Disk changes**, choosing another look left some colors of the old one on other pages.
- In Arabic, Persian and Urdu, the percentage in the water of a drive on **Overview** was hard to read where the surface runs through it.
- **Drive health** now reads hard disks and SATA SSDs in most USB cases and multi-bay enclosures (DAS) too, with their temperature and SMART values. For these drives SpaceTide has to run as administrator.
- After a Fast scan, SpaceTide took files and folders of OneDrive, Dropbox and Box for links. Moving such files to another drive skipped them, and the folders could not be renamed.
- When you deleted one name of a file that has several (hard links), the next refresh lost its size altogether. The name that is left has it now.
- **Rename** could leave out a file whose name only changes between capital and small letters when another file wanted the same name.
- Clicking the collapsed **Preview** pane in File manager could switch the active panel.
- In File manager, the pictures of a photo wall could turn into plain icons when its panel changed its size.
- Numbers read right in Russian, Ukrainian, Polish, Czech, Slovak, Serbian, Croatian and Romanian now, such as “3 файла” instead of “3 файлов”.
- A damaged ZIP file in the free space of a drive could keep **Recover** at the same spot for ever.
- **Last 7 days**, **Last 30 days** and the like in a search also listed files with a date in the future. They are left out now.
- When you compared the contents of two folders, a file that could not be read was listed as **Changed**. SpaceTide says now that it could not be read.
- If SpaceTide could not read its record of speed tests for a moment, the next test started a new record and the earlier results were lost. They are kept now.
- How much is left on a drive that is almost full can be read in every theme. In the light ones and in High contrast it was dark on dark on the chosen drive.
- The File manager preview in Settings now fits narrow windows, even with a wide Name column.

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
