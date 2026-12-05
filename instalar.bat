@echo off
setlocal
cd /d "%~dp0"
title Instalando DualArrow

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "DEST=%LOCALAPPDATA%\Programs\DualArrow"
set "LOG=%TEMP%\DualArrow-instalacion.txt"

echo.
echo   Instalando DualArrow... espera unos segundos.
echo.

if not exist "%CSC%" goto nocsc
if not exist "src\Program.cs" goto nosrc
if not exist "assets\DualArrow.ico" goto nosrc

rem Si DualArrow estaba abierto, lo cerramos para poder actualizarlo
taskkill /im DualArrow.exe /f >nul 2>&1
timeout /t 1 /nobreak >nul

if not exist "%DEST%" mkdir "%DEST%"

rem Paso interno: crear el programa con el compilador que ya trae Windows
"%CSC%" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ /out:"%DEST%\DualArrow.exe" /win32icon:assets\DualArrow.ico /resource:assets\DualArrow.ico,DualArrow.icon.ico /resource:assets\logo.png,DualArrow.logo.png /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll src\*.cs > "%LOG%" 2>&1
if errorlevel 1 goto compileerror

copy /y "LEEME.txt" "%DEST%\LEEME.txt" >nul
copy /y "desinstalar.bat" "%DEST%\desinstalar.bat" >nul

rem Accesos directos: Escritorio y menu Inicio
powershell -NoProfile -ExecutionPolicy Bypass -Command "$s = New-Object -ComObject WScript.Shell; $dir = Join-Path $env:LOCALAPPDATA 'Programs\DualArrow'; $exe = Join-Path $dir 'DualArrow.exe'; $menu = Join-Path ([Environment]::GetFolderPath('Programs')) 'DualArrow'; New-Item -ItemType Directory -Force -Path $menu | Out-Null; foreach ($p in @((Join-Path ([Environment]::GetFolderPath('Desktop')) 'DualArrow.lnk'), (Join-Path $menu 'DualArrow.lnk'))) { $l = $s.CreateShortcut($p); $l.TargetPath = $exe; $l.WorkingDirectory = $dir; $l.Save() }; $l = $s.CreateShortcut((Join-Path $menu 'DualArrow - restaurar flecha del mouse.lnk')); $l.TargetPath = $exe; $l.Arguments = '/restaurar'; $l.WorkingDirectory = $dir; $l.Save(); $l = $s.CreateShortcut((Join-Path $menu 'Desinstalar DualArrow.lnk')); $l.TargetPath = (Join-Path $dir 'desinstalar.bat'); $l.WorkingDirectory = $dir; $l.Save()" >nul 2>&1

echo   ======================================================
echo    LISTO. DualArrow quedo instalado.
echo    - Acceso directo en el Escritorio y en el menu Inicio.
echo    - Se abre ahora mismo. Ya podes borrar el ZIP.
echo   ======================================================
start "" "%DEST%\DualArrow.exe"
timeout /t 5 >nul
exit /b 0

:nocsc
echo   No encontre el compilador que trae Windows:
echo   %CSC%
echo   Mandale una captura de esta ventana a Claude.
echo.
pause
exit /b 1

:nosrc
echo   No encuentro la carpeta "src".
echo   Primero extrae el ZIP: clic derecho, Extraer todo.
echo   Despues abri instalar.bat desde la carpeta extraida.
echo.
pause
exit /b 1

:compileerror
echo   ======================================================
echo    Hubo un error al instalar.
echo    Saca una captura de esta ventana y mandasela a Claude.
echo   ======================================================
echo.
type "%LOG%"
echo.
pause
exit /b 1
