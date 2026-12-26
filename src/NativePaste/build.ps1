# Build the Windows x64 Explorer helper without installing any shell commands.
[CmdletBinding()]
param([switch]$Tests, [string]$RuntimeVersion, [switch]$Launcher)

$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (!$vs) { throw 'Install the Visual Studio x64 C++ tools and Windows SDK.' }
    # Re-entering the same tools shell can grow PATH beyond the native linker's command limit.
    if ($env:VSCMD_ARG_TGT_ARCH -ne 'x64' -or $env:VSCMD_ARG_HOST_ARCH -ne 'x64' -or
        !$env:VSINSTALLDIR -or $env:VSINSTALLDIR.TrimEnd('\') -ne $vs.TrimEnd('\')) {
        & "$vs\Common7\Tools\Launch-VsDevShell.ps1" -SkipAutomaticLocation -Arch amd64 -HostArch amd64 | Out-Null
    }

    $config = if ($Tests) { 'Tests' } else { 'Release' }
    & msbuild.exe NativePaste.csproj /nologo /v:minimal "/p:Configuration=$config" /p:PasteLanguageBuild=true /t:PackPasteLanguages
    if ($LASTEXITCODE) { throw 'Language build failed.' }

    New-Item -ItemType Directory -Path "obj\$config" -Force | Out-Null
    & "$PSScriptRoot\..\NativeHash\build.ps1" -Output "$PSScriptRoot\obj\$config" -ObjectsOnly
    & lib.exe /nologo /machine:x64 /def:combase.def "/out:obj\$config\combase.lib" | Out-Null
    if ($LASTEXITCODE) { throw 'COM import library failed.' }

    # Stage marks for traces are compiled into the developer build only.
    $define = if ($Tests) { '/DPASTE_TESTS' } else { '/DPASTE_RELEASE' }
    # Favor compact window code. Keep both data transfer and vector comparisons optimized for throughput.
    & cl.exe /c /nologo /std:c++17 /utf-8 /O1 /EHsc /GS /W4 /WX /MT $define "/Foobj\$config\" PasteWindow.cpp
    if ($LASTEXITCODE) { throw 'Window build failed.' }

    & cl.exe /c /nologo /std:c++17 /utf-8 /O1 /EHsc /GS /W4 /WX /MT "/Foobj\$config\" QuickStart.cpp
    if ($LASTEXITCODE) { throw 'Start-up build failed.' }

    & cl.exe /c /nologo /std:c++17 /utf-8 /O2 /EHsc /GS /W4 /WX /MT $define "/Foobj\$config\" CopyData.cpp
    if ($LASTEXITCODE) { throw 'C++ build failed.' }

    & cl.exe /c /nologo /std:c++17 /utf-8 /O2 /EHsc /GS /W4 /WX /MT /arch:AVX512 "/Foobj\$config\" Compare512.cpp
    if ($LASTEXITCODE) { throw 'Vector comparison build failed.' }

    $options = @()
    if ($RuntimeVersion) {
        $options += "-p:RuntimeFrameworkVersion=$RuntimeVersion"
        $options += "-p:IlcPackageVersion=$RuntimeVersion"
    }
    $publish = "bin\$config\publish"
    $binary = 'SpaceTideHelper.exe'
    if ($Launcher) {
        $options += '-p:Launcher=true'
        $publish = "bin\$config\launcher"
        $binary = 'SpaceTide.Transfer.dll'
    }
    & dotnet publish NativePaste.csproj -r win-x64 -c $config @options -o $publish
    if ($LASTEXITCODE) { throw 'Native link failed.' }
    Get-Item -LiteralPath "$publish\$binary" | Select-Object FullName,Length
}
finally { Pop-Location }
