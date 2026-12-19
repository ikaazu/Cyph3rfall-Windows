@echo off
setlocal
if defined PROCESSOR_ARCHITEW6432 (
  echo Please run this installer from 64-bit Windows Explorer.
  goto failed
)
if /I not "%PROCESSOR_ARCHITECTURE%"=="AMD64" (
  echo This build requires Windows x64.
  goto failed
)
if not exist "%~dp0Cyph3rfall.scr" (
  echo Extract the entire ZIP before running Install.cmd.
  goto failed
)
if exist "%SystemRoot%\System32\Cyph3rfall.scr" (
  echo Close Screen Saver Settings and quit the optional tray app before updating.
  choice /M "Replace the installed Cyph3rfall screen saver with version 1.0"
  if errorlevel 2 exit /b 1
  if not errorlevel 1 exit /b 1
)
copy /b /y "%~dp0Cyph3rfall.scr" "%SystemRoot%\System32\Cyph3rfall.scr" >nul
if errorlevel 1 (
  echo Copy failed. Right-click Install.cmd and choose Run as administrator.
  goto failed
)
fc /b "%~dp0Cyph3rfall.scr" "%SystemRoot%\System32\Cyph3rfall.scr" >nul
if errorlevel 1 (
  echo File verification failed. Close any running preview and retry.
  goto failed
)
echo Installed Cyph3rfall. Open Change screen saver from Start and select Cyph3rfall.
pause
exit /b 0
:failed
pause
exit /b 1
