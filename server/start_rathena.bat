@echo off
rem Start the local rAthena (login 6900) in Docker. It keeps running in the background; stop it with stop_rathena.bat.
cd /d "%~dp0"
docker compose up -d
if errorlevel 1 (
  echo Docker is not running or rAthena could not start. Start Docker Desktop first.
)
pause
