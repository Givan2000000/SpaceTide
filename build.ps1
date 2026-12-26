<#
.SYNOPSIS
    Builds SpaceTide.  Requires Visual Studio 2019/2022 or the free "Build Tools for Visual Studio"
    (MSBuild + C# compiler).  The .NET Framework 4.8 Developer Pack is optional.

.EXAMPLE
    .\build.ps1                 # Release build -> src\Spacetide\bin\Release\SpaceTide.exe
    .\build.ps1 -Configuration Debug
    .\build.ps1 -Tests          # also builds src\Spacetide\bin\Tests\SpaceTide.exe, the developer copy: the same
                                # program plus the tests (--fixtures), the checks and benchmarks (--selftest,
                                # --verify-*, --bench*) and the screenshot and timing modes (--render-all,
                                # --scan-test, --tray-test), which the app leaves out to stay small
    .\build.ps1 -Package        # x64 launcher, desktop and native DLLs. Requires the .NET Framework 4.8 SDK,
                                # C++ x64 tools, Windows SDK, .NET 10 SDK and Inno Setup 6.7 or newer.
                                # -SignedExecutable points to the signed launcher beside its matching files.
                                # -PasteExecutable selects the separate helper layout for compatibility.
                                # dist\SpaceTide-<version>-setup.exe, the installer (needs Inno Setup 6.7), and
                                # dist\SpaceTide-<version>-portable.zip, the portable copy, which is also unzipped
                                # in dist\SpaceTide-<version>\, ready to run. Older packages in dist are removed
                                # first, so what is there is always this build; dist\BUILD.txt says when and from what.
#>
param(
    [ValidateSet('Release', 'Debug')] [string] $Configuration = 'Release',
    [switch] $Package,
    [switch] $Tests,
    [string] $SignedExecutable,
    [string] $PasteExecutable,
    [string] $HashLibrary
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$project = Join-Path $root 'src\Spacetide\Spacetide.csproj'

function Find-MSBuild {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path $vswhere) {
        $path = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
        if ($path) { return $path }
    }
    $cmd = Get-Command msbuild.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    throw 'MSBuild was not found. Install "Build Tools for Visual Studio" (free) from https://visualstudio.microsoft.com/downloads/'
}

# Inno Setup 6's compiler, which makes the installer: where its own uninstall entry says it is (it installs for one
# user or for all), else on the PATH.
function Find-InnoCompiler {
    foreach ($key in 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1',
                     'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1',
                     'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1') {
        $dir = (Get-ItemProperty $key -ErrorAction SilentlyContinue).InstallLocation
        if ($dir -and (Test-Path (Join-Path $dir 'ISCC.exe'))) { return Join-Path $dir 'ISCC.exe' }
    }
    $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    throw 'Inno Setup 6.7 or newer was not found, and -Package needs it for the installer. Install it (free): winget install --id JRSoftware.InnoSetup -e'
}

# a text file for people on Windows: with Windows' line ends, whatever the checkout has
function Copy-Text([string] $from, [string] $to) {
    $text = [IO.File]::ReadAllText($from) -replace "`r?`n", "`r`n"
    [IO.File]::WriteAllText($to, $text, (New-Object Text.UTF8Encoding $false))
}

# The license as a text file: word for word, with a line under each heading instead of Markdown's marks.
function Write-LicenseText([string] $from, [string] $to) {
    $text = [IO.File]::ReadAllText($from) -replace "`r?`n", "`n"
    $text = [regex]::Replace($text, '(?m)^(#+) (.*)$', {
        param($m)
        $m.Groups[2].Value + "`n" + $(if ($m.Groups[1].Length -eq 1) { '=' } else { '-' }) * $m.Groups[2].Length
    })
    [IO.File]::WriteAllText($to, ($text -replace "`n", "`r`n"), (New-Object Text.UTF8Encoding $false))
}

# The license as the installer's license page shows it, one file for each language: what it says in short, in that
# language (a line of installer\license-summary.tsv), then the text of LICENSE.md word for word, its headings set as
# headings and its paragraphs flowing in the box, rather than Markdown's marks and the line ends of the file.
function Write-LicensePages([string] $from, [string] $summary, [string] $folder) {
    function Escape([string] $text) {
        $out = New-Object Text.StringBuilder
        foreach ($c in $text.ToCharArray()) {
            $code = [int]$c
            if ($c -eq '\' -or $c -eq '{' -or $c -eq '}') { [void]$out.Append('\').Append($c) }
            elseif ($code -gt 127) { [void]$out.Append('\u').Append($(if ($code -gt 32767) { $code - 65536 } else { $code })).Append('?') }
            else { [void]$out.Append($c) }
        }
        $out.ToString()
    }
    $license = New-Object Text.StringBuilder
    foreach ($block in [IO.File]::ReadAllText($from).Trim() -split '\r?\n[ \t]*\r?\n') {
        $lines = @($block -split '\r?\n' | ForEach-Object { $_.Trim() })
        if ($lines[0] -match '^(#{1,3}) (.*)$') {
            $style = @{ 1 = '\sb160\sa80\b\fs24'; 2 = '\sb260\sa60\b\fs21'; 3 = '\sb200\sa40\b\fs19' }[$Matches[1].Length]
            [void]$license.Append("\pard\keepn$style " + (Escape $Matches[2]) + "\b0\par`r`n")
        }
        elseif ($lines[0] -match '^(\d+)\. (.*)$') {
            $rest = Escape ((@($Matches[2]) + $lines[1..($lines.Count)] | Where-Object { $_ }) -join ' ')
            [void]$license.Append("\pard\li360\fi-360\tx360\sa80\fs18 $($Matches[1]).\tab $rest\par`r`n")
        }
        else { [void]$license.Append("\pard\sa120\fs18 $(Escape ($lines -join ' '))\par`r`n") }
    }
    # (Segoe UI has no letters for these)
    $fonts = @{ bn = 'Nirmala UI'; hi = 'Nirmala UI'; ja = 'Yu Gothic UI'; ko = 'Malgun Gothic'; th = 'Leelawadee UI'; zh = 'Microsoft YaHei UI' }
    foreach ($line in [IO.File]::ReadAllLines($summary)) {
        $language, $title, $short, $points = $line -split "`t"
        $note = $points[-1]
        $font = if ($fonts[$language]) { $fonts[$language] } else { 'Segoe UI' }
        $side = if ($language -in 'ar', 'fa', 'ur') { '\rtlpar\qr\ri360' } else { '\li360' }
        $way = if ($language -in 'ar', 'fa', 'ur') { '\rtlpar\qr' } else { '' }
        $rtf = New-Object Text.StringBuilder
        [void]$rtf.Append("{\rtf1\ansi\deff0{\fonttbl{\f0\fswiss Segoe UI;}{\f1\fswiss $font;}{\f2\fswiss Segoe UI Symbol;}}\viewkind4\uc1`r`n")
        [void]$rtf.Append("\pard$way\sa60\f1\b\fs28 $(Escape $title)\par`r`n\pard$way\sa60\fs21 $(Escape $short)\b0\par`r`n")
        for ($i = 0; $i -lt $points.Count - 1; $i++) {
            $mark = if ($i -lt 2) { '\u10003?' } elseif ($i -eq 2) { '\u10005?' } else { '\u8226?' }   # allowed, not allowed, to know
            [void]$rtf.Append("\pard$side\fi-360\tx360\sa50\fs19\f2 $mark\f1\tab $(Escape $points[$i])\par`r`n")
        }
        [void]$rtf.Append("\pard$way\sb120\sa200\fs18\i $(Escape $note)\i0\par`r`n\f0`r`n").Append($license).Append('}')
        [IO.File]::WriteAllText((Join-Path $folder "LICENSE.$language.rtf"), $rtf.ToString(), (New-Object Text.ASCIIEncoding))
    }
}

if ($PasteExecutable -and -not $Package) { throw '-PasteExecutable requires -Package.' }
if ($SignedExecutable -and -not $Package) { throw '-SignedExecutable requires -Package.' }
$launcher = $Package -and !$PasteExecutable
if ($launcher -and $Configuration -ne 'Release') { throw 'The x64 launcher requires Release.' }
$iscc = if ($Package) { Find-InnoCompiler }    # before anything is built or removed
$msbuild = Find-MSBuild
$hashArgs = @()
$hashName = 'SpaceTide.Hash.dll'
if (!$HashLibrary -and !$SignedExecutable) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    # The C++ build uses the x64 developer shell added in VS 2022 17.1 and the SDK's C headers.
    # With only the desktop tools installed, keep building the standalone desktop app.
    $kits = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots' -ErrorAction SilentlyContinue).KitsRoot10
    if ($kits -and (Test-Path "$kits\Include\*\ucrt\string.h") -and (Test-Path $vswhere) -and
        (& $vswhere -latest -products * -version '[17.1,)' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath)) {
        & "$root\src\NativeHash\build.ps1"
        $HashLibrary = Join-Path $root "src\NativeHash\bin\$hashName"
    }
    elseif ($launcher) { throw 'The x64 package needs Visual Studio 2022 17.1 or later with the x64 C++ tools and Windows SDK.' }
}
if ($HashLibrary) {
    $hashDll = Get-Item -LiteralPath $HashLibrary
    if ($hashDll.Name -cne $hashName) { throw "Expected $hashName." }
    $digestDir = New-Item -ItemType Directory -Force "$root\src\Spacetide\obj\$Configuration"
    $digest = Join-Path $digestDir.FullName 'Hash.sha256'
    $sha = [Security.Cryptography.SHA256]::Create()
    try { [IO.File]::WriteAllBytes($digest, $sha.ComputeHash([IO.File]::ReadAllBytes($hashDll.FullName))) }
    finally { $sha.Dispose() }
    $hashArgs += "/p:HashDigest=$digest"
}
Write-Host "Using $msbuild"
& $msbuild $project /nologo /m /v:minimal /p:Configuration=$Configuration /p:Platform=AnyCPU /restore:false @hashArgs
if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)" }

