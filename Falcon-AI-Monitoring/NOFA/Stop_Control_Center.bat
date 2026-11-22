@echo off
chcp 65001 >nul
echo Stopping Falcon Control Center...

REM Stop only the Control Center server (the process listening on port 5055)
for /f "tokens=5" %%p in ('netstat -ano ^| findstr ":5055" ^| findstr "LISTENING"') do (
    taskkill /F /PID %%p >nul 2>nul
)

REM Close the Control Center desktop window (does not touch your other Edge windows)
powershell -NoProfile -Command "Get-Process msedge -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowTitle -like '*Control Center*' } | ForEach-Object { $_.CloseMainWindow() | Out-Null }"

echo Done. Falcon Control Center has been shut down.
timeout /t 2 >nul
