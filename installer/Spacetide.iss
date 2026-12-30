; SpaceTide's installer, for Inno Setup 6.7 or newer (https://jrsoftware.org/isinfo.php). build.ps1 -Package compiles it:
;
;   ISCC.exe /DSourceExe=<SpaceTide.exe> [/DAppVersion=1.2.0] [/DOutputDir=<folder>] [/DOutputName=<name>] Spacetide.iss
;
; Defines, all optional but SourceExe:
;   SourceLauncher  folder with the x64 launcher's DLLs and configuration
;   SourcePaste  optional x64 helper for Explorer transfers on Windows 10 version 2004 and later
;   SourceHash   optional x64 hash library paired with SourceExe
;   SourceExe    the program to install (src\Spacetide\bin\Release\SpaceTide.exe)
;   AppVersion   its version; by default the exe's own ProductVersion
;   AppName      the name people see: the Start menu, Apps & Features, the wizard. Default "SpaceTide"
;   OutputDir    where the installer goes; default dist\ of this checkout
;   OutputName   its file name without .exe; default SpaceTide-<version>-setup
;   LicensePages folder with the license page of each language, LICENSE.<language>.rtf: what it says in short, then the
;                license word for word (build.ps1 makes them from license-summary.tsv and LICENSE.md); default LICENSE.md
;   LicenseText  the license as it is installed (made the same way); default LICENSE.md
;
; It installs for every user of the PC into Program Files\SpaceTide, asking for administrator rights once: the
; program, its license, a Start menu shortcut, a desktop shortcut if asked for, and an uninstaller that Apps & Features
; lists. Settings and scans stay where the app keeps them, each user's own (%LOCALAPPDATA%\SpaceTide), so an update or
; an uninstall leaves them alone. Paths are worked out from this file's own folder, so another script may #include it.
;
; Why Program Files: SpaceTide asks for administrator rights itself (Fast scan reads the drive directly). In a folder
; of the user's own, anything running as that user could replace SpaceTide.exe and be given those rights by the
; prompt the user is used to approving. Only administrators can change Program Files.

#if Ver < EncodeVer(6, 7, 0)
  #error This needs Inno Setup 6.7 or newer: winget install --id JRSoftware.InnoSetup -e
#endif
#ifndef SourceExe
  #error Name the program to install: /DSourceExe=<path to SpaceTide.exe>
#endif
#if !FileExists(SourceExe)
  #error The program to install is not there: SourceExe
#endif
#ifndef AppVersion
  #define AppVersion GetStringFileInfo(SourceExe, PRODUCT_VERSION)
#endif
#ifndef AppName
  #define AppName "SpaceTide"
#endif
; this checkout: the folder above this file's own (__DIR__ when it is included, SourcePath when it is compiled itself)
#if __DIR__ == ""
  #define Root RemoveBackslash(SourcePath) + "\.."
#else
  #define Root __DIR__ + "\.."
#endif
#ifndef OutputDir
  #define OutputDir Root + "\dist"
#endif
#ifndef OutputName
  #define OutputName "SpaceTide-" + AppVersion + "-setup"
#endif
; One id for every install of the app, whatever its name or version, so a new installer updates the one there in
; place - one entry in Apps & Features - instead of putting a second copy beside it. Never change it.
#define AppId "{{3AEE565C-8EE6-4325-B6E8-6DBB9F450150}"

