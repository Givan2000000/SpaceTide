# Using SpaceTide

Start on **Overview** and scan a drive or folder. Then open **Explore** to see what takes up the space, or type in its
search box to find a file by name. The pictures in this guide show made-up data.

## The window

- **Pages.** Each page is a tab in the title row: **Overview**, **Explore**, **Largest files**, **File types**,
  **Changes** and **Rename**. **Copy / Move**, **Delete**, **Cleanup**, **Duplicates**, **Apps & games**, **Recover**
  and **Drive health** follow where there is room. The rest wait in the menu **More tools**.
- **Fewer or more pages.** Turn off **View → Show all tools** to keep only Overview, Explore and Rename in the row.
  **Ctrl+B** or **View → Pages at the side** lists the pages at the side instead. Drag the edge of that list to make it
  wider.
- **Where you are.** The row under the title has **Back**, **Forward**, **Up** and **Refresh**, then the place you look
  at. Click its name for the folders above, your pinned folders, your drives, the folders you scanned and **Choose
  drives and folders…**. Click a folder in the path to go there. While you are inside a drive or folder, a blue button
  after the path, such as **Show all of This PC**, goes back to everything.
- **Page actions.** Start a search in the center of an empty page. Right-click an item in a list or chart for
  its actions. Blue buttons start tasks such as copying or searching. Red buttons are for removing items,
  including moving them to the Recycle Bin.
- **View** holds what goes for all pages: **Colors and theme…**, **Size bars**, **Units**, **Zoom**, the pages at the
  side and **Arrange layout**. What belongs to one list is in the menus over that list.
- **Tasks.** Scans, copies and other tasks go on while you use other pages. The status line at the bottom of the window
  shows the running one with **Pause** and **Stop**. **Tasks** there opens the list of all of them. **At once** says
  how many may run side by side: **Auto**, or 1 to 4. Drag a waiting task to another place, or right-click it for
  **Start now**, **Do next** and **Remove from queue**. The list stays open until you close it. **Dock at bottom** makes
  it a part of the window, under the page.
- **Loading.** While a page reads something, a thin blue bar moves along its top edge.
- **Progress cards** can be put away into the status line. The task goes on, and a click on it there brings the card
  back. A click on the dimmed window around a card or dialog closes it or puts it away.
