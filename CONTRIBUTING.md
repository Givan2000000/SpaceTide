# Contributing to SpaceTide

Open an issue for a bug, an idea or a large change you want to discuss. Submit code in a pull request. [GitHub Issues](https://github.com/zitahdev/SpaceTide/issues)

For security and privacy reports, use the [private reporting address](SECURITY.md).

## Build and run

Use Windows and PowerShell with Git and Visual Studio 2022 or its free Build Tools. In Visual Studio Installer, select **.NET desktop development** for Visual Studio, or **.NET desktop build tools** for Build Tools. This installs MSBuild and the C# compiler. SpaceTide uses WPF, C# 9 and .NET Framework 4.8. If the 4.8 targeting pack is absent, the project uses the installed framework assemblies. The desktop project has no NuGet dependencies.

To build the x64 Explorer Paste helper, install the .NET 10 SDK, Visual Studio x64 C++ tools and Windows SDK.
The first publish restores Native AOT packages. See [Explorer Paste](src/NativePaste/README.md) for its tests.

With Visual Studio 2022 17.1 or later, the x64 C++ tools and Windows SDK, the desktop build script includes an optional vector hash
library. The solution alone builds a standalone desktop app using XXH64. Both builds can read the
same scans. Explorer Paste links the vector routines directly.

Open PowerShell in the folder that contains `Spacetide.sln`. Choose the command for the build you need.

| Command | Output |
| --- | --- |
| `.\build.ps1` | The app at `src\Spacetide\bin\Release\SpaceTide.exe` |
| `.\build.ps1 -Configuration Debug` | A debug build at `src\Spacetide\bin\Debug\SpaceTide.exe` |
| `.\build.ps1 -Tests` | The release app and a developer copy at `src\Spacetide\bin\Tests\SpaceTide.exe`. Follow [Testing a change](#testing-a-change) to run the suite. |
| `.\src\NativeHash\build.ps1` | The x64 hash library in `src\NativeHash\bin\` |
| `.\src\Starter\build.ps1` | The unsigned [setup downloader](src/Starter) in `src\Starter\bin\Release\`. Requires the x86 C++ tools and Windows SDK. |
| `.\src\NativePaste\build.ps1` | The standalone Explorer helper in `src\NativePaste\bin\Release\publish\` |
| `.\build.ps1 -Package` | The x64 launcher, four DLLs, installer, portable ZIP and SHA-256 checksums in `dist\`. Install [Inno Setup](https://jrsoftware.org/isdl.php) 6.7 or newer for this command. |

You can combine `-Tests -Package`. Packaging replaces older SpaceTide packages in `dist\`, including the extracted portable folder. Run packaged builds in a fresh checkout if that folder contains scans or settings you want to keep.

For a local unsigned preview, run `.\scripts\check-release.ps1 -Directory .\dist -Version 1.6.0 -AllowUnsignedPreview`.
A public release requires signed, timestamped executables, DLLs and installer. Run the checker without the preview switch for that release.

For the [signed x64 package](docs/RELEASING.md#code-signing-policy), sign and timestamp
`SpaceTide.Hash.dll` first. Build the launcher with `.\src\Launcher\build.ps1 -HashLibrary <signed-dll-path>`
so the desktop embeds the SHA-256 of those exact bytes. Sign and timestamp the launcher and
the other three DLLs before packaging. The release checker verifies the pairing, publisher and ZIP contents
and writes the final checksums with `-WriteChecksums` after the installer is signed.

For a development session, run the app with a separate data folder and standard permissions.

```powershell
$env:SPACETIDE_DATA = Join-Path $env:TEMP 'spacetide-dev'
.\src\Spacetide\bin\Release\SpaceTide.exe --no-elevate
```

You can also open `Spacetide.sln` in Visual Studio. The project picks up new C# files under `src\Spacetide` automatically.

### If the build stops

- **MSBuild was not found:** open Visual Studio Installer, add the desktop workload above, then run the script again.
- **The output executable is in use:** exit the copy running from that output folder, including its tray icon, or build in another checkout.
- **Inno Setup was not found:** install version 6.7 or newer, or put its `ISCC.exe` on `PATH` before running `-Package`.

## Keep private files out of Git

This repository holds the full Windows app, the setup downloader and their build tools. Website, shop and SpaceTide Free packaging code belong in the separate website repository. Generate public screenshots with [the sample-data script](docs/screenshots/make.ps1). Review the image itself for names and paths. Scan reports, crash dumps, credentials and built packages belong outside Git.

Install [Gitleaks 8](https://github.com/gitleaks/gitleaks/releases) on your `PATH`. From **Git Bash**, run this once per clone to check staged files before each commit and outgoing history before each push.

```bash
bash scripts/check-public.sh --install-hooks
```

If you already use custom hooks, call `bash scripts/check-public.sh --staged` from `pre-commit` and `bash scripts/check-public.sh --pre-push` from `pre-push`. The push check reads Git’s ref list from standard input. If another check reads that list, pass a copy to each one.

Before making the repository public, fetch the remote branches and tags and run the history check in Git Bash.

```bash
git fetch origin --tags
bash scripts/check-public.sh --history
```

The check looks for private file paths and recognizable secrets in branch and tag history, including files deleted by later commits. Run it locally before publishing. Review screenshots and commit authors separately. If a credential reaches Git history, revoke it and report it through [SECURITY.md](SECURITY.md).

## How the code is laid out

```
src/Spacetide/
  App.xaml.cs            start-up: command line or window, administrator rights, crash log
  Languages/             the translations, one text file per language, and the build step that packs them
  Build/                 the build step that makes the finished app smaller
  Core/                  everything that is not UI
    Scanning/            the two scanners and the refresh (see below)
    FileTree.cs          the scan: one set of arrays for all entries, children sorted by size, totals
    TreeBuilder.cs       where scanners write entries while they run
    ScanCache.cs         saved scans (compressed)
    Snapshots*.cs        growth history: saving (Snapshots.cs), the file format, loading, the index, retention, comparing
    Native.cs            the Windows calls the scanners make
    NameSearch*.cs       searching a scan, shared by the searches in Disk usage and File manager and the --find command
    Rename/              the Rename page's engine: the rules (worked in a buffer per thread), the list of files
                         (arrays, a folder listed once), the plan (names taken, order), the rename through the
                         open folder
    Organize/            moving and sorting files (Copy / Move): plan, run, the logs both write, and Undo
    Cleanup/             what the Cleanup page can clean, and how it cleans safely
    Duplicates/          duplicate finder (content hashes, byte-for-byte check, links), the marks on the copies
                         (CopyMarks) and folders that hold the same files (SimilarFolders, FolderMatch)
    Programs/            installed apps and games and the folders they live in (Battle.net and Epic: .Launchers.cs),
                         and AppListWatcher, which notices when the list changes
    Recover/             the Recover page's engine: the Recycle Bin's items, deleted files found in a drive's own
                         records (NTFS: Scanning\NtfsMftScanner.Deleted.cs; FAT and exFAT: FatDeleted), what became of
                         their clusters, a file rebuilt and judged (FileChecks; JpegScan takes a JPEG's picture data
                         apart), what is left of one that is no longer whole written anew so that it opens (Salvage),
                         the same file looked for in Windows' restore points (RestorePoints; DeleteJournal names the
                         files whose record is gone), files without a record found in free space (FreeSpace),
                         restored to another drive (Recovery); and whether a drive erases what is deleted (TrimStatus),
                         which "Delete permanently?" says
    Drives/              the Drive health page's engine: what each drive reports about itself, read without
                         administrator rights (DriveReader asks, DriveParse reads the answers byte by byte), the
                         verdict (DriveHealth.Judge), what would help (DriveAdvice), and the speed test (SpeedTest,
                         kept in SpeedHistory)
    Safety.cs            what may never be deleted
  UI/                    WPF: AppState (the scan and selection all pages share) and the main window, in parts:
                         MainWindow.xaml.cs (pages, shortcuts), .Navigation, .Menus, .Scanning, .LastScan,
                         .Activities and .WorkQueue (the tasks), .Leaving, .Window, .Tray,
                         .Commands, .Keys and .KeyTips (the keyboard), .Sheet (the logs over a page), .Drops (files
                         dropped on the window), .Arrange (moving the parts of a page), .Updates
    Views/               one class per page
    Controls/            the charts and small widgets. The sunburst and the treemap draw themselves; every other
                         chart is a CellChart, which only says where its rectangles and circles go (hovering, the
                         label at the mouse, the selection and the clicks are shared). The list of charts - name,
                         icon, what each is good for - is Charts in UI/Settings.cs
    Theme/               colours, styles, icons and icon themes
  Cli/                   everything the program does without its window
    CommandLine.cs       the commands the app has (SpaceTide.exe --help)
    Diagnostics/         * checks and timings of the scanners on a real drive, and the other developer commands
    Tests/               * automated tests on generated files and a made-up drive index
    Tools/               * the icon maker
  UI/MainWindow.TestModes.cs  * screenshots and timing runs of the window

* only in the developer copy (see below): the app leaves these out to stay small.
```

### Two steps of the build

- **The languages.** `Languages\*.tsv` holds the translations as readable text, a line each: the English text, a tab
  and the translation. Every build checks that all languages have the same English texts, then packs them
  (`Pack.targets`, `Pack.cs`): the English texts once and each language by itself (`Core\TranslationPack.cs`). The app
  opens only the language it shows and keeps it beside the settings (`Core\Translation.cs`). The window that copies in
  File Explorer has its few texts packed in a simpler way (`Core\TextPack.cs`). To add or change a text, edit the
  `.tsv` files. A text missing in one of them stops the build. Where a language has another word for two to four, it
  stands behind the word for one, after a bar (`файл|файла`), and the text for many is the one for five (`файлов`).
- **The app in less room.** In a release build, `Build\Trim.targets` runs `Trim.cs` on the compiled app. It takes out
  what only compilers and debuggers read, such as the names of parameters, and stores the rest in less room: the
  longer texts (read by `UI\Texts.cs`), the pages (read by `UI\PackedPages.cs`) and methods with the same code. What
  a method does and the names of methods and types stay as they were, so a crash report can be read. The compiler's
  own name for a lambda in `Save`, `<Save>b__12_3`, is `>Save` there. Debug builds keep everything.

### The scanners

- `ScanEngine` picks a scanner and refreshes scans.
- `NtfsMftScanner` is **Fast scan**: it reads the NTFS Master File Table as raw sectors. It is split into files
  by concern - the scan from start to finish, reading, decoding one record, names and hard links, and the Fast
  refresh.
- `DirectoryScanner` is the **standard scan**: it lists folders on all cores with `NtQueryDirectoryFile`.
  `DirectoryScanner.Refresh` brings a standard scan up to date from Windows' change journal (`UsnJournal`).
- Both write into a `TreeBuilder`, and `FileTree.Build` turns that into the finished tree.

[docs/how-it-works.md](docs/how-it-works.md) explains how the file tools work.

### Follow a search through the code

Follow `SpaceTide.exe --find "*.mp4" <folder> --top 20` from startup to its list of results.

1. At startup, `App.OnStartup` passes the command to `CommandLine.Run`. The entry for `--find` in
   `MakeCommands` points to the handler that reads the query, folder and result limit. [CommandLine.cs](src/Spacetide/Cli/CommandLine.cs)
2. `FindFiles.Find` builds a query and scans the requested location. The search in Disk usage already has a scan.
   Both pass their tree and query to `NameSearch.Find`. [FindFiles.cs](src/Spacetide/Cli/FindFiles.cs) · [SearchView.xaml.cs](src/Spacetide/UI/Views/SearchView.xaml.cs)
3. `NameSearch.Find` divides the scan's entries among workers. Each worker matches names against the query.
   For `*.mp4`, follow `NameHolds` to `Glob`. For an added filter such as `size:>1gb`, follow `Passes`.
   [NameSearch.cs](src/Spacetide/Core/NameSearch.cs) · [NameSearch.Matching.cs](src/Spacetide/Core/NameSearch.Matching.cs) · [NameSearch.Filters.cs](src/Spacetide/Core/NameSearch.Filters.cs)
4. `OrderMatches` selects the first matching node IDs in the requested order. The caller also receives the
   total match count. When the scan covers more than the requested folder, `--find` applies the folder scope
   before matching and ranking, so `--top` also bounds the ordering work.
   [NameSearch.Ordering.cs](src/Spacetide/Core/NameSearch.Ordering.cs)

## Testing a change

Run these commands from the repository root in a fresh PowerShell window. Each run gets its own settings, test files and report under the ignored build folder. Use a checkout outside AppData so the Move tests can move their sample files.

```powershell
.\build.ps1 -Tests
$run = Join-Path (Resolve-Path 'src\Spacetide\bin') ("spacetide-tests-" + [guid]::NewGuid())
$env:SPACETIDE_DATA = Join-Path $run 'data'
$report = Join-Path $run 'fixtures.txt'
.\src\Spacetide\bin\Tests\SpaceTide.exe --fixtures (Join-Path $run 'files') --out $report | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Fixture tests failed. See $report" }
Get-Content -LiteralPath $report -Tail 1
```

A passing run ends with `ALL FIXTURE TESTS PASSED`. The suite creates its own files and simulated drives. It covers scanning, search, file changes, cleanup and recovery. Its mixed Rename test creates and removes a scratch folder in Documents. Use the developer executable in `bin\Tests\` for the checks below.

Both desktop and Explorer `--fixtures` runs remove their private test files on exit, including after
a failed check. The report and separate settings folder remain. Add `--keep` to inspect the generated
files after a run. A forced stop or locked file can leave a folder behind. Check its ownership before
removing it. Use a fresh folder under `build\` or `SpaceTide-Tests\` on the target drive for each
benchmark. Keep reports, scripts and build outputs separate from the generated files. Remove only
your run's scratch data and never follow directory links during cleanup.

For the status line, **Tasks** and the work queue, run the developer copy with
`--offscreen --no-elevate --scan . --scan-test <report> --activity-test <new scratch folder>`.
Use a new folder in a location where SpaceTide permits file moves, such as Documents. The check creates its
own files, runs concurrent drive scans, exercises FIFO order, Stop, Remove and Start now, and moves a file
while another pane is open. It also finishes a duplicate search in the tray and reopens its history.
The report ends with `SCAN ACTIVITY PASSED`. The scratch folder contains the individual queue checks and a
picture of the running tasks.

For the way from a search to Rename, use
`--offscreen --no-elevate --sample-data --view search --action rename-import-check --render import.png`.
The check holds simulated folder reads while exercising Pause, Resume and Stop on the card and in
**Tasks**, including an append to a populated preview. Expect `RENAME IMPORT PASSED` at the end of
`import.png.import.txt`.

For the Rename rule editor, run
`--offscreen --no-elevate --sample-data --view rename --action "|rules-check" --render rules.png`.
The check uses 201 rules and exercises scrolling, focus, moving, copying, switching off, removing, opening and
closing a rule in its row, the guide beside the list and the menus. It checks the fix link for an invalid pattern
and a missing tag, then saves, loads, replaces and deletes presets in the test settings. Expect `RENAME RULES PASSED`
at the end of `rules.png.rename.txt`.

For the Delete pane and the item picker it shares with Rename, run
`--offscreen --no-elevate --sample-data --view delete --action delete-check --render delete.png`.
The check exercises drag and drop, adding folders, the picker for both tools, the question a folder dropped on
Rename asks, sorting, all seven methods, confirmation,
Clear list and the three tools' Enter actions. It overwrites a generated folder tree, recycles and restores
a folder on the temporary folder's drive, and creates a scratch rename sample in Documents. It locks generated
files during Delete and Duplicates, checks that the other verified items are removed, restores recycled
copies, and checks that Stop during verification leaves the remaining files in place. It checks text
alignment and saves pictures of the queue and overwrite controls. The report `delete.png.delete.txt` should end
with `DELETE PANE PASSED`. For app-wide alignment,
run the page check below at normal size and again with `--theme light --scale 1.25`.

Call the free edition **SpaceTide Free**. In the developer build, `--sample-data` loads a made-up
drive for screenshots. Run the Copy / Move check both with and without this option to cover adding
items from an open scan and starting with an empty workspace.

Some changes need more than that:

| If you change | Also run |
|---|---|
| Anything in `NtfsMftScanner*` | `--verify-fast-refresh --out result.txt` and `--selftest --out result.txt` from an **administrator** prompt. They compare Fast scan with a standard scan, and Fast refresh and one folder read again (`--folder <path>`, or System32) with a full Fast scan on your own drive. For its speed: `--bench-mft [--file <folder on the drive>]` (no administrator rights) - a made-up index of 2 million records, scanned from memory and, with `--file`, from that drive as Fast scan reads one, every entry checked, with where the time went |
| The standard scan or its refresh | `--verify-refresh C:\ --out result.txt` |
| What the next refresh starts from after SpaceTide changed something itself (`FileTree.RefreshDrives`, `FileTree.CheckFrom`) | `--verify-set-starts <drives> --out result.txt` from an **administrator** prompt, with two drives or more joined by a vertical bar, one of them an NTFS hard disk. It only reads |
| `FileTree.Build` | `--test-tree C:\` - the finished tree against the same worked out one entry at a time |
| A page or chart | `--render-all <empty folder> --scan C:\Windows` - pictures of every page, with timings, and `align.txt`, which must end with `ALIGN PASSED`: on every page each line of words sits in the middle of its button, level with the icon, swatch or control beside it, and on the baseline of the text beside it (`Cli\Diagnostics\TextAlignCheck.cs`, which is first shown rows made wrong and must catch each). If the change shows in the README's pictures, `.\docs\screenshots\make.ps1` makes them all again from the made-up drive |
| Disk usage’s toolbar, folder tree or location behaviour | `--offscreen --no-elevate --scan . --scan-test explore.txt --explore-controls-test` checks chart selection, toolbar widths, menus, live folder browsing, page scope and scrolling a 300,000-file folder. The report ends with `EXPLORE CONTROLS PASSED`. |
| A date, time or number on screen (`Core\Region.cs`, `Core\Format.cs`) | Write it with `Format` (`Moment`, `Day`, `Clock`, `Percent` ...), which follows the region; settings files, exports and new file names never do. The fixtures write dates in every region Windows knows and read them back. The developer copy pictures and tests in en-US unless `--region fa-IR` names another region, and `--live-region fa-IR` with `--render` changes it with the page open: the picture has to look the same. `--render out.png --sample-data --view settings --action region-check` chooses regions in Settings with the keyboard; `out.png.region.txt` must end with `REGION PASSED`. Its window has to be active: run it on a desktop of its own while someone works at the PC. `--view explore --action units-check` changes the units on every page and compares its sizes and maps with the page opened anew; `out.png.units.txt` must end with `UNITS PASSED` |
| A text on screen, its translation, or where things stand on a page (`Languages`, `UI\Reading.cs`, `Core\TextRuns.cs`) | The fixtures check that every language has every text with its placeholders, and how names, paths and sizes are ordered in a sentence written from right to left. `--render-all <empty folder> --scan <folder> --language de --dump-texts` pictures every page in German and lists the texts of each picture beside it (`*.texts.txt`): a line that begins with `cut` is a text without the room it needs, and one with `over` names two texts on top of each other. Look at `ar`, `fa` or `ur` as well, at `--size 1040x640` and with `--scale 1.5`. The page checks in this table compare English words. `--from-right` lays the English pages out from right to left, and each of them has to pass with it too. The paste helper's developer copy does the same with `ST_FROM_RIGHT=1` in the environment |
| Text boxes or their hints | Add `--caret-test` to `--offscreen --sample-data --view rename --render caret.png`. Repeat with `--scale 1`, `--scale 1.25` and `--scale 1.5`. Each report ends with `TEXT CARETS PASSED`. |
| A chart of Disk usage, or the chart on the whole window or screen (`UI\Controls`, `ExploreView.SetRoom`, `MainWindow.SetChartRoom`) | The fixtures check the arithmetic (packed circles, the squares' curve and shares, months). `--render-all` shows every chart with the mouse over its largest item (`hover-<chart>.png`), writes how long each took to draw (`chart-timings.txt`), `chart-room.txt`, which must end with `CHART ROOM PASSED`, and `chart-input.txt`, which must end with `CHART INPUT PASSED`. The treemap check selects a tile, moves between parent and child, and zooms with Ctrl+wheel. The other charts open a folder under the pointer with a click, a double-click opens it once and a double-click on a file opens the file, and two notches of the wheel go two levels in and out. Four charts are put side by side, a click and the wheel in a panel are checked, a panel's chart is changed and all are closed; `--render out.png --sample-data --add-charts treemap,bars` pictures the page with charts beside its own. The place is handed to the page and the chart (`ExploreView.WheelAt`, `IFolderChart.ClickAt`), so the real mouse is left alone and may be anywhere. `--render out.png --sample-data --chart bubbles --enlarge` pictures one on the whole window, `--fullscreen` on the whole screen, and `--cover-test` afterwards puts the window over the real screen for a moment and back (`out.png.cover.txt` must end with `COVER TEST PASSED`). `--render out.png --sample-data --input-test 5` does it all with the real mouse and keyboard - the menu of charts, the wheel and a click on every chart, F11, the taskbar, Esc: it waits up to 5 minutes for mouse and keyboard to be still for half a minute, takes them for about forty seconds, and stops and steps aside if either is touched (`out.png.input.txt` must end with `INPUT TEST PASSED`). `--render out.png --scan D:\ --chart-times` writes how long each chart of a whole drive takes, the first time and again (`out.png.charts.txt`), and `--wheel-times` how long each turn of the wheel takes until it is drawn and until the page is idle, into the largest folders and back, and how far a quick spin goes (`out.png.wheel.txt`) |
| A click on a folder in Disk usage's list, or a drag from it (`UI\Views\ListSelection.cs`, `UI\FileDrag.cs`, `UI\Controls\RangeList.cs`) | `--offscreen --no-elevate --sample-data --view explore --action row-click-check --render rows.png` sends the window the mouse messages of a hand that slips, is slow, clicks quickly or is far away before the click is read, on and beside a folder's name, in the treemap and in another chart; `rows.png.rows.txt` must end with `ROW CLICKS PASSED` |
| The cross in the head of a section (`UI\Controls\Pane.cs`) | It says so with `c:Pane.Closes="True"`: pointed at, it outlines what it closes. `--no-elevate --sample-data --view explore --action close-check --render close.png` points at each one on every page and closes a chart and the search guide; `close.png.close.txt` must end with `CLOSE PASSED` |
| The sign that something loads, the task list, or **This PC** in the row under the title (`UI\MainWindow.Activities.cs`, `UI\MainWindow.Arrange.cs`) | `--offscreen --no-elevate --sample-data --view explore --action loading-check --render loading.png` lets every page load something: the thin bar at the top edge, the task below, and the task list, which stays open when the page behind it is clicked, leaves the buttons at the bottom of the page free and closes with the page. `loading.png.loading.txt` must end with `LOADING PASSED` |
| What a color of a legend does, the colors of Disk usage's list, or a row that shows its place on a map (`UI\Controls\KeyLights.cs`, `Spotlight.cs`, `RowOnChart.cs`, `UI\Views\ExploreView.ItemColors.cs`) | `--offscreen --no-elevate --sample-data --demo --demo-drive 476 --fake-drives --view explore --action colors-check --render colors.png` points at and clicks a color on every chart, compares the list's colors with the legend's, rests on rows of File types, Delete and Cleanup, and presses the buttons on Overview and **Logs**. `colors.png.colors.txt` must end with `COLORS PASSED` |
| How something looks when it is chosen or under the mouse (a chart, a tile, a row, a tab) | `--offscreen --no-elevate --sample-data --view explore --action outline-check --render outline.png` chooses and points at the items along the edges of every chart and page and compares the pictures: each outline must be whole on all its sides. `outline.png.outlines.txt` must end with `OUTLINES PASSED`. Repeat with `--size 1040x640`, `--scale 1.5` and `--language ar` |
| A color, a look (`UI\Theme\Theme.cs`), or text on a new background | `--offscreen --no-elevate --sample-data --view explore --action readable-check --render readable.png` holds every text and sign on every page, empty and filled, against the pixels behind it in every look, the two Classic ones included. `readable.png.readable.txt` must end with `READABLE PASSED`. `--action "readable-check\|Mist"` checks one look |
| The title row or the row under it (`UI\MainWindow.Window.cs`, `UI\Controls\PageTabs.cs`) | `--offscreen --no-elevate --sample-data --view explore --action move-check --render move.png` checks where a press moves the window and where it does not, and that room to hold stays after the tabs at every width. `move.txt` must end with `MOVING PASSED`. `--input-test <minutes>` drags the window with the real mouse |
| A theme, or a colour of one (`UI\Theme\Theme.cs`) | The fixtures measure every theme's text against what it is written on, and hold the first dark and the first light one - the defaults - to 7 to 1 for all text; in every theme a scroll bar's thumb and the outline of a box to type in must stand at 3 to 1, and a row pointed at or picked must be seen as such. `--render-all` puts every theme on in turn and writes `looks.txt`, which must end with `LOOKS PASSED`, with a picture of Disk usage and of Overview in each (`look-<name>-*.png`); `--render out.png --sample-data --view explore --theme light --look "Sepia"` pictures one page in one theme |
| The list of tools or the simple view (`MainWindow.ApplySimple`) | `--render-all` clicks "More tools" and "Fewer tools" itself and writes `simple-view.txt`, which must end with `SIMPLE VIEW PASSED`; `--render out.png --sample-data --view explore --simple` pictures a page in simple view |
| The Settings page (`UI\Views\SettingsView.cs` and its partial files) | `--render-all` pictures each section (`settings-<section>.png`) and exercises the list of sections and the search: a setting found by its name, sentence, choice, card, section or another word for it, a word a letter off, nothing found, the words marked, the counts in the list, Enter and Ctrl+F. It changes how tasks run from the page and from **Tasks**, checks which controls appear for startup, tray alerts and scheduling, tries each setting added with the sections, and restores defaults with saved locations and recent searches present. Check that `settings-search.txt` ends with `SETTINGS SEARCH PASSED` and `theme-switch.txt` ends with `THEME SWITCH PASSED`. The latter changes the theme and verifies that the scroll position holds. The fixtures check how the search reads words (`UI\SettingsSearch.cs`). `--render out.png --sample-data --view settings --section charts` pictures a section, and `--type "theme"` a search |
| A menu, list or card that a control opens (`ButtonMenu`, `Picker`, a `Popup`, the menu styles in `Theme.xaml`) | `--render out.png --sample-data --view recover --action menu-gaps` loads the sample recovery results so the calendar is available, then opens each one as a click does - Disk usage's toolbar menus and a submenu, the measure picker, Expand with no room under it, the "Updating" card, the menu in Tasks that says how they run, Rename's "Add a rule" and "Presets", Recover's calendar - and measures where Windows put it: each must stand `ButtonMenu.Gap` (6) clear of its control, a submenu as far from its menu. `out.png.menus.txt` must end with `MENU GAPS PASSED`, with a picture of each (`out.png.menu-*.png`). It measures on the screen, so run it on a desktop of its own (`CreateDesktop`): on the one in use, the windows of a check stand off the screen. A popup's own margin does not count - WPF places its content by its own box - so the gap is room inside it |
| The memory figure in the status line or its card (`Controls\MemoryReadout.cs`, `Controls\MemoryCard.cs`) | The fixtures check its readings, the five minutes its graph keeps and the graph's scale. `--render card.png --sample-data --view home --action memory-card` (and `--render-all`) opens the card as the pointer does, checks it follows each reading while open and does nothing once closed, times it, and pictures it in a dark and a light theme (`memory-card-dark.png`, `memory-card-light.png`); `memory-card.txt` must end with `MEMORY CARD PASSED`. The card opens over the window: run it on a desktop of its own while someone works at the PC |
| A picker (`UI\Controls\Picker.cs`: Sort, Kind, Age, Show, Colour, Size ...), or a page's row of filters | `--render out.png --sample-data --view files --choose "Audio|Video|Older than 3 years"` picks each of those from the picker of the page that has it (or from its Filters menu), as a click on the picker and then on the choice does it: `out.png.picker.txt` says how each went and must end with `PICKER PASSED`, and the picture shows what the page made of it. A page keeps one row of segments for its main switch; a second choice is a picker |
| Section layout | `--render out.png --sample-data --view recover --section-check --size 1040x640` checks visible dividers, drag limits, reordering and reset. Try `--action empty` and `--action searching` as well. Repeat with other pages using SectionGrid or TwoPanes. Check that `out.png.sections.txt` ends with `SECTION LAYOUT PASSED`. |
| Compact menus and active filters | `--render out.png --sample-data --view recover --action filter-layout --size 1040x640` checks the single-row layout, changes filters from the menu, resizes the window, checks keyboard focus and removes filters individually and together. Check that `out.png.layout.txt` ends with `FILTER LAYOUT PASSED`. |
| Deleting (`Actions`, `FastDelete`) | `--render-all <empty folder> --scan <a folder under %TEMP%>` makes a few files of its own in that folder, deletes them for good through the window and writes `delete.txt`, which must end with `DELETE PASSED`. On any other folder it leaves deleting alone, so nothing of yours is touched |
| How the app starts, or what it keeps in memory | `--bench-cache <folder>` (with `SPACETIDE_DATA` set), then `--reopen-test result.txt --no-elevate`, a few times: when the window was there, when the saved scan was on screen, and what the app holds (add `--memory` for what is left after a full collection and the arrays that hold it). Compare with the version before on the same data folder, in turn - the numbers move with what else the PC is doing |
| What opening a page runs, or the first steps after a start (`UI\WarmUp.cs`) | `--reopen-test result.txt --page-times --first-steps <folder> --no-elevate` times each page and step the first time and once more, with a saved scan in `SPACETIDE_DATA`; add `--stalls` to see what held the window. The app compiles this code ahead by the names in three lists: `UI\Overview.txt` (a start), `UI\Starting.txt` (a start with a folder) and `UI\Openings.txt` (opening the pages). After larger changes, or when the fixtures say names are gone, record them again. For `Openings.txt`, add `--record-openings src\Spacetide\UI\Openings.txt`: once with a saved scan and once without. For the other two, set `SPACETIDE_RECORD_START` to the file: `Overview.txt` with `--reopen-test result.txt --no-elevate`, once with a saved scan and once without, and `Starting.txt` with `--scan <folder> --no-elevate`, twice, closing the window each time. Names in the file stay, so delete it first to record afresh. |
| Several tasks at once (`MainWindow.WorkQueue.cs`, `MainWindow.AdditionalScans.cs`, `MainWindow.Transfers.cs`) | `--activity-test` (above) checks the queue, the list of tasks and tasks that end in an unusual way. `--reopen-test result.txt --tasks-at-random <empty folder> --scan-also "<folder>\|<folder>" --seed 1 --no-elevate` clicks scans, stops, pauses, copies, searches and pages in a random order; the report must say `NOTHING LEFT`. Try several seeds. `--several-tasks <empty folder> --scan-also "..."` in its place times tasks one after another and at once while words are typed, with the longest pause of the window, processor time and memory. Both make files of their own in the folder given and delete their copies. Run them on a desktop of their own, with `SPACETIDE_DATA` set. |
| Browsing during a scan and progress in the window | `--scan <folder or set> --scan-test result.txt --browse-test --offscreen --no-elevate` opens a folder while scanning, visits Overview and Settings, and checks the folder again when the scan finishes. Use a location that takes a few seconds. Add `stay` or `cancel` immediately after `--browse-test` to check finishing on another page or canceling. `--render out.png --sample-data --dialog scan` pictures the progress bar for Fast scan. Use `scan-slow`, `scan-off` and `scan-other` for standard scan. |
| Changes during a multi-location scan | `--scan sample --scan-test result.txt --history-test <new scratch folder> --offscreen --no-elevate` opens Disk changes as the first of two folders finishes. It checks the individual and combined history, runs F5 twice on the selected folder, and adds small files that Disk changes has to name after a refresh of the folder, of a folder inside it and of both locations. |
| Refresh while scanning | `--scan sample --scan-test result.txt --interrupt-test <new scratch folder> --offscreen --no-elevate` exercises the Refresh choices during foreground scans and saved-scan checks, then opens the drive times. The report ends with `SCAN INTERRUPTION PASSED`. |
| Switching locations in Disk usage | `--scan sample --scan-test result.txt --location-test <new scratch folder> --offscreen --no-elevate` checks G: to D: in a generated tree, folder cursors, live sizes and their order, and changing locations while a scan is running. |
| Saved scans | `--bench-cache <folder>` - save, load, compare every entry; `--bench-saved <saved scan> <folder>` - the format before this one and this one in turn, with sizes and times (the saved scan is only read) |
| Undo (`Core\Organize\OrganizeRun.WayBack.cs`, `UndoPack.cs`, `UI\UndoRuns*.cs`) | `--test-undo <empty folder> [--other <folder on another drive>] [--rounds 150]` - Undo through later changes, what it must refuse, and packed records; `--fixtures` includes it. `--render out.png --view log --action log-check` pictures its questions. |
| Explorer transfers | `--transfer-test <empty folder>` checks shortcuts in a temporary registry key, simulated file clipboard data, copy verification, moving, exclusions, collisions, cancellation and retry. Add `--startup-only` and optionally `--move` to record time to first render and memory in `transfer-start.txt`. For an end-to-end `--bench-copy` test, use the developer executable as an external program with arguments `--transfer-test "{to}" --bench-paste` and the default destination. Add `--individual` for top-level files (`--files 0 --large-count 2 --large-mb 1024`), `--verify` to measure read-back, or `--paste-times <log>` to record prompt and transfer times separately. Pick a writable folder outside AppData and other protected locations. |
| The File Explorer paste helper while it waits (`UI\ExplorerPaste.cs`, `Program.cs`, `src\Launcher\Hosted.cs`) | `--bench-listener --before <the developer SpaceTide.exe before your change>` starts each build in turn as the helper, under a name of its own, without Ctrl+V or a change to File Explorer's registration, and reads its memory while it waits. `--exe <the x64 launcher's SpaceTide.exe>` measures that build in place of this one. `--warm --ask 2` then prepares the **Ask each time** chooser and times it until drawn, on a desktop of the bench's own. Both builds must be developer builds (`build.ps1 -Tests`). Until the chooser is needed, WPF stays unloaded: its column must say `no`. |
| Releasing Rename memory | `--no-elevate --offscreen --view rename --action "memory:<folder>" --render empty.png` reads a folder recursively, clears the preview and records memory before and after an idle interval. It makes no changes to the folder. |
| Editing a large Rename preview | `--no-elevate --sample-data --view rename --action scale-check --render scale.png` passes two million synthetic entries from the picker to the window, edits rules, filters, sorts and clears the list. Check that `scale.png.rename.txt` ends with `RENAME SCALE PASSED`. No files are renamed. With `--action count-drives` instead (and without `--sample-data`) it times the count of every drive that has a saved scan in the window that adds items. |
| One folder of a scan read again (**Ctrl+F5**, the arrow beside Refresh) | `--test-rescan <empty folder>` checks what is read, against a full scan; `--view rename --action refresh-check --render rescan.png` checks what the arrow offers on each page; `--bench-rescan <folder> --folder <a folder in it>` times it beside a full scan and a refresh and only reads |
| **F5** in the lists of Copy / Move and Delete (`UI\Controls\QueueList.Check.cs`) | `--bench-list-refresh <drive or folder to scan> --list <folder in it>` - a large folder listed whole again, against taken from the scan that Windows' record of changes brings up to date, and that both give the same files and bytes; it only reads |
| Renaming (`Core\Rename`, `OrganizeRun`) | `--test-rename <empty folder>` - the fixtures of Rename alone; `--bench-add-folder <folder>` - a folder of yours added with everything in it, read again on Add against filled from one read, with the memory held and given back (only reads); `--bench-rename <empty folder> [--files 20000] [--folders 200]` - renames files of its own and puts them back, through the folder and the plain way, with timings, and times the planning of up to 500,000 names; and `--render out.png --view rename --action "<folder>\|replace:IMG_=Trip \|number\|run\|undo"` - the page's own buttons on a folder of yours (`out.png.rename.txt` says what each step did); `pick:Number` picks a rule from "Add a rule", `open:1` opens the first rule, `drop:1` clicks its "Remove rule" |
| How a page uses the window's width (`ViewHelpers.Page`, `Controls\FillPanel.cs`, a list's columns in `ColumnFitter.cs`) | The fixtures work out the rows of cards and the columns for many widths. Then look: `--render out.png --sample-data --view home --fake-drives --size 2560x1400` pictures a page on a maximized window, `--size 1040x640` on the smallest one (`--view` takes home, drives, types, apps, settings, clean, changes, about and the others). Nothing may be cut off on the small one, and no row may end short of the ones above it on the large one |
| Cleanup's measuring (`CleanupRunner`) | `--bench-cleanup [--repeat 3]` - what the Cleanup page waits for on this PC, every item at once and each alone, with the files and bytes found, which must be the same for the version before and yours where the files do not change meanwhile; it only reads |
| Disk usage and Duplicates | `--bench-explore-order --files 200000 --repeat 7` checks every entry when ordering a generated folder. `--bench-dupes <folder> --min 102400 --check` times the search and separately checks each reported copy including named streams. |
| Duplicates (`Core\Duplicates`), or how files that are only in the cloud are treated | `--test-duplicates <empty folder>` tries the samples, the list while a search runs and Google Drive's checksums. `--offscreen --no-elevate --sample-data --view dupes --action live-check --render live.png` gives the page as many copies as a full drive has and checks that the window goes on answering, and that the list stays where it is as it grows; `live.png.live.txt` ends with `LIVE COPIES PASSED`. `--test-cloud <empty folder>` runs a small cloud service of its own in that folder and checks that nothing is downloaded by searching, comparing or removing. It needs an NTFS drive. `--fixtures` includes both. |
| Cleanup's lists (`Core\Cleanup\Winapp*.cs`) | `--test-cleaning-lists <empty folder>` tries rules on files and registry keys made for it; `--fixtures` includes it. `--render out.png --view clean --action clean-lists-check` uses the page itself with a made-up list. |
| Network transfers | `--test-share <empty local folder> --share <empty SMB folder>` uses disposable files to check uploads, downloads, collisions, corruption, moves and sparse data. The local disk must support sparse files. Leave both folders empty for each new run. |
| Copying and moving (`Core\Copy`, the Copy / Move page) | The fixtures copy and move files of every size class on a real folder, with every choice for a taken name, a drive that gives back other bytes than it was sent, Stop, and moves that fail half-way. `--bench-copy <empty folder> [--files 20000] [--bytes 50] [--mix] [--large-mb 0] [--check] [--also <file>]` times the engine on files of its own beside Windows' copy call, File Explorer's copy, robocopy and any other copy program named in the file (a line each: `name \| program \| its arguments with {from} and {to}`); `--only spacetide,noverify,buffered,robocopy,robocopyj --flush-target` reports both time to return and total time including flushing the copies. Repeat in a fresh folder with `--reverse` to reverse method order. Add `--warm` to read the sources through the Windows cache before each timed run. `--probe` times the steps of a small file's copy on their own. `--render x.png --view copy --action copy-check` drives the page in the real window and writes `x.png.copy.txt`, which must end with `COPY PAGE PASSED` |
| What a page does with files, folders, drives and copied paths dropped or pasted on it (`UI\MainWindow.Drops.cs`, `UI\FolderBox.cs`, `ScanSet.PathsIn`) | `--render x.png --offscreen --no-elevate --sample-data --view explore --action given-paths-check --size 1400x900` drops and pastes on every page, with files of its own. It leaves the clipboard alone and copies nothing. Expect `GIVEN PATHS PASSED` at the end of `x.png.given.txt`. `--action files-check` does the same for files copied and moved between Disk usage and File Explorer. The fixtures check how copied text is read. A new page gets its row in `MainWindow.UseOf` and in this check |
| The card that suggests a scan (`UI\MainWindow.ScanOffer.cs`) | `--render x.png --offscreen --no-elevate --view home --action scan-offer-check` asks for it at a start without a scan, after an interrupted one and for made-up drives, picks drives, closes it and turns it off; `x.png.offer.txt` must end with `OFFER PASSED`. `--sample-data --view home --dialog scan-offer` pictures it, with `--dialog-target D:\` for one drive and `--dialog-steps old`, `cut`, `choose` or `close` for its other states |
| Disk space alerts (`UI\SpaceAlert.cs`, `UI\BackgroundTasks.Space.cs`, `UI\Settings.Alerts.cs`, `Core\SpaceWatch.cs`) | `--render x.png --offscreen --no-elevate --view home --action space-alert-check` lets made-up drives fill up and get room again, answers the card in each way and turns the alerts off and on; `x.png.alerts.txt` must end with `ALERTS PASSED`. `--sample-data --fake-drives --view home --dialog space-alert` pictures the card, with `--dialog-steps several`, `many`, `grew`, `growth`, `set`, `long`, `quiet` or `example` for its other forms. `--tray-test` below checks where it comes up on a screen and that it waits while something fills it. |
| Every list of drives (`UI\DriveWatch.cs`, `VolumeInfo`, `ScanSet.LocalDrives`) | `--render x.png --offscreen --no-elevate --sample-data --view home --action drive-lists-check --size 1500x940` opens each list in turn with made-up drives: the menu of locations, Files, the folder tree, Copy / Move, scheduled scans, and the windows that choose locations, add files or restore them. One drive wakes slowly, one is plugged in while the list is open, and one is taken out. `x.png.drives.txt` must end with `DRIVE LISTS PASSED`. For pictures, `--slow-drives F` adds a drive F: that has not answered yet, and `--dialog locations` opens the menu of locations. A new list of drives gets its row in this check |
| What may scan while a scan is running (`WorkSlot.Reads`, `MainWindow.AdditionalScans.cs`) | `--render x.png --offscreen --no-elevate --view home --action scan-once-check` holds a scan of made-up drives and asks for another everywhere one can; `x.png.once.txt` must end with `ONCE PASSED`. `--tasks-at-random` (above) fails too when a place is read twice at once; `--no-copies` leaves the copies out |
| File manager, and copying inside SpaceTide (`UI\Views\CommanderView*`, `UI\Controls\FilePanel*`, `UI\Controls\PanelRoom.cs`, `UI\TransferHere.cs`, `UI\PasteHere.cs`) | `--render x.png --offscreen --no-elevate --sample-data --view commander --action commander-check --size 1400x900` works through the page on files of its own: panels and tabs opened, moved and closed, the keys, sorting and filtering, copying and moving with taken names, checking and Undo, dropping and pasting, and folders that change or disappear meanwhile. Expect `COMMANDER PASSED` at the end of `x.png.commander.txt`. `--action commander-search` does the same for the search of a panel (`UI\Controls\FilePanel.Search.cs`, `UI\Views\PlaceFinder.cs`): what it finds and where, its order, the ways out of it and back, other places to search, and what can be done with the results. `x.png.search.txt` must end with `SEARCH PASSED`. `--action commander-clicks` opens folders with a double click, and with one click where that is chosen; `x.png.clicks.txt` must end with `CLICKS PASSED`. `--view explore --action search-start-check` opens what a search can start with, under the empty box, in every way there is, in Disk usage and in a panel; `x.png.start.txt` must end with `START PASSED`. `--action commander-copies` copies and moves 20,000 files with the panels open. Set `TEMP` to a folder outside AppData first, because SpaceTide never moves files out of AppData. Expect `COPIES PASSED` at the end of `x.png.copies.txt`. |
| The list of picked items in Rename, Copy / Move or Delete (`UI\Controls\QueueList`, `UI\Controls\QueueFilters.cs`, `UI\Views\ToolList.cs`, the styles `AddItems`, `ClearList`, `DropHint` and `ListedNames`) or what every list has (`UI\Controls\ListTop.cs`, `ListFoot.cs`, `SearchBox.cs`, `ActiveFilterBar.cs`) or the dialogs that pick files and folders (`PickFrame.cs`) | These pages are one family and share these parts: change the part, never one page's copy of it. `--render x.png --view copy --action copy-check` also compares the Add button, the filter box, the drop hint and Clear list of the three pages and fails when one differs. `--offscreen --no-elevate --sample-data --view delete --action delete-check --render delete.png` drives the same list on the Delete page, and Rename's |
| Moving and sorting (`Organizer`, "Sort into folders" on the Copy / Move page) | `--bench-organize <empty folder> [--files 20000] [--folders 20]` - makes files of its own and times the plan the page works out at each change, with its checks (protected places and installed apps' folders, which drive a file is on and goes to, names taken), for four kinds of move; each plan is summed up as one number, which must be the same for the version before and yours |
| Search (`NameSearch`), or the Largest files list (`LargestFilesView.Collect`) | `--test-search <empty folder>` tries what each word and filter finds; `--fixtures` includes it. `--bench-search` - words, patterns and regular expressions timed on 3 million made-up names, each regular expression also the slow way (one pattern object for all threads), and the Largest files list with each kind of filter and sorted by each header; run the version before and yours in turn, a few times each, as other work on the PC moves the numbers |
| What Search marks in a name, or Rename's regular expressions (`NameSearch.Marks`, `Rename\Replacement.cs`, `Controls\DiffText.cs`) | The fixtures check what is marked, the ranks, the replacement as .NET reads it and the preview's parts, and measure every look's marks. `--render out.png --sample-data --view search --action "/^VID_(\d{4})(\d\d)/"` pictures the marks on the made-up drive; `--render out.png --scan <folder of long names> --view search --action ...` the shortening at the front |
| The exFAT and FAT reader (`FatVolume`, `FatScanner`) | `--bench-fat` - large made-up volumes in memory: the reads and bytes a scan asks for, its own time, and that the list read is the same whichever way it is read; and `--check-fat E:` from an **administrator** prompt on a real drive |
| Recover (`Core\Recover`, `NtfsMftScanner.Deleted`) | `--verify-undelete <new folder on the drive to test> [--to <folder on another drive>]` - a picture recycled and put back; and, from an **administrator** prompt, eighteen files of its own written, deleted for good, found again, rebuilt and compared byte for byte (a hard disk should give all of them back; an SSD may erase them, and the check passes when that is what is said). `--find-deleted C:` says what a drive still holds of deleted files, reading only. Restore points (`RestorePoints`): `--restore-points C:` lists the points Windows keeps of a drive and how many of its deleted files they hold, and `--verify-undelete <new folder> --restore-point` has Windows make a point between writing its files and deleting them, takes from it what the drive did not give back, and removes the point again (both from an **administrator** prompt). With `--free-space` the same check asks Windows where it puts each file, searches that stretch of the drive after deleting, and accounts for every one of them: found there byte for byte, erased, another file's, or still there and not found. The search of free space (`FreeSpace`): `--search-free-space D: [--max-gb 4] [--to <folder on another drive>]` on a real drive (**administrator**; reads only - it says how long it waited for the drive and for its checkers), its own speed with `--bench-free-space [--from-file <a file of a few GB>]` (no administrator rights; `--reads-at-once N` for both), and after a change to how a kind says its length (`FreeSpace.Ends`): `--free-space-trial <folder>` - real files that are there, laid out in memory as the free space of a made-up drive, every fifth split around clusters in use and every seventh around the file after it, each to be found again byte for byte (every "not found" and "found otherwise" is to be looked at). The page itself: `--render out.png --view recover --action "lab\|<empty folder>"` runs its own check and restore on a made-up drive and writes `out.png.recover.txt`, which must end with RECOVER PAGE PASSED. After a change to what is said of a kind of file (`FileChecks*`): `--check-files <folder> --damage` - the same checks on real files that are there and whole (every "not complete" is to be looked at: a mistake of the check, or a file that really is cut short), how often each kind notices a cluster blanked or written over, and what is saved of each damaged copy (`Salvage*`) - which must end with "Everything written anew passes as a whole file of its kind" |
| Linux distros (`Wsl`, `WslScanner`) | The fixtures read made-up lists and need no distro. With one installed: `--bench \\wsl.localhost\<name> --out result.txt` scans it (it is started if it is not running), to be compared with `find / -xdev` counted in the distro; `--render out.png --sample-data --view home --fake-drives` shows a made-up distro's card, and `--dialog scan-linux` its scan card |
| Drive health or the speed test (`Core\Drives`) | The fixtures read made-up NVMe and ATA answers, judge them, turn them into advice, and run a short speed test in their own folder. On a real PC: `SpaceTide.exe --drives --out result.txt` (the app has it too) reads every drive - compare with what the drive's maker's tool or CrystalDiskInfo says - and `--speed-test D: --out result.txt` times one (it writes a test file of its own there, removed after). `--render out.png --sample-data --view drives` pictures the page with made-up drives, and `--render out.png --view drives --action "test\|F" --delay 20000` runs the page's own speed test of the drive of F: (`out.png.drives.txt` must end with DRIVES PAGE TEST PASSED) |
| What Disk changes records and compares (`Core\Snapshots*.cs`, `FileTree.Edits.cs`), or its list and map | `--test-changes <empty folder>` makes random courses of scans of drives, folders and sets, with scans deleted from the history and files deleted in the app, and compares every pair of them with what the scans really held. `--bench-changes [--files 5000000] [--changed 50000] [--scans 0]` (with `SPACETIDE_DATA` set) times recording and comparing on a made-up drive in memory; with `--scans 336` it keeps a long hourly record and says how large it is |
| The colors and options of any chart (`UI\PageCharts.cs`, `UI\ChartAppearance.cs`, `UI\TideLook.cs`), or Settings → Charts | `--test-charts <empty folder>`, then `--render out.png --sample-data --view settings --action page-charts-check` - every chart of every page is chosen, changed, shown in the preview and put back to **Same as theme** |
| What is scanned on a schedule (`BackgroundTasks*.cs`, `BackgroundSchedule.cs`) | `--test-schedule <empty folder>`, then `--schedule-test` below |
| The growth history | `--history-check <folder of SCSNAP1 .snap files> <empty folder>` - converts legacy snapshots to the current format, reads every scan back and tests deletion in the scratch folder |
| The notification area or background checks | `--test-background <folder>` (with `SPACETIDE_DATA` set) - a check with the window closed, with time and memory (`--test-background C:\ --standard` as administrator: a drive scanned without the rights goes over to Fast scan); then `--bench-cache <folder>` and `--schedule-test result.txt --no-elevate` - due scans of several drives at once and one after another, waiting, the next times and the icon - and `--tray-test result.txt --no-elevate` - that the icon stays whatever the window does until it is switched off, close to the notification area, check every watched scan with the window closed and open, open again, that Disk changes lists what a scheduled scan found, also of one drive of a set, and that nothing still holds the scan |

`--help` lists every command of the copy it is run in. The result files name folders and programs on your PC, so look
through them before attaching one to an issue.

## Code style

- Keep the selected option visible with an outline. Separate UI labels with spacing, a new line or standard punctuation.

- **Stopping a pane task.** Keep Stop where the task starts, including while it is queued. Keep the button
  in place as it changes to Stopping… and restore its original action when the task ends. For concurrent
  tasks, label each stop control with the work it stops. Keep the action in the status line
  and in **Tasks** available from other panes.

- Folder browsers scroll continuously through every child, including during a live scan. Virtualize their rows.
- On and off is always a `CheckBox`, also for a setting that takes effect at once.
- Put actions that use the displayed results or selection below the list. Keep controls that find, add or filter items above it.
- A list is one scrolling list, never pages. Rows are made when they come into sight (`LazyRows`), and a list in which many
  can be picked is a `RangeList`: everything picked in a list of a million is one range.

- **Size matters too.** Keep the launcher and libraries small. Code that only tests or screenshots use goes into the developer
  copy: a file in `Cli\Diagnostics` or `Cli\Tests`, or for a few lines inside an app class, `#if TESTS`.

