@echo off
setlocal
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo The C# compiler was not found. Install .NET Framework 4.8.
  pause
  exit /b 1
)

if not exist bin mkdir bin
"%CSC%" /nologo /optimize+ /codepage:65001 /warn:4 /out:bin\SortSearchSimulator.exe /r:System.Web.Extensions.dll src\*.cs
if errorlevel 1 (
  echo.
  echo Build failed. If the app is already running, close its window and try again.
  if /i not "%~1"=="--build-only" pause
  exit /b 1
)

if /i "%~1"=="--build-only" exit /b 0
bin\SortSearchSimulator.exe %*
if errorlevel 1 if /i not "%~1"=="--test" pause
