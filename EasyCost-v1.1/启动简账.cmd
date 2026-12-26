@echo off
setlocal
cd /d "%~dp0"
set "DOTNET_ROOT=%~dp0..\.dotnet"
set "DOTNET_CLI_HOME=%~dp0..\.cli"
set "DOTNET_NOLOGO=1"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "PATH=%DOTNET_ROOT%;%PATH%"
if exist "src\EasyCost.Desktop\bin\Release\net10.0-windows\EasyCost.Desktop.exe" goto launch
dotnet build EasyCost.slnx -c Release -m:1
if errorlevel 1 (
 pause
 exit /b 1
)
:launch
start "" "src\EasyCost.Desktop\bin\Release\net10.0-windows\EasyCost.Desktop.exe"
if errorlevel 1 pause
