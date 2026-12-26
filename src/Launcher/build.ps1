# Build the Windows x64 launcher and its libraries without touching the normal packages or Explorer settings.
[CmdletBinding()]
param([switch]$Tests, [string]$HashLibrary)

$ErrorActionPreference = 'Stop'
if ($HashLibrary) {
    $hash = Get-Item -LiteralPath $HashLibrary
    if ($hash.Name -cne 'SpaceTide.Hash.dll') { throw 'Expected SpaceTide.Hash.dll.' }
    $HashLibrary = $hash.FullName
}
Push-Location -LiteralPath $PSScriptRoot
try {
    # This also enters the x64 developer shell.
    & ..\NativePaste\build.ps1 -Launcher | Out-Host
    $transfer = '..\NativePaste\bin\Release\launcher\SpaceTide.Transfer.dll'
    $sdk = $env:NETFXSDKDir
    if (!$sdk -or !(Test-Path -LiteralPath "$sdk\Include\um\metahost.h")) {
        throw 'Install the .NET Framework 4.8 SDK in Visual Studio.'
    }

    $obj = New-Item -ItemType Directory -Force -Path 'obj'
    if (!$HashLibrary) {
        & ..\NativeHash\build.ps1 -Output $obj.FullName
        $HashLibrary = Join-Path $obj.FullName 'SpaceTide.Hash.dll'
    }
    $hash = $HashLibrary
    $digest = Join-Path $obj.FullName 'Hash.sha256'
    $sha = [Security.Cryptography.SHA256]::Create()
    try { [IO.File]::WriteAllBytes($digest, $sha.ComputeHash([IO.File]::ReadAllBytes($hash))) }
    finally { $sha.Dispose() }

    & cl.exe /c /nologo /utf-8 /O1 /std:c++17 /GS /guard:cf /W4 /WX /MT /Zl "/I$sdk\Include\um" /Foobj\Launcher.obj Launcher.cpp
    if ($LASTEXITCODE) { throw 'Launcher compile failed.' }
    & cl.exe /c /nologo /utf-8 /O1 /std:c++17 /GS /guard:cf /W4 /WX /MT /Zl /Foobj\Explorer.obj Explorer.cpp
    if ($LASTEXITCODE) { throw 'Explorer extension compile failed.' }
    $configs = @('Release')
    if ($Tests) { $configs += 'Tests' }
    foreach ($config in $configs) {
        $out = (New-Item -ItemType Directory -Path "bin\$config" -Force).FullName
        & msbuild.exe ..\Spacetide\Spacetide.csproj /nologo /v:minimal /p:Configuration=Release /p:Platform=AnyCPU `
            /p:Launcher=true "/p:Tests=$($config -eq 'Tests')" "/p:HashDigest=$digest" `
            "/p:IntermediateOutputPath=obj\Launcher\$config\" "/p:OutputPath=$out\"
        if ($LASTEXITCODE) { throw 'Desktop DLL build failed.' }
        $desktop = (Get-Item -LiteralPath "$out\SpaceTide.dll").VersionInfo
        if ($desktop.ProductVersion -cne (Get-Item -LiteralPath $transfer).VersionInfo.ProductVersion) {
            throw 'The transfer and desktop versions must match.'
        }
        $version = [version]$desktop.FileVersion
        $product = [version]$desktop.ProductVersion
        @(
            "#define FILE_VERSION $($version.ToString().Replace('.', ','))"
            "#define FILE_TEXT `"$version`""
            "#define PRODUCT_TEXT `"$product`""
        ) | Set-Content -LiteralPath 'obj\version.h' -Encoding ASCII
        & rc.exe /nologo /i obj /fo obj\Launcher.res Launcher.rc
        if ($LASTEXITCODE) { throw 'Launcher resource build failed.' }
        & link.exe /nologo /OPT:REF /OPT:ICF /dynamicbase /nxcompat /highentropyva /guard:cf /Brepro `
            /subsystem:windows,6.01 /entry:Start /nodefaultlib "/out:$out\SpaceTide.exe" obj\Launcher.obj obj\Launcher.res `
            kernel32.lib libvcruntime.lib libcmt.lib "$sdk\Lib\um\x64\mscoree.lib" /manifest:embed /manifestinput:..\Spacetide\app.manifest
        if ($LASTEXITCODE) { throw 'Launcher link failed.' }
        & rc.exe /nologo /d EXPLORER_DLL /i obj /fo obj\Explorer.res Launcher.rc
        if ($LASTEXITCODE) { throw 'Explorer extension resource build failed.' }
        & link.exe /nologo /dll /OPT:REF /OPT:ICF /dynamicbase /nxcompat /highentropyva /guard:cf /Brepro `
            /entry:Start /nodefaultlib "/out:$out\SpaceTide.Explorer.dll" /def:Explorer.def /implib:obj\Explorer.lib obj\Explorer.obj obj\Explorer.res `
            kernel32.lib user32.lib advapi32.lib shell32.lib ole32.lib uuid.lib libvcruntime.lib libcmt.lib libucrt.lib
        if ($LASTEXITCODE) { throw 'Explorer extension link failed.' }
        Copy-Item -LiteralPath $transfer, $hash, 'SpaceTide.exe.config' -Destination $out -Force
        Get-ChildItem -LiteralPath $out -File | Format-Table Name, Length | Out-Host
    }
}
finally { Pop-Location }
