@echo off
setlocal
if exist "%~dp0.tools\dotnet\dotnet.exe" set "DOTNET_ROOT=%~dp0.tools\dotnet"
set "MFSP_EXE=%~dp0artifacts\preview\FilePlayer.exe"
if not exist "%MFSP_EXE%" (
  echo FilePlayer has not been built. Run BUILD.ps1 first.
  pause
  exit /b 1
)
start "" "%MFSP_EXE%"
