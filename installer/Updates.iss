[Run]
; SpaceTide's own updates (src\Spacetide\Core\UpdateDownload.cs), #included at the very end of Spacetide.iss: one line
; to carry into another version of that script.
;
; The website hands every buyer the same installer, with their own key in its name: SpaceTide-<version>-setup-<key>.exe.
; Windows and browsers warn less about a file many people have, so nothing is written into the file itself. Setup keeps
; the key beside the app, as SpaceTide.key, for Download and install. An installer without a key in its name (one the
; app fetched itself, or a renamed one) leaves the key file that is there alone. A copy with a key also gets a random
; install number then (--take-key), SpaceTide.install, which an update keeps and Download and install sends with the
; key. SpaceTide Free has no key and needs none.
#if AppName == "SpaceTide"
Filename: "{app}\SpaceTide.exe"; Parameters: "--take-key ""{srcexe}"""; Flags: runhidden; BeforeInstall: KeepKey
; Counts the installation and asks whom the license is for: a process of its own, so that neither Setup nor the first
; launch waits for it. Without a connection SpaceTide works the same.
Filename: "{app}\SpaceTide.exe"; Parameters: "--report-install --no-elevate"; Flags: runhidden nowait runasoriginaluser
#endif
; An update the app fetched itself is started with /SILENT /RELAUNCH=1: setup shows only its progress, and starts the
; app again when it is done, as the user who started it (not as administrator).
Filename: "{app}\SpaceTide.exe"; Flags: nowait runasoriginaluser; Check: RelaunchAfterUpdate

[UninstallDelete]
Type: files; Name: "{app}\SpaceTide.key"
Type: files; Name: "{app}\SpaceTide.install"

[Code]
#if AppName == "SpaceTide"
// The key in the installer's name as the app and the website write it, or ''. Whatever a browser or a person puts
// after it, such as " (1)", does not matter, nor do small letters.
function KeyInName(Name: String): String;
var
  I: Integer;
begin
  Result := '';
  Name := Uppercase(ExtractFileName(Name));
  I := Pos('-SETUP-', Name);
  if I = 0 then Exit;
  Name := Copy(Name, I + 7, 17);
  if Length(Name) < 17 then Exit;
  for I := 1 to 16 do
    if Pos(Name[I], '23456789ABCDEFGHJKLMNPQRSTUVWXYZ') = 0 then Exit;
  if Pos(Name[17], '0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ') > 0 then Exit;   // (longer than a key)
  Result := 'license1.' + Copy(Name, 1, 16);
end;

procedure KeepKey;
var
  Key: String;
begin
  Key := KeyInName(ExpandConstant('{srcexe}'));
  if Key = '' then Exit;
  if not SaveStringToFile(ExpandConstant('{app}\SpaceTide.key'), Key + #13#10, False) then Log('The key could not be kept.');
end;
#endif

// Anyone else's silent install does not start the app.
function RelaunchAfterUpdate: Boolean;
begin
  Result := WizardSilent and (ExpandConstant('{param:relaunch|0}') = '1');
end;
