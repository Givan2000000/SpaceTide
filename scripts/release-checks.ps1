# Make a public Markdown summary from a local desktop test run and the final Free downloads.
# The report contains private paths. Only counts and fixed descriptions may leave this script.
param(
    [Parameter(Mandatory)] [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+(?:\.[0-9]+)?\z')] [string] $Version,
    [Parameter(Mandatory)] [string] $FixtureReport,
    [Parameter(Mandatory)] [string] $FreeDirectory,
    [Parameter(Mandatory)] [string] $Downloader
)
$ErrorActionPreference = 'Stop'
$lines = [IO.File]::ReadAllLines((Get-Item -LiteralPath $FixtureReport).FullName)
$fileVersion = if ([version]::Parse($Version).Revision -lt 0) { "$Version.0" } else { $Version }
if (!$lines -or !$lines[0].StartsWith("SpaceTide $fileVersion - ") -or
    @($lines -cmatch '^SpaceTide [0-9]').Count -ne 1 -or
    @($lines -cmatch '^=== Fixture tests in ').Count -ne 1 -or
    @($lines -cmatch '^ALL FIXTURE TESTS PASSED$').Count -ne 1 -or
    $lines[-1] -cne 'ALL FIXTURE TESTS PASSED' -or ($lines -match '^\s*FAIL')) {
    throw "Expected one complete, passing SpaceTide $Version fixture report."
}
$passed = @($lines -cmatch '^PASS  ').Count
if (!$passed) { throw 'The report contains no passing checks.' }
$skipped = @($lines -cmatch '^SKIP  ')
$exception = ''
if ($skipped.Count -eq 1 -and $skipped[0].StartsWith('SKIP  drive reads: the real drive (needs administrator rights')) {
    $exception = ' The direct drive read check was skipped because it requires administrator rights.'
} elseif ($skipped.Count) {
    throw 'Review the skipped checks and describe them without sharing private details.'
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
# The public downloader is signed once. A new release changes only the files it fetches.
$starter = Get-Item -LiteralPath $Downloader
$starterHash = (Get-FileHash -LiteralPath $starter.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
if ($starter.Name -cne 'SpaceTide-setup.exe' -or
    $starterHash -cne '1d2d093eef127fda14b8745b6039397a1bd0a3863fe706cbebcbb24d5ffcdd26') {
    throw 'The public SpaceTide downloader differs from the original signed file.'
}
$setup = Get-Item -LiteralPath (Join-Path $FreeDirectory "SpaceTide-Free-$Version-setup.exe")
$zip = Get-Item -LiteralPath (Join-Path $FreeDirectory "SpaceTide-Free-$Version-portable.zip")
$app = Get-Item -LiteralPath (Join-Path $FreeDirectory 'SpaceTide-Free.exe')
$library = Get-Item -LiteralPath (Join-Path $FreeDirectory 'SpaceTide.Hash.dll')
foreach ($file in $starter, $setup, $app) {
    $info = $file.VersionInfo
    $sig = Get-AuthenticodeSignature -LiteralPath $file.FullName
    if ($sig.Status -ne 'Valid' -or !$sig.TimeStamperCertificate -or
        $sig.SignerCertificate.GetNameInfo('SimpleName', $false) -cne 'Zitah LLC') {
        throw "$($file.Name) needs a valid, timestamped Zitah LLC signature."
    }
    if ($file -ne $starter -and (([string]$info.ProductName).TrimEnd() -cne 'SpaceTide Free' -or
        ([string]$info.ProductVersion).TrimEnd() -cne $Version)) {
        throw "Expected SpaceTide Free $Version files."
    }
}
& "$PSScriptRoot\check-hash-library.ps1" -Desktop $app.FullName -Library $library.FullName
$archive = [IO.Compression.ZipFile]::OpenRead($zip.FullName)
try {
    $names = @($app.Name, $library.Name, 'LICENSE.txt', 'portable.txt', 'README.txt', 'THIRD-PARTY-NOTICES.txt')
    if ($archive.Entries.Count -ne $names.Count) { throw 'Unexpected Free ZIP contents.' }
    foreach ($name in $names) {
        if (!$archive.GetEntry($name)) { throw "Missing $name in the Free ZIP." }
    }
    foreach ($file in $app, $library) {
        $stream = $archive.GetEntry($file.Name).Open()
        try { $inside = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash } finally { $stream.Dispose() }
        if ($inside -ne (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash) {
            throw "The Free ZIP contains a different $($file.Name)."
        }
    }
} finally { $archive.Dispose() }

$culture = [Globalization.CultureInfo]::InvariantCulture
$rows = foreach ($download in $setup, $zip) {
    $hash = (Get-FileHash -LiteralPath $download.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    if ([IO.File]::ReadAllText("$($download.FullName).sha256").Trim() -ne "$hash  $($download.Name)") {
        throw "Checksum mismatch for $($download.Name)."
    }
    $label = if ($download.Extension -eq '.exe') { "Offline installer $Version" } else { "Portable ZIP $Version" }
    $size = ($download.Length / 1000000).ToString('F2', $culture)
    '| {0} | {1} MB | `{2}` |' -f $label, $size, $hash
}

$source = "https://github.com/zitahdev/SpaceTide/blob/v$Version"
"## Verify SpaceTide $Version"
''
"The local Windows [test suite]($source/CONTRIBUTING.md#testing-a-change) recorded **$($passed.ToString('N0', $culture)) passing checks** and **0 failures**.$exception"
''
"The small downloader stays the same across releases and fetches the latest SpaceTide Free installer. For version $Version, choose its offline installer or portable ZIP."
''
"[Check the Zitah LLC signature]($source/docs/RELEASING.md#verify-a-download) and compare your file with its own SHA-256."
''
'| SpaceTide Free | Size | SHA-256 |'
'| --- | ---: | --- |'
'| Downloader (latest) | {0} KB | `{1}` |' -f ($starter.Length / 1000).ToString('F0', $culture), $starterHash
$rows
