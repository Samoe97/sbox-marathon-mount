@echo off
title Marathon mount for s^&box
if not exist "%~dp0install.ps1" (
	echo Extract the whole zip first, then run Install.bat from the extracted folder.
	pause
	exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" %*
set result=%errorlevel%
pause
exit /b %result%
