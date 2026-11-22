@echo off
REM Binjarra Falcon AI - Control Center launcher
REM Delegates to the silent VBS launcher so the backend keeps running after this
REM batch file exits (no console window, no terminal logs; logs show inside the app).
cd /d "%~dp0"
set PYTHONIOENCODING=utf-8
set PYTHONUTF8=1
wscript.exe "%~dp0Falcon_Control_Center.vbs"
exit /b 0
