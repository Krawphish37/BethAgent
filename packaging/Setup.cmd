@echo off
setlocal
rem Sets BethAgent up: checks that it starts, lists the games it reads, connects it to your AI agent.
rem Run it again after moving this folder.
rem   Setup.cmd /noregister     the same, but registers nothing: it only prints and saves the settings
rem The settings file is written as UTF-8, so a folder with letters outside English keeps its name in it.
chcp 65001 >nul
set "H=%~dp0"
set "H=%H:~0,-1%"
set "J=%H:\=\\%"
set "REGISTER=1"
if /i "%~1"=="/noregister" set "REGISTER="
echo BethAgent is in: %H%
echo.

rem .NET is inside bin\: nothing has to be installed first.
rem (not "if errorlevel 1": .NET's own errors have negative numbers, which that lets through)
"%H%\bin\BethAgent.exe" version
if not "%errorlevel%"=="0" (
  echo BethAgent didn't start. If Windows blocked it, see "If Windows warns you" in README.md.
  goto :end
)
echo.
"%H%\bin\BethAgent.exe" packs
echo.
rem Mod Organizer 2: offered in a line, never set unasked
rem (an instance with an empty mods folder is passed over: it would show the game without mods)
for /d %%D in ("%LOCALAPPDATA%\ModOrganizer\*") do if exist "%%~D\ModOrganizer.ini" call :mo2 "%%~D"
goto :mo2done
:mo2
if exist "%~1\mods\" (
  dir /b /ad "%~1\mods" 2>nul | findstr "." >nul || exit /b 0
)
rem (through for: a folder name with an & in it)
for %%A in ("%~1") do (
  echo Mod Organizer 2 is used here: %%~A
  echo   To read that game with its mods: beth.cmd --game ^<name^> SetMO2 "%%~A"   ^(README.md, "With Mod Organizer 2"^)
)
echo.
exit /b 0
:mo2done

rem The settings as a complete file, for agents that take a file or pasted lines.
set "F=%H%\bethagent.mcp.json"
> "%F%" echo {
>> "%F%" echo   "mcpServers": {
>> "%F%" echo     "bethagent": {
>> "%F%" echo       "command": "%J%\\bin\\BethAgent.exe",
>> "%F%" echo       "args": ["mcp", "--home", "%J%"]
>> "%F%" echo     }
>> "%F%" echo   }
>> "%F%" echo }

if not defined REGISTER (
  echo Nothing was registered: Setup.cmd was run with /noregister.
  goto :json
)

rem Claude Code: its command-line program if that is installed; else the copy the Claude desktop app keeps for its
rem Code tab, which is not on the PATH. Both keep their MCP servers in the same place.
set "CLAUDE="
set "APP=Claude Code"
for /f "delims=" %%F in ('where claude 2^>nul') do if not defined CLAUDE set "CLAUDE=%%F"
if defined CLAUDE goto :register
set "APP=the Claude desktop app"
for %%R in ("%LOCALAPPDATA%\Claude-Data" "%APPDATA%\Claude" "%LOCALAPPDATA%\Claude" "%LOCALAPPDATA%\AnthropicClaude") do call :look "%%~R"
if defined CLAUDE goto :register

echo Claude Code wasn't found on this PC, so nothing was registered.
echo.
echo If you use the Claude desktop app: open its Code tab once, so the app sets up Claude Code, then run
echo Setup.cmd again. If it still isn't found, "Connect your agent" in README.md has two other ways.
goto :json

:register
echo Registering BethAgent with %APP% for all your projects...
if not "%APP%"=="Claude Code" echo   with: %CLAUDE%
call "%CLAUDE%" mcp remove bethagent --scope user >nul 2>nul
call "%CLAUDE%" mcp add bethagent --scope user -- "%H%\bin\BethAgent.exe" mcp --home "%H%"
if not "%errorlevel%"=="0" goto :failed
echo.
if "%APP%"=="Claude Code" goto :donecli
echo Done. In the Claude desktop app, start a new session in the Code tab and ask it something like
echo "which games can BethAgent read here?". If it has no BethAgent tools, quit the app completely and open it again.
goto :json
:donecli
echo Done. Start a new Claude Code session and approve the "bethagent" server when it asks. The Claude desktop
echo app's Code tab uses the same registration.
goto :json
:failed
echo That didn't work. Use the settings below instead.

:json
echo.
echo For any other agent (Codex, Gemini CLI, Cursor, LM Studio, the Claude desktop app's Chat tab ...), add this
echo server to its MCP settings:
echo.
echo   "bethagent": {
echo     "command": "%J%\\bin\\BethAgent.exe",
echo     "args": ["mcp", "--home", "%J%"]
echo   }
echo.
echo Most agents keep these under "mcpServers"; VS Code uses "servers". The complete file is saved here as
echo bethagent.mcp.json. README.md has the details.
goto :end

:look
rem %1: a folder the Claude desktop app may keep Claude Code under (a claude-code folder with a folder for each version).
rem Only a claude.exe below a claude-code folder counts: the desktop app itself is a claude.exe too.
if not exist "%~1\" goto :eof
for /f "delims=" %%F in ('dir /b /s /a-d "%~1\claude.exe" 2^>nul ^| findstr /i /c:"claude-code"') do set "CLAUDE=%%F"
goto :eof

:end
echo.
pause
