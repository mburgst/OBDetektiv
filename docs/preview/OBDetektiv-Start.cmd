@echo off
setlocal EnableExtensions DisableDelayedExpansion
set "ERRORLEVEL="
set "onlyCheck="
if /i "%~1"=="--check" set "onlyCheck=1"
echo OBDetektiv - .NET 10 Runtime
if not exist "%~dp0OBDetektiv.Desktop.exe" goto incomplete
if not exist "%~dp0OBDetektiv.Desktop.runtimeconfig.json" goto incomplete
call :test x64
if not "%errorlevel%"=="0" goto required
call :test x86
if not "%errorlevel%"=="0" goto optional
if defined onlyCheck exit /b 0
:launch
rem START preserves a previous error on success. Clear the optional x86 result.
call :clearStatus
start "" /D "%~dp0" "%~dp0OBDetektiv.Desktop.exe"
exit /b %errorlevel%

:clearStatus
exit /b 0

:test
if not exist "%~dp0artifacts\probe-%1\OBDetektiv.Cli.exe" goto missing
"%~dp0artifacts\probe-%1\OBDetektiv.Cli.exe" runtime-check %1 2>nul
if not "%errorlevel%"=="0" exit /b 1
echo %1 OK
exit /b 0
:missing
echo %1 - OBDetektiv.Cli.exe fehlt. Bitte das ZIP vollstaendig entpacken.
exit /b 1

:optional
echo x86 OPTIONAL - 32-Bit-J2534 ist nicht startbereit.
echo Desktop und ELM327 bleiben mit x64 verfuegbar.
echo Bei Bedarf .NET Runtime 10 x86 und die entpackten Dateien pruefen.
echo https://dotnet.microsoft.com/download/dotnet/10.0
if defined onlyCheck exit /b 1
echo Weiter zum Desktop
pause
goto launch

:required
echo x64 FEHLER - .NET Runtime 10 x64 und die entpackten Dateien pruefen.
echo https://dotnet.microsoft.com/download/dotnet/10.0
goto stop
:incomplete
echo OBDetektiv.Desktop fehlt. Bitte das ZIP vollstaendig entpacken.
:stop
if not defined onlyCheck pause
exit /b 2
