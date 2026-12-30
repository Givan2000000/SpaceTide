<#
.SYNOPSIS
Builds an unsigned copy of the SpaceTide setup downloader.

.DESCRIPTION
The default output is bin\Release under this folder. Use -Tests to build the separate test program
in bin\Tests for test.mjs. Never distribute a test build.
#>
[CmdletBinding()]
param([switch] $Tests, [string] $OutputRoot = $PSScriptRoot)
$ErrorActionPreference = 'Stop'

$repository = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$icon = Join-Path $repository 'src\Spacetide\Assets\app.ico'
if (!(Test-Path -LiteralPath $icon)) { throw 'Missing src\Spacetide\Assets\app.ico. Build from the SpaceTide source tree.' }
$config = if ($Tests) { 'Tests' } else { 'Release' }
$root = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputRoot)
$output = Join-Path $root "bin\$config"
$objects = Join-Path $root "obj\$config"
$null = New-Item -ItemType Directory -Force -Path $output, $objects
Copy-Item -LiteralPath $icon -Destination (Join-Path $objects 'app.ico')

# words.h: every text of every language, English first; a missing one stops the build
$keys = 'Starting', 'Downloading', 'Cancel', 'Again', 'Page', 'Close', 'Stopped', 'Failed', 'Refused', 'Full'
$words = [ordered]@{}
foreach ($line in [IO.File]::ReadAllLines((Join-Path $PSScriptRoot 'words.tsv'))) {
    $language, $key, $text = $line -split "`t"
    if (!$text -or $key -cnotin $keys) { throw "words.tsv: $line" }
    if (!$words[$language]) { $words[$language] = @{} }
    $words[$language][$key] = $text
}
if ($words.Count -ne 25 -or @($words.Keys)[0] -cne 'en') { throw 'words.tsv must hold 25 languages, English first.' }
$header = [Text.StringBuilder]::new("enum Word { $(($keys | ForEach-Object { $_ + 'Word' }) -join ', '), Words };`nstruct Language { const wchar_t* name; const wchar_t* words[Words]; };`nstatic constexpr Language languages[] = {`n")
foreach ($language in $words.Keys) {
    $texts = foreach ($key in $keys) {
        $text = $words[$language][$key]
        if (!$text) { throw "words.tsv has no $key in $language." }
        foreach ($place in '{0}', '{1}') { if ($words['en'][$key].Contains($place) -ne $text.Contains($place)) { throw "words.tsv, $language, ${key}: $place" } }
        'L"' + $text.Replace('\', '\\').Replace('"', '\"') + '"'
    }
    $null = $header.Append("    { L`"$language`", { $($texts -join ', ') } },`n")
}
[IO.File]::WriteAllText((Join-Path $objects 'words.h'), $header.Append("};`n").ToString(), [Text.UTF8Encoding]::new($false))

# A 32-bit program, as the installer is: it starts on every Windows, and the installer says what SpaceTide itself needs.
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$studio = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$studio) { throw 'Install the Visual Studio C++ tools and the Windows SDK.' }
$script = Join-Path $objects 'compile.ps1'
@'
param($studio, $source, $output, $config)
$ErrorActionPreference = 'Stop'
& (Join-Path $studio 'Common7\Tools\Launch-VsDevShell.ps1') -SkipAutomaticLocation -Arch x86 -HostArch amd64 | Out-Null
Set-Location -LiteralPath $PSScriptRoot
$defines = @()
if ($config -eq 'Tests') { $defines += '/DSTARTER_TESTS' }
cl.exe /c /nologo /std:c++17 /utf-8 /O1 /GS /guard:cf /W4 /WX /MT @defines /I. "/I$source" /FoStarter.obj "$source\Starter.cpp"
if ($LASTEXITCODE) { exit 1 }
rc.exe /nologo /i . /fo Starter.res "$source\Starter.rc"
if ($LASTEXITCODE) { exit 1 }
link.exe /nologo /machine:x86 /subsystem:windows,6.01 /OPT:REF /OPT:ICF /dynamicbase /nxcompat /safeseh /guard:cf /Brepro /DEPENDENTLOADFLAG:0x800 `
    /manifest:embed "/manifestinput:$source\Starter.manifest" /manifestuac:no "/out:$output\SpaceTide-setup.exe" Starter.obj Starter.res `
    kernel32.lib user32.lib gdi32.lib shell32.lib ole32.lib advapi32.lib comctl32.lib winhttp.lib bcrypt.lib wintrust.lib crypt32.lib version.lib delayimp.lib `
    /delayload:winhttp.dll /delayload:bcrypt.dll /delayload:wintrust.dll /delayload:crypt32.dll /delayload:version.dll
exit $LASTEXITCODE
'@ | Set-Content -LiteralPath $script -Encoding utf8
# Leave the caller's PATH and developer environment unchanged.
& (Get-Process -Id $PID).Path -NoProfile -ExecutionPolicy Bypass -File $script $studio $PSScriptRoot $output $config
if ($LASTEXITCODE) { throw 'The starter did not build.' }
Get-Item -LiteralPath (Join-Path $output 'SpaceTide-setup.exe') | Select-Object FullName, Length
