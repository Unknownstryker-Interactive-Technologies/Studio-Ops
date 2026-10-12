@echo off
setlocal
cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 (
  echo [StudioOps] .NET 10 SDK is required: https://dotnet.microsoft.com/download/dotnet/10.0
  echo [StudioOps] or run:  winget install Microsoft.DotNet.SDK.10
  pause
  exit /b 1
)

echo [StudioOps] Running tests...
dotnet run --project tests\StudioOps.Tests\StudioOps.Tests.csproj -c Release
if errorlevel 1 (
  echo [StudioOps] Tests failed. See the output above.
  pause
  exit /b 1
)

echo.
echo [StudioOps] Building a single-file exe (win-x64, no .NET install needed to run it)...
dotnet publish src\StudioOps.App\StudioOps.App.csproj -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true ^
  -o publish
if errorlevel 1 (
  echo [StudioOps] Build failed. See the output above.
  pause
  exit /b 1
)

echo.
echo [StudioOps] Done: %CD%\publish\StudioOps.exe
pause
