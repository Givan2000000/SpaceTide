# Create the portable ZIP with the usual file names, dates and checksums.
# Only the build spends extra time on compression. Windows can open it as before.
param(
    [Parameter(Mandatory)][string] $Destination,
    [Parameter(Mandatory)][string[]] $Files
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
if (!('PortableDeflate' -as [type])) { Add-Type -Path "$PSScriptRoot\PortableDeflate.cs" }
$level = if ([Enum]::IsDefined([IO.Compression.CompressionLevel], 'SmallestSize')) {
    [IO.Compression.CompressionLevel]::SmallestSize
} else { [IO.Compression.CompressionLevel]::Optimal }
$buffer = [IO.MemoryStream]::new()
try {
    $archive = [IO.Compression.ZipArchive]::new($buffer, [IO.Compression.ZipArchiveMode]::Create, $true)
    try {
        foreach ($file in $Files) {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file, [IO.Path]::GetFileName($file), $level)
        }
    }
    finally { $archive.Dispose() }
    $bytes = [PortableDeflate]::Shrink($buffer.ToArray())
}
finally { $buffer.Dispose() }

# Read every entry back through the framework before writing the package.
$archive = [IO.Compression.ZipArchive]::new([IO.MemoryStream]::new($bytes, $false), [IO.Compression.ZipArchiveMode]::Read)
try {
    if ($archive.Entries.Count -ne $Files.Count) { throw 'Unexpected file count in the portable ZIP.' }
    for ($i = 0; $i -lt $Files.Count; $i++) {
        $entry = $archive.Entries[$i]
        $file = $Files[$i]
        if ($entry.FullName -cne [IO.Path]::GetFileName($file)) { throw "Wrong entry in the portable ZIP for $file." }
        $stream = $entry.Open()
        try { $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
        finally { $stream.Dispose() }
        if ($hash -ne (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash) { throw "Portable ZIP verification failed for $file." }
    }
}
finally { $archive.Dispose() }
$output = [IO.File]::Open($Destination, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
try { $output.Write($bytes, 0, $bytes.Length) }
finally { $output.Dispose() }
