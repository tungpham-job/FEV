; Bộ cài FURU Tool Launcher. Chạy build_setup.bat để build, không mở file này trực tiếp.
; Cài cho tài khoản Windows đang đăng nhập, không cần quyền quản trị.
;
; Launcher tự cập nhật bằng: /VERYSILENT hoặc /SILENT, /SUPPRESSMSGBOXES /NORESTART /UPDATE=1 /DIR=... /REOPEN=... /LOG=...
; Khi có /UPDATE=1, launcher được mở lại dù cài xong hay cài hỏng; thư mục cài chưa có launcher thì mở file ở /REOPEN.

#ifndef AppFiles
  #error Run build_setup.bat
#endif
#define AppExe "FuruToolLauncher.exe"
#define AppVer GetStringFileInfo(AddBackslash(AppFiles) + AppExe, "ProductVersion")

; TestBuild: bản để thử bộ cài, tách khỏi bản thật và không tạo shortcut hay mục khởi động
#ifdef TestBuild
  #define AppTitle "FURU Tool Launcher (test)"
  #define AppKey "FuruToolLauncher.Test"
#else
  #define AppTitle "FURU Tool Launcher"
  #define AppKey "FuruToolLauncher"
#endif

[Setup]
AppId={#AppKey}
AppName={#AppTitle}
AppVersion={#AppVer}
AppVerName={#AppTitle} {#AppVer}
AppPublisher=FurukawaDenki(FEV)
VersionInfoVersion={#AppVer}
PrivilegesRequired=lowest
; Cùng một đường dẫn trên mọi máy. Không đặt trong C:\tool\FURU_TOOLS vì FDIS-Update xóa file không có ở nguồn.
; Phải khớp với Installation.DefaultFolder
DefaultDirName=C:\tool\FuruToolLauncher
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputBaseFilename=FuruToolLauncher-Setup
SetupIconFile=..\src\FuruToolLauncher\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=no
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ja"; MessagesFile: "compiler:Languages\Japanese.isl"

[CustomMessages]
en.InstallFor=Windows account:
ja.InstallFor=インストール先の Windows アカウント:
en.FileInUse=This file is in use, so nothing was changed. Exit FURU Tool Launcher from its icon in the notification area, then run Setup again.
ja.FileInUse=次のファイルが使用中のため、何も変更していません。通知領域のアイコンから FURU Tool Launcher を終了して、もう一度実行してください。

[Files]
Source: "{#AppFiles}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

#ifndef TestBuild
[Icons]
Name: "{userprograms}\{#AppTitle}"; Filename: "{app}\{#AppExe}"

[Registry]
; Tên phải khớp với Installation.RunValue
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#AppKey}"; ValueData: """{app}\{#AppExe}"""; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"; ValueType: none; ValueName: "{#AppKey}"; Flags: uninsdeletevalue
#endif

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppTitle}}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\{#AppExe}"; Flags: nowait skipifnotsilent; Check: not IsUpdate

[UninstallRun]
Filename: "{app}\{#AppExe}"; Parameters: "--quit"; RunOnceId: "Quit"

[Code]
function IsUpdate: Boolean;
begin
  Result := ExpandConstant('{param:UPDATE|0}') = '1';
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo, MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := CustomMessage('InstallFor') + NewLine + Space + GetUserNameString + NewLine + NewLine + MemoDirInfo;
end;

{ Trả về file đầu tiên không thay được, hoặc chuỗi rỗng }
function FindLockedFile(const Dir: String): String;
var
  Rec: TFindRec;
  Stream: TFileStream;
begin
  Result := '';
  if not FindFirst(Dir + '\*', Rec) then Exit;
  try
    repeat
      if Rec.Attributes and FILE_ATTRIBUTE_DIRECTORY <> 0 then
      begin
        if (Rec.Name <> '.') and (Rec.Name <> '..') then
          Result := FindLockedFile(Dir + '\' + Rec.Name);
      end
      else
      try
        Stream := TFileStream.Create(Dir + '\' + Rec.Name, fmOpenReadWrite or fmShareExclusive);
        Stream.Free;
      except
        Result := Dir + '\' + Rec.Name;
      end;
    until (Result <> '') or not FindNext(Rec);
  finally
    FindClose(Rec);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Exe, Locked: String;
  Code, Tries: Integer;
begin
  Result := '';
  Exe := ExpandConstant('{app}\{#AppExe}');
  if not FileExists(Exe) then Exit;
  { Launcher tự lưu và thoát; lệnh này chờ đến khi nó thoát hẳn }
  Exec(Exe, '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);

  { Cài hỏng giữa chừng sẽ để lại lẫn file cũ và mới, nên phải chắc chắn thay được mọi file rồi mới bắt đầu }
  for Tries := 1 to 20 do
  begin
    Locked := FindLockedFile(ExpandConstant('{app}'));
    if Locked = '' then Exit;
    Sleep(500);
  end;
  Log('File in use: ' + Locked);
  Result := CustomMessage('FileInUse') + #13#10#13#10 + Locked;
end;

procedure DeinitializeSetup;
var
  Exe: String;
  Code: Integer;
begin
  if not IsUpdate then Exit;
  Exe := ExpandConstant('{param:DIR|}') + '\{#AppExe}';
  if not FileExists(Exe) then Exe := ExpandConstant('{param:REOPEN|}');
  if FileExists(Exe) then
    Exec(Exe, '', ExtractFileDir(Exe), SW_SHOWNORMAL, ewNoWait, Code);
end;