# Using SpaceTide

[Open the illustrated user guide](https://www.spacetide.app/guide?lang=en) or jump to the [command reference](#command-line).

Start on **Overview** and scan a drive or folder. Then open **Disk usage** to see what takes up the space, or
type in its search box to find a file by name. **File manager** is where you open folders, copy and move. The pictures in this guide show made-up data.

## The window

- **Pages.** Each page is a tab in the title row. **Overview** and **Disk usage** show what is on your drives, and **File manager**
  is for working with folders. **Largest files**, **File types** and **Disk changes** look closer at your scans. After a gap come
  the tools: **Rename**, **Copy / Move**, **Delete**, **Cleanup**, **Duplicates**, **Apps & games**, **Recover** and
  **Drive health**. What has no room in the row waits in the menu **More tools**.
- **From page to page.** Right-click a file or folder and choose **Open in File manager** or **Show in Disk usage** to go on
  with it on the other page. **Tools** in the same menu sends it to Rename, Copy / Move, Delete and the others.
- **Fewer or more pages.** Turn off **View → Show all tools** to keep only Overview, Disk usage and Rename in the row.
  **Ctrl+B** or **View → Pages at the side** lists the pages at the side instead. Drag the edge of that list to make it
  wider.
- **Where you are.** The row under the title has **Back**, **Forward**, **Up** and **Refresh**, then the place you look
  at. Click its name for the folders above, your pinned folders, your drives, the folders you scanned and **Choose
  drives and folders…**. Click a folder in the path to go there. While you are inside a drive or folder, a blue button
  after the path, such as **Show all of This PC**, goes back to everything.
- **Page actions.** Start a search in the center of an empty page. Right-click an item in a list or chart for
  its actions. Blue buttons start tasks such as copying or searching. Red buttons are for removing items,
  including moving them to the Recycle Bin.
- **View** has the settings for all pages: **Colors and theme…**, **Size bars**, **Units**, **Zoom**, the pages at the
  side and **Arrange layout**. What belongs to one list is in the menus over that list.
- **Tasks.** Scans, copies and other tasks continue while you use other pages. The status line at the bottom of the window
  shows the running one with **Pause** and **Stop**. **Tasks** there opens the list of all of them. **At once** says
  how many may run side by side: **Auto**, or 1 to 4. Drag a waiting task to another place, or right-click it for
  **Start now**, **Do next** and **Remove from queue**. The list stays open until you close it. **Dock at bottom** makes
  it a part of the window, under the page.
- **Loading.** While a page reads something, a thin blue bar moves along its top edge.
- **Progress cards** can be put away into the status line. The task continues, and a click on it there brings the card
  back. A click on the dimmed window around a card or dialog closes it or puts it away.
- **The status line** also says what is scanned and how long the scan took. Click the time to see how long each drive
  took. **Logs** opens **Action log**, **Scan history**, **Error log** and **Notifications** over the page. See [Action log and Scan
  history](#action-log-and-scan-history). A shield says that SpaceTide runs as administrator.
- **Closing the window.** If tasks are not finished, SpaceTide lists them and asks. **Keep in tray** closes the window
  and lets them finish. **Stop all and exit** ends them, and what is done so far is kept.
- **The icon by the clock** is there as long as SpaceTide runs, also while its window is open. Click it to get back to the
  window. Right-click it for your last scan, the main pages, **Check now** and **Exit**. Windows may keep it behind the
  small arrow (**^**) at first: drag it out to have it in view. **Settings → General → Show tray icon** hides it. With
  **Keep running in the system tray**, SpaceTide keeps running when you close the window.
- **Administrator rights.** Without them, a line at the top offers **Restart as administrator** and **Always start as
  administrator**. Fast scan and the search for deleted files need them. The **×** closes the line and asks whether to
  show it at the next start. **Settings → General → Fast scan reminder** changes that later.
- **Scan suggestions.** A card in the bottom right corner offers a scan when you start without one, when your last scan
  is more than 30 days old, or when you open a drive in File manager that was never scanned. Without a scan, searches there are
  slow. **Scan This PC** takes all drives, and **Choose drives** opens the list. You can go on working without an answer.
  The **×** closes the card and asks whether to show it again. **Settings → General → Suggest scans** changes that later.
- **Interrupted scans.** If SpaceTide was closed during a scan, the card says so at the next start and names the drives
  that are still missing. **Finish the scan** reads only those, and keeps what was already scanned.

Drag a divider to give a part of the page more room, or focus it and use the arrow keys. Double-click it for the usual
size. The **×** over a part closes it, and a narrow button at the edge brings it back.

**View → Arrange layout** lets you move the parts of a page. Drag a part, or focus it and use the arrow keys, and you
see where it will be: onto another part to swap the two, or in **Disk usage** also down, up or to a side. **Done** or
**Esc** ends it. **Reset layout** restores the current page. **View → Reset all layouts…** restores the original
section order, sizes and visibility across the app. Your files, open tabs and other settings stay as they are.

## What it does

- [Scans drives and folders](#scan-drives-and-folders) and shows what fills them, in lists and [15
  charts](#ways-to-look-at-a-folder).
- [Finds any file by name](#find-any-file-instantly) as you type.
- [Renames](#rename-files-and-folders), [copies, moves and sorts](#copy-and-move-files) and [deletes](#delete-files)
  many files at once, with a preview.
- [Opens many folders side by side](#many-folders-side-by-side) and copies or moves files between them.
- [Finds duplicates](#find-duplicates), [cleans up](#clean-up) leftovers and shows how much [apps and
  games](#apps-and-games) take.
- [Gets deleted files back](#recover-deleted-files) and says which ones are whole.
- [Reads the health and speed of your drives](#drive-health) and shows [what changed over time](#changes-over-time).

SpaceTide has no accounts or ads. Your scans stay on this PC. Checking for a newer version sends no license or
installation number. The full app sends both when it is installed, together with its version, and when it downloads an
update. The website answers with the email address of your purchase, which **About** shows.
[What the app sends](how-it-works.md#checking-for-a-newer-version)

## Scan drives and folders

![Overview: a tile for each drive with its free space, and a map of what fills it](screenshots/overview.png)

**Overview** has a tile for each drive with its free space, its file system and how it will be scanned. **Scan This
PC** reads all of them. **Scan** on a tile reads one. **Scan locations…** lets you put drives and folders together. The
figures show the free space, what [Cleanup](#clean-up) suggests, how much extra copies take and what changed in the
last 30 days. The map shows what fills the chosen drive. Choose one in the list, or with the name of the place at the
top.

- **Fast scan or Standard scan.** Fast scan reads the list of files that NTFS drives keep, and needs administrator
  rights. Standard scan goes from folder to folder and is slower. Each drive says which one it gets and why. Drives
  that come from a program, such as Google Drive, always get a standard scan, and so does a folder you choose on its
  own: SpaceTide reads just that folder then and not the list of the whole drive. If you scanned a drive without those
  rights, the next refresh with them changes to Fast scan. **Scan history** says how each drive was read, and why.
- **Browse during a scan.** Open folders while the scan runs. A standard scan reads the folder you open first. After
  using other pages, **Browse scan** takes you back.
- **One scan at a time for each drive.** A drive that is being scanned is not scanned a second time. Its **Scan** button
  is off until it is done. **Refresh**, **Full scan** and **Scan This PC** leave it out and read the others.
- **Refresh.** In Disk usage, **F5** brings the current location up to date, including changes made by other apps. Where it
  can, it reads only what changed. On a tool page **F5** refreshes that tool's list.
- **Full scan.** The arrow beside **Refresh** reads everything again, not only what changed, and takes longer: the folder
  that is open (**Ctrl+F5**), or the whole drive or group of drives you scanned. The rest of the scan stays when you
  read one folder again. In **File manager**, each panel has this arrow for its own folder and drive.
- **Changing drives in Disk usage.** When you add or remove drives, SpaceTide keeps scanning the drives still
  selected and stops reading drives you removed. When you add locations to a finished scan, SpaceTide can reuse
  results for the same drives and folders. Scans of separate locations can keep running under **Tasks**.
- **After a file operation.** SpaceTide lists the folders it changed and updates the totals above them.
  For example, moving a file between drives updates its old and new folders. New folders are read with their
  contents. If SpaceTide can't safely reuse a scan, it may need to read the affected location again.
- **Recent scan groups** lists the drives and folders you scanned together, with **Open results**, **Scan again** and
  **Edit…**.
- **USB drives.** Plug one in and its tile appears. Choose **Eject…** there when you are done.
- **Linux (WSL).** Overview shows the size of each WSL 2 disk file and the Windows folder for WSL 1. Choose **Start now**
  or **Start and scan** for a stopped WSL 2 distro. SpaceTide keeps it available after the scan. You can open
  saved results even when the distro is stopped.
- **Stop distro…** asks for confirmation because it closes every Linux program running in that distro. Save your
  work first. When you exit SpaceTide, it asks about each distro it started that is still running. **Exit without
  stopping** releases SpaceTide’s connection and leaves other programs running. Hiding the window in the tray
  keeps the connection open.
- A separate disk mounted under `/mnt/wsl/` can have its own **Scan** button. **Unmount…** asks for confirmation
  and checks the mount again. It unmounts only that verified location. The disk stays attached and the distro keeps running.
- **Choose locations** and File manager list running Linux distributions and their available mounts separately.
  A scan of **This PC** covers only Windows drives.
  You can browse, scan, copy files out and look for duplicates. SpaceTide leaves the Linux files alone. Linux
  locations are unavailable for Recover, Rename, Delete, moves and copy destinations.
- **Refresh** or **F5** updates the drives in **Choose locations** without changing the folders you picked.

| A Fast scan with its map | A Standard scan says why it is slower |
|---|---|
| ![A Fast scan of two drives with the treemap filling in](screenshots/scanning.png) | ![A Standard scan with the sizes so far and the reason it is slow](screenshots/scanning-slow.png) |

### Choose what to scan

![Choose what to scan: drives at the left, the folders in them at the right](screenshots/choose-what-to-scan.png)

**Scan locations…** opens a dialog with your drives and the folders inside them. Check whole drives, or single folders
from any of them. You can also type or paste paths, separated by semicolons (`D:\Photos; C:\Projects`), and press
**Enter**. Choosing a folder reads only that folder. Everything you choose is scanned together and shown as one place,
with a history of its own. Duplicates, Recover and Drive health use the same dialog.

**Chosen and recent folders** includes folders you confirmed with **Use locations** or **Browse…**, even before
a scan. A folder marked **Included in** is already covered by a drive or folder you chose. To leave it out, uncheck
it in the tree on the right.

## Scan from File Explorer

Both installers offer to open files and folders with SpaceTide from the right-click menu. You can also turn on
**SpaceTide… in the right-click menu** in **Settings → File Explorer**. Right-click a file, folder, drive or the empty
space in a folder and choose **SpaceTide…**. On Windows 11 look under **Show more options**. A folder or drive opens
in Disk usage. For a file, Disk usage opens its folder with the file selected.

Turn the same setting off to remove the command. If old commands stay behind, choose **Remove** beside **Remove
remaining scan commands**. If another copy of SpaceTide owns the command, the row names it and offers **Use this
copy**.

You can also drop files, folders and drives from File Explorer on the window, or copy them there and press **Ctrl+V**
in SpaceTide. Each page does what fits, and the pointer says what that is before you let go:

- **Overview** and **Disk usage** show where they are. A drive dropped on Overview is shown right there.
- **File manager** opens their folder when you drop them on its tab. In a panel they are copied or moved into its folder.
- **Largest files**, **File types** and **Disk changes** show that folder, or the one a file is in. **Drive health** shows its
  drive, and **Apps & games** the app a file or shortcut belongs to.
- **Duplicates** searches the folder too. A folder inside the ones you chose narrows the search to it. **Recover** looks
  for deleted files there, and **Cleanup** for project build folders.
- **Rename**, **Copy / Move** and **Delete** add them to the list. A folder dropped on **Destination** in Copy / Move
  becomes the destination.
- **Action log** shows what was done with them, and **Scan history** the scans of their drive.

Hold them over a tab and its page opens.

**Paths work as well.** Copy the path of a file or folder anywhere, for example with **Copy as path** in File Explorer,
and press **Ctrl+V** on a page. It does the same as with the file itself. In Disk usage and File manager it takes you there. For
several paths, put each on a line of its own. **Ctrl+Shift+C** copies the paths of what you selected, or of the open
folder when nothing is selected.

## Lists and filters

All lists work the same way.

- **A box with a funnel** filters the list below it by name. Patterns such as `*.mp4` work in it too. In Cleanup and Drive
  health, the name of a section finds all that is in it, as `winapp2` or `SMART` does. In Rename, the name of a folder
  you added finds all that came with it. A regular expression looks at the names of the files alone there.
- **A box with a magnifier** searches a drive or folder with everything inside, and says which one. In Disk usage,
  Largest files and File types that is [every file in the scan](#find-any-file-instantly), and in File manager each panel has one
  of its own. The windows where you pick files and folders have one too.
- **Filters** narrow the list by size, date, kind and more. Each filter in use stands over the list. Click its **×** to
  take it off, or **Show all** to clear them.
- **Columns** chooses the columns and the order. Click a column's name to sort by it, and click again to turn the
  order around. [In Disk usage](#ways-to-look-at-a-folder), each location opens with your default sorting. Drag the name
  to move the column, and drag its right edge to resize it. Double-click the edge for the automatic width. **Reset
  columns** brings the usual ones back.
- **Options** holds what else the page can do. In a narrow window it also takes in the menus that have no room.
- **The figures beside a list** sum it up, and the map shows where the items are. Turn them off with **Options → Large
  numbers and a map beside the list**.
- **Size bars** show how much each row takes. **View → Size bars** draws them behind the row, as a line below, striped
  or in a column of their own, for all lists. They are colored **By kind** of file, **By size**, **By age** from red
  for today to violet for long ago, **By folder level** or all in the **Accent color**.
- **Folder levels.** While folders are open in a list, fine lines show which folder each item is in. Point at the list to
  see the lines of all folders. **Settings → Disk usage → Folder levels** has **Colored lines**, **Shades** and **Colored
  names** instead, or **None**.
- **The line at the bottom of a page** shows details of your selection. When you zoom in Disk usage, the chart path
  appears here too.
- **Select several** with **Ctrl**+click, **Shift**+click or **Ctrl+A**. **Right-click** them for everything you can do
  with them.

The right-click menu opens files, copies them or their paths, renames, deletes and shows
[permissions](#inspect-ntfs-permissions). In Disk usage it starts with **Open in File manager**, where the menu has more, such as
**More → PowerShell here** and **More → Make a ZIP file**. Under **Tools**, send items to Rename, Copy / Move or Delete, or add a
folder to Duplicates or Recover. **Add to Rename…** opens the picker with the folder already on the right. Choose
whether to include the folder, its contents or both. Copy / Move and Delete take what you selected into their list at once,
and Recover looks in all the folders you selected. **Tools** also offers large files and NTFS compression. In File manager, **More → File Explorer menu…** has the commands of your other
programs.

**Pinned folders.** Right-click a folder or drive and choose **Pin folder** or **Pin drive**, or press **Ctrl+D**.
Click a pin above the folder list to expand it in Disk usage, or double-click it to show only that folder or drive.
**Ctrl+1** to **Ctrl+9** open the first nine. Right-click a pin to unpin it, change its order or choose **Show only
this folder** or **Show only this drive**. If you hide them, **Options → Pinned folders** in Disk usage shows them again.
A pin on a drive that is not connected is dimmed. Click it, or one whose folder no longer exists, and SpaceTide tells you
what happened.

**Ignore list.** Right-click items and choose **Add to ignore list** to leave them out of every page. A button in the
status line says how much is left out and opens the list, which is also in **Settings → Ignore list**. Ignoring never
deletes anything, and taking an item off the list shows it again without a new scan. Copy skips ignored items. A folder
that holds some cannot be moved, renamed or deleted as a whole: pick the other items in it.

<a id="twelve-ways-to-look-at-a-folder"></a>

## Ways to look at a folder

![Disk usage: the folder list at the left, a chart of the same folder at the right](screenshots/explore.png)

**Disk usage**, **Largest files**, **File types** and **Disk changes** share the location under the title. It is the first
row of the Disk usage list. For example, with `D:\Photos` at the top, the list starts with Photos expanded. Searching
and switching between these pages keeps that location.

**The folder list.** Click a folder to open it, and again to close it. Zooming in a chart opens folders in the list
and shows the chart path below. Zooming out stops at the location you chose. To make a drive or folder the new
top row, right-click it in the list, a chart or your pins and choose **Show only this folder** or **Show only this
drive**. A double click on a pin does the same. Use **Up** or the path under the title to see the folders above it.

**Sorting.** Each drive or folder you open starts with the largest items first. **Settings → Disk usage → Default sorting
for Disk usage** starts with **Size**, **Name**, **Files** or **Last change** instead, and that column is then always
shown. Turn on **Maintain sorting in Disk usage** to keep the sorting you chose while you go from place to place, and the
next time you start SpaceTide.

The menus over the list include these controls.

- **Measure** switches between **Size**, **Size on disk**, **File count**, **% of location** and **% of folder**.
  **% of location** also shows percentages instead of sizes on the charts.
- **Expand** opens all folders down to a level, or collapses them.
- **Filters** hides small files, files by last change, hidden and system items, empty folders and more. **Name…** opens
  the rest in **Settings → Disk usage**, where you can leave out folders and files by name, such as `node_modules` or
  `*.tmp`. A right-click and **Hide in Disk usage** leaves out the folder, its name or the kind of file. **Pause filters**
  shows everything for now. These filters change the list, its totals and the charts, and nothing on other pages or in
  a search.
- **Options** shows or hides **Folders**, **Charts** and **Pinned folders**, and has **Export** and **Move and sort files…**.

You can work with the files as in File Explorer: **Ctrl+C**, **Ctrl+X** and **Ctrl+V** copy, cut and paste, and you can
drag files out of the list or drop them on a folder in it. Dropped files are moved on the same drive and copied to
another one. Hold **Ctrl** to copy or **Shift** to move. Moving something inside the list asks first, and so does a drop
with the right mouse button. While SpaceTide copies or moves the files here, the progress bar below the list lets you
pause or stop the transfer. **Tasks** shows all transfers.

### Charts

![Three charts of the same folder: Sunburst above Treemap and Folder map](screenshots/explore-charts.png)

Four chart buttons stand over the chart. **All 15 charts** has the rest and **Arrange chart shortcuts…**, where the
first four become the buttons. **C** and **Shift+C** go through the charts in that order.

- **Look around.** Click a folder to open it. The wheel opens the folder under the pointer and goes back up. In the
  treemap a click selects, and a double-click or the wheel zooms in. **Zoom out** moves up one level. A middle-click resets
  the zoom. The arrow keys move through a chart, **Enter** opens, and **+** and **−** zoom.
- **Color by** colors a chart by kind of file, by extension, by folder or by **Activity**, which shows what changed
  lately. When a chart gives each item a color of its own, the item has the same color in the folder list.
- **One color alone.** Point at a color in the legend, and only what has that color stays lit in the chart. Click it to
  keep it that way, and click again to see everything. The maps on the other pages do the same.
- **Several charts.** The button with the plus adds a chart, up to four. Each has its own type and colors, so you can
  see the same folder by kind and by age. Drag the line between two charts to give one more room.
- **The menu ⋯** of a chart has its labels, the number of **Levels**, free space, the legend, the **Chart position**
  beside or above the folders, and **Hide folder list and navigation**.
- **Full screen** or **F11** shows one chart alone. **Esc** goes back.
- **Colors and details.** **Settings → Charts** has the colors of every chart in SpaceTide, not only those of Disk usage:
  choose the page and the chart, and a picture shows exactly what you change. All of them follow your theme until you
  choose otherwise, and **Same as theme** goes back to that. There are 15 color sets, single colors, and for the treemap
  shading, light, grid and tile height. **Save preset…** keeps your colors for all charts.

| **Bubbles**: folders as circles, with what they hold inside | **Folder map**: every folder inside its parent |
|---|---|
| ![Bubbles](screenshots/chart-bubbles.png) | ![Folder map with nested folders and free space](screenshots/chart-foldermap.png) |
| **Flow**: where the space goes, level by level | **Squares**: each square is the same amount of space |
| ![Flow chart with bands from each folder to what is in it](screenshots/chart-flow.png) | ![Squares](screenshots/chart-squares.png) |
| **Scatter**: large and long untouched is at the top left | **Name cloud**: the bigger the name, the more space |
| ![Scatter of size against last change](screenshots/chart-scatter.png) | ![Name cloud of a folder](screenshots/chart-cloud.png) |
| **Timeline**: when the files were last changed | **File sizes**: a few huge files or many small ones |
| ![Timeline of space by last change](screenshots/chart-timeline.png) | ![Space by size of file](screenshots/chart-sizes.png) |
| **Treemap by Activity**: red changed today | **Sunburst** in a light theme |
| ![Treemap colored by how recently files changed](screenshots/chart-by-age.png) | ![Sunburst in a light theme](screenshots/explore-sunburst-light.png) |

**Sunburst**, **Treemap**, **Icicle**, **Bars**, **Kinds**, **Pie** and **3D pie** are the others. On a whole drive,
Treemap and Folder map can also show the free space, and the used space no file accounts for. To put the treemap below the list,
right-click the map and choose **Treemap options → Below the folders**. Choose **Color by → Extensions**
to give each file extension its own color. Adjust **Treemap gradient** and **Treemap legend** in **Settings → Charts**.

### Save a chart or a list

- **Options → Export** in Disk usage saves a chart as a picture or copies it. A right-click on the chart does too.
- **Export current view to CSV…** saves the open folder with everything in it, as the filters show it. **Export full
  scan to CSV…** saves every file and folder of the scan. Overview has it too.
- **All matches → Export current view to CSV…** in a search and on Largest files saves everything that was found.

Sizes in these files are in bytes.

## Find any file, instantly

![Search: every file and folder on the drive by name, as you type](screenshots/search.png)

Type in the search box of Disk usage. **Ctrl+Shift+F** goes there from any page. It finds every file and folder of the
scan as you type, and there is no index to wait for. Press **F5** first to include files made since the scan.

**In File manager**, the magnifier beside the path or **Ctrl+F** opens search in that panel. Choose **This folder only**
to search its immediate contents or **Folder and subfolders** to search all levels. **This drive** includes everything
on the drive, and **This PC** searches across drives. At the top of a drive, **This drive** already covers all levels.
You can open, copy, rename or delete results. **Show in its folder** takes you to the item. The arrow
**Up** or an empty box brings the folder back. If a drive was never scanned, SpaceTide looks through its folders at once
and scans the drive meanwhile, so that your next search is instant and Disk usage can show it too.

In Disk usage, the results take the place of the folder list, and every chart shows just what was found: its sizes add up to the
**On disk** figure over the charts. Clear the box to see everything again. **Folders** over the results brings the
folder list back.

Click in a search box to see recent searches and filters for kind, size and last change. The suggestions
open even when the box already contains a search. Typing hides them. To turn them off, close them with
**✕** and choose **Don’t show again**.
**Settings → Layout → Search suggestions** brings them back.

**Guide** opens over the list. Choose **Use** beside an example to try it, or click in the box to return to
suggestions. The blue bar shows what you searched for. Remove a word or filter with the cross beside it.
The counts appear below the list, with the search time on the right. A filter alone shows a funnel and no time.

Put a space between words and filters to require all of them.

- **A few words** find names that contain all of them, in any order: `budget 2025`.
- **A pattern** finds a kind of name: `*.mp4`, `IMG_20??*`, `*.iso`.
- **A regular expression** works with the `.*` button on, or between slashes: `/^IMG_\d{4}\.jpe?g$/`. `report` matches
  anywhere in a name, `^report$` only the whole name. A red warning explains a mistake in it. An amber one says that it
  can match nothing at all, and so finds every name.
- **Filters** mix with words and patterns as you like:

  | Write | To find |
  |---|---|
  | `size:=1gb`, `size:1gb`, `size:>1gb` | exactly 1 GB, at least 1 GB, or more than 1 GB |
  | `size:<500kb`, `size:10mb..50mb`, `size:empty` | below 500 KB, 10 through 50 MB, or zero bytes |
  | `date:today`, `date:7days`, `date:2024`, `date:>2024-06-01`, `date:2023..2024` (`dm:` too) | by last change |
  | `video:`, `audio:`, `pic:`, `doc:`, `zip:`, `exe:`, `code:`, `data:`, `system:`, `other:` | by kind |
  | `ext:mp4;mkv` | by extension |
  | `kind:video`, `type:pdf` | the same, written out: a kind or an extension |
  | `file:`, `folder:` | only files, only folders |
  | `path:projects`, or a word with a backslash: `downloads\`, `2021\*.mov` | by the folders above |
  | `is:hidden`, `is:readonly`, `is:system` | hidden, read-only or system files and folders |
  | `is:compressed`, `is:encrypted`, `is:sparse`, `is:offline` | by file system attribute; `is:offline` finds files that are only online |
  | `is:noext` | files without an extension, including names like `.config` |
  | `!draft`, `jpg\|png`, `"two words"` | not, either, as written |

  For example, `file: is:hidden size:>100mb` finds large hidden files, and `downloads\ zip: date:<1year` old archives
  in Downloads. A word or pattern can follow a kind, `file:`, `folder:` or `path:`, as in `pic:IMG_*`. Put `!` before a
  filter to turn it around, as in `video: !is:offline`. A size can stand before a regular expression, as in
  `size:>1mb /^IMG_/`. You can write a day as your regional format does, as in `date:12/21/2026`, with quotes around
  one that has spaces. One KB is 1,024 bytes.

What was found is marked in every name, and each `( )` group of a regular expression has a color of its own. **Best
match** puts the name itself first, then names that start with it. **Options → Sort by** and the column names change
the order. When nothing is found and the text looks like another kind of search, SpaceTide offers to try it as one.

A file with several names (hard links) is found under each of them. Its size counts once, and its other names say
**Shared**.

Right-click a result and choose **Show in folders** to see it among its neighbors. **All matches** lets you rename,
move or export everything the search found.

### Largest files and File types

![Largest files: videos that have not changed for a year](screenshots/largest-files.png)

Both pages have the same search as Disk usage, with its guide, your recent searches and **Filters** to click. It looks
through every file of the location: `size:>1gb` lists all files over 1 GB, and `video: date:<1year` old videos.

**Largest files** lists the biggest files of the scan. The figures show how much the list takes, its largest file and the
year most of it comes from. **Everything else** adds the rest of the drive to the map. **All matches** beside
**Color by** acts on the whole list. If you close the map, the menu moves above the list. Right-click a row to act on
the selected files.

**File types** shows how much space each kind of file takes, or with **By extension** each extension. While you search, it
counts just what was found. Double-click a kind or an extension to see its files in Largest files.

## Inspect NTFS permissions

In File manager, right-click a file or folder and choose **More → Inspect NTFS permissions**. You see its owner and who
may do what with it. **Explicit** and **Inherited** show only the rules set there or taken over from a folder above.
**Copy SDDL** copies the security descriptor of Windows.

![SpaceTide permission report showing a selected folder’s owner, inherited permissions and explicit allow and deny rules](screenshots/permission-report.png)

**Permission report…** in the inspector covers the folder, what is directly in it, **All folders** or **All files and
folders**. For several scanned items in File manager, choose **More → Permission report for selected items…**. **Filter by
account** and **Filter by owner** take a name or a SID. **Filters** has allow or deny, the rights, inheritance and
items that could not be read. **Export report…** saves the rules shown to Excel, CSV, HTML or text. For SIDs only, turn
off **Names in permission reports** in **Settings → Scanning**.

## Pick files and folders

**Rename**, **Copy / Move** and **Delete** work on a list you fill yourself. Drop files on the page, paste them or
their paths with **Ctrl+V**, right-click them on another page and look under **Tools**, or choose **Add files or folders…**. That opens
one list to pick from:

- **Check what you want.** Your checks stay while you open other folders, search and sort. Double-click a folder to
  open it, and go up with **Alt+Up** or the path over the list. On **This PC**, use **Refresh** or **F5** to
  update the drives without losing your checks. **Add this folder** takes the open folder itself.
- **Whole drives** you have scanned are counted at once from that scan, also with millions of files. **Add** then reads
  only what has changed since.
- **Search.** The box searches the open folder and everything below it. It uses your scans, also saved ones, so matches
  come at once. **Show** and **Size** beside it narrow the list, and **Add all matching** takes all matches at once.
  Where there is no scan yet, SpaceTide looks through the folders on the drive, and **Scan now** reads them for faster
  searches. **Refresh scan** looks for changes, and **Stop scan** keeps what is done.
- **A checkmark without a box** means the item is already on the page, either on its own or inside a listed folder.
  The picker shows the page’s list separately on the right. To remove an existing item, go back to the page.
- **Items to add** shows only your new choices and what each item adds. You can drop or paste items
  there. **×** takes one off, and **Clear** starts over. The button at the bottom says how many items it adds. If you
  close the dialog with items checked, it asks first.
- **Protected items**, such as Windows itself, cannot be picked for a rename or delete, and a line under them says why.

In the list, select rows and press **Del** or choose **Remove from list** to take them off. **Clear list** empties it.
Nothing on the disk changes. Only what the box and the filters leave in the list is worked on, or only the rows you
select. **F5** refreshes the sizes and marks items that no longer exist. For a large folder it uses the scan of its drive and
reads only what changed since. SpaceTide never adds anything to these lists on its own.

<a id="rename-many-files"></a>

## Rename files and folders

![Rename: rules turn camera names into dated ones, with removed text struck out and new text marked](screenshots/rename.png)

**Rename** shows every new name before anything changes. Add files and folders, then add rules or a preset at the
right. Each rule works on the result of the one above it. The list shows each old and new name, with removed text struck
out and new text marked.

- **What of a folder is renamed.** Choose **The folder itself**, **Files inside**, **Folders inside**, or several of
  them. **Include subfolders** goes to every depth. You can change it later at the folder's row in the list. Files you
  picked one by one are always in. To name a drive, right-click it in Disk usage or on Overview and choose **Rename
  drive…**.
- **Rules.** **Add a rule** has **Replace**, **Add text**, **Remove**, **Number**, **Date**, **Letter case**,
  **Extension**, **Tidy up** and **Build whole name**. Click a rule to open it, drag it to another place, or clear its
  check box to leave it out. **Clear rules** removes all of them and keeps the list.
- **Presets** are ready-made rules, sorted into **Dates and numbering**, **Photos and videos**, **Music tags**, **Name
  cleanup** and **Extensions**. **Save preset…** keeps your own rules under **My presets**. Rules on their own are also
  under **Add a rule → My rules**.
- **Guide** opens the **Rename guide** over the page, with examples you can try without moving the list.
- **Follow one name.** Select a file to see it go through the rules. Without files, a sample name shows what they do.
- **Order.** Numbers follow the list, so sort it first if you need to.
- **If a name is taken**, the file gets a number, or is left out with **Skip file**. **Filters** shows only the names
  that change, stay or need attention. Nothing is ever overwritten.
- **Protected names.** Drives, Windows, Program Files and profile folders such as Desktop keep their names. What is
  inside them can be renamed, except in Windows itself.

**Build whole name** makes a name from text and variables. Type `{` to choose one, or use **Insert variable**, which
also has **Date, time and number formats**:

| Variable | Where the value comes from | Example |
| --- | --- | --- |
| `{date modified}` or `{date}` | When Windows says the file last changed | `2024-07-15` |
| `{date created}` or `{created}` | When the file came onto this drive; a copy gets a new date | `2024-07-16` |
| `{date taken}` or `{taken}` | When the photo or video was taken, as the camera noted it | `2024-07-12` |
| `{date taken or modified}` | The date taken, or else the last change | `2024-07-15` |
| `{number}` or `{n}` | The place in the list, padded to fit the last number | `001` |
| `{folder number:3}` | A number that starts again in each folder; `:3` gives at least three digits | `001` |
| `{name}` | The name after the earlier rules, without its extension | `IMG_1234` |
| `{original name}` | The name before any rule, without its extension | `IMG_1234` |
| `{size bytes}` | The file size in bytes | `245760` |
| `{folder}` | The folder the file is in | `Holiday` |
| `{file type}` or `{kind}` | The kind of file | `Images` |
| `{extension}` or `{ext}` | The extension as text; the file still keeps its own | `JPG` |
| `{camera model}` or `{camera}` | The camera, from the photo | `Canon EOS 5D` |
| `{artist}`, `{album}`, `{track number}` (also `{track}`) | From the tags of a song | `03` |
| `{title}` | The title in a song, a PNG or a PDF | `Blue Skies` |

Formats go after a colon: `{date taken:yyyy-MM-dd HH.mm.ss} {number:3}` gives `2024-07-12 14.32.07 001`.

- **Details inside files.** Dates taken, cameras and song tags are read from the files themselves: from JPEG, TIFF and
  most camera raw photos, MP4 and MOV videos, MP3, FLAC, Ogg, Opus and M4A songs, PNG and PDF files. HEIC photos and
  Canon's CR3 are not read yet. SpaceTide looks at a few files first. **Preview all names** reads the rest, and
  **Rename** waits for that. Files that lack the detail keep their names, and the list says why. Files that are only
  online, such as in OneDrive, are never downloaded for it.
- **Regular expressions.** Turn on `.*` in the **Find** box of a **Replace** rule. `$1` and `${name}` bring back what a
  group found, and `$&` the whole match. `\U` and `\L` write what follows in capitals or small letters, and `\u` and
  `\l` only the next letter. `\u\L$2, \u\L$1` makes `Smith, John` from `JOHN SMITH`. **Include extension** lets the
  pattern see the whole name.
- **Extensions.** To turn `.jpeg` and `.jpe` into `.jpg`, set the **Extension** rule to **Replace**, with `jpeg; jpe`
  in **From** and `jpg` as the new one. This changes only the name, never the file itself.
- **Stop and go on.** **Stop** ends after the current item, and you can go on with the rest later. Nothing is renamed
  twice when you continue a stopped run. **Back to the list** keeps your rules checked as you left them.
  Review the preview before applying them again to the new names. **Start over** clears the list for a new batch
  and keeps the rules. Neither button changes any files.
- **Undo** below the list restores the old names. Later, choose **Options → Undo earlier runs…**. If an old name is now
  taken, SpaceTide skips that item and lists it. Free the name and choose **Undo** again. If you renamed the same files
  again since then, see [Undo a move](#undo-a-move): it works the same way.

How it is this fast is in [How it works](how-it-works.md#renaming-many-files-fast).

### Undo a move

If files went to the wrong folder, open **Logs** in the status line and choose **Action log**. Find the run by its time and place, choose
**Undo…** and confirm. Undo restores each item's original name and location. **Open folder** lets you look at the files first. **Ctrl+Z** in File Explorer cannot undo what
SpaceTide moved, and may undo something you did earlier instead.

- **What it needs.** SpaceTide keeps an Undo record for moves on NTFS drives in your PC, also for files you cut and
  paste in File Explorer. Renamed and sorted files can be undone on USB sticks too. **Keep Undo history for moves** in
  **Settings → History and data** turns that off. **Undo history** there sets how much to keep: all runs, a number of
  runs, or a size in MB.
- **Later changes.** If you moved or renamed the same files again since then, those later changes must be undone first.
  The question lists them, and SpaceTide undoes them in the right order. Later changes to other files are not touched.
- **What it checks.** SpaceTide checks every item before it moves anything, and the question says how many cannot be
  restored and why: the file was changed or replaced since then, it no longer exists, or its old name is now taken.
  These items are not touched, so nothing is lost or overwritten. A file that another program has open is skipped. Fix
  the cause and choose **Undo…** again for the rest. A folder that was moved as a whole is moved back as a whole, or not
  at all if its contents changed.
- **Between drives**, SpaceTide copies the files back, verifies them and only then deletes the moved ones. Empty folders
  can be left over.
- **What it cannot undo.** Copies, files that were replaced, and moves without a record. A **System paste** belongs to
  Windows or the other program that did it.

## Copy and move files

![Copy / Move: the list, what goes where, and the folders at the destination](screenshots/copy-move.png)

Add files or folders, choose **Copy** or **Move**, and pick the destination folder under **To**. SpaceTide creates it if it does not exist.
**Browse…** opens the location picker for one destination. Click a drive or folder and check the path at the bottom.
You can also drop a folder on the box, or paste one there.
**File Explorer…** lets you make a new folder or pick a network location.

The figures show how much is copied, how much is free afterwards and how long it should take. Click through **Destination**
to choose a folder there, or make a new one.

- **If a file already exists**, you can skip it, replace it, replace it only if it is older, or keep both. With
  **Skip it**, running the same copy again adds only what is missing. Before files are replaced, SpaceTide says how
  many and asks.
- **Auto verify** checks every copy automatically: once a transfer has copied its files, it reads them back and compares
  them with the originals. It stays on for the next copies. **Verify all files after copying**, on a copy that runs,
  is for that one only. If a check fails, SpaceTide says so and leaves the files there.
- **Moves between drives** are verified before the originals are deleted. **Verify moves between drives** in **Settings → Copy
  / Move** turns that off. On the same drive a move only changes where the file is listed, so there is no second copy
  to compare.
- **Sort into** puts moved files into folders by kind, by year, or by year and month. **Custom** takes a pattern such
  as `{kind}\{date:yyyy}`. **Sort inside their current folders** makes the folders where the files are, and **Keep
  folder structure** makes the old folders again at the destination. **Review move…** shows where each file will go
  first.
- **Several items.** The progress card lists them. Each can wait with **Pause** or leave this run with **×**, and it
  stays in the list. **Stop** ends the copy without leaving half files behind. What could not be copied stays in the
  list with the reason, and **Retry** tries it again.
- **Minimize** sends a confirmed transfer to **Tasks** and opens a fresh list. Choose a task to see its progress
  again. **History** switches between transfers and their results. Choose **Action log** there for earlier copies
  and moves, including those made from File manager.
- **Locked and protected files.** A file that another program is writing to is reported and not copied. Windows,
  Program Files and the folders installed programs need can be copied, but not moved.

**Results** fill the page after a copy or move. Choose **Back to the list** to see any remaining items and the
destination again. You can also choose **Add files or folders…** directly from the results.

**When a copy is done.** A new copy to a drive inside your PC is done as soon as Windows has it, as in File Explorer.
Windows then writes it to the drive, and SpaceTide watches that it gets there. A power cut in those moments can damage
the new copy, never the original. Copies to USB and network drives, replaced files, verified copies and moves wait for
the drive. Turn on **Wait until each copy is on the drive** in **Settings → Copy / Move** to wait for all of them. Then
**Fast copy (background writes)** lets one copy finish early.

How it is this fast is in [How it works](how-it-works.md#copying-and-moving-fast).

### Copy or move from File Explorer

SpaceTide can also do the copying when you press **Ctrl+V** in File Explorer. This is off until you turn it on. Setup
asks once, and **Copy and move in File Explorer** in **Settings → File Explorer** turns it on or off at any time. It
starts a small helper when you sign in to Windows. Updates keep your choice.

Paste also works while SpaceTide is closed. If the helper is not running either, the next file paste starts it again,
with **Ctrl+V**, right-click **Paste** and the toolbar. That stays so when you turn off SpaceTide under **Startup apps**
in Windows: the helper then starts with your first paste instead of at sign-in. If it cannot start within a few
seconds, Windows handles that paste.

Then copy or cut files in File Explorer as always, open the folder they go to and paste. A small window shows what you
paste and where it goes:

- **Paste with SpaceTide…** copies or moves, and asks only when a name is taken.
- **Paste and Replace with SpaceTide…** replaces files with the same name without asking, even newer ones.
- **System paste** leaves this paste to Windows, or to the copy tool you had before.
- **Verify each copy with SpaceTide** checks this paste, and **Verify moves between drives** does so for files you cut.

For **When you paste**, choose **Always use SpaceTide** to skip this window. It still asks about names that are taken.
If the folder needs administrator rights, SpaceTide offers **System paste**, so that Windows can ask for them.

- **If a name is taken**, compare the two files by folder, size and date. **Skip file** leaves both where they are, and
  so does **Enter**. **Keep both** adds a number. **Replace** replaces the existing file for good. New files go on
  while you decide.
- **Several pastes** share one window. Select one at the right to see it. Each has its own **Pause** and **Stop**.
  Pastes that need the same drive wait for each other. **Start now** starts one at once, and **Copies at once in File
  Explorer** in Settings changes the rule.
- **Show activity** shows the full paths, the speed over time and every file. **Skip this file** leaves out the file
  you select, or the one being copied.
- **Auto verify** checks every copy in the list as soon as it is copied. The list says **Verifying** and then
  **Verified**.
- **When it is done**, a copy without problems just closes. **Keep window open** in the window, or **Keep the copy
  window open** in Settings, shows the report every time. **Verify** in the report checks a copy afterwards.
- **Closing the window** asks first when something still runs. **Stop all** ends every paste, and **Keep going**
  changes nothing.
- **Pasting into the same folder** makes a numbered copy, such as `Notes (2).txt`.

**Copy window in File Explorer** and **Progress bar in File Explorer** in **Settings → File Explorer** choose how it
looks. Only one copy of SpaceTide on a PC can do this. If it is another one, choose **Use this copy** in Settings.
Before you delete a portable copy, turn **Copy and move in File Explorer** off. If you still see **Copy**, **Move** or
**Paste** commands from an older version in the right-click menu, choose **Remove** there.

More in **Settings → Copy / Move**:

- **Hash algorithm** is the way copies are checked. **Auto** picks a fast one for your PC. Duplicates uses it too.
- **Files copied at once** is for one copy. **Auto** chooses by the drives and the files.
- **Verify moves between drives** is on at first. Turning it off can save time, but damage in a copy could then go
  unnoticed after the original is deleted.
- **Skip write confirmation for moves** works only while moves are not verified. The original is then removed before
  the drive has confirmed the copy. **A crash or power cut can leave you without the file**, so use it only with a
  backup.

And in **Settings → File Explorer**:

- **Review before pasting** shows the destination and options first when another file manager starts the paste.
- **Use this window in SpaceTide too** is off at first. Files you paste or drop in Disk usage and File manager are then copied
  in the window of SpaceTide itself, and **Tasks** shows them. Turn it on to use the copy window for them as well.

## Many folders side by side

![File manager: three folders side by side, and a preview of the selected photo](screenshots/commander.png)

**File manager** has as many panels as you need. Each panel shows one folder. Each panel has its own **Options** menu.
In **Settings → File manager → New panels**, choose the opening folder, view, sorting, columns and their widths,
folder navigation, colors and size bars. The preview shows your choices on sample files.
Changing those defaults leaves open panels as they are. To pin a drive or folder, use the pin beside its path
or right-click its tab. The panel you are
working in has a thin outline, so you see where a key or a button acts.

- **Copy and move.** Select files or folders, then choose **Copy to** or **Move to** at the bottom. They go to the folder
  in the other panel, which the button names. You can also drag them to a panel, a folder, a tab or a folder in the
  path. SpaceTide then asks whether to copy or move them, and the cross leaves everything as it is. Check **Remember my
  choice** to be asked no more. **Settings → File manager → Dragging between panels** changes it again. **Ctrl** always copies
  and **Shift** always moves, without a question. The right-click menu has every open folder under **Copy to** and
  **Move to**.
- **It starts at once** and asks only when a name is taken. The task runs at the bottom of the window while you go on
  working, and **Tasks** shows all of them with **Pause** and **Stop**. **Layout → Auto verify** compares every copy with
  its original. **Ctrl+Z** takes back a move, and what went to the Recycle Bin.
- **To and from other programs.** **Ctrl+C** and **Ctrl+X** use the clipboard of Windows. Files you copy here can be
  pasted in File Explorer or another file manager, and the other way round.
- **Panels.** **Add panel** opens one more. Drag a panel by the dots at its left edge, and the panels move to where they
  will be: onto another one to swap the two, down to put it below, up out of the panels to put it above. With three or
  more, the upper, lower, left or right part of a panel puts it on that side of it, and past the edge of all of them it
  has that whole side. **Esc** leaves everything as it was. Drop it on the tabs of another panel to join them. Drag the
  lines between the panels to resize. **Layout** has ready ones for one to six panels and makes all the same size. Your
  panels are there again at the next start.
- **Presets.** **Layout → Save preset…** keeps the panels with their folders and tabs under a name, such as one for
  photos and one for backups. Choose it in the same menu to open them again.
- **Tabs.** **+** adds a tab. Drag it to another panel, or to the edge of one to make it a panel of its own. A middle
  click closes it, and **Ctrl+Shift+T** opens it again.
- **Pinned folders** are on one line above the panels. Click one to open it in the panel you are working in, or click it
  with the middle button to open it in a new tab. **Ctrl+1** to **Ctrl+9** open the first nine. Right-click one to move
  or unpin it. Those that do not fit are under **…** at the end of the line. The cross there hides the line, and
  **Layout → Pinned folders** shows it again. If the drive of a pin is unplugged, the panel says so, and opens the
  folder automatically when you connect the drive again. If the folder no longer exists, you can unpin it there.
- The outline shows which panel has the keyboard. With two panels **Swap**, **Same folder** and **Compare** use both.
  With three or more, check the boxes beside the tabs or **Ctrl+click** each panel header. The toolbar counts the checked
  panels. Press **Esc** to clear the checks. **Swap** exchanges two panels. **Compare** needs two different folders.
  **Same folder** opens the active panel’s folder in the other checked panels. If the active panel is unchecked,
  the first checked panel supplies the folder.
- **Options → View** in a panel shows a folder as **Details**, **List**, **Tiles**, **Thumbnails**, **Large
  thumbnails** or **Photos**. Each tab remembers separate views for its folders and **This PC**.
  **Folder tree** puts the folders of this PC beside the list, and
  **Folder columns** the way to the open folder over it, from the drives on. Click a folder there once and the next
  column opens at the right, as deep as you go. Click a file and it is selected in the list below. Each panel has its
  own. To see only folders in the columns, choose **Options → Folders only**.
- **Preview** at the right shows the selected file with its size, dates and attributes. Music and films play
  right there. For a folder whose size is known, it draws what fills it.
  **Settings → File manager → Preview** hides it completely if you do not need it.
- **Large preview.** Press **Space** to see the selected file large. The arrow keys go on to the next one, and **Space**
  or **Esc** closes it.
- **The path.** Click beside the folders in it, or press **Ctrl+L**, to type a path. A command works there too: `cmd`,
  `powershell` or `code .` starts in the open folder.
- **Labels.** The row of colors in the right-click menu marks the selected files and folders. **Note…** keeps a few words
  with an item, and **Folder icon** gives a folder a sign of its own. They stay with an item you rename or move.
  SpaceTide keeps them among its own settings and does not change the files.
- **Archives** open like folders: ZIP, 7z, RAR, TAR (also as GZ, BZ2, XZ and ZST), CAB and LZH. Copy out what you need, or
  right-click one and choose **Extract all to a new folder**. **More → Make a ZIP file** packs what you selected. An archive with
  a password has to be opened in the app that made it. Other archives than ZIP need Windows 11 or an updated Windows 10.
- **Disc images.** An ISO file opens as a drive of its own. Eject that drive in File Explorer when you are done.
- **SFTP and FTP.** **Options → Connect to a server…** opens a server in the panel. Copy files in both directions, and
  make new folders there. If the connection drops, SpaceTide reconnects automatically and the copy continues. It asks for the
  password in each session and never saves it. These connections are available only in File manager.
  To check server files for duplicates, first copy them to a local folder.
  - **SFTP** signs in with your password or with a **Key file** in the OpenSSH format. If the key has a password of its
    own, enter that as the password. Keys in the `.ssh` folder of your user folder are found without choosing them. On the
    first connection SpaceTide shows the fingerprint of the server's key, so you can check that it is the right server, and
    it warns you if that key is ever a different one. It uses the OpenSSH Client that comes with Windows.
  - **FTP** encrypts the password and the files with **Secure connection**. Turn that off only for a server that cannot do
    it, such as one at home.
- **Compare** marks in both lists what the other folder does not have, or has with another size or date. **Select what
  differs** selects it, ready to copy. **Compare both folders…** lists every file of both side by side, also those in the
  folders inside. It opens a window of its own, so you can go on in SpaceTide. With large drives, **Tasks** shows how far
  it is. **Check contents** compares the files byte for byte, and says when it finished and what it could not read.
- **From a browser or a mail.** Drop a picture or an attachment on a panel, and it is saved in that folder.
- **One more window.** **Options → New window** opens this folder in a second SpaceTide window, for another screen.
- **Search.** The magnifier beside the path or **Ctrl+F** searches this folder, with or without subfolders, the whole
  drive or all drives. See [Find any file, instantly](#find-any-file-instantly).
- **Create a shortcut.** Right-click one file or folder and choose **More → Create shortcut…**. Give the shortcut a name.
  SpaceTide adds the Windows `.lnk` extension and places it beside the original.
- **Filter by color.** In **View**, pick one or more colors. The list shows items with any of those colors.
  Choose **None** for items without a color, or **All** to clear the color filter. You can combine colors with a
  name filter and filter a list of search results.
- **Find a name in the list.** Just type to jump to the first match. **Filter by name** in the menu beside the magnifier
  keeps only the names that match, and **Esc** shows all again. Turn on **Options → Filter while typing** to have that
  as you type. In a ZIP file or on a server, a funnel stands in the place of the magnifier and does the same.
- **Sorting.** Choose **Options → Sort by** or right-click in a panel and choose **Sort by**. Sort folders by name,
  size, last change or type in either direction. On **This PC**, sort by name or size. Only **Details** shows headings.
  Click a heading to sort, or choose **Options → Columns** to change the columns.
- **Show hidden items** applies only to the panel where you turn it on under **Options**.
- **Options → Color by file type** colors the names of files SpaceTide recognizes, such as photos and videos.
  Folder names keep their usual color. The squares under **Last change** show how recently each file or folder
  changed. Hover over a square or date to see the exact date and time.
- **Folder sizes.** Folders a scan knows show their size at once. **Options → Count folder sizes** counts the others
  while you look at them. **F5** brings the sizes from a scan up to date where that is quick. Where it is not, the line
  under the list says from when the scan is.
- **Size bars** show how much of the open folder each row takes. **Options → Size bars** turns them off for this panel,
  and **View → Size bars → None** at the top does it for all lists.
- **Take the list along.** **Options → Export this list to CSV…** saves the names, sizes, dates and paths for a
  spreadsheet. **Print this list…** puts it on paper. **Export all…** saves the visible lists in one CSV with a
  panel number and location for each row. Each list keeps its filters and sort order.
- **New** below the panels, or in the right-click menu, makes a folder, a text file, or a file of any kind your programs
  offer in Windows, such as a Word document.
- **Copy and move progress.** When you paste or drop files, the panel receiving them shows the progress bar with
  **Pause** and **Stop**. If several transfers are running in that panel, it shows the newest one. Open **Tasks** for the others.
- **Paste as a file.** After you take a screenshot or copy a picture in another program, press **Ctrl+V** to make a file
  of it. For a copied text, choose **Paste as a file** in the right-click menu or under **New**. What you paste is
  selected, so you can go on with it at once.
- **Settings → File manager** has these choices in one place, and two more. Folders can open with a **Double-click** or a
  **Single click**: with a single click, hold **Ctrl** to select a folder instead, and pull one by its name to drag it.
  A new panel can open your drives or the folder you are in.

SpaceTide does not have to scan anything for this. It reads the folders you open, and the lists follow every change.

| Key | What it does | In the Commander set |
|---|---|---|
| **Tab**, **Shift+Tab** | The next panel, the one before | the same |
| **Ctrl+Enter** | Copy to the other panel | **F5** |
| **Ctrl+Shift+Enter** | Move to the other panel | **F6** |
| **F7** | New folder | the same |
| **Ctrl+Right**, **Ctrl+Left** | The same folder in the other panel | the same |
| **Ctrl+U** | Swap the panels | the same |
| **Ctrl+T**, **Ctrl+W** | New tab, close tab | the same |
| **Ctrl+PgDn**, **Ctrl+PgUp** | The next tab, the one before | **Ctrl+PgDn** |
| **Ctrl+N**, **Ctrl+Shift+W** | Add a panel, close it | the same |
| **Ctrl+Shift+T** | Open the closed tab or panel again | the same |
| | Select what differs from the other panel | **Shift+F2** |
| | Places of the first and the second panel | **Alt+F1**, **Alt+F2** |

## Delete files

![Delete: the list, how much goes, and where the items are](screenshots/delete.png)

Add files or folders, choose **Recycle Bin** or **Delete permanently** and review the list. A question then says what
will happen and shows the paths once more before anything is deleted. The map highlights the selected rows, or the whole list if you select
none. When you zoom out too far to see any highlights, the map shows its usual colors so you can keep picking
files. Uncheck **Everything else** to give the highlighted items the whole map. Click another file to add it.

Minimize a confirmed deletion to follow it in **Tasks** while you prepare another list. Use **History** to
return to a job or its results. **Action log** in this menu shows earlier deletions.

- **Recycle Bin** is the usual method. **Undo** restores the items until you empty the bin. The space is only freed
  when you empty it. **Empty Recycle Bin…** beside **Undo** does that right away: it shows how much is in the whole bin and
  asks before anything is deleted. If Windows cannot move something to the bin, because the drive has none or the item is too large for it,
  SpaceTide leaves it where it is and asks whether to delete it permanently.
- **Delete permanently** skips the bin. This cannot be undone.
- **Method** beside it can write over a file before deleting it: **Overwrite with zeros**, **Overwrite with random data**
  and several more, with 1 to 35 **Passes**. This is for hard disks. An SSD can keep older copies of a file whatever
  you write, and the question says so.
- **Files in use** are skipped, with the reason, and the rest continues. Close the program and choose **Retry**. A folder
  may be only partly deleted.

In File manager, Disk usage and the other lists, **Del** and **Shift+Del** delete right there. The question lets you choose
**Recycle Bin** or **Delete permanently**. Under **Method** you can have the files overwritten first.

## Find duplicates

Free can find, compare and mark copies. Removing marked copies, replacing them with links and sending matching
files from a folder comparison to Delete require the paid edition or a build from source.

![Duplicates: each set of identical files with the copy that is kept](screenshots/duplicates.png)

**Duplicates** has its own **Choose locations** button. Choose where to look here, or right-click a folder in
Disk usage and choose **Tools → Add to Duplicates…**. You can add another folder the same way. Click **Find
duplicates** to start. **Rescan for duplicates** runs the search again from the results. SpaceTide asks before
changing locations and clearing the results and marks. **Cancel** keeps the current list. Files are compared by their contents regardless of their names. Nothing is marked at first, and one copy of each set is always kept.

Large files are listed as soon as samples of them are the same, often within seconds. SpaceTide then compares them in
full while you look through the list, and takes off any set that turns out to be different.

- **Mark extra copies** marks them for you and keeps the newest, the oldest, the one with the shortest path, the one on
  the fastest drive or the ones in a folder. You can do it for all sets, the chosen ones or those shown. **Keep**
  beside a set decides for that set alone. Program files are only marked by hand, as an app may need each of them.
- **Keep newest** uses the last modification time reported by the drive. A number added to a filename or the time
  you downloaded it may tell a different story. Check **Last change** before removing a copy.
- **Delete copies** compares each marked copy once more with the one that is kept, then moves it to the Recycle Bin or
  deletes it for good.
- **Replace with hard links…** keeps every path but stores the file once. A change through one path then shows in all
  of them. It works for copies on the same drive. For the others, you choose whether they are kept, moved to the
  Recycle Bin or replaced with symbolic links. There is no Undo for links.
- **Smallest file** leaves out small files. **Any size** compares them all, except empty ones. The same menu
  has **Skip system folders** and **Use existing scan**, which starts sooner but can miss files newer than the scan.
- **Smallest file → Compare full contents** turned off ends the search when every set is listed. That is much faster on a hard
  disk. Those sets say **Compared by samples**, and a copy is still compared in full before it is deleted.
- **Google Drive** works too. Choose its drive or a folder in it. Your files are compared by the checksum that Google
  Drive for desktop keeps for each of them, so nothing is downloaded. Files that have no checksum yet, for example
  because they are still being uploaded, are left out, and SpaceTide says how many. You can search other drives together
  with it. That is fastest when the files in Google Drive are available offline.
- **OneDrive, Dropbox and Box** folders work like any other for the files that are on your PC. Files that are only in the
  cloud would have to be downloaded to compare them, so they are left out, and SpaceTide says how many. To include them,
  choose **Always keep on this device** for the folder in File Explorer first. A copy you remove from such a folder also
  goes from the cloud and your other devices. Files there cannot be replaced with hard links.
- **Folders** lists folders that hold the same files. **Alike** is how much of them is the same, by size. **Compare 2
  folders** shows two of them side by side: what is the same, what changed and what only one has. From there you can
  copy missing files over or add the same ones to Delete. **Check contents** also reads the small files that were
  compared only by name, size and last change.

## Clean up

![Cleanup: what can be deleted, sorted by Windows, browsers, apps and developers](screenshots/cleanup.png)

**Cleanup** measures what Windows, your browsers, your apps and developer tools leave behind. **Mark suggested** marks
what they recreate automatically. Everything else you mark yourself. Click a row for its description. The figures show
how much space you get back, and the map shows what can be deleted.

- **The box of a section**, such as Windows or Browsers, marks everything in it, and clears it again. A right-click on the
  section has the same.
- **Filter by name** also finds sections. Type `browsers` or `winapp` to see all that is in them.
- **Clean marked items…** first shows everything that will be deleted. You can leave out single folders there. It is all deleted
  permanently, not moved to the Recycle Bin.
- **Recycle Bin → Empty…** shows the number and size of the items on all responding drives. Check them before
  confirming. On supported NTFS drives you can watch the file count and speed, **Pause** or **Stop**.
  Stopping leaves the remaining items in the bin. It cannot bring back files already removed.
  When Windows handles the whole operation, SpaceTide cannot pause or stop it.
  The full installer also offers **Empty with SpaceTide…** on the Recycle Bin's right-click menu for everyone
  on the PC. On Windows 11 look under **Show more options**. A small window asks, shows the progress and lets
  you pause or stop. SpaceTide itself stays closed. Each person empties their own bin. The Windows **Empty Recycle Bin** command stays available.
- **Temporary files** are only deleted if they were created and last changed at least 24 hours ago. **Choose folders…** picks
  single Temp folders. Look first if a program may still need something there.
- **Project build folders** such as `node_modules` are found in a scan or in a folder you choose. They are
  deleted with all of their contents, and your build tools recreate them.
- **Running apps** and files in use are skipped.
- **With Windows' own tools** lists large items that only Windows can clean, with a button for the tool.
- **Cleaning lists…** adds what other people know about thousands of programs. See below.

While SpaceTide deletes, the map is washed clean. **Settings → Motion → Cleanup** turns that off.

### Cleaning lists

The lists `winapp2.ini` and `winapp3.ini` of the [Winapp2 project](https://github.com/MoscaDotTo/Winapp2) say where more
than 2,000 programs keep their caches, logs and other leftovers. All of this is off until you turn it on with
**Cleaning lists…** beside **Mark suggested** in Cleanup. SpaceTide then downloads the list from the project and keeps
it on your PC. When it has measured what the list finds, Cleanup goes to it. **Show what it cleans** takes you there again.

- **winapp2.ini** adds a group with every rule that finds something on your PC. SpaceTide never marks these for you. Click
  one to see its folders, and **Show the rule** to read it as it is written in the list. The box of the section marks
  all of them except those with a warning and those that may contain sign-ins or settings. You mark these one by one.
- **winapp3.ini** is for experts. Its makers warn that it is dangerous for everyday use, since its rules can remove
  settings, saved data and files that programs need. So its section has no box, and you mark each rule yourself.
- **Registry entries** also lists what both lists remove from the Windows registry, such as recently opened files. This
  frees almost no space. SpaceTide saves a backup first, and removes nothing if it cannot. Open the backup file to restore
  them.
- Some rules also delete a browser's history, sign-ins or settings. **Description** says so. If the list
  itself warns of a rule, the question before cleaning shows that too.
- Items protected by SpaceTide are never deleted, whatever a rule says. Neither is text you have not saved yet, such as the open tabs of Notepad. The page shows how many rules are left out for that reason.
- **Update the lists every week** looks for newer lists when you open Cleanup. **Update now** does it at once.

The question before cleaning lists every single file and registry entry. Only those are deleted. A file that changed in the
meantime is kept.

## Apps and games

![Apps & games: installed apps with their size and last change](screenshots/apps-and-games.png)

**Apps & games** lists installed apps, games from Steam, Epic, Battle.net, GOG and other launchers, and Microsoft Store
apps, with the space they really take. The map shows where they are. **Uninstall…** starts the app's own uninstaller or
its launcher. Afterwards SpaceTide shows the leftover files on the PC, and you can add them to Delete. A note says where saved
games may be. The list notices when something is uninstalled elsewhere.

## Recover deleted files

![Recover: deleted files, each one checked before it is called complete](screenshots/recover.png)

**Recover** brings back what was deleted by mistake. It writes nothing to the drive it looks at. **Until you have your
file back, save nothing on that drive**, or its space may be used for something else.

- **Recycle Bin** lists items automatically when you choose a drive or folder. This only checks the bin. Restored
  items go back to where they were. If the name is taken, you can keep both or leave the item in the bin.
- In **Permanently deleted**, choose one or more locations at the top left, then choose **Look for deleted files**.
  This read-only search needs administrator rights. It checks file records for names and original folders.
  Expand **Drives searched** to see progress. **Records read on drive** counts file records examined on the entire drive,
  even when you searched just one folder. Use **Pause**, **Resume** or **Stop** here or in
  **Tasks**. **Pause** lets you resume. **Stop** ends the work and keeps the results so far. You can then choose
  files to recover or **Rescan for deleted files**. Changing locations asks before clearing the results and marks.
  **Cancel** keeps the current list.
- **Restore points.** Where Windows made restore points, SpaceTide looks in them for earlier copies. The list says from
  which day a copy is.
- With whole drives selected, **Search free space** checks their file records first, then reads the unused
  space for files that lost their name. They come back without their
  old names and folders, but with what they say about themselves, such as the date and camera of a photo. This takes as
  long as reading that space, and you can stop it.

![Where to look for deleted files](screenshots/recover-locations.png)

Every file is read and checked before the list says how it is:

| In the list | What it means |
|---|---|
| **Complete** | Read in full, and the check built into the file is right. |
| **Looks complete** | Read in full, and it looks fine. This kind of file has no check for everything, so small damage can go unnoticed. |
| **Partial** | Part of the data is lost. Select the file to see which parts are intact. A photo is shown as a picture. |
| **Could not verify** | There is data, but nothing that proves it belongs to this file. |
| **In a restore point** | The whole file is in a restore point, as it was when it was deleted. |
| **Version from** a day | The file as it was on that day. Later changes are missing. |
| **Erased**, **Overwritten**, **Name only** | The data cannot be recovered. |

Select a checked file to see which parts are intact. A picture is shown as it will be saved, with missing parts in
gray. A text shows its first lines. A Word, Excel, PowerPoint or OpenDocument file and a ZIP archive are drawn as a map
of their parts, such as slides, sheets and pictures, with the missing ones framed. Point at a slide or a sheet to read
its first words. Any other file is a map of squares that shows where data is missing. If checks are paused, choose
**Check now** to check just that file.

Free includes built-in previews and restores Recycle Bin items. Opening permanently deleted files in another
program or saving them to another drive requires the paid edition or a build from source.

Choose **Open**, double-click a document, picture, video or sound, or press **Enter**, to open it in its usual program
before you restore it. The program gets a temporary, read-only copy. SpaceTide never puts that copy on a drive you are
searching, and deletes it when you start another search or close SpaceTide. Restore the file to keep it. A file you
already restored opens where you saved it.

**Preview** shows the picture or the map of parts larger inside SpaceTide. Press **Esc** to close it. A double-click
does the same for other kinds of files and when no other drive has room for a copy. A complete file without a preview
then opens the restore dialog for that file alone.

Below **Permanently deleted**, **Mark all complete files** marks the complete files that match your filters.
**Clear marks** unchecks everything in the list, including hidden rows. **Clear list** discards the search results
and keeps your chosen locations. As in Duplicates, SpaceTide asks first if any files are marked, even if a filter hides them.
It leaves files on disk and in the Recycle Bin alone.

Mark the files you want and choose **Restore** at the bottom. They always go to another drive, and SpaceTide shows
which ones have room. Each copy is verified. Only complete files go straight into the folder you pick. **Save partial
files…** saves the intact parts of the others in a folder named "Not complete", with a note about what is missing. Files
that cannot be checked, versions from restore points and files from free space get folders of their own too.

![Restoring: the file as a bar, piece by piece](screenshots/recover-restoring.png)

While files are restored, the pictures that came back appear one after the other. Partial ones show what is there and
what is missing.

What to expect:

- **SSDs** erase deleted files, often within seconds. Then only the Recycle Bin, a restore point or a backup helps.
  Hard disks, USB sticks and memory cards usually keep them until the space is used again.
- **A drive in use** forgets quickly. Start soon, and let other programs rest.
- **Files in many pieces** may not come back whole.

[How it works](how-it-works.md#finding-and-restoring-deleted-files) has more about what can be found, and why.

## Drive health

![Drive health: temperature, wear and connection of each drive, what would help it, and its speed](screenshots/drive-health.png)

**Drive health** lists the drives in your PC. Select one to see its temperature, its wear, how long it ran, how much
was written, how it is connected and what else it reports. Only drives in a USB case or a multi-bay enclosure (DAS)
need SpaceTide to run as administrator.

- **Health** says **Good**, **Keep an eye on it** or **Back it up now**, going by what the drive itself reports. A
  drive that is or was too hot says **Running hot** or **Ran hot**. USB sticks, memory cards and some USB cases report
  nothing, and say **Not reported**.
- **What would help** has advice in plain words, such as better cooling, more free space or a faster slot, with a
  button for the page or Windows tool that does it. A drive slows down as it fills up. It says so for a drive that is
  more than 90% full, and from 80% on if the last speed test was slow.
- **Test speed…** reads and writes a file of its own, and removes it afterwards. Choose what to test, how often and with
  how large a file. Large blocks are what copying big files needs, small blocks what programs and Windows need. The line
  over the results says whether that is usual for such a drive, and a sign marks each speed that is lower. Do not test
  a drive you still want to get deleted files back from.
- **Across the whole disk** is part of the test of a hard disk, as administrator. It only reads, from the start of the
  disk to its end, and draws the speed. A hard disk is fastest at its start. A deep notch is a place it has trouble
  reading.
- **Large blocks over time** has every test of the drive. Click a column to see that test, and **Show latest test** to go
  back. **View** shows the results as MB/s, GB/s, blocks a second or response time, and **Copy results** copies them.
- **Last check (chkdsk)** says when Windows last looked for errors on a drive and how that ended. **Show report…** has
  what Windows wrote. Only an administrator can read these reports.
- **Enable faster rescans…** lets Windows keep track of changed files on an NTFS drive, so a refresh reads only those.
  It says how much space that takes and asks first.
- **SMART attributes** lists every value a SATA drive reports, with the limit at which the drive counts as failing.
- **Copy readings** copies all of it as text, with the speeds and what PC it is, for a forum or a support request. The
  serial number is left out.
- **A resting hard disk** is left alone. **Wake drive** reads it.

How each kind of drive is read is in [How it works](how-it-works.md#drive-health-and-speed).

## Changes over time

![Disk changes: the size over time, what grew and what shrank](screenshots/changes.png)

**Disk changes** compares two scans and lists every file and folder that is new, grew, shrank or was deleted in between. It
needs at least two scans, with **Record every scan** on in **Settings → History and data**.

**Let it keep the record for you.** Choose **Every hour** or **Every 24 hours** under **Scan automatically** over the chart.
Each of these [scheduled scans](#scheduled-scans) adds what changed on your drives, so you can look back to any date and
see what filled them up. The button says when the next scan is. A drive that has a scan already is only checked for what
changed, which takes a moment and hardly any space.

Every scan and every refresh counts, whether you started it, a schedule did, or SpaceTide looked again after a file
operation. A scan of a drive counts for every folder in it.

- **From** and **To** choose the two scans, such as **7 days ago**, **First scan** or **Pick a scan…**. The arrows go
  one scan back or forward. In the chart you can also click a dot or drag the markers.
- **The chart** shows the last 24 hours, a week, a month, a year or **All**, in one of three ways:
  - **Bars** has a bar for each hour, day, week or month. Above the line is the space that filled up, and below it the
    space that became free, in the colors of the folders where it happened. A bar that is much longer than the others is
    shortened, with an arrow at its end and its full size beside it.
  - **Layers** stacks your folders, so you see how each of them grew or shrank over time.
  - **Line** draws the used space of the whole drive, with a dot for each scan. Right-click a dot to compare from it
    or to delete that scan.
- **Folders over time**, beside the chart, lists the folders that changed the most, each with a small line of its own.
  Point at one to see it alone in the chart, or at the chart to see what happened then.
- **Zoom** with the mouse wheel, and drag the markers **From** and **To** to compare other times. The list and the map
  follow.
- **The menu ⋯** has more for each of the three: how many folders are shown, one bar for each hour, day, week or month,
  the height, names and dots. The same choices are in **Settings → Disk changes**, with a picture of the result.
- **What changed** lists the files and folders where something changed, the largest change first. **New**, **Grew**,
  **Shrank** and **Deleted** show one kind only. **Filters** narrows it to files, to folders or to larger changes.
- **When** says when a scan first found a change. For a new file that is about when it was added.
- **Scans from before version 1.6.0** know only folders of 1 MB or more, and no files. A line over the list says so when
  you compare with one of them.
- **Recently written data** shows where files were written lately, even with a single scan.
- **The figures** show the free space and how much the used space changed since the first scan, in the last 30 days and
  in an average week.
- **When it is full.** If the drive has been filling up, the chart goes on as a dashed line and says around when the
  drive is full at this pace.
- **The map** draws only what changed. The larger a box, the more it changed, and its color says whether it is new, grew,
  shrank or was deleted. Click a box to find it in the list, or a row to find it on the map. Double-click a folder to look
  inside. **Page file and hibernation** adds the files that Windows changes automatically.

### Action log and Scan history

**Logs** in the status line opens them over the page you are on: the one you used last, or **Error log** when there are
new errors. Their number stands on the button. **Action log** (**Ctrl+Shift+H**) lists what SpaceTide
changed on your drives: what it copied, moved, renamed, deleted and restored, the Recycle Bins it emptied, new folders,
compressed files and uninstalled apps. **Scan history** (**Ctrl+H**) lists scans, searches for duplicates and deleted
files, drive checks and speed tests. For a scan of several drives it says how each one was read, and why. **Error log**
lists what did not work, with the files and the reasons. It keeps the newest 1,000 errors.

**Logs → Notifications** shows the last 200 messages from this window, newest first. You can search their text and
filter by type. **Options → Clear list** clears just these messages. They disappear when you close the window.

- **Find an entry** with the box and the filters over the list, or select a bar in the chart of days where available.
- **Select an entry** to see its files, where they were and where they are now. **Open folder** and **Copy paths** are
  at the bottom.
- **Undo…** restores renamed and moved files, and deleted ones while they are in the Recycle Bin. Items that could not
  be restored can be tried again later. Permanently deleted and replaced files cannot be restored.
- **Options → Export this list to CSV…** saves the entries shown. **How much is kept…** opens the limits in **Settings
  → History and data**.

## Settings

Changes in Settings are saved at once. To find one, type in **Filter settings** or press **Ctrl+F**. Everyday words
work too, so "night mode" finds **Light or dark**.

- **General:** the language, the regional format for dates and numbers, the page to start with,
  tasks, the system tray, [disk space alerts](#disk-space-alerts) and updates. **Restore default settings** puts all of it
  back and keeps your scans, history and saved places. It also turns off copying in File Explorer and **Track changes while
  SpaceTide is closed**, and says so first.
- **Keyboard:** the set of [keys](#keys), with a picture of the ones for every day.
- **File Explorer:** everything SpaceTide does there, see [Copy or move from File
  Explorer](#copy-or-move-from-file-explorer) and [Scan from File Explorer](#scan-from-file-explorer).
- **Copy / Move:** how copies are checked, and how many files are copied at once.
- **Theme:** 16 dark and 12 light themes, **Classic** and **Classic dark** with thin lines and tight rows, or **Same as
  Windows** to follow it. In **Change this theme**, use **+** to add an accent or selection color. Right-click a
  custom color or press **Delete** to remove it. Each row keeps up to eight custom colors.
  **Save preset…** saves the light and dark themes, mode, accent, selection, buttons, corners and color-blind setting.
  Choose it again under **My presets**. **Delete preset…** removes the saved name and leaves your current look in place.
  **Use the theme’s own** returns the colors and shapes to the built-in theme. Resetting Settings keeps saved presets
  and color swatches. Icons, folder colors and size bars have their own settings.
- **Text and size:** the size of everything, five fonts, how sharp letters are, and text colors.
- **Layout:** pages at the side, their order, **Simple view** with only the main pages, **Classic layout** for tighter rows in any
  theme, and the memory use at the bottom.
- **Motion:** animations, moving charts, the task icons and nine kinds of progress bars.
- **Sizes and dates:** size on disk or of the files, 1,024 or 1,000, how dates look, and whether you see the full path when
  you point at a file or folder.
- **Charts:** the colors of the charts on every page. They follow the theme until you choose others.
- **Disk usage:** the [filters](#ways-to-look-at-a-folder) and what its list and charts show.
- **File manager:** see [Many folders side by side](#many-folders-side-by-side).
- **Disk changes:** which chart [Disk changes](#changes-over-time) opens with, and what it shows.
- **Scanning**, **Ignore list**, **Scheduled scans** and **History and data:** how drives are read, what is left out,
  when SpaceTide scans automatically, and what it keeps on this PC.

**Languages.** SpaceTide uses the language of Windows, or the one you picked when you installed it. Choose another one
under **Display language** and restart SpaceTide to apply it. Arabic, Hebrew, Persian and Urdu are laid out from right to
left. The translations are in preview.

**Updates.** In **Settings → General → Updates**, choose **Check now** to see if a newer version is available.
**Check automatically** checks at startup and once a day while the app is minimized or in the system tray.
An **Update** button appears in the title bar when the window is active and idle, and its card opens automatically. Press
**Esc** or click beside the card to close it. The button opens it again. Choose **Not now** to put it
away until the next start, **Skip this version** to wait for a later release, or **Don’t show again** to turn off
automatic checks. You can still check manually. **Show again** in Settings clears a skipped version.

**Download and install** checks the installer before starting it. If you switch away during the download,
choose **Install now** when you return. Your settings and scans stay in place. Portable copies and full copies
without a license key offer **Open download page**. Copies built from source never check for updates.

If the shop reports that update access has been revoked, you can keep using your installed version.
Automatic notices pause for that purchase. After access is restored, choose **Check now** and then
**Download and install**. Once SpaceTide verifies the download, it follows your automatic update setting again.

### Scheduled scans

Scheduled scans keep a record of all the changes on your drives over time. Each one adds what is new, grew, shrank or was
deleted to [Disk changes](#changes-over-time), where you can look back to any date.

![Scheduled scans, the record they keep and the next three times](screenshots/schedule.png)

1. In **Settings → Scheduled scans**, choose **Interval**, **Daily**, **Weekly** or **Monthly**. A scan every day shows
   which day something changed, and one every hour shows the hour.
2. Under **Locations to check**, choose **Automatic** for your groups and the location you opened last, **All drives**, or
   **Selected locations** to check off the drives, folders and groups you want. **Choose drives and folders…** adds
   others, and **New group…** puts several drives and folders together under a name. Each says when its next scan is.
3. Turn on **Keep running in the system tray**, so the scans run with the window closed, and **Start in the tray at
   sign-in**, so they continue after a restart.

Scans of different drives run at the same time. One that needs a drive another scan is reading waits for it. While a scan
runs, a green ring turns in SpaceTide's icon by the clock, and its taskbar button has a green dot. **Settings → General →
Show scans on the icon** turns that off.

A scan missed while the PC was off or SpaceTide was closed runs once, about a minute after SpaceTide starts. A drive that
was scanned on its own is up to date in **This PC** too, without another scan. After a scan, SpaceTide can also tell you
that a drive [fills up quickly](#disk-space-alerts) (full version).

### Disk space alerts

SpaceTide tells you before a drive is full (full version). When a drive has less free space than your limit, a card comes
up by the clock, over whatever you have open. It stays until you close it, and you can go on typing meanwhile.

- **See what fills D:** opens the drive in **Disk usage**, and **Free up space** opens **Cleanup**.
- **Don’t show again for D:**, at the bottom left, ends the alerts for that drive.
- **Settings**, at the bottom right, opens the choices below.

The card comes once for a drive, and once more when less than a quarter of your limit is left. When there is room again,
it starts over. It waits while a film, a game or a presentation fills the screen, and it goes by itself when you have
made room. SpaceTide has to run for it, with its window open, minimized or closed to the
[system tray](#the-window). To be told at any time, turn on **Keep running in the system tray** and **Start in the tray at
sign-in**.

Choose how it works in **Settings → General → Disk space alerts**:

- **Show alerts** turns all of them on or off.
- **Low space warning** is the limit: 5 to 20 percent of the drive, or 10 to 100 GB. It starts with 10 percent. On a small
  drive, a size counts for at most a fifth of it.
- **When a drive fills up quickly** tells you after a [scheduled scan](#scheduled-scans) that a drive grew by 1 to 100 GB
  since the scan before.
- **Drives to watch** has a box for each drive. The disks of your PC are checked at first. Check a USB stick or a memory
  card to watch it too.
- **Example** shows you the card.

### Portable preferences

The portable copy keeps its look and habits in `SpaceTide.preferences.ini` beside `SpaceTide.exe`: language, themes,
charts, layout, units and your Rename presets. To update it or take it to another PC, close SpaceTide, extract the new
ZIP and put that file beside the new `SpaceTide.exe`. Look at your preset names and rules before you share the file.
Rules with paths stay on the PC.

Scans, history, Undo records, schedules and the settings for safe copying stay in `%LOCALAPPDATA%\SpaceTide` on each
PC. Copying in File Explorer is never turned on by a preferences file.

**Settings → History and data → Stored on this PC** can do more:

- **Portable preferences** exports the file to a folder, or imports one, also the `Data\settings.ini` of an older copy.
  Restart SpaceTide afterwards.
- **Import scan history** adds scans from an older `Data` folder. Use it only if they were made on this PC, as the same
  drive letter can be another drive elsewhere.

## Keys

**F1** shows all keys and commands, and you can type there to find one. **Settings → Keyboard** has three sets:
**Windows**, **Commander** for people used to two-pane file managers, and **Vim**. Press **Alt** alone for a letter on
every button. **Function keys at the bottom** shows a row of them to click. These are the most used keys of the Windows
set:

| Key | What it does |
|---|---|
| **Alt+1** to **Alt+9** | Go to a page |
| **Ctrl+Tab**, **Ctrl+Shift+Tab** | The next page, the one before |
| **Alt+Left**, **Alt+Right** | Back, forward |
| **Alt+Up** or **Backspace** | Up one folder |
| **Ctrl+L** | Choose the place to look at |
| **Ctrl+F** | Search or filter this page |
| **Ctrl+Shift+F** | Search all files and folders, in Disk usage or in the panel of File manager |
| **Alt+F**, **Alt+M**, **Alt+V** | The menus Filters, Options and View |
| **Alt+G** | The guide of the page |
| **F5**, **Ctrl+F5** | Refresh, full scan of the open folder |
| **F6**, **Shift+F6** | The next part of the page, the one before |
| **Enter** | Open the file or folder |
| **Ctrl+Enter** | The main button of the page |
| **F2** | Rename |
| **Ctrl+C**, **Ctrl+X**, **Ctrl+V** | Copy, cut and paste files. **Ctrl+V** also goes to a copied path |
| **Ctrl+Shift+C** | Copy the path of what is selected, or of the open folder |
| **Ctrl+M**, **Ctrl+Del** | Add to Copy / Move, add to Delete |
| **Del**, **Shift+Del** | Move to the Recycle Bin, delete permanently. In a list you filled yourself, **Del** takes rows off it |
| **Ctrl+Z** | Undo |
| **Ctrl+O** | Add files or folders |
| **Ctrl+G** | Show in Disk usage |
| **Ctrl+Shift+E**, **Ctrl+T** | Open in File Explorer, PowerShell here |
| **Alt+Enter** | Properties |
| **Ctrl+D**, **Ctrl+1** to **Ctrl+9** | Pin the folder, open a pinned one |
| **C**, **Shift+C**, **Alt+P** | The next chart, the one before, show or hide the chart |
| **F11** | The chart in full screen |
| **Ctrl+J** | Tasks |
| **Ctrl+H**, **Ctrl+Shift+H** | Scan history, Action log |
| **Ctrl+B** | Pages at the side |
| **Ctrl++**, **Ctrl+-**, **Ctrl+0** | Larger, smaller, normal size |
| **Ctrl+,** | Settings |

In a list, type the first letters of a name to go to it.

## Safety

- Nothing is deleted without a question that shows what will be deleted and how much.
- Windows, Program Files and profile folders such as Documents, Desktop and Pictures are protected, and so are the
  folders they are in. In Disk usage, **System** after a name marks them.
- Links to other folders (junctions and symbolic links) are never followed.
- Duplicates always keeps one copy, and compares every other one with it right before it goes. In Google Drive it compares
  the checksums, so that nothing is downloaded.
- Recover only reads the drive it searches. Restoring from the Recycle Bin never replaces what is there now.
- Files inside a Linux distro (WSL) are never changed from here, and its disk file cannot be deleted.
- Drive health only reads. A speed test writes one file and removes it.

[How it works](how-it-works.md) explains the rest.

## Command line

Both editions can open a folder or drive from its path. The commands below that start with `--` require the
paid edition or a build from source. Use `SpaceTide.exe --help` to list the commands.

```
SpaceTide.exe D:\                       open the app and scan a folder or drive
SpaceTide.exe --largest C:\ --top 20    list the 20 largest files below a folder
SpaceTide.exe --find "*.mp4 size:>1gb" D:\           what Search finds, as a table (--csv found.csv: all of it, as a file)
SpaceTide.exe --export folders.csv D:\                every folder with its sizes, as a CSV file (--files: every file)
SpaceTide.exe --drives                  drive health, temperature and connection (add --wake to include sleeping drives)
SpaceTide.exe --speed-test D:           how fast a drive reads and writes (a test file of its own, removed after)
```

`--find` and `--export` scan first, then answer from that scan. CSV files use UTF-8 and give sizes in bytes.
`--largest` ranks files by length. Add `--on-disk` to rank by the space they use, or `--skip-hidden` to leave out
hidden files. Pipe the output (`| more`) so the prompt waits for it.
