@echo off
cd /d "%~dp0"
where dotnet >nul 2>nul
if errorlevel 1 (
  echo [StudioOps] .NET 10 SDK is required: https://dotnet.microsoft.com/download/dotnet/10.0
  pause
  exit /b 1
)
dotnet run --project src\StudioOps.App\StudioOps.App.csproj
