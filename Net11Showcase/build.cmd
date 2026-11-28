@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1" %*
echo.
echo Xong. Log: %~dp0logs\build.log
timeout /t 5 >nul
