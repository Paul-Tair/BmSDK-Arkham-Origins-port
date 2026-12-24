@echo off
rem Installs BmSDK-AO.
rem This window runs installer\BmSDK-AO-Setup.ps1 with Windows PowerShell, which is part of Windows.
rem "-ExecutionPolicy Bypass" lets this one script run without changing any Windows setting.
setlocal
title BmSDK-AO - Install
if not exist "%~dp0installer\BmSDK-AO-Setup.ps1" (
    echo The installer folder is missing. Extract the whole download first
    echo ^(right-click the zip file, Extract All^), then run Install.bat from the extracted BmSDK-AO folder.
    echo.
    pause
    exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\BmSDK-AO-Setup.ps1" -Action Install
echo.
pause
