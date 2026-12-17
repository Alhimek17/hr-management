@echo off
cd /d "%~dp0"
where dotnet || exit /b 1
where mongod || (echo Add MongoDB Server bin to PATH & pause & exit /b 1)
if not exist .venv\Scripts\python.exe (py -3 -m venv .venv || exit /b 1)
call npm ci --prefix frontend || exit /b 1
.venv\Scripts\python.exe -m pip install -r lab7\requirements.txt || exit /b 1
.venv\Scripts\python.exe -m playwright install chromium || exit /b 1
.venv\Scripts\python.exe lab7\run.py
set result=%errorlevel%
for /f "delims=" %%i in ('dir /b /ad /o-n reports') do if exist "reports\%%i\index.html" (
  start "" "reports\%%i\index.html"
  goto done
)
:done
pause
exit /b %result%
