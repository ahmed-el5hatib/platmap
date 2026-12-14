@echo off
rem Platmap doctor. It checks what this copy of the app needs on this machine and writes
rem platmap-doctor.txt, next to the app when it can and in the app's own folder when it cannot.
rem It changes nothing: the one scan it does is read only.
setlocal
set "HERE=%~dp0"
echo Checking this copy of Platmap. A big drive takes a minute, so let it finish.
echo.
if not exist "%HERE%coreclr.dll" (
  echo This copy of Platmap needs the .NET 8 desktop runtime, and the runtime is not in this
  echo folder. Install .NET 8 from https://dotnet.microsoft.com/download/dotnet/8.0 or use the
  echo self-contained download, which carries the runtime inside it.
  echo.
)
start /wait "" "%HERE%platmap.exe" --doctor
echo.
rem Installed under Program Files the report cannot sit beside the app, so the doctor puts it in
rem the app's own folder instead. Show it from wherever it actually landed.
set "REPORT=%HERE%platmap-doctor.txt"
if not exist "%REPORT%" set "REPORT=%LOCALAPPDATA%\Platmap\platmap-doctor.txt"
if not exist "%REPORT%" set "REPORT=%TEMP%\platmap-doctor.txt"
if exist "%REPORT%" (
  echo Report: %REPORT%
  echo.
  type "%REPORT%"
) else (
  echo No report was written: not in this folder, not in %LOCALAPPDATA%\Platmap, not in %TEMP%.
  echo That means Platmap could not start at all on this machine. Send this window's text on.
)
echo.
pause
