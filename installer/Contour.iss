#ifndef Payload
  #error Payload is required
#endif
#define FileVersion GetVersionNumbersString(Payload)
#define AppVersion RemoveFileExt(FileVersion)
[Setup]
AppId=Contour.ipprokopiev.Win64
AppName=Contour
AppVersion={#AppVersion}
AppVerName=Contour {#AppVersion}
AppPublisher=Contour
AppPublisherURL=https://github.com/ipprokopiev/Contour
AppUpdatesURL=https://github.com/ipprokopiev/Contour/releases
DefaultDirName={localappdata}\Programs\Contour
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
WizardStyle=modern
WizardImageFile=Welcome.png
WizardSmallImageFile=Wizard.png
SetupIconFile=..\Assets\Contour.ico
UninstallDisplayIcon={app}\Contour.exe
UninstallDisplayName=Contour
VersionInfoVersion={#FileVersion}
VersionInfoDescription=Contour Setup
OutputBaseFilename=Contour-Setup
OutputDir=..\dist
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=no
RestartApplications=no
SetupMutex=Local\Contour.ipprokopiev.Setup
DisableWelcomePage=no

[Languages]
Name: "bg"; MessagesFile: "compiler:Languages\Bulgarian.isl"

[Messages]
WelcomeLabel1=Инсталиране на Contour
WelcomeLabel2=Версия {#AppVersion} за Windows x64%n%nПрограмата ще се инсталира за текущия потребител. .NET е включен. Ако е необходим Visual C++ Runtime, той ще се изтегли от Microsoft и Windows може да поиска администраторско потвърждение.%n%nЗапазете работата си и затворете инсталираното копие на Contour, преди да продължите.

[Tasks]
Name: "startmenu"; Description: "Добави Contour в менюто „Старт“"; GroupDescription: "Преки пътища"
Name: "desktopicon"; Description: "Създай пряк път на работния плот"; GroupDescription: "Преки пътища"

[Files]
Source: "{#Payload}"; DestDir: "{app}"; DestName: "Contour.exe"; Flags: replacesameversion

[Icons]
Name: "{userprograms}\Contour"; Filename: "{app}\Contour.exe"; WorkingDir: "{app}"; Tasks: startmenu
Name: "{userdesktop}\Contour"; Filename: "{app}\Contour.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\Contour.exe"; WorkingDir: "{app}"; Description: "Стартирай Contour"; Flags: nowait postinstall skipifsilent

[Code]
const
  VcKey = 'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64';
  VcHash = '7ACA0477C32519E54D888102ECF02495C8C05F83D61858A73BF75958DDC29835';
  VcUrl = 'https://download.visualstudio.microsoft.com/download/pr/c5d455ba-0384-409f-a5c4-c8faba4b0205/' + VcHash + '/VC_redist.x64.exe';
  CloseMessage = 'Запазете работата си и затворете Contour, след което опитайте отново.';
var
  DownloadPage: TDownloadWizardPage;

procedure InitializeWizard;
begin
  DownloadPage := CreateDownloadPage('Microsoft Visual C++ Runtime', 'Изтегляне и проверка на пакета за Windows x64', nil);
  DownloadPage.ShowBaseNameInsteadOfUrl := True;
end;

function RuntimePresent: Boolean;
var
  Installed, Major, Minor: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM64, VcKey, 'Installed', Installed) and (Installed = 1) and
    RegQueryDWordValue(HKLM64, VcKey, 'Major', Major) and
    RegQueryDWordValue(HKLM64, VcKey, 'Minor', Minor) and
    ((Major > 14) or ((Major = 14) and (Minor >= 51)));
end;

function Running: Boolean;
var
  Key: String;
begin
  { Match the per-directory mutex in Lifetime.cs. }
  Key := Uppercase(ExpandConstant('{app}\Contour.exe'));
  StringChangeEx(Key, '\', '/', True);
  Result := CheckForMutexes('Local\Contour.' + Key);
end;

function InitializeUninstall: Boolean;
begin
  Result := not Running;
  if not Result then SuppressibleMsgBox(CloseMessage, mbError, MB_OK, IDOK);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
  Existing, Incoming: Int64;
begin
  Result := '';
  if Running then begin
    Result := CloseMessage;
    Exit;
  end;
  if GetPackedVersion(ExpandConstant('{app}\Contour.exe'), Existing) and
     StrToVersion('{#FileVersion}', Incoming) and (ComparePackedVersion(Existing, Incoming) > 0) then begin
    Result := 'Вече е инсталирана по-нова версия на Contour.';
    Exit;
  end;
  if RuntimePresent then Exit;
  DownloadPage.Clear;
  DownloadPage.Add(VcUrl, 'VC_redist.x64.exe', VcHash);
  DownloadPage.Show;
  try
    try
      DownloadPage.Download;
      if not Exec(ExpandConstant('{tmp}\VC_redist.x64.exe'), '/install /passive /norestart',
        '', SW_SHOWNORMAL, ewWaitUntilTerminated, Code) then
        Result := 'Неуспешно стартиране на Visual C++ Runtime. ' + SysErrorMessage(Code)
      else if Code = 3010 then NeedsRestart := True
      else if not RuntimePresent then
        Result := 'Неуспешно инсталиране на Visual C++ Runtime x64. Код ' + IntToStr(Code) + '.';
    except
      Result := 'Проверете интернет връзката или инсталирайте Visual C++ Runtime x64 от Microsoft. ' + GetExceptionMessage;
    end;
  finally
    DownloadPage.Hide;
  end;
end;
