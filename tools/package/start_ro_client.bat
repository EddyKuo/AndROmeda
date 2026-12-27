@echo off
rem Start the game with the server below. An update replaces this file. For another server make
rem a file my_server.bat beside it, which no update touches, with these two lines:
rem   set HOST=192.168.1.20
rem   set PORT=6900
rem Game files in other places (GRF, HD packs, 3D maps): ro_client.ini, see the readme.
setlocal
set "HOST=127.0.0.1"
set "PORT=7900"
if exist "%~dp0my_server.bat" call "%~dp0my_server.bat"
start "" "%~dp0ro_client.exe" --online --host %HOST% --port %PORT%
