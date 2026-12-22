@echo off
setlocal
cd /d "%~dp0"
if errorlevel 1 exit /b 1

dotnet publish -f net10.0 -r browser-wasm -c Release
if errorlevel 1 exit /b 1

set "APPBUNDLE=%~dp0..\artifacts\bin\plushie-friends\release_browser-wasm\AppBundle"
if not exist "%APPBUNDLE%\index.html" set "APPBUNDLE=%~dp0bin\Release\net10.0\browser-wasm\AppBundle"
if not exist "%APPBUNDLE%\index.html" (
  echo ERROR: published AppBundle was not found.
  exit /b 1
)
for %%I in ("%APPBUNDLE%") do set "APPBUNDLE=%%~fI"

where dotnet-serve >nul 2>nul
if errorlevel 1 (
  echo ERROR: dotnet-serve was not found on PATH. Install it with:
  echo   dotnet tool install -g dotnet-serve
  exit /b 1
)

set "ADDRESS=0.0.0.0"
where tailscale >nul 2>nul
if not errorlevel 1 (
  for /f "usebackq delims=" %%I in (`tailscale ip -4`) do if not "%%I"=="" set "ADDRESS=%%I"
)

echo Serving %APPBUNDLE%
echo Open http://%ADDRESS%:5199/ (if 0.0.0.0, use this PC's LAN IP on the phone)
dotnet serve -d "%APPBUNDLE%" --port 5199 --address %ADDRESS% --open-browser
