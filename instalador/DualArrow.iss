; DualArrow - instalador directo (DualArrow-Setup.exe), armado por el publicador en cada versión.
; Instala solo para el usuario actual (no pide permisos de administrador), crea los accesos
; directos y registra el desinstalador en "Aplicaciones instaladas" de Windows.
; La versión y el sitio llegan desde el publicador:
;   ISCC /DMyAppVersion=0.7 /DMyAppURL=https://dominio/dualarrow DualArrow.iss

#ifndef MyAppVersion
  #define MyAppVersion "0.0"
#endif
#ifndef MyAppURL
  #define MyAppURL ""
#endif

[Setup]
AppId={{8F3C2A57-6D2B-4E3A-9B5D-2C7A1E4F9D10}
AppName=DualArrow
AppVersion={#MyAppVersion}
AppVerName=DualArrow {#MyAppVersion}
AppPublisher=DualArrow
AppPublisherURL={#MyAppURL}
DefaultDirName={localappdata}\Programs\DualArrow
DefaultGroupName=DualArrow
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
PrivilegesRequired=lowest
OutputDir=..\salida
OutputBaseFilename=DualArrow-Setup
SetupIconFile=..\assets\DualArrow.ico
UninstallDisplayIcon={app}\DualArrow.exe
UninstallDisplayName=DualArrow
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "escritorio"; Description: "Crear un acceso directo en el Escritorio"

[InstallDelete]
; Restos de las versiones instaladas con instalar.bat
Type: files; Name: "{app}\desinstalar.bat"

[Files]
Source: "..\salida\DualArrow.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LEEME.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\DualArrow"; Filename: "{app}\DualArrow.exe"
Name: "{group}\DualArrow - restaurar flecha del mouse"; Filename: "{app}\DualArrow.exe"; Parameters: "/restaurar"
Name: "{group}\Desinstalar DualArrow"; Filename: "{uninstallexe}"
Name: "{userdesktop}\DualArrow"; Filename: "{app}\DualArrow.exe"; Tasks: escritorio

[Run]
; Instalación normal: casilla "Abrir DualArrow" al final
Filename: "{app}\DualArrow.exe"; Description: "Abrir DualArrow"; Flags: nowait postinstall skipifsilent
; Actualización automática (silenciosa): se vuelve a abrir sola. AppHub Cloud instala con /NOABRIR=1
Filename: "{app}\DualArrow.exe"; Flags: nowait; Check: AbrirSola

[Code]
function AbrirSola: Boolean;
begin
  Result := WizardSilent and (ExpandConstant('{param:NOABRIR|0}') <> '1');
end;

[UninstallRun]
; Devolver la flecha normal de Windows antes de borrar
Filename: "{app}\DualArrow.exe"; Parameters: "/restaurar /silencioso"; Flags: runhidden waituntilterminated; RunOnceId: "RestaurarFlecha"

[UninstallDelete]
Type: filesandordirs; Name: "{userappdata}\DualArrow"
