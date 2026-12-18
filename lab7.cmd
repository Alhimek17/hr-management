@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul || exit /b 1
where mongod >nul 2>nul || set "LAB_MONGO_PORT=27017"
if not exist .venv\Scripts\python.exe (
  python -m venv .venv || exit /b 1
)
if not exist frontend\node_modules\.bin\ng.cmd (
  call npm.cmd ci --prefix frontend || exit /b 1
)
.venv\Scripts\python.exe -c "import playwright" 2>nul || (
  .venv\Scripts\python.exe -m pip install -r lab7\requirements.txt || exit /b 1
)
if exist "%ProgramFiles%\Google\Chrome\Application\chrome.exe" set "LAB_CHROMIUM=%ProgramFiles%\Google\Chrome\Application\chrome.exe"
if not defined LAB_CHROMIUM (
  .venv\Scripts\python.exe -m playwright install chromium || exit /b 1
  for /f "delims=" %%i in ('.venv\Scripts\python.exe -c "from playwright.sync_api import sync_playwright; print(sync_playwright().start().chromium.executable_path)"') do set "CHROME_BIN=%%i"
)
.venv\Scripts\python.exe lab7\run.py
set result=%errorlevel%
for /f "delims=" %%i in ('dir /b /ad /o-n reports') do if exist "reports\%%i\index.html" (
  start "" "reports\%%i\index.html"
  goto done
)
:done
pause
exit /b %result%
