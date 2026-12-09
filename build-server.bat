@echo off
rem Battle for the Planes - builds the rules engine server (Forge + bridge).
rem Needs: Java JDK 17 or newer (see README). Maven is downloaded automatically.
rem Takes about 3-10 minutes the first time. Result: server\target\planes-server.jar
cd /d "%~dp0"
if not exist "forge\pom.xml" (
  echo Fetching the Forge engine submodule...
  git submodule update --init --depth 1 || goto :fail
)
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
