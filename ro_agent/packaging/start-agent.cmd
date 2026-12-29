@echo off
setlocal
rem Double-click: the start menu. With a plan's name: starts that plan at once.
rem   start-agent.cmd
rem   start-agent.cmd "PLAN" [--observe] [--allow-active] [--character NAME] [--record-live]
rem Every end closes this window, at the latest after a minute: a window that is left open keeps its conhost.exe.
rem timeout.exe is named with its whole path: the tools of Git have one too, which ends at once.
rem No account or password belongs in here: the menu asks for them and keeps them in a private file.
title ro-agent
if not exist "%~dp0ro_agent.exe" goto missing
rem The first start after unpacking can take many seconds while the virus scanner looks at everything.
echo ro-agent ...
"%~dp0ro_agent.exe" --start %*
set "CODE=%ERRORLEVEL%"
rem With these the program has told what happened by itself. 77: a mistake in the settings.
for %%c in (0 2 3 77 130) do if "%CODE%"=="%%c" exit /b %CODE%
echo.
echo ro_agent.exe: %CODE%
rem 1: Task Manager and taskkill, 15: another program. Any other number: Windows could not run it, or it crashed.
set "WHY=1"
for %%c in (1 15) do if "%CODE%"=="%%c" set "WHY=3"
call :say %WHY%
call :say 4
"%SystemRoot%\System32\timeout.exe" /t 60 >nul 2>nul
exit /b %CODE%

:missing
call :say 2
call :say 4
"%SystemRoot%\System32\timeout.exe" /t 60 >nul 2>nul
exit /b 3

rem cmd.exe breaks Chinese lines apart where its read buffer ends, so it never runs one: they are looked up below.
:say
chcp 65001 >nul
for /f "tokens=1* delims=]" %%a in ('findstr /b "::%1]" "%~f0"') do echo %%b
exit /b

::1]ro_agent.exe 沒有辦法執行，上面是它的代碼。
::1]請重新解壓縮整個 ro-agent 資料夾。防毒軟體擋下來的話，把這個資料夾設為信任。
::2]找不到 ro_agent.exe。
::2]這個檔案要和 ro_agent.exe 放在同一個資料夾裡，不能單獨搬走。想放桌面請建立捷徑。
::3]ro_agent.exe 被強制關閉了。遊戲不會跟著關，但角色沒有人在操作了，請先看一下遊戲畫面。
::3]要繼續的話，再開一次「開始.cmd」，選同一個方案，它會接回原本的遊戲視窗，自己接著玩。
::3]「設定.yaml」的 ask_in_game 寫成 true 的話，接回後要按 F1。
::4]看完可以直接關掉這個視窗，或按任意鍵關閉；放著不管，60 秒後會自己關。
