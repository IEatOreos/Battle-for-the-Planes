@echo off
rem Battle for the Planes - starts the rules engine by hand (Unity normally starts it for you).
cd /d "%~dp0"
java -Xmx2g -jar server\target\planes-server.jar
pause
