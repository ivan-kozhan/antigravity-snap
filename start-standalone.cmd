@echo off
setlocal
set "DIR=%~dp0"
if exist "%DIR%ScreenSnip.exe" (
  start "" "%DIR%ScreenSnip.exe"
) else if exist "%DIR%bin\snip-hotkey.exe" (
  start "" "%DIR%bin\snip-hotkey.exe" --standalone --data-dir "%LOCALAPPDATA%\Screen Snip" --capture-exe "%DIR%bin\snip-capture.exe"
) else (
  echo Please run install.cmd first to build ScreenSnip.exe.
  pause
)
