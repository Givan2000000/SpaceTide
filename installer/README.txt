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
Setup offers to open files and folders with SpaceTide from the right-click menu. You can change this
later in Settings > File Explorer. On Windows 11, look under Show more options for SpaceTide...

The full installer asks separately about Copy and move in File Explorer. If you turn it on, Paste and
Ctrl+V use SpaceTide, and a small helper starts when you sign in. Turn it off in Settings > File Explorer
to use Windows again.

The full installer can also add Empty with SpaceTide... to the Recycle Bin's menu for everyone on the PC.
This asks before permanently emptying your own bin. Windows keeps its usual command. Both editions also
offer this review in Cleanup > Recycle Bin > Empty...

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
SpaceTide is open source under the GNU General Public License (GPL-3.0) in LICENSE.txt. Its source code is at
https://github.com/zitahdev/SpaceTide. Whoever passes SpaceTide on, changed or not, has to offer its source code
under the same license. See THIRD-PARTY-NOTICES.txt for notices covering the icon, hashing code and .NET runtime.
