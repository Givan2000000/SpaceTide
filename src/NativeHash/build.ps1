# The desktop loads the exact DLL paired with its build. Paste links the same objects directly.
param([string] $Output = "$PSScriptRoot\bin", [switch] $ObjectsOnly)
$ErrorActionPreference = 'Stop'
if ($env:VSCMD_ARG_TGT_ARCH -ne 'x64' -or $env:VSCMD_ARG_HOST_ARCH -ne 'x64') {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (!$vs) { throw 'Install the Visual Studio x64 C++ tools and Windows SDK.' }
    & "$vs\Common7\Tools\Launch-VsDevShell.ps1" -SkipAutomaticLocation -Arch amd64 -HostArch amd64 | Out-Null
}
New-Item -ItemType Directory -Path $Output -Force | Out-Null
Push-Location -LiteralPath $Output
try {
    $options = '/nologo', '/c', '/O2', '/std:c++17', '/W4', '/WX', '/GS', '/MT', '/utf-8'
    & cl.exe @options "$PSScriptRoot\Features.cpp"
    if ($LASTEXITCODE) { throw 'CPU detection build failed.' }
    & cl.exe @options /arch:AVX2 "$PSScriptRoot\Xxh3.cpp"
    if ($LASTEXITCODE) { throw 'XXH3 build failed.' }
    & cl.exe @options /arch:AVX512 "$PSScriptRoot\ChainHash.cpp" "$PSScriptRoot\Xxh3Wide.cpp"
    if ($LASTEXITCODE) { throw 'Wide hash build failed.' }
    if (!$ObjectsOnly) {
        & cl.exe @options "$PSScriptRoot\Mft.cpp" "$PSScriptRoot\Search.cpp" "$PSScriptRoot\Order.cpp" "$PSScriptRoot\Inflate.cpp"
        if ($LASTEXITCODE) { throw 'MFT reader, search or unpacking build failed.' }
        & cl.exe @options /arch:AVX512 "$PSScriptRoot\..\NativePaste\Compare512.cpp"
        if ($LASTEXITCODE) { throw 'Vector compare build failed.' }
        # Pure functions with no initializers, imports or CRT. An unexpected dependency fails the link.
        & link.exe /nologo /dll /noentry /nodefaultlib /Brepro /dynamicbase /nxcompat /subsystem:windows,6.00 /out:SpaceTide.Hash.dll `
            Features.obj Xxh3.obj Xxh3Wide.obj ChainHash.obj Compare512.obj Mft.obj Search.obj Order.obj Inflate.obj /export:SelectNames /export:ParseMftFiles /export:SearchNames `
            /export:SearchScopedNames /export:SearchPatterns=SearchScopedNames /export:HashWidth /export:Xxh3Avx2 /export:Xxh3Avx512 `
            /export:PrepareChain /export:Chain512 /export:PasteEqual512 /export:Inflate /export:Crc32 /export:HasCrc32
        if ($LASTEXITCODE) { throw 'Hash library link failed.' }
    }
}
finally { Pop-Location }
