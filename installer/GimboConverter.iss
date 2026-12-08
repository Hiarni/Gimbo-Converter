; Gimbo Converter - Setup (Inno Setup 6)
; Gebaut im GitHub-Workflow nach "dotnet publish":
;   iscc /DAppVersion=3.1.0 /DSourceDir=..\publish installer\GimboConverter.iss
; Ergebnis: setup-out\Gimbo-Converter-Setup.exe (der Workflow benennt sie mit Version um).
; Die AppId ist fest: sie steht auch in app\src\FilmKonverter.App\Services\InstallInfo.cs und im winget-Manifest (ProductCode).
;
; Installiert fuer den angemeldeten Benutzer nach "%LOCALAPPDATA%\Programs\Gimbo Converter", ohne Administratorrechte:
; Gimbo laeuft als normaler Benutzer und tauscht beim Update aus dem Programm seine EXE selbst aus, das ginge unter
; "Programme" nicht. winget installiert dasselbe Setup (Scope user).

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
; Laeuft Gimbo noch (z. B. im Infobereich bei "winget upgrade"), schliesst Setup es ueber den Restart Manager:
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
; "gimbo-converter" ueber Win+R und Start-Process (wie frueher der Befehl aus dem portablen winget-Paket)
Root: HKA; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\gimbo-converter.exe"; ValueType: string; ValueName: ""; ValueData: "{app}\{#AppExe}"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\gimbo-converter.exe"; ValueType: string; ValueName: "Path"; ValueData: "{app}"

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Autostart und Rechtsklickmenue entfernen, soweit sie auf diese Installation zeigen (eine portable Kopie behaelt ihre).
; Einstellungen, Statistik und Vermerke bleiben fuer eine spaetere Installation.
Filename: "{app}\{#AppExe}"; Parameters: "--deinstallieren"; Flags: runhidden waituntilterminated; RunOnceId: "GimboAufraeumen"

[UninstallDelete]
; Reste eines Updates aus dem Programm heraus
Type: files; Name: "{app}\{#AppExe}.old"
Type: files; Name: "{app}\{#AppExe}.new"

[Code]
const
  AppMutex = 'Local\GimboKonverter.Instanz';

{ Deinstallieren: ein laufendes Gimbo erst beenden (samt ffmpeg), sonst bliebe die EXE liegen. }
function InitializeUninstall(): Boolean;
var
  Code: Integer;
begin
  Result := True;
  if CheckForMutexes(AppMutex) then
  begin
    if not UninstallSilent then
      if MsgBox(CustomMessage('CloseRunning'), mbConfirmation, MB_OKCANCEL) <> IDOK then
      begin
        Result := False;
        Exit;
      end;
    Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM "{#AppExe}" /T /F', '', SW_HIDE, ewWaitUntilTerminated, Code);
    Sleep(1500);
  end;
end;
