# SpaceTide performance tests

## Desktop scan times

Median times from launch until the results are in the app's window. Lower is faster.

| Median time and peak working set | 3.3 TB drive (admin) | 250,000 files (standard user) |
| --- | ---: | ---: |
| SpaceTide Free 1.4.0 | 1.41 s (365.7 MiB) | 0.52 s (101.6 MiB) |
| WizTree 4.34 | 6.56 s (2,282.3 MiB) | 1.03 s (161.4 MiB) |
| WinDirStat 2.9.3 | 7.29 s (2,062.8 MiB) | 0.56 s (124.2 MiB) |
| TreeSize Free 4.8.1 | 23.72 s (428.9 MiB) | 1.81 s (133.4 MiB) |

Small differences, especially on the folder, can turn around on another run or PC.

### Process memory

Medians in MiB: the peak during the scan, and what was still held five seconds after the results.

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
Windows may still cache them. Browsing the tree or using file tools can increase memory use.

SpaceTide had the lowest median peak private commit in both tests. The gap to TreeSize Free on the
folder was just 0.4 MiB, smaller than the variation between runs. Five seconds after the folder's results,
WinDirStat held the least private commit at 72.7 MiB. SpaceTide held 82.2 MiB.

[All 48 runs (CSV)](https://www.spacetide.app/scan-times-1.4.0.csv)

## Scan and export

SpaceTide 1.5.0 preview took **151.5 ms** and WizTree 4.34 took **411.3 ms** at the median
to scan a folder and export 50,000 paths and logical sizes to CSV, from start to exit.

| Windows app | Eight runs in milliseconds | Median |
| --- | --- | ---: |
| SpaceTide 1.5.0 preview | 146.058, 151.627, 147.389, 151.664, 154.373, 151.833, 149.098, 151.472 | **151.5 ms** |
| WizTree 4.34 | 409.262, 403.853, 403.910, 413.994, 429.423, 410.492, 413.381, 412.053 | **411.3 ms** |

Both lists were complete in every run. The two CSV formats include different fields.

## Desktop engine

SpaceTide 1.5.0 developer build, without starting the app.

| Workload | Run 1 | Run 2 | Run 3 | Median |
| --- | ---: | ---: | ---: | ---: |
| NTFS index, 2 million records (ms) | 347 | 344 | 347 | **347** |
| Search 3 million names (ms) | 1.7 | 1.6 | 1.8 | **1.7** |
| Plan 20,000 names (ms) | 15.4 | 17.6 | 15.9 | **15.9** |
| List, plan and rename 20,000 files (s) | 0.426 | 0.427 | 0.437 | **0.427** |
| Copy and verify 10,000 files of 16 KiB (s) | 0.52 | 0.44 | 0.47 | **0.47** |

## Emptying the Recycle Bin

The same 10,000 deleted files each time, SpaceTide and Windows in turn, from the start of emptying until the
Recycle Bin was empty.

| Program | Seven runs in seconds | Median |
| --- | --- | ---: |
| SpaceTide 1.6.0 | 0.17, 0.14, 0.19, 0.14, 0.14, 0.12, 0.13 | **0.14 s** |
| Windows | 1.51, 1.27, 1.63, 1.30, 1.28, 2.80, 1.27 | **1.30 s** |

## Browsing a saved scan

Opening Explore, Search and Largest files from a saved scan of 3 million entries peaked at
**85.1 to 88.5 MiB** of private working set in six runs. With shared and mapped pages, the median
peak was 216.2 MiB in three runs. A fresh scan and large file operations can use more. Measured with
SpaceTide 1.2.0.

## What was used

- Windows 11 Pro x64, AMD Ryzen 9 9950X3D, 16 cores and 32 logical processors. For the scans and the export,
  the folder lists were already in Windows' cache.
- Desktop scans, 15 December 2026: the 3.3 TB drive is a Crucial T705 with about five million files, scanned
  as administrator. The folder is on a Samsung 990 PRO and holds 250,000 files of 4 KiB in 5,100 subfolders,
  scanned as a standard user. All drives are NTFS.
- Scan and export, 19 December 2026: 50,000 files of 100 bytes in 100 folders on a 4 TB Samsung 990 PRO,
  standard user, SpaceTide 1.5.0 preview.
- Recycle Bin: 29 December 2026, one deleted folder with 10,000 files of 4 KiB in 400 subfolders, on a 4 TB
  Samsung 990 PRO. Windows is its own function for emptying the Recycle Bin, without its window.
- Desktop engine: 19 December 2026, the search 25 December 2026, on the same Samsung 990 PRO. Generated data.

Copies and moves beside File Explorer, Robocopy, FastCopy and TeraCopy have [a page of their own](copy-benchmarks.md).

[Benchmark source](../src/Spacetide/Cli/Diagnostics/CopyBench.cs)
