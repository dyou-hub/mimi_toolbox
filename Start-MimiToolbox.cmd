@echo off
setlocal
set "MIMI_EXE=%~dp0artifacts\desktop\win-x64\Mimi_toolbox.exe"
if not exist "%MIMI_EXE%" (
  echo Desktop package is missing. Run scripts\Publish-Desktop.ps1 first.
  pause
  exit /b 1
)
start "" "%MIMI_EXE%"