- **The status line** also says what is scanned and how long the scan took. Click the time to see how long each drive
  took. **Scan history** and **Action log** open over the page. See [Action log and Scan
  history](#action-log-and-scan-history).
- **Closing the window.** If tasks are not finished, SpaceTide lists them and asks. **Keep in tray** closes the window
  and lets them finish. **Stop all and exit** ends them, and what is done so far stays.
- **Administrator rights.** Without them, a line at the top offers **Restart as administrator** and **Always start as
  administrator**. Fast scan and the search for deleted files need them. The **×** closes the line and asks whether to
  show it at the next start. **Settings → General → Fast scan reminder** changes that later.

Drag a divider to give a part of the page more room, or focus it and use the arrow keys. Double-click it for the usual
size. The **×** over a part closes it, and a narrow button at the edge brings it back.

**View → Arrange layout** lets you move the parts of a page. Drag a part, or focus it and use the arrow keys. **Done**
or **Esc** ends it, and **Reset layout** puts everything back.

## What it does

- [Scans drives and folders](#scan-drives-and-folders) and shows what fills them, in lists and [15
  charts](#ways-to-look-at-a-folder).
- [Finds any file by name](#find-any-file-instantly) as you type.
- [Renames](#rename-files-and-folders), [copies, moves and sorts](#copy-and-move-files) and [deletes](#delete-files)
  many files at once, with a preview.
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
  rights. Standard scan goes from folder to folder and is slower. Each drive says which one it gets and why.
- **Browse during a scan.** Open folders while the scan runs. A standard scan reads the folder you open first. After
  using other pages, **Browse scan** takes you back.
- **Refresh.** In Explore, **F5** or **Ctrl+F5** scans the current location again, including changes made
  by other apps. On a tool page **F5** refreshes that tool's list.
- **Changing drives in Explore.** When you add or remove drives, SpaceTide keeps scanning the drives still
  selected and stops reading drives you removed. When you add locations to a finished scan, SpaceTide can reuse
  results for the same drives and folders. Scans of separate locations can keep running under **Tasks**.
- **After a file operation.** SpaceTide lists the folders it changed and updates the totals above them.
  For example, moving a file between drives updates its old and new folders. New folders are read with their
  contents. If SpaceTide can't safely reuse a scan, it may need to read the affected location again.
- **Recent scan groups** lists the drives and folders you scanned together, with **Open results**, **Scan again** and
  **Edit…**.
- **USB drives.** Plug one in and its tile appears. Choose **Eject…** there when you are done.
- **Linux (WSL).** Each distro has a tile with the size of its disk file on your Windows drive. **Scan** starts the
  distro if it is not running and reads its files. Nothing else starts one, and nothing in it is changed.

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

Turn on **SpaceTide… in the right-click menu** in **Settings → General → File Explorer**. Then right-click a file,
folder, drive or the empty space in a folder and choose **SpaceTide…**. On Windows 11 it is under **Show more
options**. A folder or drive opens in Explore. For a file, Explore opens its folder with the file selected.

Turn the same setting off to remove the command. If old commands stay behind, choose **Remove** beside **Remove
remaining scan commands**. If another copy of SpaceTide owns the command, the row names it and offers **Use this
copy**.

You can also drop files and folders from File Explorer on the window. Dropped on Overview or Explore, they are shown
there. Dropped on Rename, Copy / Move or Delete, they are added to the list. Hold them over one of these tabs and its
page opens.

## Lists and filters

All lists work the same way.

- **The box over a list** finds rows by name. Patterns such as `*.mp4` work in it too. The box of Explore is different:
  it searches [every file in the scan](#find-any-file-instantly).
- **Filters** narrow the list by size, date, kind and more. Each filter in use stands over the list. Click its **×** to
  take it off, or **Show all** to clear them.
- **Columns** chooses the columns and the order. Click a column's name to sort by it, and click again to turn the
  order around. [In Explore](#ways-to-look-at-a-folder), each location opens with your default sorting. Drag the name
  to move the column, and drag its right edge to resize it. Double-click the edge for the automatic width. **Reset
  columns** brings the usual ones back.
- **Options** holds what else the page can do. In a narrow window it also takes in the menus that have no room.
- **The figures beside a list** sum it up, and the map shows where the items are. Turn them off with **Options → Large
  numbers and a map beside the list**.
- **Size bars** show how much each row takes. **View → Size bars** draws them behind the row, as a line below, striped
  or in a column of their own, for all lists. They are colored **By kind** of file, **By size**, **By age** from red
  for today to violet for long ago, **By folder level** or all in the **Accent color**.
- **The line at the bottom of a page** shows details of your selection. When you zoom in Explore, the chart path
  appears here too.
- **Select several** with **Ctrl**+click, **Shift**+click or **Ctrl+A**. **Right-click** them for everything you can do
  with them.

The right-click menu opens files, copies them or their paths, opens **PowerShell here**, renames, deletes and shows
[permissions](#inspect-ntfs-permissions). Under **Tools**, send items to Rename, Copy / Move or Delete, or add a
folder to Duplicates or Recover. **Add to Rename…** opens the picker with the folder already on the right. Choose
whether to include the folder, its contents or both. **Tools** also offers large files and NTFS compression. **File Explorer menu…** has the commands of your other
programs.

**Pinned folders.** Right-click a folder or drive and choose **Pin folder** or **Pin drive**, or press **Ctrl+D**.
Click a pin above the folder list to expand it in Explore, or double-click it to show only that folder or drive.
**Ctrl+1** to **Ctrl+9** open the first nine. Right-click a pin to unpin it, change its order or choose **Show only
this folder** or **Show only this drive**. If you hide them, **Options → Pinned folders** in Explore shows them again.

**Ignore list.** Right-click items and choose **Add to ignore list** to leave them out of every page. A button in the
status line says how much is left out and opens the list, which is also in **Settings → Ignore list**. Ignoring never
deletes anything, and taking an item off the list shows it again without a new scan. Copy skips ignored items. A folder
that holds some cannot be moved, renamed or deleted as a whole: pick the other items in it.

<a id="twelve-ways-to-look-at-a-folder"></a>

## Ways to look at a folder

![Explore: the folder list at the left, a chart of the same folder at the right](screenshots/explore.png)

**Explore**, **Largest files**, **File types** and **Changes** share the location under the title. It is the first
row of the Explore list. For example, with `D:\Photos` at the top, the list starts with Photos expanded. Searching
and switching between these pages keeps that location.

**The folder list.** Click a folder to open it, and again to close it. Zooming in a chart opens folders in the list
and shows the chart path below. Zooming out stops at the location you chose. To make a drive or folder the new
top row, right-click it in the list, a chart or your pins and choose **Show only this folder** or **Show only this
drive**. A double click on a pin does the same. Use **Up** or the path under the title to see the folders above it.

**Sorting.** Each drive or folder you open starts with the largest items first. **Settings → Explore → Default sorting
for Explore** starts with **Size**, **Name**, **Files** or **Last change** instead, and that column is then always
shown. Turn on **Maintain sorting in Explore** to keep the sorting you chose while you go from place to place, and the
next time you start SpaceTide.

The menus over the list include these controls.

- **Measure** switches between **Size**, **Size on disk**, **File count**, **% of location** and **% of folder**.
  **% of location** also shows percentages instead of sizes on the charts.
- **Expand** opens all folders down to a level, or collapses them.
- **Filters** hides small files, files by last change, hidden and system items, empty folders and more. **Name…** opens
  the rest in **Settings → Explore**, where you can leave out folders and files by name, such as `node_modules` or
  `*.tmp`. A right-click and **Hide in Explore** leaves out the folder, its name or the kind of file. **Pause filters**
  shows everything for now. These filters change the list, its totals and the charts, and nothing on other pages or in
  a search.
- **Options** shows or hides **Folders**, **Charts** and **Pinned folders**, runs a full scan and has **Export** and
  **Move and sort files…**.

You can work with the files as in File Explorer: **Ctrl+C**, **Ctrl+X** and **Ctrl+V** copy, cut and paste, and you can
drag files out of the list or drop them on a folder in it. Dropped files are moved on the same drive and copied to
another one. Hold **Ctrl** to copy or **Shift** to move. Moving something inside the list asks first.

### Charts

![Three charts of the same folder: Sunburst above Treemap and Folder map](screenshots/explore-charts.png)

Four chart buttons stand over the chart. **All 15 charts** has the rest and **Arrange chart shortcuts…**, where the
first four become the buttons. **C** and **Shift+C** go through the charts in that order.

- **Look around.** Click a folder to open it. The wheel opens the folder under the pointer and goes back up. In the
  treemap a click selects, and a double-click or the wheel zooms in. **Zoom out** moves up one level. A middle-click resets
  the zoom. The arrow keys move through a chart, **Enter** opens, and **+** and **−** zoom.
- **Color by** colors a chart by kind of file, by extension, by folder or by **Activity**, which shows what changed
  lately.
- **Several charts.** The button with the plus adds a chart, up to four. Each has its own type and colors, so you can
  see the same folder by kind and by age. Drag the line between two charts to give one more room.
- **The menu ⋯** of a chart has its labels, the number of **Levels**, free space, the legend, the **Chart position**
  beside or above the folders, and **Hide folder list and navigation**.
- **Full screen** or **F11** shows one chart alone. **Esc** goes back.
- **Colors and details.** **Settings → Charts → Customize a chart** has 15 color sets for each chart, your own colors,
  and the lighting, grid and tile height of the treemap. The first set, **Default**, has the colors the chart comes
  with. **Save preset…** keeps your colors for all charts.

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
Treemap and Folder map can also show the free space, and the used space no file accounts for. **Treemap options** in
the right-click menu has **Use classic treemap**, a shaded map with a color for each extension.

### Save a chart or a list

- **Options → Export** in Explore saves a chart as a picture or copies it. A right-click on the chart does too.
- **Export current view to CSV…** saves the open folder with everything in it, as the filters show it. **Export full
  scan to CSV…** saves every file and folder of the scan. Overview has it too.
- **All matches → Export current view to CSV…** in a search and on Largest files saves everything that was found.

Sizes in these files are in bytes.

## Find any file, instantly

![Search: every file and folder on the drive by name, as you type](screenshots/search.png)

Type in the search box of Explore. **Ctrl+Shift+F** goes there from any page. It finds every file and folder of the
scan as you type, and there is no index to wait for. Press **F5** first to include files made since the scan.

The results take the place of the folder list, and every chart shows just what was found: its sizes add up to the
**On disk** figure over the charts. Clear the box to see everything again. **Folders** over the results brings the
folder list back. An empty box offers your recent searches, and filters by kind, size and last
change to click.

**Guide** in the box opens the **Search guide** beside the page. Click **Use** at an example to try it. Separate words
and filters with spaces to require all of them:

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
  | `video:`, `audio:`, `pic:`, `doc:`, `zip:`, `exe:`, `code:` | by kind |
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

Right-click a result and choose **Show in folders** to see it among its neighbors. **All matches** lets you rename,
move or export everything the search found.

### Largest files and File types

![Largest files: videos that have not changed for a year](screenshots/largest-files.png)

**Largest files** lists the biggest files of the scan. Its box takes the same filters as the search, such as
`date:2024-01..2024-06`. **Kind** and **Last change** under **Filters** are there to click. The figures show how much
the list takes, its largest file and the year most of it comes from. **Everything else** adds the rest of the drive to
the map. **All matches** beside **Color by** acts on the whole list. If you close the map, the menu moves above
the list. Right-click a row to act on the selected files.

**File types** shows how much space each kind of file takes, or with **By extension** each extension. Double-click one
to see its files in Largest files.

## Inspect NTFS permissions

Right-click a file or folder in any list or chart and choose **Inspect NTFS permissions**. You see its owner and who
may do what with it. **Explicit** and **Inherited** show only the rules set there or taken over from a folder above.
**Copy SDDL** copies the security descriptor of Windows.

![SpaceTide permission report showing a selected folder’s owner, inherited permissions and explicit allow and deny rules](screenshots/permission-report.png)

**Permission report…** in the inspector covers the folder, what is directly in it, **All folders** or **All files and
folders**. For several items, right-click them and choose **Permission report for selected items…**. **Filter by
account** and **Filter by owner** take a name or a SID. **Filters** has allow or deny, the rights, inheritance and
items that could not be read. **Export report…** saves the rules shown to Excel, CSV, HTML or text. For SIDs only, turn
off **Names in permission reports** in **Settings → Scanning**.

## Pick files and folders

**Rename**, **Copy / Move** and **Delete** work on a list you fill yourself. Drop files on the page, paste them with
**Ctrl+V**, right-click them on another page and look under **Tools**, or choose **Add files or folders…**. That opens
one list to pick from:

- **Check what you want.** Your checks stay while you open other folders, search and sort. Double-click a folder to
  open it, and go up with **Alt+Up** or the path over the list. **Choose locations…** changes which drives and
  folders you can search. It keeps your checks. **Add this folder** takes the open folder itself.
- **Search.** The box searches the open folder and everything below it. **Show** and **Size** beside it narrow the
  list, and **Add all matching** takes all matches at once. Where there is no scan yet, **Scan now** reads the folders
  inside. **Refresh scan** looks for changes, and **Stop scan** keeps what is done.
- **A checkmark without a box** means the item is already on the page, either on its own or inside a listed folder.
  The picker shows the page’s list separately on the right. To remove an existing item, go back to the page.
- **Items to add** shows only your new choices and what each item adds. You can drop or paste items
  there. **×** takes one off, and **Clear** starts over. The button at the bottom says how many items it adds. If you
  close the dialog with items checked, it asks first.
- **Protected items**, such as Windows itself, cannot be picked for a rename or delete, and a line under them says why.

In the list, select rows and press **Del** or choose **Remove from list** to take them off. **Clear list** empties it.
Nothing on the disk changes. Only what the box and the filters leave in the list is worked on, or only the rows you
select. **F5** refreshes the sizes and marks what is gone. For a large folder it uses the scan of its drive and
reads only what changed since. SpaceTide never adds anything to these lists by itself.

<a id="rename-many-files"></a>

## Rename files and folders

![Rename: rules turn camera names into dated ones, with what goes struck out and what comes marked](screenshots/rename.png)

**Rename** shows every new name before anything changes. Add files and folders, then add rules or a preset at the
right. Each rule works on what the one above it made. The list shows each old and new name, with what goes struck out
and what comes marked.

- **What of a folder is renamed.** Choose **The folder itself**, **Files inside**, **Folders inside**, or several of
  them. **Include subfolders** goes to every depth. You can change it later at the folder's row in the list. Files you
  picked one by one are always in. To name a drive, right-click it in Explore or on Overview and choose **Rename
  drive…**.
- **Rules.** **Add a rule** has **Replace**, **Add text**, **Remove**, **Number**, **Date**, **Letter case**,
  **Extension**, **Tidy up** and **Build whole name**. Click a rule to open it, drag it to another place, or clear its
  check box to leave it out. **Clear rules** removes all of them and keeps the list.
- **Presets** are ready-made rules, sorted into **Dates and numbering**, **Photos and videos**, **Music tags**, **Name
  cleanup** and **Extensions**. **Save preset…** keeps your own rules under **My presets**. Rules on their own are also
  under **Add a rule → My rules**.
- **Guide** opens the **Rename guide** with examples to click.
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
  twice. **Back to the list** shows the new names with your rules turned off.
- **Undo** below the list brings the old names back. Later, choose **Options → Undo earlier runs…**. If a name is taken
  in the meantime, SpaceTide leaves that item alone and lists it. Free the name and choose **Undo** again.

How it is this fast is in [How it works](how-it-works.md#renaming-many-files-fast).

### Undo a move

If files went to the wrong folder, open **Action log** in the status line. Find the run by its time and place, choose
**Undo…** and confirm. **Open folder** lets you look at the files first. **Ctrl+Z** in File Explorer cannot undo what
SpaceTide moved, and may undo something you did earlier instead.

- **What it needs.** SpaceTide keeps an Undo record for moves on NTFS drives in your PC, also for files you cut and
  paste in File Explorer. Renamed and sorted files can be undone on USB sticks too. **Keep Undo history for moves** in
  **Settings → History and data** turns that off. **Undo history** there says how many records to keep.
- **What it checks.** Each item must still be the one that was moved. SpaceTide leaves out what changed, what another
  program has open, and names that are taken. Fix that and choose **Undo…** again for the rest. A folder that was moved
  as a whole goes back as a whole, or stays where it is if its contents changed.
- **Between drives**, SpaceTide copies the files back, checks them and only then removes the moved ones. Empty folders
  can stay behind.
- **What it cannot undo.** Copies, files that were replaced, and moves without a record. A **System paste** belongs to
  Windows or the other program that did it.

## Copy and move files

![Copy / Move: the list, what goes where, and the folders at the destination](screenshots/copy-move.png)

Add files or folders, choose **Copy** or **Move**, and pick the folder they go **To**. It is made if it is not there.
**Browse…** opens the location picker for one destination. Click a drive or folder and check the path at the bottom.
**File Explorer…** lets you make a new folder or pick a network location.

The figures show how much goes, how much is free afterwards and how long it should take. Click through **Destination**
to choose a folder there, or make a new one.

- **If a file is already there**, you can skip it, replace it, replace it only if it is older, or keep both. With
  **Skip it**, running the same copy again adds only what is missing. Before files are replaced, SpaceTide says how
  many and asks.
- **Auto verify** checks every copy by itself: once a transfer has copied its files, it reads them back and compares
  them with the originals. It stays on for the next copies. **Verify all files after copying**, on a copy that runs,
  is for that one only. If a check fails, SpaceTide says so and leaves the files there.
- **Moves between drives** are read back before the originals go. **Verify moves between drives** in **Settings → Copy
  / Move** turns that off. On the same drive a move only changes where the file is listed, so there is no second copy
  to compare.
- **Sort into** puts moved files into folders by kind, by year, or by year and month. **Custom** takes a pattern such
  as `{kind}\{date:yyyy}`. **Sort inside their current folders** makes the folders where the files are, and **Keep
  folder structure** makes the old folders again at the destination. **Review move…** shows where each file will go
  first.
- **Several items.** The progress card lists them. Each can wait with **Pause** or leave this run with **×**, and it
  stays in the list. **Stop** ends the copy without leaving half files behind. What could not be copied stays in the
  list with the reason, and **Retry** tries it again.
- **New transfer** starts another list while one runs. The menu beside it switches between them.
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
asks once, and **Copy and move in File Explorer** in **Settings → Copy / Move** turns it on or off at any time. It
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

**Copy window in File Explorer** and **Progress bar in File Explorer** in **Settings → Copy / Move** choose how it
looks. Only one copy of SpaceTide on a PC can do this. If it is another one, choose **Use this copy** in Settings.
Before you delete a portable copy, turn **Copy and move in File Explorer** off. If you still see **Copy**, **Move** or
**Paste** commands from an older version in the right-click menu, choose **Remove** there.

More in **Settings → Copy / Move**:

- **Hash algorithm** is the way copies are checked. **Auto** picks a fast one for your PC. Duplicates uses it too.
- **Files copied at once** is for one copy. **Auto** chooses by the drives and the files.
- **Verify moves between drives** is on at first. Turning it off can save time, but damage in a copy could then go
  unnoticed after the original is gone.
- **Skip write confirmation for moves** works only while moves are not verified. The original is then removed before
  the drive has confirmed the copy. **A crash or power cut can leave you without the file**, so use it only with a
  backup.
- **Review before pasting** shows the destination and options first when another file manager starts the paste.

## Delete files

![Delete: the list, how much goes, and where the items are](screenshots/delete.png)

Add files or folders, choose a **Method** and review the list. The button names what will happen, and a question shows
the paths once more before anything goes. The map highlights the selected rows, or the whole list if you select
none. When you zoom out too far to see any highlights, the map shows its usual colors so you can keep picking
files. Uncheck **Everything else** to give the highlighted items the whole map. Click another file to add it.

- **Recycle Bin** is the usual method. **Undo** brings the items back until you empty the bin, and the space is free
  only then. If Windows cannot take something into the bin, because the drive has none or the item is too large for it,
  SpaceTide leaves it where it is and asks whether to delete it permanently.
- **Delete permanently** skips the bin. This cannot be undone.
- **Overwrite** methods write over a file before deleting it: **Overwrite with zeros**, **Overwrite with random data**
  and several more, with 1 to 35 **Passes**. This is for hard disks. An SSD can keep older copies of a file whatever
  you write, and the question says so.
- **Files in use** stay, with the reason, and the rest goes on. Close the program and choose **Retry**. A folder
  deleted permanently can be gone in part.

In Explore and the other lists, **Del** and **Shift+Del** delete right there, with the same questions.

## Find duplicates

![Duplicates: each set of equal files with the copy that stays](screenshots/duplicates.png)

**Duplicates** has its own **Choose locations** button. Choose where to look here, or right-click a folder in
Explore and choose **Tools → Add to Duplicates…**. You can add another folder the same way. Click **Find
duplicates** to start. You can search again from the bottom of
the results. Files are compared by what is in them, and
their names do not matter. Nothing is marked at first, and one copy of each set always stays.

- **Mark extra copies** marks them for you and keeps the newest, the oldest, the one with the shortest path, the one on
  the fastest drive or the ones in a folder. You can do it for all sets, the chosen ones or those shown. **Keep**
  beside a set decides for that set alone. Program files are only marked by hand, as an app may need each of them.
- **Delete copies** compares each marked copy once more with the one that stays, then moves it to the Recycle Bin or
  deletes it for good.
- **Replace with hard links…** keeps every path but stores the file once. A change through one path then shows in all
  of them. It works for copies on the same drive. For the others, you choose whether they stay, go to the Recycle Bin
  or become symbolic links. There is no Undo for links.
- **Smallest file** leaves out small files. **Options** has **Skip system folders** and **Use existing scan**, which
  starts sooner but can miss files newer than the scan.
- **Folders** lists folders that hold the same files. **Alike** is how much of them is the same, by size. **Compare 2
  folders** shows two of them side by side: what is the same, what changed and what only one has. From there you can
  copy missing files over or add the same ones to Delete. **Check contents** also reads the small files that were
  compared only by name, size and last change.

## Clean up

![Cleanup: what can go, sorted by Windows, browsers, apps and developers](screenshots/cleanup.png)

**Cleanup** measures what Windows, your browsers, your apps and developer tools leave behind. **Mark suggested** marks
what they make again by themselves. Everything else you mark yourself. Click a row to read what it is. The figures show
how much room you get, and the map shows what can go.

- **Clean marked items…** first shows **What goes**, where you can leave out single folders. Everything is deleted
  permanently, not moved to the Recycle Bin.
- **Temporary files** go only if they were made and last changed at least 24 hours ago. **Choose folders…** picks
  single Temp folders. Look first if a program may still need something there.
- **Project build folders** such as `node_modules` are found in a scan or in a folder you choose. They go with
  everything in them, and your build tools make them again.
- **Running apps** are skipped, and files in use stay.
- **With Windows' own tools** lists large items that only Windows can clean, with a button for the tool.

While SpaceTide deletes, the map is washed clean. **Settings → Motion → Cleanup** turns that off.

## Apps and games

![Apps & games: installed apps with their size and last change](screenshots/apps-and-games.png)

**Apps & games** lists installed apps, games from Steam, Epic, Battle.net, GOG and other launchers, and Microsoft Store
apps, with the space they really take. The map shows where they are. **Uninstall…** starts the app's own uninstaller or
its launcher. Afterwards SpaceTide shows what is left on the PC, and you can add it to Delete. A note says where saved
games may be. The list notices when something is uninstalled elsewhere.

## Recover deleted files

![Recover: deleted files, each one checked before it is called complete](screenshots/recover.png)

**Recover** brings back what was deleted by mistake. It writes nothing to the drive it looks at. **Until you have your
file back, save nothing on that drive**, or its space may be used for something else.

- **Recycle Bin** lists items automatically when you choose a drive or folder. This only checks the bin. Restored
  items go back to where they were. If the name is taken, you can keep both or leave the item in the bin.
- To find files that skipped the bin or were emptied from it, choose **Look for deleted files** in the center
  of the empty list or at the bottom when Recycle Bin items are shown.
  This searches the selected locations using the drive's file records and needs administrator rights. Results
  appear under **Permanently deleted**. **Drives searched** shows how far each drive is.
- **Restore points.** Where Windows made restore points, SpaceTide looks in them for earlier copies. The list says from
  which day a copy is.
- **Search free space** reads the unused part of a drive for files that lost their name. They come back without their
  old names and folders, but with what they say about themselves, such as the date and camera of a photo. This takes as
  long as reading that space, and you can stop it.

![Where to look for deleted files](screenshots/recover-locations.png)

Every file is read and checked before the list says how it is:

| In the list | What it means |
|---|---|
| **Complete** | Read in full, and the check built into the file is right. |
| **Looks complete** | Read in full, and it looks fine. This kind of file has no check for everything, so small damage can go unnoticed. |
| **Partial** | Part of it is gone. Select it to see what is left, for a photo as a picture. |
| **Could not verify** | There is data, but nothing that proves it belongs to this file. |
| **In a restore point** | The whole file is in a restore point, as it was when it was deleted. |
| **Version from** a day | The file as it was on that day. Later changes are missing. |
| **Erased**, **Overwritten**, **Name only** | The data is gone. |

Select a checked file to see what is there of it. A picture is shown as it will be saved, and what is gone of it stays
gray. A text shows its first lines. A Word, Excel, PowerPoint or OpenDocument file and a ZIP archive are drawn as a map
of their parts, such as slides, sheets and pictures, with the missing ones framed. Point at a slide or a sheet to read
its first words. Any other file is a map of squares that shows where data is missing. If checks are paused, choose
**Check now** to check just that file.

Choose **Open**, double-click a document, picture, video or sound, or press **Enter**, to open it in its usual program
before you restore it. The program gets a temporary, read-only copy. SpaceTide never puts that copy on a drive you are
searching, and deletes it when you start another search or close SpaceTide. Restore the file to keep it. A file you
already restored opens where you saved it.

**Preview** shows the picture or the map of parts larger inside SpaceTide. Press **Esc** to close it. A double-click
does the same for other kinds of files and when no other drive has room for a copy. A complete file without a preview
then opens the restore dialog for that file alone.

Below **Permanently deleted**, **Mark all complete files** marks the complete files that match your filters.
**Clear marks** unchecks everything in the list, including hidden rows. **Clear list** discards the search results
and keeps your chosen locations. It leaves files on disk and in the Recycle Bin alone.

Mark the files you want and choose **Restore** at the bottom. They always go to another drive, and SpaceTide shows
which ones have room. Each copy is read back. Only complete files go straight into the folder you pick. **Save partial
files…** puts what is left of the others into a folder named "Not complete", with a note about what is missing. Files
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
was written, how it is connected and what else it reports. No administrator rights are needed.

- **Health** says **Good**, **Keep an eye on it** or **Back it up now**, going by what the drive itself reports. A
  drive that is or was too hot says **Running hot** or **Ran hot**. Most USB drives and memory cards report nothing,
  and say **Not reported**.
- **What would help** has advice in plain words, such as better cooling, more free space or a faster slot, with a
  button for the page or Windows tool that does it.
- **Test speed…** reads and writes a file of its own, and removes it afterwards. The result stands beside the last one.
  Do not test a drive you still want to get deleted files back from.
- **Enable faster rescans…** lets Windows keep track of changed files on an NTFS drive, so a refresh reads only those.
  It says how much space that takes and asks first.
- **SMART attributes** lists every value a SATA drive reports.
- **A resting hard disk** is left alone. **Wake drive** reads it.

How each kind of drive is read is in [How it works](how-it-works.md#drive-health-and-speed).

## Changes over time

![Changes: the size over time, what grew and what shrank](screenshots/changes.png)

**Changes** compares two scans and shows which folders grew and which shrank. It needs at least two scans, with
**Record every scan** on in **Settings → History and data**.

- **From** and **To** choose the two scans, such as **7 days ago**, **First scan** or **Pick a scan…**. The arrows go
  one scan back or forward. In the chart you can also click a dot or drag the markers.
- **The chart** has a dot for each scan. Show a day, a week, a month, a year or **All**, and choose **Layers**, **One
  line** or **Change in each scan**. Right-click a dot to compare from it or to delete that scan.
- **What changed** lists the folders where something changed. **Grew** and **Shrank** show only one direction. Small
  changes are left out, and a line under the list brings them in.
- **Recently written data** shows where files were written lately, even with a single scan.
- **The figures** show the free space and how much the used space changed since the first scan, in the last 30 days and
  in an average week. The map shows what grew and shrank.

### Action log and Scan history

Both open from the status line, over the page you are on. **Action log** (**Ctrl+Shift+H**) lists what SpaceTide
copied, moved, renamed, deleted and restored. **Scan history** (**Ctrl+H**) lists scans, searches for duplicates and
deleted files, drive checks and speed tests.

- **Find an entry** with the box and the filters over the list, or click a bar in the chart of days.
- **Select an entry** to see its files, where they were and where they are now. **Open folder** and **Copy paths** are
  at the bottom.
- **Undo…** puts renamed and moved files back, and recycled ones while they are in the Recycle Bin. What could not go
  back yet can be tried again later. Permanently deleted and replaced files cannot come back.
- **Options → Export this list to CSV…** saves the entries shown. **How much is kept…** opens the limits in **Settings
  → History and data**.

## Settings

Changes in Settings are saved at once. To find one, type in **Filter settings** or press **Ctrl+F**. Everyday words
work too, so "night mode" finds **Light or dark**.

- **General:** the language, the regional format for dates and numbers, the page to start with, the [keys](#keys),
  tasks, the system tray, File Explorer and updates. **Restore default settings** puts all of it back and keeps your
  scans, history and saved places. It also turns off copying in File Explorer and **Track changes while
  SpaceTide is closed**, and says so first.
- **Copy / Move:** see [Copy or move from File Explorer](#copy-or-move-from-file-explorer).
- **Theme:** 16 dark and 12 light themes, **Classic** and **Classic dark** with thin lines and tight rows, or **Same as
  Windows** to follow it. In **Change this theme**, use **+** to add an accent or selection color. Right-click a
  custom color or press **Delete** to remove it. Each row keeps up to eight custom colors.
  **Save preset…** saves the light and dark themes, mode, accent, selection, buttons, corners and color-blind setting.
  Choose it again under **My presets**. **Delete preset…** removes the saved name and leaves your current look in place.
  **Use the theme’s own** returns the colors and shapes to the built-in theme. Resetting Settings keeps saved presets
  and color swatches. Icons, folder colors and size bars have their own settings.
- **Text and size:** the size of everything, five fonts, how sharp letters are, and text colors.
- **Layout:** pages at the side, **Simple view** with only the main pages, **Classic layout** for tighter rows in any
  theme, and the memory use at the bottom.
- **Motion:** animations, moving charts, the task icons and nine kinds of progress bars.
- **Sizes and dates:** size on disk or of the files, 1,024 or 1,000, and how dates look.
- **Explore** and **Charts:** the [filters](#ways-to-look-at-a-folder) and colors of Explore.
- **Scanning**, **Ignore list**, **Scheduled scans** and **History and data:** how drives are read, what is left out,
  when SpaceTide scans by itself, and what it keeps on this PC.

**Languages.** SpaceTide uses the language of Windows, or the one you choose under **Display language**. Restart it to
apply that. Arabic, Persian and Urdu are laid out from right to left. The translations are in preview.

**Updates.** In **Settings → General → Updates**, choose **Check now** to see if a newer version is available.
**Check automatically** checks at startup and once a day while the app is minimized or in the system tray.
An **Update** button appears in the title bar when the window is active and idle. Choose **Not now** to put it
away until the next start, **Skip this version** to wait for a later release, or **Don’t show again** to turn off
automatic checks. You can still check manually. **Show again** in Settings clears a skipped version.

**Download and install** checks the installer before starting it. If you switch away during the download,
choose **Install now** when you return. Your settings and scans stay in place. Portable copies and full copies
without a license key offer **Open download page**. Copies built from source never check for updates.

**Scheduled scans.** Choose **Interval**, **Daily**, **Weekly** or **Monthly**, and which locations to check. SpaceTide
must be running, so turn on **Keep running in the system tray**, and **Start in the tray at sign-in** if you like. A
scan missed while the PC was off runs once later. **Disk space alerts** and **Low space warning** tell you when a drive
fills up.

![Scheduled scans and the next three times](screenshots/schedule.png)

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

**F1** shows all keys and commands, and you can type there to find one. **Settings → General → Keys** has three sets:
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
| **Ctrl+Shift+F** | Search all files and folders in Explore |
| **Alt+F**, **Alt+M**, **Alt+V** | The menus Filters, Options and View |
| **Alt+G** | The guide of the page |
| **F5**, **Ctrl+F5** | Refresh, run a full scan |
| **F6**, **Shift+F6** | The next part of the page, the one before |
| **Enter** | Open the file or folder |
| **Ctrl+Enter** | The main button of the page |
| **F2** | Rename |
| **Ctrl+C**, **Ctrl+X**, **Ctrl+V** | Copy, cut and paste files |
| **Ctrl+Shift+C** | Copy the path |
| **Ctrl+M**, **Ctrl+Del** | Add to Copy / Move, add to Delete |
| **Del**, **Shift+Del** | Move to the Recycle Bin, delete permanently. In a list you filled yourself, **Del** takes rows off it |
| **Ctrl+Z** | Undo |
| **Ctrl+O** | Add files or folders |
| **Ctrl+G** | Show in Explore |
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

- Nothing is deleted without a question that shows what goes and how much.
- Windows, Program Files and profile folders such as Documents, Desktop and Pictures are protected, and so are the
  folders they are in. In Explore, **System** after a name marks them.
- Links to other folders (junctions and symbolic links) are never followed.
- Duplicates always keeps one copy, and compares every other one with it right before it goes.
- Recover only reads the drive it searches. Restoring from the Recycle Bin never replaces what is there now.
- Files inside a Linux distro (WSL) are never changed from here, and its disk file cannot be deleted.
- Drive health only reads. A speed test writes one file and removes it.

[How it works](how-it-works.md) explains the rest.

## Command line

```
SpaceTide.exe D:\                       open the app and scan a folder or drive
SpaceTide.exe --largest C:\ --top 20    list the 20 largest files below a folder
SpaceTide.exe --find "*.mp4 size:>1gb" D:\           what Search finds, as a table (--csv found.csv: all of it, as a file)
SpaceTide.exe --export folders.csv D:\                every folder with its sizes, as a CSV file (--files: every file)
SpaceTide.exe --drives                  every drive's health, temperature and connection, and what would help it
SpaceTide.exe --speed-test D:           how fast a drive reads and writes (a test file of its own, removed after)
```

`--find` and `--export` scan first, then answer from that scan. CSV files use UTF-8 and give sizes in bytes.
`--largest` ranks files by length. Add `--on-disk` to rank by the space they use, or `--skip-hidden` to leave out
hidden files. Pipe the output (`| more`) so the prompt waits for it.