[Setup]
AppId={#AppId}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Zitah LLC
AppPublisherURL=https://www.spacetide.app
AppSupportURL=https://www.spacetide.app
AppUpdatesURL=https://www.spacetide.app
AppCopyright=Copyright (c) 2026 Zitah LLC. GPL-3.0 License.
VersionInfoVersion={#GetVersionNumbersString(SourceExe)}
VersionInfoProductName={#AppName}
VersionInfoProductTextVersion={#AppVersion}
VersionInfoDescription={#AppName} Setup
VersionInfoOriginalFileName={#OutputName}.exe
; for every user, in the folder only administrators can change: the 64-bit Program Files on 64-bit Windows
PrivilegesRequired=admin
#ifdef SourceLauncher
ArchitecturesAllowed=x64compatible
#endif
ArchitecturesInstallIn64BitMode=x64compatible
DefaultDirName={autopf}\SpaceTide
DisableProgramGroupPage=yes
SetupIconFile={#Root}\src\Spacetide\Assets\app.ico
UninstallDisplayIcon={app}\SpaceTide.exe
UninstallDisplayName={#AppName}
OutputDir={#OutputDir}
OutputBaseFilename={#OutputName}
; SpaceTide's own look: the sea behind the head of each page and, quietly, behind the buttons
WizardStyle=modern dark
WizardBackColor=#13181E
WizardBackImageFile={#Root}\installer\back.png
WizardImageFile={#Root}\installer\side.png
WizardSmallImageFile={#Root}\installer\logo.png
Compression=lzma2/max
LZMANumFastBytes=273
InternalCompressLevel=max
SolidCompression=yes
; a copy that is running is asked to close before its file is replaced, and is not started again unasked
CloseApplications=yes
; Leave File Explorer open. Its extension can be replaced at restart if still in use.
CloseApplicationsFilterExcludes=SpaceTide.Explorer.dll
RestartApplications=no
ChangesAssociations=yes
; in the language of Windows; asks only where that is none of these, and SpaceTide then starts in what was picked (ChosenLanguage)
ShowLanguageDialog=auto

; Every language SpaceTide has. Inno Setup brings most of them, the folder Languages the others; Words.iss has what
; this installer says itself.
#ifdef LicensePages
  #define Language(Id, File) 'Name: "' + Id + '"; MessagesFile: "' + File + '"; LicenseFile: "' + LicensePages + '\LICENSE.' + Id + '.rtf"'
#else
  #define Language(Id, File) 'Name: "' + Id + '"; MessagesFile: "' + File + '"; LicenseFile: "' + Root + '\LICENSE.md"'
#endif
#define Theirs(Id, Name) Language(Id, "compiler:Languages\" + Name + ".isl")
#define Ours(Id, Name) Language(Id, "compiler:Default.isl," + Root + "\installer\Languages\" + Name + ".isl")
[Languages]
{#Language("en", "compiler:Default.isl")}
{#Theirs("ar", "Arabic")}
{#Ours("bn", "Bengali")}
{#Theirs("cs", "Czech")}
{#Theirs("de", "German")}
{#Theirs("es", "Spanish")}
{#Ours("fa", "Persian")}
{#Theirs("fr", "French")}
{#Ours("hi", "Hindi")}
{#Ours("id", "Indonesian")}
{#Theirs("it", "Italian")}
{#Theirs("ja", "Japanese")}
{#Theirs("ko", "Korean")}
{#Ours("ms", "Malay")}
{#Theirs("nl", "Dutch")}
{#Theirs("pl", "Polish")}
{#Theirs("pt", "BrazilianPortuguese")}
{#Theirs("ru", "Russian")}
{#Theirs("sv", "Swedish")}
{#Theirs("th", "Thai")}
{#Theirs("tr", "Turkish")}
{#Theirs("uk", "Ukrainian")}
{#Ours("ur", "Urdu")}
{#Ours("vi", "Vietnamese")}
{#Ours("zh", "ChineseSimplified")}
{#Theirs("bg", "Bulgarian")}
{#Theirs("da", "Danish")}
{#Ours("el", "Greek")}
{#Theirs("fi", "Finnish")}
{#Theirs("he", "Hebrew")}
{#Theirs("hu", "Hungarian")}
{#Theirs("nb", "Norwegian")}
{#Ours("ro", "Romanian")}
{#Theirs("sk", "Slovak")}
{#Ours("sr", "Serbian")}
{#Ours("hr", "Croatian")}
{#Ours("zh_Hant", "ChineseTraditional")}

#include "Words.iss"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "explorermenu"; Description: "{cm:MenuTask}"; GroupDescription: "{cm:MenuGroup}"; Flags: unchecked; Check: MenuIsOff
#ifdef SourceLauncher
Name: "recyclebin"; Description: "{cm:BinTask}"; GroupDescription: "{cm:MenuGroup}"; Flags: unchecked; Check: BinMenuIsOff

; The Recycle Bin is a system shell folder. Add a separate verb, never change its default or Windows' Empty command.
#define BinKey "Software\Classes\CLSID\{{645FF040-5081-101B-9F08-00AA002F954E}\shell\SpaceTide.Empty"
#define BinArg "--review-recycle-bin"
[Registry]
Root: HKLM; Subkey: "{#BinKey}"; ValueType: string; ValueName: ""; ValueData: "{cm:BinVerb}"; Tasks: recyclebin; Flags: createvalueifdoesntexist
Root: HKLM; Subkey: "{#BinKey}"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\SpaceTide.exe"",0"; Tasks: recyclebin; Flags: createvalueifdoesntexist
Root: HKLM; Subkey: "{#BinKey}"; ValueType: string; ValueName: "NeverDefault"; ValueData: ""; Tasks: recyclebin; Flags: createvalueifdoesntexist
Root: HKLM; Subkey: "{#BinKey}\command"; ValueType: string; ValueName: ""; ValueData: """{app}\SpaceTide.exe"" {#BinArg}"; Tasks: recyclebin; Flags: createvalueifdoesntexist
#endif

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; DestName: "SpaceTide.exe"; Flags: ignoreversion
#ifdef SourceLauncher
Source: "{#SourceLauncher}\SpaceTide.exe.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceLauncher}\SpaceTide.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceLauncher}\SpaceTide.Hash.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceLauncher}\SpaceTide.Transfer.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceLauncher}\SpaceTide.Explorer.dll"; DestDir: "{app}"; Flags: ignoreversion restartreplace uninsrestartdelete; BeforeInstall: SetExplorerAside
#endif
#ifdef SourceHash
Source: "{#SourceHash}"; DestDir: "{app}"; DestName: "SpaceTide.Hash.dll"; Flags: ignoreversion; Check: IsWin64
#endif
#ifdef SourcePaste
Source: "{#SourcePaste}"; DestDir: "{app}"; DestName: "SpaceTideHelper.exe"; Flags: ignoreversion; MinVersion: 10.0.19041; Check: IsWin64
#endif
#ifdef LicenseText
Source: "{#LicenseText}"; DestDir: "{app}"; Flags: ignoreversion
#else
Source: "{#Root}\LICENSE.md"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
#endif
Source: "{#Root}\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\SpaceTide.exe"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\SpaceTide.exe"; Tasks: desktopicon

[Run]
#ifdef SourceLauncher
; Paste in File Explorer is the user's own choice, asked for once (PastePage): a yes stays on with every later install,
; also a silent one, and a no stays a no. Both commands recheck the original user's choice and exit before the next step.
; The first one also takes over the language chosen for Setup and reads the app's language ahead (UI\SetupLanguage.cs).
Filename: "{app}\SpaceTide.exe"; Parameters: "--repair-explorer-paste{code:ChosenLanguage}"; Flags: runasoriginaluser
Filename: "{app}\SpaceTide.exe"; Parameters: "--enable-explorer-paste"; Flags: runasoriginaluser; Check: WantsPaste
#else
Filename: "{app}\SpaceTide.exe"; Parameters: "--explorer-paste-keys"; Flags: nowait runasoriginaluser; Check: ResumePaste
Filename: "{app}\SpaceTide.exe"; Parameters: "--setup-language{code:ChosenLanguage}"; Flags: runasoriginaluser; Check: LanguageChosen
#endif
Filename: "{app}\SpaceTide.exe"; Parameters: "--enable-explorer-menu"; Flags: runasoriginaluser; Tasks: explorermenu
Filename: "{app}\SpaceTide.exe"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Code]
// A message-only window is invisible to Restart Manager. Ask just the listener
// in the directory being updated to stop, never a running transfer or a portable copy.
function FindWindowEx(Parent: Integer; After: HWND; WindowClass: String; Title: Integer): HWND;
  external 'FindWindowExW@user32.dll stdcall';
function GetWindowThreadProcessId(Window: HWND; var ProcessId: Cardinal): Cardinal;
  external 'GetWindowThreadProcessId@user32.dll stdcall';
function OpenProcess(Access: Cardinal; Inherit: Boolean; ProcessId: Cardinal): THandle;
  external 'OpenProcess@kernel32.dll stdcall';
function QueryFullProcessImageName(Process: THandle; Flags: Cardinal; Path: String; var Size: Cardinal): Boolean;
  external 'QueryFullProcessImageNameW@kernel32.dll stdcall';
function FindTitled(Parent: Integer; After: HWND; WindowClass: Integer; Title: String): HWND;
  external 'FindWindowExW@user32.dll stdcall';
function SendMessageTimeout(Window: HWND; Msg, WParam, LParam, Flags, Timeout: Cardinal; var Reply: Cardinal): Integer;
  external 'SendMessageTimeoutW@user32.dll stdcall';
function WaitForSingleObject(Process: THandle; Timeout: Cardinal): Cardinal;
  external 'WaitForSingleObject@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): Boolean;
  external 'CloseHandle@kernel32.dll stdcall';
// (with no new name: deleted at the next restart)
function MoveFileExAtRestart(Existing: String; NoNewName: Cardinal; Flags: Cardinal): Boolean;
  external 'MoveFileExW@kernel32.dll stdcall';

procedure DeleteFound(const Pattern: String);
var
  Found: TFindRec;
begin
  if not FindFirst(Pattern, Found) then Exit;
  try
    repeat
      DeleteFile(ExtractFilePath(Pattern) + Found.Name);
    until not FindNext(Found);
  finally
    FindClose(Found);
  end;
end;

// File Explorer, and every program that shows its menu or a file dialog, keeps SpaceTide.Explorer.dll loaded, and a
// loaded file can be renamed but not replaced or deleted. So the one in use is moved aside under a name of its own,
// which Windows deletes at the next restart: the new one takes its place at once, and nothing asks for a restart.
// A program that had the old one loaded goes on with it until it closes. Those moved aside before are deleted here
// once nothing has them loaded. True when one in use was moved aside.
function MoveExplorerAside: Boolean;
var
  Path, Aside: String;
begin
  Result := False;
  Path := ExpandConstant('{app}\SpaceTide.Explorer.dll');
  DeleteFound(Path + '.*.old');
  if not FileExists(Path) or DeleteFile(Path) then Exit;
  Aside := Path + '.' + GetDateTimeString('yyyymmddhhnnss', #0, #0) + '.old';
  if not RenameFile(Path, Aside) then Exit;   // (then the file is replaced at the restart, as Setup asks)
  MoveFileExAtRestart(Aside, 0, 4);   // MOVEFILE_DELAY_UNTIL_REBOOT
  Result := True;
end;

procedure SetExplorerAside;
begin
  MoveExplorerAside;
end;

// An earlier Setup may have left its file as is-*.tmp for Windows to put in place at the restart. Without a restart
// since then that would put the older file over the new one, so it is deleted: Windows skips a file that is gone.
// Only before anything is installed: from then on this Setup has files of its own under such names.
procedure DeleteWaiting;
begin
  DeleteFound(ExpandConstant('{app}\is-*.tmp'));
end;

const
  Sea = $C47F2F;   // the blue of SpaceTide, as Windows writes a color (blue, green, red),
  Pale = $6B5D4F;   // what it is compared with,
  Trough = $32291F;   // and the empty part of a progress bar

function SetWindowTheme(Window: HWND; App, Ids: String): Integer;
  external 'SetWindowTheme@uxtheme.dll stdcall';

// a progress bar in SpaceTide's blue instead of the style's green
procedure Color(const Bar: TNewProgressBar);
begin
  if HighContrastActive then Exit;
  Bar.StyleElements := [];
  SetWindowTheme(Bar.Handle, ' ', ' ');   // (a name that is none: without a theme, which has its own color)
  SendMessage(Bar.Handle, $409, 0, Sea);   // PBM_SETBARCOLOR
  SendMessage(Bar.Handle, $2001, 0, Trough);   // PBM_SETBKCOLOR
end;

procedure InitializeUninstallProgressForm;
begin
  Color(UninstallProgressForm.ProgressBar);
end;

#ifdef SourceLauncher
var
  PastePage: TWizardPage;   // nil: answered before, or nobody there to ask
  PasteYes, PasteNo: TNewRadioButton;
  PasteAsked: Boolean;

function PasteText(const Words: String; const Left, Top: Integer): TNewStaticText;
begin
  Result := TNewStaticText.Create(PastePage);
  Result.Parent := PastePage.Surface;
  Result.WordWrap := True;
  Result.ShowAccelChar := False;
  Result.SetBounds(Left, Top, PastePage.SurfaceWidth - Left, 0);
  Result.Caption := Words;
  WizardForm.AdjustLabelHeight(Result);
end;

// one line of the comparison: who copied, a bar as long as it took, and the time (in tenths of a second)
function PasteTime(const Who: String; const Tenths, Top, Color: Integer): Integer;
var
  Bar: TPanel;
  Name, Time: TNewStaticText;
  Said: String;
begin
  Name := PasteText(Who, 0, Top);
  Bar := TPanel.Create(PastePage);
  Bar.Parent := PastePage.Surface;
  Bar.BevelOuter := bvNone;
  Bar.ParentBackground := False;
  Bar.StyleElements := [];
  Bar.Color := Color;
  Bar.SetBounds(ScaleX(76), Top + ScaleY(2), (PastePage.SurfaceWidth - ScaleX(76 + 90)) * Tenths div 118, Name.Height - ScaleY(3));
  Said := IntToStr(Tenths div 10) + CustomMessage('PastePoint') + IntToStr(Tenths mod 10);
  Time := PasteText(FmtMessage(CustomMessage('PasteSeconds'), [Said]), Bar.Left + Bar.Width + ScaleX(8), Top);
  if Color = Sea then Time.Font.Style := [fsBold];
  Result := Top + Name.Height + ScaleY(3);
end;

function PasteChoice(const Words: String; const Top: Integer): TNewRadioButton;
begin
  Result := TNewRadioButton.Create(PastePage);
  Result.Parent := PastePage.Surface;
  Result.SetBounds(0, Top, PastePage.SurfaceWidth, ScaleY(20));
  Result.Caption := Words;
end;

// the words beside what matters more, as SpaceTide shows them
procedure Quiet(const Words: TNewStaticText);
begin
  if HighContrastActive then Exit;
  Words.StyleElements := Words.StyleElements - [seFont];
  Words.Font.Color := $B9ACA0;
end;

// SpaceTide Free is what this install replaces: the same id, under another name in Apps & Features.
function ReplacesFree: Boolean;
var
  Entry, Installed: String;
begin
  Entry := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\' + ExpandConstant('{#AppId}') + '_is1';
  Result := (RegQueryStringValue(HKA, Entry, 'DisplayName', Installed) or RegQueryStringValue(HKCU, Entry, 'DisplayName', Installed)) and
    (CompareText(Installed, '{#AppName}') <> 0);
end;

// Next waits until one of the two is picked. Until then the keyboard can reach them without picking one: Windows
// picks a radio button that gets the focus unless told not to (BM_SETDONTCLICK).
procedure WaitForPaste(Sender: TObject);
var
  Picked: Boolean;
begin
  Picked := PasteYes.Checked or PasteNo.Checked;
  SendMessage(PasteYes.Handle, $F8, Ord(not Picked), 0);
  SendMessage(PasteNo.Handle, $F8, Ord(not Picked), 0);
  PasteYes.TabStop := not PasteNo.Checked;
  PasteNo.TabStop := not PasteYes.Checked;
  WizardForm.NextButton.Enabled := Picked;
end;

<event('CurPageChanged')>
procedure ShowPaste(CurPageID: Integer);
begin
  if (PastePage <> nil) and (CurPageID = PastePage.ID) then WaitForPaste(nil);
end;

<event('InitializeWizard')>
procedure AskAboutPaste;
var
  Top: Integer;
  Said: TNewStaticText;
begin
  PasteAsked := GetPreviousData('PasteAsked', '') <> '';
  // Any existing value, even one owned by a different copy, is a choice to keep. So is an earlier no.
  if WizardSilent or PasteAsked or RegValueExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'SpaceTidePaste') then Exit;
  PastePage := CreateCustomPage(wpSelectTasks, CustomMessage('PasteTitle'), CustomMessage('PasteAsk'));
  // the published results: docs/copy-benchmarks.md, On one SSD
  Said := PasteText(CustomMessage('PasteSmall'), 0, 0);
  Said.Font.Style := [fsBold];
  Top := PasteTime('SpaceTide', 10, Said.Height + ScaleY(4), Sea);
  Top := PasteTime('Windows', 118, Top, Pale);
  Said := PasteText(CustomMessage('PasteLarge'), 0, Top + ScaleY(7));
  Said.Font.Style := [fsBold];
  Top := PasteTime('SpaceTide', 14, Said.Top + Said.Height + ScaleY(4), Sea);
  Top := PasteTime('Windows', 21, Top, Pale);
  Said := PasteText(CustomMessage('PasteTested'), 0, Top + ScaleY(4));
  Quiet(Said);
  Said := PasteText(CustomMessage('PasteSafer'), 0, Said.Top + Said.Height + ScaleY(8));
  PasteYes := PasteChoice(CustomMessage('PasteYes'), Said.Top + Said.Height + ScaleY(8));
  Said := PasteText(CustomMessage('PasteYesMore'), ScaleX(18), PasteYes.Top + PasteYes.Height);
  PasteNo := PasteChoice(CustomMessage('PasteNo'), Said.Top + Said.Height + ScaleY(4));
  PasteText(CustomMessage('PasteNoMore'), ScaleX(18), PasteNo.Top + PasteNo.Height);
  // Free does not have this, so whoever comes from it picks one. For everyone else it starts with No.
  PasteNo.Checked := not ReplacesFree;
  PasteYes.OnClick := @WaitForPaste;
  PasteNo.OnClick := @WaitForPaste;
end;

function WantsPaste: Boolean;
begin
  Result := (PastePage <> nil) and PasteYes.Checked;
end;

function BinMenuIsOff: Boolean;
begin
  Result := not WizardSilent and not RegKeyExists(HKLM, ExpandConstant('{#BinKey}'));
end;
#else
var
  PasteStopped: Boolean;

function ResumePaste: Boolean;
begin
  Result := PasteStopped;
end;
#endif

// "SpaceTide…" in File Explorer's menu is offered while it is off, and never by an update that asks nothing.
function MenuIsOff: Boolean;
begin
  Result := not WizardSilent and not RegKeyExists(HKCU, 'Software\Classes\Directory\shell\Spacetide');
end;

function LocaleNameToLCID(Name: String; Flags: Integer): Integer;
  external 'LocaleNameToLCID@kernel32.dll stdcall';

var
  InstalledBefore: Boolean;

// (at the start: when [Run] comes, this install has an entry of its own)
<event('InitializeWizard')>
procedure LookForInstall;
var
  Entry: String;
begin
  Entry := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\' + ExpandConstant('{#AppId}') + '_is1';
  InstalledBefore := RegKeyExists(HKA, Entry) or RegKeyExists(HKCU, Entry);
end;

// The language someone chose for Setup at a first install, as SpaceTide calls it and after a space, or ''. By itself
// Setup only finds the language of Windows, so another one was picked when it asked, or given with /LANG=.
function ChosenLanguage(Param: String): String;
begin
  Result := ActiveLanguage;
  StringChangeEx(Result, '_', '-', True);
  if InstalledBefore or ((CompareText(ExpandConstant('{param:LANG|}'), ActiveLanguage) <> 0) and
    ((LocaleNameToLCID(Result, 0) and $3FF) = (GetUILanguage and $3FF))) then
    Result := ''
  else
    Result := ' ' + Result;
end;

#ifndef SourceLauncher
function LanguageChosen: Boolean;
begin
  Result := ChosenLanguage('') <> '';
end;
#endif

var
  MenuOffered: Boolean;

// A tick kept from an earlier install is no yes for this one: it may have been turned off in Settings since.
<event('CurPageChanged')>
procedure OfferMenu(CurPageID: Integer);
begin
  if (CurPageID <> wpSelectTasks) or MenuOffered then Exit;
  MenuOffered := True;
#ifdef SourceLauncher
  WizardSelectTasks('!explorermenu,!recyclebin');
#else
  WizardSelectTasks('!explorermenu');
#endif
end;

// The groups of options stand right below each other: an empty line above the second one's name keeps them apart.
<event('CurPageChanged')>
procedure SpaceGroups(CurPageID: Integer);
var
  I: Integer;
begin
  if CurPageID <> wpSelectTasks then Exit;
  with WizardForm.TasksList do
    for I := 1 to Items.Count - 1 do
      if ItemCaption[I] = CustomMessage('MenuGroup') then ItemCaption[I] := #13#10 + ItemCaption[I];
#ifdef SourceLauncher
  // The Recycle Bin comes last, and why one wants it stands below it.
  with WizardForm.TasksList do
    if (Items.Count > 0) and (ItemCaption[Items.Count - 1] = CustomMessage('BinTask')) then AddGroup(CustomMessage('BinWhy'), '', 2, nil);
#endif
end;

function StopPaste: String;
var
  Window: HWND;
  Process: THandle;
  ProcessId, Size, Reply: Cardinal;
  Path: String;
begin
  Result := '';
  Window := 0;
  while True do
  begin
    Window := FindWindowEx(-3, Window, 'SpaceTide.PasteListener', 0);
    if Window = 0 then Exit;
    if GetWindowThreadProcessId(Window, ProcessId) = 0 then Continue;
    Process := OpenProcess($101000, False, ProcessId); // synchronize and query limited information
    if Process = 0 then Continue;
    try
      Size := 32768;
      SetLength(Path, Size);
      if not QueryFullProcessImageName(Process, 0, Path, Size) then Continue;
      if CompareText(Copy(Path, 1, Size), ExpandConstant('{app}\SpaceTide.exe')) <> 0 then Continue;
      // The listener declines while a question is open. Never force it to exit.
      SendMessageTimeout(Window, $8010, 0, 0, 3, 2000, Reply);
      if WaitForSingleObject(Process, 3000) <> 0 then
        Result := CustomMessage('PasteBusy');
#ifndef SourceLauncher
      if Result = '' then PasteStopped := True;
#endif
      Exit;
    finally
      CloseHandle(Process);
    end;
  end;
end;

// One more window of SpaceTide says when it is asked whether it works on something (SingleInstance.AnswerWork). Setup
// would close it in the middle of that, so it asks to let it finish.
function WindowWorking: String;
var
  Window: HWND;
  Process: THandle;
  ProcessId, Size, Reply: Cardinal;
  Path: String;
begin
  Result := '';
  Window := 0;
  while True do
  begin
    Window := FindTitled(-3, Window, 0, 'SpaceTide.Window.1');
    if Window = 0 then Exit;
    if GetWindowThreadProcessId(Window, ProcessId) = 0 then Continue;
    Process := OpenProcess($1000, False, ProcessId); // query limited information
    if Process = 0 then Continue;
    try
      Size := 32768;
      SetLength(Path, Size);
      if not QueryFullProcessImageName(Process, 0, Path, Size) then Continue;
      if CompareText(Copy(Path, 1, Size), ExpandConstant('{app}\SpaceTide.exe')) <> 0 then Continue;
      Reply := 1;
      if (SendMessageTimeout(Window, $8002, 0, 0, 2, 2000, Reply) <> 0) and (Reply = 2) then Continue;
      Result := CustomMessage('CopyBusy');
      Exit;
    finally
      CloseHandle(Process);
    end;
  end;
end;

// A copy or move that this copy of SpaceTide runs for File Explorer has a window, shown or waiting its turn,
// that carries these marks. Its program can be neither replaced nor removed while it works, and closing it
// would leave the transfer half done: setup asks to let it finish. A question that has not started and a
// finished transfer's report are not in the way.
function GetProp(Window: HWND; Name: String): THandle;
  external 'GetPropW@user32.dll stdcall';

function TransferRunning: String;
var
  Window: HWND;
  Process: THandle;
  ProcessId, Size: Cardinal;
  Stage: Integer;
  Path: String;
begin
  Result := WindowWorking;
  if Result <> '' then Exit;
  Window := 0;
  while True do
  begin
    Window := FindWindowEx(0, Window, '#32770', 0);
    if Window = 0 then Exit;
    if GetProp(Window, 'SpaceTide.Transfer.1') = 0 then Continue;
    Stage := GetProp(Window, 'SpaceTide.Stage.1');
    if (Stage = 1) or (Stage = 5) then Continue;
    if GetWindowThreadProcessId(Window, ProcessId) = 0 then Continue;
    Process := OpenProcess($1000, False, ProcessId); // query limited information
    if Process = 0 then Continue;
    try
      Size := 32768;
      SetLength(Path, Size);
      if not QueryFullProcessImageName(Process, 0, Path, Size) then Continue;
      Path := Copy(Path, 1, Size);
      if (CompareText(Path, ExpandConstant('{app}\SpaceTide.exe')) <> 0) and
        (CompareText(Path, ExpandConstant('{app}\SpaceTideHelper.exe')) <> 0) then Continue;
      Result := CustomMessage('CopyBusy');
      Exit;
    finally
      CloseHandle(Process);
    end;
  end;
end;

// The head of each page is written on the water, close to what is under it.
<event('InitializeWizard')>
procedure DrawHead;
var
  Less: Integer;
begin
  if not HighContrastActive then
  begin
    WizardForm.PageNameLabel.StyleElements := WizardForm.PageNameLabel.StyleElements - [seFont];
    WizardForm.PageNameLabel.Font.Color := clWhite;
    WizardForm.PageDescriptionLabel.StyleElements := WizardForm.PageDescriptionLabel.StyleElements - [seFont];
    WizardForm.PageDescriptionLabel.Font.Color := $FBEFE1;
  end;
  Color(WizardForm.ProgressGauge);
  Less := ScaleY(6);
  WizardForm.InnerNotebook.SetBounds(WizardForm.InnerNotebook.Left, WizardForm.InnerNotebook.Top - Less,
    WizardForm.InnerNotebook.Width, WizardForm.InnerNotebook.Height + Less);
end;

// The last page has its own picture; the one behind the other pages would run under its words.
<event('CurPageChanged')>
procedure ClearLastPage(CurPageID: Integer);
begin
  if (CurPageID = wpFinished) and not HighContrastActive then WizardSetBackImage([], True, True, 255);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := TransferRunning;
  if Result = '' then Result := StopPaste;
end;

function InitializeSetup: Boolean;
var
  Entry, Installed, Uninstaller: String;
  ErrorCode: Integer;
begin
  Result := True;
  if WizardSilent then Exit;

  Entry := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\' + ExpandConstant('{#AppId}') + '_is1';
  // Older per-user installations have a user-writable uninstall command.
  // Never execute it from an installer running with administrator rights.
  if not RegQueryStringValue(HKLM, Entry, 'DisplayName', Installed) then
  begin
    if RegValueExists(HKCU, Entry, 'UninstallString') then
      MsgBox(CustomMessage('OwnInstall'), mbInformation, MB_OK);
    Exit;
  end;
  if CompareText(Installed, '{#AppName}') <> 0 then Exit;
  if not RegQueryStringValue(HKLM, Entry, 'UninstallString', Uninstaller) then Exit;
  Uninstaller := RemoveQuotes(Uninstaller);
  if not FileExists(Uninstaller) then Exit;

  case TaskDialogMsgBox(FmtMessage(CustomMessage('ThereTitle'), ['{#AppName}']), CustomMessage('ThereText'),
    mbConfirmation, MB_YESNOCANCEL, [CustomMessage('ThereAgain'), CustomMessage('ThereRemove')], 0) of
    IDYES: Result := True;
    IDNO:
      begin
        Result := False;
        if not Exec(Uninstaller, '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode) then
          MsgBox(CustomMessage('NoUninstaller') + ' ' + SysErrorMessage(ErrorCode), mbError, MB_OK);
      end;
    else Result := False;
  end;
end;

// The shortcuts' name is kept with the install. An install over one made under another name (an earlier name of
// the app, say) removes the old shortcuts, so the Start menu and the desktop are left with this one's only.
procedure RegisterPreviousData(PreviousDataKey: Integer);
begin
  SetPreviousData(PreviousDataKey, 'ShortcutName', '{#AppName}');
#ifdef SourceLauncher
  // (every install starts with none of these, also what an earlier one left)
  if (PastePage <> nil) or PasteAsked then SetPreviousData(PreviousDataKey, 'PasteAsked', '1');
#endif
end;

#ifdef SourceLauncher
var
  BinAdded: Boolean;

{ Setup was cancelled while it copied: the entry it had just added would open a program that is not there. }
procedure DeinitializeSetup;
begin
  if BinAdded then RegDeleteKeyIncludingSubkeys(HKLM, ExpandConstant('{#BinKey}'));
end;
#endif

procedure CurStepChanged(CurStep: TSetupStep);
var
  Old: String;
begin
#ifdef SourceLauncher
  if CurStep = ssPostInstall then BinAdded := False;
#endif
  if CurStep <> ssInstall then Exit;
#ifdef SourceLauncher
  BinAdded := WizardIsTaskSelected('recyclebin') and not RegKeyExists(HKLM, ExpandConstant('{#BinKey}'));
#endif
  DeleteWaiting;
  Old := GetPreviousData('ShortcutName', '');
  if (Old = '') or (CompareText(Old, '{#AppName}') = 0) or (Pos('\', Old) > 0) or (Pos('/', Old) > 0) or (Pos(':', Old) > 0) then Exit;
  DeleteFile(ExpandConstant('{autoprograms}\') + Old + '.lnk');
  DeleteFile(ExpandConstant('{autodesktop}\') + Old + '.lnk');
end;

// What the app itself may have added to the user's registry, from its Settings: the start with Windows, the
// background helper's start, and "SpaceTide…" in File Explorer's menu. They go with the uninstall when
// they start this copy, and are left alone when they start another one, such as a portable copy elsewhere.
function StartsThisCopy(Command: String): Boolean;
begin
  Command := Lowercase(Trim(Command)) + ' ';
  Result := (Pos(Lowercase(ExpandConstant('"{app}\SpaceTide.exe" ')), Command) = 1) or
    (Pos(Lowercase(ExpandConstant('"{app}\SpaceTide.Paste.exe" ')), Command) = 1) or
    (Pos(Lowercase(ExpandConstant('"{app}\SpaceTideHelper.exe" ')), Command) = 1);
end;

// (Root and User name whose registry: HKCU and '' for the one who removes SpaceTide, HKU and 'S-1-…\' for
// another user who is signed in.)
procedure RemoveStart(Root: Integer; User, Name: String);
var
  Command: String;
begin
  if RegQueryStringValue(Root, User + 'Software\Microsoft\Windows\CurrentVersion\Run', Name, Command) and StartsThisCopy(Command) then
    RegDeleteValue(Root, User + 'Software\Microsoft\Windows\CurrentVersion\Run', Name);
end;

// Removing an entry also removes the keys it alone kept, such as an emptied shell or shellex key, up to
// Software\Classes - as the app does when these are turned off in its Settings.
procedure RemoveEmptyParents(Root: Integer; User, Key: String);
var
  Cut: Integer;
begin
  while True do
  begin
    Cut := Length(Key);
    while (Cut > 0) and (Key[Cut] <> '\') do Cut := Cut - 1;
    if Cut = 0 then Exit;
    Key := Copy(Key, 1, Cut - 1);
    if CompareText(Key, User + 'Software\Classes') = 0 then Exit;
    if not RegDeleteKeyIfEmpty(Root, Key) then Exit;
  end;
end;

procedure RemoveMenu(Root: Integer; User, Key: String);
var
  Command: String;
begin
  Key := User + Key;
  if RegQueryStringValue(Root, Key + '\command', '', Command) and StartsThisCopy(Command) then
    if RegDeleteKeyIncludingSubkeys(Root, Key) then RemoveEmptyParents(Root, User, Key);
end;

procedure RemoveDropHandler(Root: Integer; User, Kind, ClassId: String);
var
  Key, Value: String;
begin
  Key := User + 'Software\Classes\' + Kind + '\shellex\DragDropHandlers\Zitah.SpaceTide';
  if RegQueryStringValue(Root, Key, '', Value) and (Value = ClassId) then
  begin
    RegDeleteValue(Root, Key, '');
    if RegDeleteKeyIfEmpty(Root, Key) then RemoveEmptyParents(Root, User, Key);
  end;
end;

procedure RemovePasteHandler(Root: Integer; User: String);
var
  ClassId, Parent, Server, LibraryPath: String;
begin
  ClassId := '{9D87C608-50E3-49D8-B7DD-B34E9F7B56E1}';
  Parent := User + 'Software\Classes\CLSID\' + ClassId;
  Server := Parent + '\InprocServer32';
  if not RegQueryStringValue(Root, Server, '', LibraryPath) then Exit;
  if CompareText(LibraryPath, ExpandConstant('{app}\SpaceTide.Explorer.dll')) <> 0 then Exit;
  RemoveDropHandler(Root, User, 'Directory', ClassId);
  RemoveDropHandler(Root, User, 'Folder', ClassId);
  RemoveDropHandler(Root, User, 'Drive', ClassId);
  RemoveDropHandler(Root, User, '*', ClassId);
  RegDeleteValue(Root, Server, 'Listener');
  RegDeleteValue(Root, Server, 'Chosen');
  RegDeleteValue(Root, Server, 'ThreadingModel');
  RegDeleteValue(Root, Server, '');
  if RegDeleteKeyIfEmpty(Root, Server) then RemoveEmptyParents(Root, User, Server);
end;

procedure RemoveFor(Root: Integer; User: String);
begin
  RemoveStart(Root, User, 'Spacetide');
  RemoveStart(Root, User, 'SpacetideFollower');
  RemoveStart(Root, User, 'SpaceTidePaste');
  RemovePasteHandler(Root, User);
  RemoveMenu(Root, User, 'Software\Classes\*\shell\Spacetide');
  RemoveMenu(Root, User, 'Software\Classes\AllFilesystemObjects\shell\SpaceTide.Copy');
  RemoveMenu(Root, User, 'Software\Classes\AllFilesystemObjects\shell\SpaceTide.Move');
  RemoveMenu(Root, User, 'Software\Classes\Directory\shell\SpaceTide.Paste');
  RemoveMenu(Root, User, 'Software\Classes\Drive\shell\SpaceTide.Paste');
  RemoveMenu(Root, User, 'Software\Classes\Directory\Background\shell\SpaceTide.Paste');
  RemoveMenu(Root, User, 'Software\Classes\Directory\shell\SpaceTide.PasteAll');
  RemoveMenu(Root, User, 'Software\Classes\Drive\shell\SpaceTide.PasteAll');
  RemoveMenu(Root, User, 'Software\Classes\Directory\Background\shell\SpaceTide.PasteAll');
  RemoveMenu(Root, User, 'Software\Classes\Directory\shell\Spacetide');
  RemoveMenu(Root, User, 'Software\Classes\Drive\shell\Spacetide');
  RemoveMenu(Root, User, 'Software\Classes\Directory\Background\shell\Spacetide');
end;

#ifdef SourceLauncher
procedure RemoveBinMenu;
var
  Key, Command: String;
begin
  Key := ExpandConstant('{#BinKey}');
  if not RegQueryStringValue(HKLM, Key + '\command', '', Command) or
    (CompareText(Command, ExpandConstant('"{app}\SpaceTide.exe" {#BinArg}')) <> 0) then Exit;
  RegDeleteValue(HKLM, Key + '\command', '');
  RegDeleteKeyIfEmpty(HKLM, Key + '\command');
  RegDeleteValue(HKLM, Key, 'NeverDefault');
  RegDeleteValue(HKLM, Key, 'Icon');
  RegDeleteValue(HKLM, Key, '');
  RegDeleteKeyIfEmpty(HKLM, Key);
end;
#endif

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Problem: String;
  Users: TArrayOfString;
  I: Integer;
begin
  if CurUninstallStep <> usUninstall then Exit;
  Problem := TransferRunning;
  if Problem = '' then Problem := StopPaste;
  if Problem <> '' then
  begin
    SuppressibleMsgBox(Problem, mbError, MB_OK, IDOK);
    Abort;
  end;
  DeleteWaiting;
  // (the folder, empty by then, goes at the restart too)
  if MoveExplorerAside then MoveFileExAtRestart(ExpandConstant('{app}'), 0, 4);
#ifdef SourceLauncher
  RemoveBinMenu;
#endif
  RemoveFor(HKCU, '');
  // An administrator's name and password given at the prompt make the uninstaller run as that administrator,
  // whose own registry holds none of this. So the same goes for each person who is signed in: their accounts
  // (S-1-5-21-…, or S-1-12-1-… from Microsoft Entra), not "…_Classes", which is reached through the account.
  if RegGetSubkeyNames(HKU, '', Users) then
    for I := 0 to GetArrayLength(Users) - 1 do
      if ((Pos('S-1-5-21-', Users[I]) = 1) or (Pos('S-1-12-1-', Users[I]) = 1)) and (Pos('_Classes', Users[I]) = 0) then
        RemoveFor(HKU, Users[I] + '\');
end;

#include "Updates.iss"