$exe = Join-Path $root "src\Spacetide\bin\$Configuration\SpaceTide.exe"
if ($HashLibrary) { Copy-Item -LiteralPath $hashDll.FullName -Destination (Split-Path $exe) -Force }
Write-Host "Built $exe"

if ($Tests) {
    & $msbuild $project /nologo /m /v:minimal /p:Configuration=$Configuration /p:Platform=AnyCPU /restore:false `
        '/p:Tests=true' '/p:OutputPath=bin\Tests\' '/p:IntermediateOutputPath=obj\Tests\' @hashArgs
    if ($LASTEXITCODE -ne 0) { throw "Test build failed ($LASTEXITCODE)" }
    if ($HashLibrary) { Copy-Item -LiteralPath $hashDll.FullName -Destination "$root\src\Spacetide\bin\Tests" -Force }
    Write-Host "Built $(Join-Path $root 'src\Spacetide\bin\Tests\SpaceTide.exe') (the developer copy: --help lists its tests and checks)"
}

if ($Package) {
    # dist holds what is handed out for a version, all made together from the same build - so none can be newer
    # than another:
    #   SpaceTide-<version>-setup.exe      the installer (installer\Spacetide.iss)
    #   SpaceTide-<version>-portable.zip   the portable copy: the program, its licenses, README.txt and portable.txt,
    #                                      which keeps display preferences beside the program and scans on this PC
    #   SpaceTide-<version>\               the same files, ready to run
    # plus SHA256SUMS.txt for unsigned previews. For releases, hash the installer after signing.
    $desktopVersion = (Get-Item $exe).VersionInfo
    $version = $desktopVersion.ProductVersion
    if ($SignedExecutable) {
        $signed = Get-Item -LiteralPath $SignedExecutable
        if ($signed.Name -ne 'SpaceTide.exe' -or $signed.VersionInfo.ProductName -cne 'SpaceTide' -or
            $signed.VersionInfo.FileDescription -cne 'SpaceTide' -or $signed.VersionInfo.ProductVersion -cne $version -or
            $signed.VersionInfo.FileVersion -cne $desktopVersion.FileVersion) { throw 'Signed app does not match this release.' }
        $signature = Get-AuthenticodeSignature -LiteralPath $signed.FullName
        if ($signature.Status -ne 'Valid' -or -not $signature.TimeStamperCertificate) {
            throw 'Packaging the signed release requires a valid, timestamped app signature.'
        }
        $exe = $signed.FullName
    }
    if ($launcher) {
        if (!$SignedExecutable) {
            & "$root\src\Launcher\build.ps1" -HashLibrary $hashDll.FullName
            $exe = Join-Path $root 'src\Launcher\bin\Release\SpaceTide.exe'
        }
        $runtime = @(& "$root\scripts\check-launcher.ps1" -Directory (Split-Path $exe) -Version $version -AllowUnsignedPreview:(!$SignedExecutable))
        if ($HashLibrary -and (Get-FileHash -LiteralPath $hashDll.FullName).Hash -ne
            (Get-FileHash -LiteralPath (Join-Path (Split-Path $exe) $hashName)).Hash) {
            throw 'The supplied acceleration library differs from the launcher package.'
        }
    }
    else {
        $hashSource = if ($HashLibrary) { $hashDll.FullName }
        & "$root\scripts\check-hash-library.ps1" -Desktop $exe -Library $hashSource -AllowUnsignedPreview:(!$SignedExecutable)
        $paste = Get-Item -LiteralPath $PasteExecutable
        if ($paste.Name -ne 'SpaceTideHelper.exe' -or $paste.VersionInfo.ProductName -cne 'SpaceTide' -or
            $paste.VersionInfo.OriginalFilename -cne $paste.Name -or $paste.VersionInfo.CompanyName -cne $desktopVersion.CompanyName -or
            $paste.VersionInfo.FileDescription -cne 'SpaceTideHelper' -or $paste.VersionInfo.ProductVersion -cne $version -or
            $paste.VersionInfo.FileVersion -cne $desktopVersion.FileVersion) {
            throw 'Paste helper does not match this release.'
        }
        if ($SignedExecutable) {
            $helperSignature = Get-AuthenticodeSignature -LiteralPath $paste.FullName
            if ($helperSignature.Status -ne 'Valid' -or -not $helperSignature.TimeStamperCertificate -or
                $helperSignature.SignerCertificate.Subject -cne $signature.SignerCertificate.Subject) {
                throw 'Paste must be signed and timestamped by the same publisher as the app.'
            }
        }
    }
    $dist = Join-Path $root 'dist'
    $folder = Join-Path $dist "SpaceTide-$version"
    $zip = Join-Path $dist "SpaceTide-$version-portable.zip"
    $setup = Join-Path $dist "SpaceTide-$version-setup.exe"
    # only one build in dist: the packages of earlier builds (also under the app's old name) go first
    New-Item -ItemType Directory -Force $dist | Out-Null
    Get-ChildItem $dist -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -like 'SpaceTide-*' -or $_.Name -like 'SystemCleaner-*' -or $_.Name -in 'SHA256SUMS.txt', 'BUILD.txt' } |
        ForEach-Object {
            $path = $_.FullName
            try { Remove-Item -LiteralPath $path -Recurse -Force -ErrorAction Stop }
            catch { throw "Could not remove $path. Close SpaceTide if it is running from there, then run this again." }
        }
    New-Item -ItemType Directory -Force $folder | Out-Null
    try { Copy-Item $exe $folder -Force -ErrorAction Stop }
    catch { throw "Could not replace $folder\SpaceTide.exe. Close SpaceTide if it is running from there, then run this again." }
    Write-LicenseText (Join-Path $root 'LICENSE.md') (Join-Path $folder 'LICENSE.txt')
    $licensePages = (New-Item -ItemType Directory -Force "$root\src\Spacetide\obj\$Configuration\License").FullName   # for the installer
    Write-LicensePages (Join-Path $root 'LICENSE.md') (Join-Path $root 'installer\license-summary.tsv') $licensePages
    Copy-Text (Join-Path $root 'THIRD-PARTY-NOTICES.txt') (Join-Path $folder 'THIRD-PARTY-NOTICES.txt')
    Copy-Text (Join-Path $root 'installer\README.txt') (Join-Path $folder 'README.txt')
    Copy-Text (Join-Path $root 'installer\portable.txt') (Join-Path $folder 'portable.txt')
    $files = 'SpaceTide.exe', 'LICENSE.txt', 'THIRD-PARTY-NOTICES.txt', 'README.txt', 'portable.txt' | ForEach-Object { Join-Path $folder $_ }
    $installerArgs = @("/DLicensePages=$licensePages", "/DLicenseText=$folder\LICENSE.txt")
    if ($launcher) {
        foreach ($part in $runtime) {
            if ($part.Name -eq 'SpaceTide.exe') { continue }
            Copy-Item -LiteralPath $part.FullName -Destination $folder
            $files += Join-Path $folder $part.Name
        }
        $installerArgs += "/DSourceLauncher=$folder"
    }
    else {
        Copy-Item -LiteralPath $paste.FullName -Destination $folder -ErrorAction Stop
        $files += Join-Path $folder 'SpaceTideHelper.exe'
        $installerArgs += "/DSourcePaste=$($paste.FullName)"
        if ($hashSource) {
            Copy-Item -LiteralPath $hashSource -Destination $folder
            $files += Join-Path $folder $hashName
            $installerArgs += "/DSourceHash=$hashSource"
        }
    }
    # Use the smallest standard ZIP setting where available, including on builds made with PowerShell 7.
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $level = if ([Enum]::IsDefined([IO.Compression.CompressionLevel], 'SmallestSize')) {
        [IO.Compression.CompressionLevel]::SmallestSize
    } else { [IO.Compression.CompressionLevel]::Optimal }
    $archive = [IO.Compression.ZipFile]::Open($zip, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in $files) {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file, [IO.Path]::GetFileName($file), $level)
        }
    }
    finally { $archive.Dispose() }
    & $iscc /Q @installerArgs "/DSourceExe=$folder\SpaceTide.exe" "/DAppVersion=$version" "/DOutputDir=$dist" "/DOutputName=$([IO.Path]::GetFileNameWithoutExtension($setup))" (Join-Path $root 'installer\Spacetide.iss')
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $setup)) { throw "The installer was not made (Inno Setup said $LASTEXITCODE)." }
    $commit = $null
    $dirty = ''
    if ((Test-Path -LiteralPath (Join-Path $root '.git')) -and (Get-Command git -ErrorAction SilentlyContinue)) {
        $commit = git -C $root rev-parse --short HEAD
        if (git -C $root status --porcelain --untracked-files=no) { $dirty = ' plus uncommitted changes' }
    }
    "SpaceTide $version, built $(Get-Date -Format 'yyyy-MM-dd HH:mm') from commit $(if ($commit) { $commit } else { 'unknown' })$dirty" |
        Set-Content (Join-Path $dist 'BUILD.txt')
    Write-Host "Packaged $setup (the installer), $zip (portable) and $folder (the same, ready to run)"
    if ($SignedExecutable) {
        Write-Host 'Sign and timestamp the installer, then run scripts\check-release.ps1 -WriteChecksums on the final files.'
    }
    else {
        $sums = foreach ($f in $setup, $zip) { "$((Get-FileHash -LiteralPath $f -Algorithm SHA256).Hash)  $(Split-Path $f -Leaf)" }
        $sums | Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Encoding ASCII
        $sums | ForEach-Object { Write-Host "SHA-256 $_" }
    }
}
