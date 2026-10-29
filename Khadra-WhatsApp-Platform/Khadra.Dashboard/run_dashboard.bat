@echo off
title Khadra WhatsApp Dashboard (Port 5350)
cd /d "%~dp0"
echo ========================================================
echo   Green Concrete - Khadra WhatsApp Standalone Dashboard
echo   Listening on: http://localhost:5350
echo ========================================================
dotnet run --launch-profile http
pause
