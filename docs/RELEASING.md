# SpaceTide Windows releases

## Code signing policy

Zitah LLC builds, signs and publishes SpaceTide's Windows downloads: the full app, its installer and portable ZIP,
and SpaceTide Free. The official downloads come from [spacetide.app](https://www.spacetide.app/get). Every
distributed EXE and DLL must have a valid, timestamped signature from Zitah LLC before publication. Copies you build yourself from this source are unsigned.

Zitah LLC maintains SpaceTide through [zitahdev](https://github.com/zitahdev). The maintainer reviews outside
changes, reviews the source revision of each release and approves its signing. Ordinary CI builds the app and runs
the fixtures; it publishes no binaries. [Privacy policy](https://www.spacetide.app/privacy)

`scripts/check-release.ps1` checks the product metadata, timestamped Zitah LLC signatures and portable ZIP
contents before publication. The x64 package contains `SpaceTide.exe`, `SpaceTide.exe.config`,
`SpaceTide.dll`, `SpaceTide.Transfer.dll`, `SpaceTide.Explorer.dll` and `SpaceTide.Hash.dll`. Keep the matching files together.

1. Sign and timestamp `SpaceTide.Hash.dll` first. Pass its path to
   `.\src\Launcher\build.ps1 -HashLibrary` so the desktop embeds the final file digest.
2. Sign and timestamp the launcher and the three remaining DLLs. Supply the signed
   launcher to `.\build.ps1 -Package -SignedExecutable` from a directory outside `dist`.
3. Sign and timestamp the installer. Put the final installer and portable ZIP beside the
   signed launcher, its configuration and all four signed DLLs. Run
   `.\scripts\check-release.ps1 -Directory <release-folder> -Version <version> -WriteChecksums`.
   The check compares the ZIP contents with the approved files before writing `SHA256SUMS.txt`
   for the signed installer and ZIP. Signing changes the installer checksum.

The separate AnyCPU desktop and x64 helper layout is available with `-PasteExecutable`.
Both executables and the paired acceleration library require signing for distribution.

## Verify a download

Check the installer and all executables and libraries extracted from the portable ZIP. Each must
show `Valid`, Zitah LLC as the signer and a timestamp.

```powershell
Get-ChildItem -File .\SpaceTide*.exe, .\SpaceTide*.dll | Get-AuthenticodeSignature |
    Select-Object Path, Status, SignerCertificate, TimeStamperCertificate
```

Compare each download with the SHA-256 the site shows beside it, using `Get-FileHash <download> -Algorithm SHA256`.

## Reporting false positives

- Submit a Defender false positive through the [Microsoft file submission portal](https://www.microsoft.com/wdsi/filesubmission). For a site listing, use the [Google Search Console Security Issues report](https://support.google.com/webmasters/answer/9044101) to request review.
