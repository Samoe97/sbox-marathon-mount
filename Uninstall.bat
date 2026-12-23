@echo off
title Marathon mount for s^&box
if not exist "%~dp0install.ps1" (
	echo Extract the whole zip first, then run Uninstall.bat from the extracted folder.
	pause
	exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" -Uninstall %*
set result=%errorlevel%
pause
exit /b %result%
