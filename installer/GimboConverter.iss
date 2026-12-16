; Gimbo Converter - Setup (Inno Setup 6)
; Gebaut im GitHub-Workflow nach "dotnet publish":
;   iscc /DAppVersion=3.1.0 /DSourceDir=..\publish installer\GimboConverter.iss
; Ergebnis: setup-out\Gimbo-Converter-Setup.exe (der Workflow benennt sie mit Version um).
; Die AppId ist fest: sie steht auch in app\src\FilmKonverter.App\Services\InstallInfo.cs.
;
; Installiert fuer den angemeldeten Benutzer nach "%LOCALAPPDATA%\Programs\Gimbo Converter", ohne Administratorrechte:
; Gimbo laeuft als normaler Benutzer und tauscht beim Update aus dem Programm seine EXE selbst aus, das ginge unter
; "Programme" nicht.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish"
#endif
#define AppName "Gimbo Converter"
#define AppExe "Gimbo Converter.exe"
#define RepoUrl "https://github.com/Hiarni/Gimbo-Converter"
; Versionsinfo der Setup-EXE braucht Zahlen: Zusatz wie "-beta" abschneiden
#if Pos("-", AppVersion) > 0
  #define NumVersion Copy(AppVersion, 1, Pos("-", AppVersion) - 1)
#else
  #define NumVersion AppVersion
#endif

