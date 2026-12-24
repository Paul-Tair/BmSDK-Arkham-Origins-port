@echo off
rem Removes Arkham Origins Split-Screen.
rem This window runs installer\SplitScreen-Setup.ps1 with Windows PowerShell, which is part of Windows.
rem "-ExecutionPolicy Bypass" lets this one script run without changing any Windows setting.
setlocal
title Arkham Origins Split-Screen - Uninstall
if not exist "%~dp0installer\SplitScreen-Setup.ps1" (
    echo The installer folder is missing. Extract the whole download first
    echo ^(right-click the zip file, Extract All^), then run Uninstall.bat from the extracted ArkhamOrigins-SplitScreen folder.
    echo.
    pause
    exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\SplitScreen-Setup.ps1" -Action Uninstall
echo.
pause
