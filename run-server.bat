@echo off
rem Battle for the Planes - starts the rules engine by hand (Unity normally starts it for you).
cd /d "%~dp0"
rem Separate settings folder, so a regular Forge installation is never touched.
set "APPDATA=%APPDATA%\BattleForThePlanes\engine"
set "LOCALAPPDATA=%LOCALAPPDATA%\BattleForThePlanes\engine"
java -Xmx2g -jar server\target\planes-server.jar
pause
