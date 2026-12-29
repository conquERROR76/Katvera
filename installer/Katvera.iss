; Per-user setup. Build with installer\build.ps1.
#ifndef AppVersion
  #error Run installer\build.ps1
#endif

[Setup]
AppId={{6C0B7B0E-5C0E-4B8E-9D3B-0F6C2B7E41A9}
AppName=Katvera
AppVersion={#AppVersion}
AppPublisher=bykyo
AppPublisherURL=https://github.com/conquERROR76/Katvera
AppSupportURL=https://github.com/conquERROR76/Katvera/issues
DefaultDirName={localappdata}\Programs\Katvera
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
OutputDir=..\artifacts
OutputBaseFilename=Katvera-Setup-{#AppVersion}
SetupIconFile=..\app\Assets\katvera.ico
UninstallDisplayIcon={app}\Katvera.exe
; Room for the sandbox apps that Katvera prepares after the files are copied.
ExtraDiskSpaceRequired=4300000000
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
UsePreviousLanguage=yes
ShowLanguageDialog=yes

[Languages]
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ar"; MessagesFile: "compiler:Languages\Arabic.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "sl"; MessagesFile: "compiler:Languages\Slovenian.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "pt"; MessagesFile: "compiler:Languages\Portuguese.isl"
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"

[CustomMessages]
#include "messages.iss"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked
Name: "filemenu"; Description: "{cm:FileMenuTask}"

[Files]
Source: "..\artifacts\setup-files\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\Katvera"; Filename: "{app}\Katvera.exe"
Name: "{autodesktop}\Katvera"; Filename: "{app}\Katvera.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Katvera.exe"; Description: "{cm:LaunchProgram,Katvera}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Takes the right-click entries away again. Profiles and settings in %LOCALAPPDATA%\Katvera stay.
Filename: "{app}\Katvera.exe"; Parameters: "--uninstall"; Flags: runhidden; RunOnceId: "Katvera"

[UninstallDelete]
; Downloaded apps, about 4 GB. Katvera can fetch them again.
Type: filesandordirs; Name: "{localappdata}\Katvera\ready"
Type: filesandordirs; Name: "{localappdata}\Katvera\cache"
Type: files; Name: "{localappdata}\Katvera\prepare.txt"

[Code]
var
  Page: TOutputProgressWizardPage;
  Skip: Boolean;

procedure SkipClick(Sender: TObject);
begin
  Skip := True;
end;

procedure InitializeWizard;
var
  Note: TNewStaticText;
  Button: TNewButton;
begin
  Page := CreateOutputProgressPage(CustomMessage('PrepareTitle'), CustomMessage('PrepareHint'));
  Button := TNewButton.Create(Page);
  Button.Parent := Page.Surface;
  Button.Caption := CustomMessage('PrepareSkip');
  Button.SetBounds(0, ScaleY(84), WizardForm.CalculateButtonWidth([Button.Caption]), WizardForm.NextButton.Height);
  Button.OnClick := @SkipClick;
  Note := TNewStaticText.Create(Page);
  Note.Parent := Page.Surface;
  Note.AutoSize := False;
  Note.WordWrap := True;
  Note.SetBounds(0, Button.Top + Button.Height + ScaleY(12), Page.SurfaceWidth, ScaleY(90));
  Note.Caption := CustomMessage('PrepareSkipHint') + #13#10#13#10 + CustomMessage('PrepareNote');
end;

{ The app writes "percent|installing" to the file and "done" at the end. It goes on when the setup does not wait. }
procedure Prepare;
var
  Status, Text: String;
  Raw: AnsiString;
  Code, Percent: Integer;
begin
  Status := ExpandConstant('{localappdata}\Katvera\prepare.txt');
  ForceDirectories(ExtractFileDir(Status));
  DeleteFile(Status);
  if not Exec(ExpandConstant('{app}\Katvera.exe'), '--prepare "' + Status + '"', '', SW_HIDE, ewNoWait, Code) or WizardSilent then
    Exit;
  Page.SetText(CustomMessage('PrepareDownloading'), '');
  Page.SetProgress(0, 100);
  Page.Show;
  try
    while not Skip do
    begin
      if LoadStringFromFile(Status, Raw) then
      begin
        Text := String(Raw);
        if Pos('done', Text) = 1 then
          Break;
        Percent := StrToIntDef(Copy(Text, 1, Pos('|', Text) - 1), 0);
        if Copy(Text, Pos('|', Text) + 1, 1) = '1' then
          Page.SetText(CustomMessage('PrepareInstalling'), IntToStr(Percent) + '%')
        else
          Page.SetText(CustomMessage('PrepareDownloading'), IntToStr(Percent) + '%');
        Page.SetProgress(Percent, 100);
      end
      else
        Page.SetProgress(0, 100);
      Sleep(100);
    end;
  finally
    Page.Hide;
  end;
end;

procedure CurStepChanged(Step: TSetupStep);
var
  Code: Integer;
  Menu: String;
begin
  if Step <> ssPostInstall then
    Exit;
  Menu := '0';
  if WizardIsTaskSelected('filemenu') then
    Menu := '1';
  Exec(ExpandConstant('{app}\Katvera.exe'), '--setup ' + ActiveLanguage + ' ' + Menu, '', SW_HIDE, ewWaitUntilTerminated, Code);
  Prepare;
end;
