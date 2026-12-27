@echo off
rem Connect ro_client to the local rAthena (login 127.0.0.1:6900). rAthena must already be running (start_rathena.bat).
start "" "%~dp0..\dist\ro_client.exe" --online --host 127.0.0.1 --port 6900