[Setup]
AppId={{0B754D3C-424C-4649-A3A4-B46C0DAE1822}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Hiarni
AppPublisherURL=https://github.com/Hiarni
AppSupportURL={#RepoUrl}/issues
AppUpdatesURL={#RepoUrl}/releases
AppCopyright=Copyright (c) 2026 Hiarni
VersionInfoVersion={#NumVersion}
VersionInfoProductVersion={#NumVersion}
VersionInfoProductTextVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoDescription={#AppName} Setup
VersionInfoCompany=Hiarni
PrivilegesRequired=lowest
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
WizardStyle=modern
SetupIconFile=..\app\src\FilmKonverter.App\Assets\GimboKonverter.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
LicenseFile=..\LICENSE
OutputDir=..\setup-out
OutputBaseFilename=Gimbo-Converter-Setup
Compression=lzma2/max
SolidCompression=yes
; Laeuft Gimbo noch (z. B. im Infobereich), schliesst Setup es ueber den Restart Manager:
; Gimbo speichert dabei und bricht laufende Arbeiten sauber ab (wie beim Abmelden)
CloseApplications=force
RestartApplications=no
ShowLanguageDialog=auto
LanguageDetectionMethod=uilanguage

[Languages]
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
de.CloseRunning=Gimbo Converter läuft noch und wird für die Deinstallation beendet. Laufende Umwandlungen werden abgebrochen; fertige Dateien, Einstellungen und Statistik bleiben erhalten.
en.CloseRunning=Gimbo Converter is still running and will be closed for uninstalling. Running conversions are cancelled; finished files, settings and statistics are kept.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\FFmpeg-GPL-3.0.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; "gimbo-converter" ueber Win+R und Start-Process
Root: HKA; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\gimbo-converter.exe"; ValueType: string; ValueName: ""; ValueData: "{app}\{#AppExe}"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\gimbo-converter.exe"; ValueType: string; ValueName: "Path"; ValueData: "{app}"

[Run]
; Hat das Setup ein laufendes Gimbo fuer das Update geschlossen, startet es Gimbo danach selbst wieder (CurStepChanged):
; dann nicht noch einmal anbieten, sonst holte der zweite Start nur das Fenster nach vorne.
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent; Check: NotRestarted

; Autostart, Rechtsklickmenue und Benachrichtigungs-Anmeldung entfernt beim Deinstallieren die App selbst
; ("--deinstallieren", aufgerufen aus CurUninstallStepChanged): vorher beendet sie dort eine noch laufende Installation sanft.

[UninstallDelete]
; Reste eines Updates aus dem Programm heraus (AppUpdate.cs: .exe.old/.exe.new, Download und Schreibprobe im Programmordner)
Type: files; Name: "{app}\{#AppExe}.old"
Type: files; Name: "{app}\{#AppExe}.new"
Type: files; Name: "{app}\.gimbo-update-*"
Type: files; Name: "{app}\.gimbo-schreibtest-*"

[Code]
const
  AppMutex = 'Local\GimboKonverter.Instanz';

var
  { Lief Gimbo aus dem Installationsordner, bevor das Setup es fuer das Update geschlossen hat? }
  WasRunning: Boolean;
  { Danach wieder gestartet (dann kein Haken "Gimbo starten" auf der letzten Seite) }
  Restarted: Boolean;

{ Sucht laufende Gimbo-Prozesse, deren EXE in Dir liegt. Pids: Argumente fuer taskkill ("/PID 12 /PID 34"), leer: keiner.
  Eine portable Kopie an anderem Ort hat denselben EXE-Namen und denselben Mutex, zaehlt hier aber nicht.
  False, wenn WMI nicht antwortet (dann ist nichts bekannt). }
function FindAppProcesses(const Dir: String; var Pids: String): Boolean;
var
  Locator, Service, Items, Item, Value: Variant;
  I, Pid: Integer;
  ProcPath: String;
begin
  Pids := '';
  Result := False;
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Service := Locator.ConnectServer('.', 'root\CIMV2');
    Items := Service.ExecQuery('SELECT ProcessId, ExecutablePath FROM Win32_Process WHERE Name = "{#AppExe}"');
    for I := 0 to Items.Count - 1 do
    begin
      Item := Items.ItemIndex(I);
      Value := Item.ExecutablePath;
      { Ohne Pfad (z. B. mit Administratorrechten gestartet): nicht zuordenbar, also nicht beenden }
      if (not VarIsNull(Value)) and (not VarIsEmpty(Value)) then
      begin
        ProcPath := Value;
        if CompareText(RemoveBackslashUnlessRoot(ExtractFileDir(ProcPath)), RemoveBackslashUnlessRoot(Dir)) = 0 then
        begin
          Pid := Item.ProcessId;
          Pids := Pids + ' /PID ' + IntToStr(Pid);
        end;
      end;
    end;
    Pids := Trim(Pids);
    Result := True;
  except
    Pids := '';
    Result := False;
  end;
end;

{ Setup/Update: merken, ob Gimbo aus dem Installationsordner laeuft. Danach schliesst Setup es ueber den Restart Manager
  (CloseApplications=force); eine portable Kopie an anderem Ort benutzt keine Datei von hier und laeuft weiter. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Pids: String;
begin
  Result := '';
  WasRunning := FindAppProcesses(ExpandConstant('{app}'), Pids) and (Pids <> '');
end;

{ Nach dem Update ein vorher laufendes Gimbo wieder starten: im Infobereich bzw. minimiert, wie nach
  einem Update aus dem Programm. Nicht, wenn inzwischen eine andere Kopie laeuft (der Start holte nur deren Fenster nach vorne).
  Ein vorher laufender Dauerbetrieb startet nur, wenn "Lauf beim Programmstart beginnen" eingeschaltet ist. }
procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
begin
  if (CurStep = ssPostInstall) and WasRunning and (not CheckForMutexes(AppMutex)) then
    Restarted := ExecAsOriginalUser(ExpandConstant('{app}\{#AppExe}'), '--versteckt', ExpandConstant('{app}'), SW_SHOWNORMAL, ewNoWait, Code);
end;

function NotRestarted(): Boolean;
begin
  Result := not Restarted;
end;

{ Deinstallieren: nur fragen, wenn Gimbo aus diesem Ordner laeuft. Eine laufende portable Kopie haelt zwar denselben Mutex,
  ist aber nicht betroffen. Antwortet WMI nicht, bleibt der Mutex als Hinweis. }
function InitializeUninstall(): Boolean;
var
  Pids: String;
  Running: Boolean;
begin
  Result := True;
  if FindAppProcesses(ExpandConstant('{app}'), Pids) then
    Running := Pids <> ''
  else
    Running := CheckForMutexes(AppMutex);
  if Running and (not UninstallSilent) then
    if MsgBox(CustomMessage('CloseRunning'), mbConfirmation, MB_OKCANCEL) <> IDOK then
      Result := False;
end;

{ Vor dem Loeschen der Dateien (nach der Rueckfrage des Deinstallierens): die App beendet eine laufende Installation sanft
  (wie beim Abmelden: speichert, bricht Arbeiten sauber ab) und entfernt Autostart, Rechtsklickmenue und die Anmeldung fuer
  Benachrichtigungen, soweit sie auf diese Installation zeigen (eine portable Kopie behaelt ihre). Einstellungen, Statistik und
  Vermerke bleiben fuer eine spaetere Installation. Laeuft danach noch etwas aus diesem Ordner, wird es hart beendet
  (samt ffmpeg), sonst bliebe die EXE liegen. }
{ Ersatz, falls die EXE nicht startet (Virenscanner, fehlt): Rechtsklickmenue und Autostart entfernen, soweit sie in diesen
  Ordner zeigen. Sonst blieben Eintraege auf eine geloeschte EXE stehen. }
function PointsHere(const Value: String): Boolean;
begin
  Result := Pos(Lowercase(AddBackslash(ExpandConstant('{app}'))), Lowercase(Value)) > 0;
end;

procedure RemoveMenuKey(const Key: String);
var
  Icon: String;
begin
  if RegQueryStringValue(HKCU, Key, 'Icon', Icon) and PointsHere(Icon) then
    RegDeleteKeyIncludingSubkeys(HKCU, Key);
end;

procedure RemoveLeftovers();
var
  Cmd: String;
begin
  RemoveMenuKey('Software\Classes\Directory\shell\GimboKonverter');
  RemoveMenuKey('Software\Classes\SystemFileAssociations\.mkv\shell\GimboKonverter');
  RemoveMenuKey('Software\Classes\SystemFileAssociations\.m2ts\shell\GimboKonverter');
  RemoveMenuKey('Software\Classes\SystemFileAssociations\.mp4\shell\GimboKonverter');
  RemoveMenuKey('Software\Classes\SystemFileAssociations\.avi\shell\GimboKonverter');
  RemoveMenuKey('Software\Classes\SystemFileAssociations\.ts\shell\GimboKonverter');
  RemoveMenuKey('Software\Classes\SystemFileAssociations\.m4v\shell\GimboKonverter');
  RemoveMenuKey('Software\Classes\SystemFileAssociations\.mov\shell\GimboKonverter');
  RemoveMenuKey('Software\Classes\SystemFileAssociations\.mpg\shell\GimboKonverter');
  RemoveMenuKey('Software\Classes\SystemFileAssociations\.mpeg\shell\GimboKonverter');
  RemoveMenuKey('Software\Classes\SystemFileAssociations\.wmv\shell\GimboKonverter');
  if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Gimbo Converter', Cmd) and PointsHere(Cmd) then
  begin
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Gimbo Converter');
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run', 'Gimbo Converter');
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Code: Integer;
  Pids: String;
begin
  if CurUninstallStep <> usUninstall then
    Exit;
  Exec(ExpandConstant('{app}\{#AppExe}'), '--deinstallieren', ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, Code);
  RemoveLeftovers();
  if FindAppProcesses(ExpandConstant('{app}'), Pids) and (Pids <> '') then
  begin
    Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /T ' + Pids, '', SW_HIDE, ewWaitUntilTerminated, Code);
    Sleep(1500);
  end;
end;
