@echo off
setlocal
set "DIR=%~dp0"
if exist "%DIR%bin\snip-hotkey.exe" (
  start "" "%DIR%bin\snip-hotkey.exe" --standalone --data-dir "%USERPROFILE%\.gemini\antigravity\plugin_data\screen-snip" --capture-exe "%DIR%bin\snip-capture.exe"
) else (
  echo Please run install.cmd first to build bin\snip-hotkey.exe.
  pause
)