The `.editorconfig` file sets the basics (4 spaces, UTF-8). Beyond that:

- **Speed comes first, in every change.** SpaceTide is meant to be as fast as it can be, and stays so only if each
  change is. The scanners avoid an object per file: entries live in arrays indexed by number. Keep it that way in
  anything that runs once per file; give long work all the cores (a long sort whose comparison calls into Windows -
  File Explorer's order, the user's language - goes through `Core/ParallelSort.cs`); do nothing twice. Measure before
  and after, in turn on the same data (`--bench`, which also says how much processor time went to SpaceTide's own
  code and how much to Windows; `--bench-search`, `--bench-rename`, `--bench-cache`, `--reopen-test`), and include
  the results in your pull request. Keep public performance figures in the [scan](docs/benchmarks.md)
  and [transfer](docs/copy-benchmarks.md) reports. Preserve all features and safety checks.
- **Calls into Windows** are declared in a class marked `[SuppressUnmanagedCodeSecurity]` (most of them in
  `Core/Native.cs`): without it, .NET Framework checks permissions on every call, which cost a scan a quarter to a
  third of its own processor time.
- **One file per job, a few hundred lines each.** When a class grows past that, split it into `partial` files named
  after what each part does (`Snapshots.Format.cs`, `MainWindow.Scanning.cs`), moving whole sections unchanged.
