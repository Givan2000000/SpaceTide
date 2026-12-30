# Copy and move benchmarks

SpaceTide was fastest in **10 of 12** tests against File Explorer’s own copy, Robocopy, FastCopy and TeraCopy.
File Explorer’s copy, FastCopy and TeraCopy were slower in all 12. Robocopy led in the other two:

- Two 64 MiB files, on one SSD: 44.5 ms (/MT:16 /J) against 46.0 ms.
- Move 146 mixed files, every copy checked first (default), between two SSDs: 66.4 ms (/MT:32 /J) against 94.7 ms.

## Results

**Median milliseconds of eight runs, from launch until every file is on the drive.** Lower is faster.
Bold marks the fastest in a row. Robocopy ran with four settings (/MT:16 and /MT:32, each with and without /J),
and its column shows the fastest of the four. Small differences can turn around on another run.
[Every run of every program](copy-benchmarks.csv) is in one table.

### On one SSD

Both folders on the same Samsung 990 PRO.

| Selection | SpaceTide | Robocopy | Its fastest setting | FastCopy | Windows copy | TeraCopy |
| --- | ---: | ---: | --- | ---: | ---: | ---: |
| 100 office documents | **28.4** | 31.4 | /MT:16 | 129.3 | 247.0 | 1,404.3 |
| 146 mixed files | **69.1** | 71.0 | /MT:16 /J | 181.2 | 356.1 | 1,443.8 |
| 100 photo-sized files | **99.9** | 114.0 | /MT:16 | 224.9 | 360.4 | 1,455.3 |
| 10,000 project files | **940.6** | 1,564.0 | /MT:32 /J | 1,646.3 | 12,362.6 | 2,692.9 |
| Two 64 MiB files | 46.0 | **44.5** | /MT:16 /J | 131.6 | 107.4 | 1,335.3 |
| One 5 GiB file | **1,299.5** | 1,521.7 | /MT:32 /J | 1,475.9 | 2,222.6 | 3,568.9 |

### Between two SSDs

From one Samsung 990 PRO to another.

| Selection | SpaceTide | Robocopy | Its fastest setting | FastCopy | Windows copy | TeraCopy |
| --- | ---: | ---: | --- | ---: | ---: | ---: |
| 146 mixed files | **55.3** | 67.3 | /MT:16 /J | 176.8 | 362.4 | 1,448.7 |
| One 1,152 MiB file | **227.9** | 326.5 | /MT:32 /J | 354.8 | 611.0 | 1,697.5 |
| Move 146 mixed files, every copy checked first (default) | 94.7 | **66.4** | /MT:32 /J | 180.2 | 508.2 | 1,432.5 |
| Move 146 mixed files, without that check | **59.7** | 66.6 | /MT:16 /J | 182.6 | 506.8 | 1,433.4 |

### SSD to hard drive

From a Samsung 990 PRO to a WD Gold hard drive.

| Selection | SpaceTide | Robocopy | Its fastest setting | FastCopy | Windows copy | TeraCopy |
| --- | ---: | ---: | --- | ---: | ---: | ---: |
| 100 photo-sized files | **1,473.8** | 1,736.8 | /MT:32 | 2,043.7 | 2,042.4 | 3,085.2 |

### Hard drive to SSD

From a WD Gold hard drive to a Samsung 990 PRO.

| Selection | SpaceTide | Robocopy | Its fastest setting | FastCopy | Windows copy | TeraCopy |
| --- | ---: | ---: | --- | ---: | ---: | ---: |
| 146 mixed files | **1,222.9** | 1,400.6 | /MT:32 | 1,366.2 | 1,534.3 | 2,414.4 |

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
| 100 office documents | 23.0 | **20.8** | /MT:32 | 123.9 | 236.2 | 1,392.2 |
| 146 mixed files | 63.2 | **38.8** | /MT:16 | 170.3 | 316.6 | 1,404.2 |
| 100 photo-sized files | 95.5 | **61.5** | /MT:32 | 219.2 | 308.1 | 1,403.1 |
| 10,000 project files | **527.9** | 1,391.0 | /MT:32 | 1,114.1 | 11,931.0 | 2,277.6 |
| Two 64 MiB files | 43.9 | **29.4** | /MT:16 | 129.6 | 86.6 | 1,312.2 |
| One 5 GiB file | **1,298.0** | 1,520.1 | /MT:32 /J | 1,473.4 | 1,591.1 | 2,918.7 |

**Between two SSDs**

From one Samsung 990 PRO to another.

| Selection | SpaceTide | Robocopy | Its fastest setting | FastCopy | Windows copy | TeraCopy |
| --- | ---: | ---: | --- | ---: | ---: | ---: |
| 146 mixed files | 51.7 | **39.4** | /MT:16 | 166.2 | 323.4 | 1,410.1 |
| One 1,152 MiB file | **227.4** | 280.6 | /MT:32 | 353.4 | 324.1 | 1,416.5 |
| Move 146 mixed files, every copy checked first (default) | 89.1 | **44.0** | /MT:16 | 169.8 | 468.8 | 1,394.9 |
| Move 146 mixed files, without that check | 54.9 | **44.0** | /MT:16 | 171.2 | 464.6 | 1,395.9 |

**SSD to hard drive**

From a Samsung 990 PRO to a WD Gold hard drive.

| Selection | SpaceTide | Robocopy | Its fastest setting | FastCopy | Windows copy | TeraCopy |
| --- | ---: | ---: | --- | ---: | ---: | ---: |
| 100 photo-sized files | 1,363.2 | **60.7** | /MT:32 | 1,927.1 | 311.1 | 1,400.7 |

**Hard drive to SSD**

From a WD Gold hard drive to a Samsung 990 PRO.

| Selection | SpaceTide | Robocopy | Its fastest setting | FastCopy | Windows copy | TeraCopy |
| --- | ---: | ---: | --- | ---: | ---: | ---: |
| 146 mixed files | **1,218.7** | 1,362.7 | /MT:32 | 1,359.5 | 1,498.2 | 2,374.7 |

</details>

## What was used

- 29 December 2026, Windows 11 Pro x64 build 26300, AMD Ryzen 9 9950X3D. Two Samsung 990 PRO 4 TB NVMe SSDs
  and a WD Gold WD261KRYZ 26 TB hard drive, all NTFS. Every program read the files from the drive.
- SpaceTide 1.6.0.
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
