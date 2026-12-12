@echo off
rem Battle for the Planes - builds the rules engine server (Forge + bridge).
rem Needs: Java JDK 17 or newer (see README). Maven is downloaded automatically.
rem Takes about 3-10 minutes the first time. Result: server\target\planes-server.jar
cd /d "%~dp0"
if not exist "forge\pom.xml" (
  echo Fetching the Forge engine submodule...
  git submodule update --init --depth 1 || goto :fail
)
rem An engine left running from an earlier Play would keep the old jar in use, and Unity would
rem connect to it instead of starting the new one. Close it first.
powershell -NoProfile -Command "Get-CimInstance Win32_Process | Where-Object { $_.Name -like 'java*' -and $_.CommandLine -like '*planes-server.jar*' } | ForEach-Object { Write-Host ('Closing the engine that is still running (process ' + $_.ProcessId + ')'); Stop-Process -Id $_.ProcessId -Force }"
call mvnw.cmd -B -pl server -am package -DskipTests -Dcheckstyle.skip || goto :fail
echo.
echo Done! The engine is at server\target\planes-server.jar
echo You can now press Play in Unity.
pause
exit /b 0
:fail
echo.
echo Build FAILED. Scroll up for the first error, or copy this window's text to Claude.
pause
exit /b 1
