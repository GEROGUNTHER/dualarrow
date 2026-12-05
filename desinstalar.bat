@echo off
setlocal
title Desinstalando DualArrow
set "DEST=%LOCALAPPDATA%\Programs\DualArrow"

echo.
echo   Desinstalando DualArrow...

taskkill /im DualArrow.exe /f >nul 2>&1
timeout /t 1 /nobreak >nul

rem Devolver la flecha normal de Windows por las dudas
if exist "%DEST%\DualArrow.exe" "%DEST%\DualArrow.exe" /restaurar /silencioso

rem Borrar accesos directos y colores guardados
powershell -NoProfile -ExecutionPolicy Bypass -Command "Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path ([Environment]::GetFolderPath('Desktop')) 'DualArrow.lnk'); Remove-Item -Recurse -Force -ErrorAction SilentlyContinue (Join-Path ([Environment]::GetFolderPath('Programs')) 'DualArrow'); Remove-Item -Recurse -Force -ErrorAction SilentlyContinue (Join-Path $env:APPDATA 'DualArrow')" >nul 2>&1

echo   Listo. DualArrow se desinstalo.
timeout /t 3 >nul

rem Borra la carpeta del programa (incluido este archivo)
cd /d "%TEMP%"
(goto) 2>nul & rmdir /s /q "%DEST%"
