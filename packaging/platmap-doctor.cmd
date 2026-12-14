@echo off
rem Platmap doctor. It checks what this copy of the app needs on this machine and writes
rem platmap-doctor.txt in this folder. It changes nothing: the one scan it does is read only.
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
if exist "%HERE%platmap-doctor.txt" (
  type "%HERE%platmap-doctor.txt"
) else (
  echo No report was written in this folder. Look for platmap-doctor.txt in
  echo %LOCALAPPDATA%\Platmap and in %TEMP%.
)
echo.
pause
