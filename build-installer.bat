@echo off
rem Thin wrapper so the build also works from a plain cmd prompt.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build-installer.ps1" %*
exit /b %ERRORLEVEL%
