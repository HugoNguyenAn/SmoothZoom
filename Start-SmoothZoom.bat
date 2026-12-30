@echo off
chcp 65001 >nul
set "APP_EXE=%~dp0SmoothZoom.exe"
if not exist "%APP_EXE%" (
    echo [LOI] Khong tim thay SmoothZoom.exe tai %APP_EXE%
    pause
    exit /b 1
)
start "" "%APP_EXE%" %*
exit /b 0
