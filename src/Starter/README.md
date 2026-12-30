# SpaceTide setup downloader

This is the source for the small `SpaceTide-setup.exe` signed by Zitah LLC. It is part of SpaceTide
and is licensed under the [GNU GPL version 3](../../LICENSE.md).

The downloader stays the same across app releases. Running it requires an internet connection.
With its original filename it fetches the current **SpaceTide Free** installer. The full desktop app
can also be [built from source](https://github.com/zitahdev/SpaceTide#build).

## What it does

1. It contacts `https://www.spacetide.app/api/setup` over HTTPS. It sends the Windows version and
   processor architecture. If a buyer's filename contains a license key, it sends the key to that
   server for verification. **Keep personalized filenames private.**
2. It downloads the installer into a new temporary folder and checks its size, SHA-256, Windows
   signature, publisher and edition. A failed check stops the installation.
3. It starts the verified installer and waits for it to finish before cleaning up the temporary files.

The [download verification guide](https://github.com/zitahdev/SpaceTide/blob/main/docs/RELEASING.md#verify-a-download) lists the SHA-256
of the signed downloader. Local builds are unsigned and have a different checksum.

## Build on Windows

Install Visual Studio 2022 or Build Tools with the MSVC x86/x64 C++ tools and Windows SDK.
From the repository root, run this in PowerShell.

```powershell
.\src\Starter\build.ps1
```

The result is `src\Starter\bin\Release\SpaceTide-setup.exe`. The script uses the app icon in
`src\Spacetide\Assets` and builds the language table from [words.tsv](words.tsv).
No signing credentials, license key or web server are needed to compile it.

## Test locally

Use Node.js 20 or later and the separate test build. Supply the paths to the signed full and Free
offline installers in that order. The tests use a local server and a synthetic license. They verify
both installers without running either one. A temporary stand-in checks that launching works.

```powershell
.\src\Starter\build.ps1 -Tests
$run = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([guid]::NewGuid().ToString()))
node .\src\Starter\test.mjs .\src\Starter\bin\Tests\SpaceTide-setup.exe $run.FullName $fullInstaller $freeInstaller
```

The test build has controls for simulating failures. Never distribute it. Keep the test files,
offline installers and signing credentials out of Git.
