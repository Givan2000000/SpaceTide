# Copy and move benchmarks

SpaceTide was fastest in **10 of 12** tests against File Explorer’s own copy, Robocopy, FastCopy and TeraCopy.
File Explorer’s copy, FastCopy and TeraCopy were slower in all 12. Robocopy led in the other two:

- Two 64 MiB files, on one SSD: 43.9 ms (/MT:16 /J) against 45.4 ms.
- Move 146 mixed files, every copy checked first (default), between two SSDs: 66.5 ms (/MT:32 /J) against 94.5 ms.

## Results

**Median milliseconds of eight runs, from launch until every file is on the drive.** Lower is faster.
Bold marks the fastest in a row. Robocopy ran with four settings (/MT:16 and /MT:32, each with and without /J),
and its column shows the fastest of the four. Small differences can turn around on another run.
[Every run of every program](copy-benchmarks.csv) is in one table.

### On one SSD

Both folders on the same Samsung 990 PRO.

| Selection | SpaceTide | Robocopy | Its fastest setting | FastCopy | Windows copy | TeraCopy |
| --- | ---: | ---: | --- | ---: | ---: | ---: |
| 100 office documents | **27.1** | 28.5 | /MT:32 | 120.1 | 239.1 | 1,405.7 |
| 146 mixed files | **66.7** | 69.4 | /MT:32 /J | 177.1 | 355.4 | 1,439.6 |
| 100 photo-sized files | **100.0** | 112.2 | /MT:16 | 220.2 | 353.7 | 1,558.8 |
| 10,000 project files | **574.6** | 1,070.3 | /MT:16 | 1,848.5 | 11,166.5 | 2,792.1 |
| Two 64 MiB files | 45.4 | **43.9** | /MT:16 /J | 127.3 | 109.3 | 1,418.3 |
| One 5 GiB file | **1,306.3** | 1,511.8 | /MT:16 /J | 1,462.8 | 2,210.1 | 3,428.8 |

### Between two SSDs

From one Samsung 990 PRO to another.

| Selection | SpaceTide | Robocopy | Its fastest setting | FastCopy | Windows copy | TeraCopy |
| --- | ---: | ---: | --- | ---: | ---: | ---: |
| 146 mixed files | **55.8** | 67.1 | /MT:32 /J | 169.5 | 357.4 | 1,436.6 |
| One 1,152 MiB file | **232.3** | 320.8 | /MT:32 /J | 351.6 | 594.8 | 1,789.2 |
| Move 146 mixed files, every copy checked first (default) | 94.5 | **66.5** | /MT:32 /J | 177.2 | 505.8 | 1,441.9 |
| Move 146 mixed files, without that check | **59.0** | 66.2 | /MT:32 /J | 178.2 | 505.2 | 1,491.2 |

### SSD to hard drive

From a Samsung 990 PRO to a WD Gold hard drive.

| Selection | SpaceTide | Robocopy | Its fastest setting | FastCopy | Windows copy | TeraCopy |
| --- | ---: | ---: | --- | ---: | ---: | ---: |
| 100 photo-sized files | **1,464.6** | 1,720.7 | /MT:32 | 1,695.7 | 1,921.7 | 2,920.4 |

### Hard drive to SSD

From a WD Gold hard drive to a Samsung 990 PRO.

| Selection | SpaceTide | Robocopy | Its fastest setting | FastCopy | Windows copy | TeraCopy |
| --- | ---: | ---: | --- | ---: | ---: | ---: |
| 146 mixed files | **1,149.5** | 1,375.9 | /MT:32 /J | 1,362.6 | 1,509.8 | 2,476.6 |

When SpaceTide moves files to another drive, it checks every copy before it removes the original. None of the
other programs did that here. The row “without that check” has SpaceTide do the same work as they do.

<details>
<summary>Time until each program finished</summary>

A program can end while Windows still holds part of its files in memory and writes them a moment later.
Robocopy without /J and TeraCopy work this way. Measured to that point, SpaceTide was fastest in 4 of 12.

**On one SSD**

Both folders on the same Samsung 990 PRO.

