# Check the exact files that will be handed to users. Return names and SHA-256 values for the site.
param(
    [Parameter(Mandatory)] [string] $Directory,
    [Parameter(Mandatory)] [ValidatePattern('^\d+\.\d+\.\d+(?:\.\d+)?$')] [string] $Version,
    [string] $ExpectedPublisher = 'Zitah LLC',
    [switch] $AllowUnsignedPreview,
    [switch] $WriteChecksums
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$setup = Get-Item -LiteralPath (Join-Path $Directory "SpaceTide-$Version-setup.exe")
$zip = Get-Item -LiteralPath (Join-Path $Directory "SpaceTide-$Version-portable.zip")
$binaries = $Directory
# build.ps1 puts the binaries in the versioned portable folder for both signed and preview builds.
if (-not (Test-Path -LiteralPath (Join-Path $Directory 'SpaceTide.exe') -PathType Leaf)) {
    $binaries = Join-Path $Directory "SpaceTide-$Version"
}
$exe = Get-Item -LiteralPath (Join-Path $binaries 'SpaceTide.exe')
$launcher = Test-Path -LiteralPath (Join-Path $binaries 'SpaceTide.dll')
if ($launcher) {
    $programs = @(& "$PSScriptRoot\check-launcher.ps1" -Directory $binaries -Version $Version `
        -ExpectedPublisher $ExpectedPublisher -AllowUnsignedPreview:$AllowUnsignedPreview)
    $verify = @($setup)
}
else {
    $programs = @($exe)
    if ([version]$Version -ge [version]'1.4.1') {
        $programs += Get-Item -LiteralPath (Join-Path $binaries 'SpaceTideHelper.exe')
        foreach ($program in $programs) {
            if ($program.VersionInfo.FileDescription -cne $program.BaseName -or
                $program.VersionInfo.OriginalFilename -cne $program.Name -or
                $program.VersionInfo.CompanyName -cne $exe.VersionInfo.CompanyName -or
                $program.VersionInfo.FileVersion -cne $exe.VersionInfo.FileVersion) {
                throw "Unexpected program, file version or developer build in $($program.Name)."
            }
        }
    }
    $verify = $programs + $setup
}
foreach ($file in $verify) {
    # Inno Setup pads its VERSIONINFO strings with spaces.
    $product = ([string] $file.VersionInfo.ProductName).TrimEnd(' ')
    $productVersion = ([string] $file.VersionInfo.ProductVersion).TrimEnd(' ')
    if ($product -cne 'SpaceTide' -or $productVersion -cne $Version) {
        throw "Unexpected product or version in $($file.Name)."
    }
    $sig = Get-AuthenticodeSignature -LiteralPath $file.FullName
    if ($AllowUnsignedPreview -and $sig.Status -eq 'NotSigned') { continue }
    if ($sig.Status -ne 'Valid' -or -not $sig.TimeStamperCertificate -or
        $sig.SignerCertificate.GetNameInfo('SimpleName', $false) -cne $ExpectedPublisher) {
        throw "$($file.Name) requires a valid, timestamped signature from $ExpectedPublisher (status $($sig.Status))."
    }
}
if (!$launcher) {
    $hashPath = Join-Path $binaries 'SpaceTide.Hash.dll'
    $library = if (Test-Path -LiteralPath $hashPath) { Get-Item -LiteralPath $hashPath }
    & "$PSScriptRoot\check-hash-library.ps1" -Desktop $exe.FullName -Library $library.FullName -AllowUnsignedPreview:$AllowUnsignedPreview
    if ($library) { $programs += $library }
}
$archive = [IO.Compression.ZipFile]::OpenRead($zip.FullName)
try {
    $expected = @($programs.Name) + @('LICENSE.txt', 'THIRD-PARTY-NOTICES.txt', 'README.txt', 'portable.txt')
    if ($archive.Entries.Count -ne $expected.Count) { throw 'Unexpected portable ZIP contents.' }
    foreach ($name in $expected) {
        if (-not $archive.GetEntry($name)) { throw "Missing $name in the portable ZIP." }
    }
    foreach ($program in $programs) {
        $stream = $archive.GetEntry($program.Name).Open()
        try { $inside = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash } finally { $stream.Dispose() }
        if ($inside -ne (Get-FileHash -LiteralPath $program.FullName -Algorithm SHA256).Hash) {
            throw "The portable ZIP contains a different $($program.Name)."
        }
    }
} finally { $archive.Dispose() }
$results = foreach ($file in $setup, $zip, $exe) {
    [pscustomobject]@{ Name = $file.Name; Path = $file.FullName; Bytes = $file.Length
        Hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash }
}
if ($WriteChecksums) {
    $results[0,1] | ForEach-Object { "$($_.Hash)  $($_.Name)" } |
        Set-Content -LiteralPath (Join-Path $Directory 'SHA256SUMS.txt') -Encoding ASCII
}
$results