- **Nothing is deleted without a confirmation** that says what and how much, and the Recycle Bin is the default.
  New cleanup targets start as "measure and open only" until their layout is verified.
- **Comments say why**, not what the next line does. Put measurements in your pull request, not in the code.
- **Do not rename what is stored**: settings keys, the saved-scan and snapshot formats, and the data folder name are
  read back by earlier installs.
- Keep text in the app short and plain: say what happens, in the words a non-technical user would use.
- **From right to left.** Lay a page out as for English: WPF turns its margins, columns and docks over with it, and
  `UI/Reading.cs` keeps names, paths and sizes in order inside a sentence. What code works out by itself asks
  `Reading`: `Along` for the arrow keys, `Side` for the side a chart opens on, `Drawn` with `dc.Write` for text a control
  draws. A block that shows nothing but a path gets `FlowDirection="LeftToRight"`, an icon that points along the line
  a place in `Reading.Pointing`, and a Windows message box its text from `TextRuns.Boxed`. A check measures with
  `MainWindow.Area`, not from the left edge of the window.
- Give adjacent controls and labels room with layout spacing. Use sentences for instructions and parentheses for
  related values, and avoid centered dots as inline separators.
- Use the shared `Badge` style for inline status labels so they stay centered at their content height beside taller controls.
- Use the shared padding for standard actions so text sits consistently in buttons across pages.
