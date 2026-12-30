# SpaceTide Windows releases

## Code signing policy

Zitah LLC builds, signs and publishes SpaceTide's Windows downloads: the full app, its installer and portable ZIP,
and SpaceTide Free. The official downloads come from [spacetide.app](https://www.spacetide.app/get).
The [SpaceTide project on SourceForge](https://sourceforge.net/projects/spacetide/) also distributes
the same signed [setup downloader](../src/Starter). Every
distributed EXE and DLL must have a valid, timestamped signature from Zitah LLC before publication. Copies you build yourself from this source are unsigned.

Zitah LLC maintains SpaceTide through [zitahdev](https://github.com/zitahdev). The maintainer reviews outside
changes, reviews the source revision of each release and approves its signing. Release builds and tests run
locally on Windows. The public source builds the full app. SpaceTide Free is packaged separately with the
[Free edition limits](../README.md#free). [Privacy policy](https://www.spacetide.app/privacy)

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

## Prepare the GitHub release

1. Sign the release commit and the annotated version tag with a [Git signing key](https://docs.github.com/en/authentication/managing-commit-signature-verification/about-commit-signature-verification).
   Check that the tag points to the reviewed commit. Git signatures identify the source. The Windows signatures
   identify the publisher of the downloads.
2. [Run the desktop tests](../CONTRIBUTING.md#testing-a-change) for that version. Keep the report private.
   After the package checks above, generate a summary with the report and the signed Free files from the same release.
   Set `$downloader` to the original, signed `SpaceTide-setup.exe` from the [public download page](https://www.spacetide.app/get).
   Keep that file unchanged across releases. Do not rebuild, re-sign or replace it when the app version changes.

   ```powershell
   .\scripts\release-checks.ps1 -Version $version -FixtureReport $report -FreeDirectory $freeDirectory -Downloader $downloader
   ```

3. Review the counts and any skipped checks. Match each SHA-256 against the actual download. Check vendor
   reports for the downloader, offline installer and ZIP separately and investigate any warnings. The script
   runs locally and uploads nothing. Never submit paid packages, purchase links or raw logs.
4. Add the reviewed summary to the draft release notes. Attach a copy as `SpaceTide-<version>-checks.md`
   before publishing. [Immutable releases](https://docs.github.com/en/code-security/concepts/supply-chain-security/immutable-releases)
   lock the tag and attached files at publication. The release notes can still be edited. The hashes in the
   attachment let readers check the downloads hosted on spacetide.app.

## Verify a download

The main download is **SpaceTide-setup.exe** (212 KB). It stays the same across releases and fetches the latest
installer for your edition. It checks that file's SHA-256, Windows signature, publisher and edition before opening it.
If you need a specific version, use that release's offline installer or portable ZIP. Each file has its own hash.

The downloader's SHA-256 is `1d2d093eef127fda14b8745b6039397a1bd0a3863fe706cbebcbb24d5ffcdd26`.
If your file name includes a license key, keep the name private.

Before running the installer, right-click it in File Explorer and choose **Properties → Digital Signatures**.
Select **Zitah LLC** and open **Details**. Windows should report that the signature is valid.
For a portable ZIP, check the ZIP's SHA-256 first, then check each EXE and DLL after extraction.

Find the matching version on the [releases page](https://github.com/zitahdev/SpaceTide/releases) for Free
or on your download page for the full app. Compare the SHA-256 of the file you downloaded with the one
listed for that package. A matching hash confirms you have the published file. If your antivirus
flags it, leave it closed and [report the warning](../SECURITY.md).

In PowerShell, open the folder containing the download and replace `<download>` with its file name.
For the signature check, run the second command in the folder with the installer or the extracted files.
Look for `Valid`, Zitah LLC as the signer and a timestamp.

```powershell
Get-FileHash -LiteralPath '<download>' -Algorithm SHA256
Get-ChildItem -File .\SpaceTide*.exe, .\SpaceTide*.dll | Get-AuthenticodeSignature |
    Select-Object Path, Status, SignerCertificate, TimeStamperCertificate
```

If a hash differs or a signature is missing or invalid, do not run the file.
[Report the problem privately](../SECURITY.md).

## Reporting false positives

- Submit a Defender false positive through the [Microsoft file submission portal](https://www.microsoft.com/wdsi/filesubmission). For a site listing, use the [Google Search Console Security Issues report](https://support.google.com/webmasters/answer/9044101) to request review.
