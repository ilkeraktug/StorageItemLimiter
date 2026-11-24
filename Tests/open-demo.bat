@echo off
rem Builds the mod, starts RimWorld 1.7 with the test profile and opens a demo map:
rem a limited stockpile, a limited shelf, two linked shelves, an over-limit stockpile and loose items.
rem The game stays open. Steam must be running. Your own saves and mod list are not touched.
setlocal
set "BASH=%ProgramFiles%\Git\bin\bash.exe"
if not exist "%BASH%" (
  echo Git Bash not found at "%BASH%".
  pause
  exit /b 1
)
"%BASH%" "%~dp0run-tests.sh" --keep-open demo.
echo.
echo The demo map is open in RimWorld. Close the game when you are done.
pause
