# SpaceTide performance tests

## Desktop scan times

Times run from launch until the results are in the app's window, including startup and prompts.
Measured on 15 December 2026 on one Windows 11 Pro PC with a Ryzen 9 9950X3D.

| Median time and peak working set | 3.3 TB drive (admin) | 250,000 files (standard user) |
| --- | ---: | ---: |
| SpaceTide Free 1.4.0 | 1.41 s (365.7 MiB) | 0.52 s (101.6 MiB) |
| WizTree 4.34 | 6.56 s (2,282.3 MiB) | 1.03 s (161.4 MiB) |
| WinDirStat 2.9.3 | 7.29 s (2,062.8 MiB) | 0.56 s (124.2 MiB) |
| TreeSize Free 4.8.1 | 23.72 s (428.9 MiB) | 1.81 s (133.4 MiB) |

The drive test used administrator rights on a live NTFS system volume with about five million files
on a Crucial T705. The folder test used ordinary permissions on a Samsung 990 PRO with 5,100
subfolders and 250,000 generated 4 KiB files. The measurements above are medians of four drive
runs and eight folder runs per app, with a warm filesystem cache.
Small differences, especially on the folder, can turn around on another run or PC.

SpaceTide Free’s own drive timer reported a median 1.20 s. WizTree’s reported 4.61 s.
Built-in timers may start and stop at different points. Drive capacity describes the volume.
The apps read filesystem metadata.

### Process memory

These are medians in MiB. Windows tracked each app's peak from launch until five seconds after
we detected results. The other two columns show memory at that five-second mark. Each metric
has its own median.

| App | Test | Peak working set | Working set at +5 s | Peak private commit | Private commit at +5 s |
| --- | --- | ---: | ---: | ---: | ---: |
| SpaceTide Free 1.4.0 | Drive | 365.7 | 15.7 | 229.5 | 96.3 |
| SpaceTide Free 1.4.0 | Folder | 101.6 | 23.8 | 86.5 | 82.2 |
| WizTree 4.34 | Drive | 2,282.3 | 2,282.3 | 2,261.9 | 2,261.8 |
| WizTree 4.34 | Folder | 161.4 | 158.2 | 133.8 | 130.8 |
| WinDirStat 2.9.3 | Drive | 2,062.8 | 42.6 | 2,044.5 | 1,108.0 |
| WinDirStat 2.9.3 | Folder | 124.2 | 12.2 | 103.0 | 72.7 |
| TreeSize Free 4.8.1 | Drive | 428.9 | 418.8 | 382.2 | 371.7 |
| TreeSize Free 4.8.1 | Folder | 133.4 | 128.8 | 86.9 | 82.6 |

The working set counts resident pages, including shared libraries and mapped files. Private
commit counts memory Windows has agreed to back for the process. The measures overlap.
SpaceTide maps large index and treemap buffers to temporary files and releases cold pages.
Windows may still cache them. On a direct launch, rendering acceleration and some background
preparation can start on first input. These results describe an untouched scan. Browsing
the tree or using file tools can increase memory use.

SpaceTide had the lowest median peak private commit in both tests. The gap to TreeSize Free on the
folder was just 0.4 MiB, smaller than the variation between runs. Five seconds after the folder's results,
WinDirStat held the least private commit at 72.7 MiB. SpaceTide held 82.2 MiB.

[All 48 runs (CSV)](https://www.spacetide.app/scan-times-1.4.0.csv) | [Test method](https://www.spacetide.app/scan-method-1.4.0.txt)

## Scan and export

SpaceTide 1.5.0 preview took **151.5 ms** and WizTree 4.34 took **411.3 ms** at the median
to scan a folder and export 50,000 paths and logical sizes to CSV. Both commands
ran without elevation on a warm filesystem cache. Elapsed time includes process
startup, scanning, CSV writing and exit.

| Windows app | Eight runs in milliseconds | Median |
| --- | --- | ---: |
| SpaceTide 1.5.0 preview | 146.058, 151.627, 147.389, 151.664, 154.373, 151.833, 149.098, 151.472 | **151.5 ms** |
| WizTree 4.34 | 409.262, 403.853, 403.910, 413.994, 429.423, 410.492, 413.381, 412.053 | **411.3 ms** |

The exported paths and logical sizes matched the generated set in every run.
The 100 folders each held 500 files of 100 bytes, for a total of 5,000,000 bytes.
The two CSV formats include different fields. The comparison excludes allocated
sizes. File mix, permissions and cache state can change the result.

## Desktop engine

The 1.5.0 developer build used generated data. These times exclude starting the app.

| Workload | Run 1 | Run 2 | Run 3 | Median |
| --- | ---: | ---: | ---: | ---: |
| NTFS index, 2 million records (ms) | 347 | 344 | 347 | **347** |
| Search 3 million names (ms) | 1.7 | 1.6 | 1.8 | **1.7** |
| Plan 20,000 names (ms) | 15.4 | 17.6 | 15.9 | **15.9** |
| List, plan and rename 20,000 files (s) | 0.426 | 0.427 | 0.437 | **0.427** |
| Copy and verify 10,000 files of 16 KiB (s) | 0.52 | 0.44 | 0.47 | **0.47** |

Each NTFS result is the median of three unbuffered reads of a generated index.
All nine scans matched the in-memory reference entry for entry. Each search
result is the best of five attempts to find “report final” in memory, with 1,764
matches. All renamed files across 20 folders passed the undo and content checks.

## Browsing a saved scan

Opening Explore, Search and Largest files from a saved scan of 3 million entries peaked at
**85.1 to 88.5 MiB** of private working set in six runs. With shared and mapped pages, the median
peak was 216.2 MiB in three runs. A fresh scan and large file operations can use more. Measured with
SpaceTide 1.2.0.

## Test conditions

The export and engine results above are from 19 December 2026, the search from 25 December 2026, on
Windows 11 Pro x64 build 26300, Ryzen 9 9950X3D, 16 cores and 32 logical processors,
a 4 TB Samsung 990 PRO NVMe SSD with NTFS, and standard permissions.
The export used the unsigned SpaceTide 1.5.0 x64 preview. The signed desktop scan
comparison at the top of the page is from an earlier release.
Copies and moves beside File Explorer, Robocopy, FastCopy and TeraCopy have [a page of their own](copy-benchmarks.md).

[Benchmark source](../src/Spacetide/Cli/Diagnostics/CopyBench.cs)
