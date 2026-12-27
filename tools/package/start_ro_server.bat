@echo off
rem Start ro_server (login 7900, char 7121, map 7122) in this window. Ctrl+C stops it and saves online characters.
setlocal
set "SERVER=%~dp0server"
set "PROGRAM=%SERVER%\program\ro_server.exe"
if exist "%PROGRAM%" goto found
rem No server in this folder: the one built in the source tree around it.
set "SERVER=%~dp0..\ro_server"
set "PROGRAM=%~dp0..\build\ro_server\bin\RoServer.Host\Release\net10.0\ro_server.exe"
if exist "%PROGRAM%" goto found
echo There is no server here: "%~dp0server\program\ro_server.exe"
pause
exit /b 1

:found
docker compose -f "%SERVER%\docker\compose.yml" up -d --wait
if errorlevel 1 (
  echo Docker is not running or the database could not start. Start Docker Desktop first.
  pause
  exit /b 1
)
title ro_server
cd /d "%SERVER%"
"%PROGRAM%"
pause
