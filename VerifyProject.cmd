@echo off
setlocal
cd /d "%~dp0"
if not exist "vision\.venv\Scripts\python.exe" (
    echo Run SetupVision.cmd first.
    exit /b 1
)
if "%~1"=="" (
    "vision\.venv\Scripts\python.exe" -B Tools\project_tasks.py quick
) else (
    "vision\.venv\Scripts\python.exe" -B Tools\project_tasks.py %*
)
exit /b %ERRORLEVEL%
