@echo off
chcp 65001 >nul
cd /d "%~dp0"

echo =======================================================
echo     RESTARTING BINJARRA FALCON AI CONTROL CENTER
echo =======================================================
echo.
echo Closing existing instance...
for /f "tokens=5" %%p in ('netstat -ano ^| findstr ":5055" ^| findstr "LISTENING"') do (
    taskkill /F /PID %%p >nul 2>nul
)
powershell -NoProfile -Command "Get-Process msedge -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowTitle -like '*Control Center*' } | ForEach-Object { $_.CloseMainWindow() | Out-Null }"
ping 127.0.0.1 -n 3 >nul

echo Starting Falcon AI Control Center...
set PYTHONIOENCODING=utf-8
set PYTHONUTF8=1
wscript.exe "%~dp0Falcon_Control_Center.vbs"
echo Launched. The software window will open in a few seconds.
ping 127.0.0.1 -n 2 >nul
exit /b 0
