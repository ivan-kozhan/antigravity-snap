@echo off
setlocal
set "DIR=%~dp0"
if exist "%DIR%bin\snip-hotkey.exe" (
  start "" "%DIR%bin\snip-hotkey.exe" --standalone --data-dir "%USERPROFILE%\.gemini\antigravity\plugin_data\screen-snip" --capture-exe "%DIR%bin\snip-capture.exe"
) else (
  echo Please run install.cmd first to build bin\snip-hotkey.exe.
  echo 请先运行 install.cmd 构建后再启动独立模式。
  pause
)