| Selection | SpaceTide | Robocopy | Its fastest setting | FastCopy | Windows copy | TeraCopy |
| --- | ---: | ---: | --- | ---: | ---: | ---: |
| 100 office documents | 21.4 | **18.6** | /MT:32 | 115.3 | 229.2 | 1,393.8 |
| 146 mixed files | 61.0 | **39.1** | /MT:32 | 162.6 | 316.6 | 1,395.3 |
| 100 photo-sized files | 94.8 | **60.7** | /MT:32 | 213.5 | 301.8 | 1,507.0 |
| 10,000 project files | **371.2** | 633.4 | /MT:16 | 1,493.5 | 10,711.7 | 2,324.8 |
| Two 64 MiB files | 42.8 | **28.6** | /MT:16 | 125.5 | 87.7 | 1,394.8 |
| One 5 GiB file | **1,302.5** | 1,509.8 | /MT:16 /J | 1,461.3 | 1,632.8 | 2,836.9 |

**Between two SSDs**

From one Samsung 990 PRO to another.

| Selection | SpaceTide | Robocopy | Its fastest setting | FastCopy | Windows copy | TeraCopy |
| --- | ---: | ---: | --- | ---: | ---: | ---: |
| 146 mixed files | 52.2 | **38.5** | /MT:16 | 158.9 | 317.1 | 1,397.5 |
| One 1,152 MiB file | **231.4** | 279.2 | /MT:16 | 350.1 | 323.0 | 1,517.3 |
| Move 146 mixed files, every copy checked first (default) | 89.3 | **44.2** | /MT:32 | 164.9 | 466.0 | 1,401.8 |
| Move 146 mixed files, without that check | 54.0 | **44.2** | /MT:16 | 165.9 | 466.0 | 1,452.7 |

**SSD to hard drive**

From a Samsung 990 PRO to a WD Gold hard drive.

| Selection | SpaceTide | Robocopy | Its fastest setting | FastCopy | Windows copy | TeraCopy |
| --- | ---: | ---: | --- | ---: | ---: | ---: |
| 100 photo-sized files | 1,416.0 | **61.5** | /MT:16 | 1,688.5 | 307.4 | 1,295.5 |

**Hard drive to SSD**

From a WD Gold hard drive to a Samsung 990 PRO.

| Selection | SpaceTide | Robocopy | Its fastest setting | FastCopy | Windows copy | TeraCopy |
| --- | ---: | ---: | --- | ---: | ---: | ---: |
| 146 mixed files | **1,145.8** | 1,354.0 | /MT:32 | 1,352.3 | 1,473.2 | 2,434.4 |

</details>

## What was used

- 22 December 2026, Windows 11 Pro x64 build 26300, AMD Ryzen 9 9950X3D. Two Samsung 990 PRO 4 TB NVMe SSDs
  and a WD Gold WD261KRYZ 26 TB hard drive, all NTFS. Every program read the files from the drive.
- SpaceTide 1.5.0 preview.
- Windows copy is the copy File Explorer uses (IFileOperation), started by
  [a small program](../scripts/windows-copy.cpp) without a progress window.
- Robocopy 10.0.26100.1 with /E, and /MOVE for moves.
- FastCopy 5.12.1, its command line program with /cmd=force_copy or force_move and /verify=FALSE.
- TeraCopy 4.0.5 with /SkipAll and /Close, its own check off.

| Selection | Files | Sizes |
| --- | ---: | --- |
| 100 office documents | 100 | From 8 KiB to 3 MiB, in 10 folders |
| 146 mixed files | 146 | 144 smaller files in 12 folders and two of 64 MiB |
| 100 photo-sized files | 100 | From 3 to 3.5 MiB, in 5 folders |
| 10,000 project files | 10,000 | Mostly under 16 KiB, up to 1 MiB, in 100 folders |
| Two 64 MiB files | 2 | |
| One 1,152 MiB file | 1 | |
| One 5 GiB file | 1 | |

Your drives, files and programs in the background will give other times.

[Benchmark script](../scripts/benchmark-copy.ps1) | [Transfer safeguards](how-it-works.md#checking-the-end-of-a-copy)
