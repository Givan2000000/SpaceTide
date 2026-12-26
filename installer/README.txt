SpaceTide, portable
===================

SpaceTide shows what is filling your disk and helps you clear it: a fast disk space analyzer and cleanup tool
for Windows 7 SP1 to Windows 11. The x64 package requires x64-compatible Windows.

Website: https://www.spacetide.app


How to run it
-------------
Start SpaceTide.exe. It runs on .NET Framework 4.8.
Choose Restart as administrator in SpaceTide for Fast scan. You can also scan with standard permissions.

Extract the entire ZIP and keep SpaceTide.exe together with its libraries and configuration.


File Explorer (optional)
------------------------
Copying in File Explorer stays as Windows does it until you turn it on: Settings > Copy / Move >
Copy and move in File Explorer. Paste and Ctrl+V then use SpaceTide, and a small helper starts when
you sign in. Turn the same check box off to get the Windows way back at once.
The right-click entry SpaceTide... has its own switch in Settings > General > File Explorer.

If you already copy with SpaceTide in File Explorer, close any open question about a copy and keep
the previous program in place. Open the newer package (1.5.0 or later) on a fixed local drive so it can check
the previous copy and carry over your choice. Check the setting in the new copy before removing the old one.

Before moving or deleting a copy of the program that is in use in File Explorer, turn off Copy and move in
File Explorer in it, and its right-click entry too if you turned that on.


Where it keeps its settings and data
------------------------------------
Keep SpaceTide.preferences.ini with the extracted files when updating or changing PCs. It carries language,
appearance, sizes, layout and reusable Rename presets. Review custom rule text before sharing that file.
You can also export and import preferences in Settings > History and data.
If the program folder is read-only, export to a writable folder.

Installed and portable copies share this Windows user's scans, history, paths, schedules and transfer safety
settings in %LOCALAPPDATA%\SpaceTide. Turn on copying in File Explorer separately on each PC.

For an older portable copy, use Import scan history in Settings > History and data and select its Data folder
only if the scans came from this PC. Use Import under Portable preferences to read its Data\settings.ini.
Keep the old folder until you have checked the result. Scan caches and Undo records stay in the old folder.


Check the download
------------------
The page you downloaded the zip from shows its SHA-256. In PowerShell, run:

    Get-FileHash $HOME\Downloads\SpaceTide-*-portable.zip

It must print the same SHA-256 (in capital letters).


License
-------
SpaceTide uses the Functional Source License (FSL-1.1-MIT) in LICENSE.txt. You may use it at home or at work,
but not sell it or offer it in a competing commercial product. Each release becomes MIT-licensed two years after
it comes out. See THIRD-PARTY-NOTICES.txt for notices covering the icon, hashing code and .NET runtime.
