[Run]
; SpaceTide's own updates (src\Spacetide\Core\UpdateDownload.cs), #included at the very end of Spacetide.iss: one line
; to carry into another version of that script.
;
; The website stamps each buyer's key into the installer it hands them, in the signature. The installed app reads it from this installer once and keeps it beside itself, as SpaceTide.key, for
; Download and install. An installer without a key (one the app fetched itself, or an older one) leaves the key file
; that is there alone. A copy with a key also gets a random install number then, SpaceTide.install, which an update
; keeps and Download and install sends with the key. SpaceTide Free has no key and needs none.
#if AppName == "SpaceTide"
Filename: "{app}\SpaceTide.exe"; Parameters: "--take-key ""{srcexe}"""; Flags: runhidden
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
// Anyone else's silent install does not start the app.
function RelaunchAfterUpdate: Boolean;
begin
  Result := WizardSilent and (ExpandConstant('{param:relaunch|0}') = '1');
end;
