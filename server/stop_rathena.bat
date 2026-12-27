@echo off
rem Stop the local rAthena containers (the data stays).
cd /d "%~dp0"
docker compose stop
pause
