# Check the files together before building either package and again before release.
param(
    [Parameter(Mandatory)][string] $Directory,
    [Parameter(Mandatory)][string] $Version,
    [string] $ExpectedPublisher = 'Zitah LLC',
    [switch] $AllowUnsignedPreview
)
$ErrorActionPreference = 'Stop'
$programs = foreach ($name in 'SpaceTide.exe', 'SpaceTide.dll', 'SpaceTide.Transfer.dll', 'SpaceTide.Explorer.dll') {
    $file = Get-Item -LiteralPath (Join-Path $Directory $name)
    $info = $file.VersionInfo
    if ($info.OriginalFilename -cne $name -or $info.FileDescription -cne $file.BaseName -or
        $info.ProductName -cne 'SpaceTide' -or $info.ProductVersion -cne $Version -or
        $info.CompanyName -cne $ExpectedPublisher -or ([version]$info.FileVersion).ToString(3) -cne $Version) {
        throw "Unexpected product, version or developer build in $name."
    }
    $file
}
$desktop = $programs[1]
$library = Get-Item -LiteralPath (Join-Path $Directory 'SpaceTide.Hash.dll')
$config = Get-Item -LiteralPath (Join-Path $Directory 'SpaceTide.exe.config')
if ([IO.File]::ReadAllText($config.FullName).Replace("`r`n", "`n") -cne
    [IO.File]::ReadAllText("$PSScriptRoot\..\src\Launcher\SpaceTide.exe.config").Replace("`r`n", "`n")) {
    throw 'Unexpected launcher configuration.'
}
$publisher = $null
foreach ($program in $programs) {
    if ($program.VersionInfo.FileVersion -cne $desktop.VersionInfo.FileVersion) {
        throw "Mismatched file version in $($program.Name)."
    }
    $sig = Get-AuthenticodeSignature -LiteralPath $program.FullName
    if ($AllowUnsignedPreview -and $sig.Status -eq 'NotSigned') { continue }
    if ($sig.Status -ne 'Valid' -or !$sig.TimeStamperCertificate -or
        $sig.SignerCertificate.GetNameInfo('SimpleName', $false) -cne $ExpectedPublisher -or
        ($publisher -and $sig.SignerCertificate.Subject -cne $publisher)) {
        throw "$($program.Name) must be signed and timestamped by $ExpectedPublisher."
    }
    $publisher = $sig.SignerCertificate.Subject
}
& "$PSScriptRoot\check-hash-library.ps1" -Desktop $desktop.FullName -Library $library.FullName -AllowUnsignedPreview:$AllowUnsignedPreview
$programs + $library + $config
