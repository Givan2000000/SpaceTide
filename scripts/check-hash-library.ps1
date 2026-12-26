# The desktop build pins its optional x64 library by the SHA-256 of the final file,
# including any signature. Check the pair before packaging and again at release.
param([Parameter(Mandatory)][string] $Desktop, [string] $Library, [switch] $AllowUnsignedPreview)
$ErrorActionPreference = 'Stop'
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($Desktop))
$pin = $assembly.GetManifestResourceStream('Hash.sha256')
if (!$pin) {
    if ($Library) { throw 'This desktop build does not use a hash library.' }
    return
}
if (!$Library) { throw 'Supply the SpaceTide.Hash.dll used when building this desktop executable.' }
try {
    $expected = New-Object byte[] 32
    if ($pin.Read($expected, 0, 32) -ne 32 -or $pin.ReadByte() -ne -1 -or
        [BitConverter]::ToString($expected).Replace('-', '') -cne (Get-FileHash -LiteralPath $Library -Algorithm SHA256).Hash) {
        throw 'SpaceTide.Hash.dll does not match the desktop build.'
    }
} finally { $pin.Dispose() }

$signature = Get-AuthenticodeSignature -LiteralPath $Library
if ($AllowUnsignedPreview -and $signature.Status -eq 'NotSigned') { return }
$desktopSignature = Get-AuthenticodeSignature -LiteralPath $Desktop
if ($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate -or
    $desktopSignature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -cne $desktopSignature.SignerCertificate.Subject) {
    throw 'SpaceTide.Hash.dll must be timestamped and signed by the desktop publisher.'
}
